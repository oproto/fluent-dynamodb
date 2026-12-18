using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// A <c>Prefix</c> on a partition or sort key is only valid on a string key (GitHub issue #291). The mapper
/// writes a prefixed key as the string "prefix#value", but reads a typed key back with the plain attribute
/// reader (<c>int.Parse(pk.N)</c>, <c>bool</c> reads <c>BOOL</c>), so every typed read threw and
/// <c>CreateTableAsync</c> declared a number key for a string value. The combination is DYNDB129.
/// </summary>
[Trait("Category", "Unit")]
public class KeyPrefixOnNonStringKeyTests
{
    private static IEnumerable<Diagnostic> Errors(IEnumerable<Diagnostic> diagnostics) =>
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error);

    private static string Source(string pkAttribute, string pkType, string skAttribute, string skType) => $@"
#nullable enable
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Kpfx")}
{{
    public enum Shade {{ Red = 1, Green = 2 }}

    [DynamoDbTable(""keys"")]
    public partial class Keyed
    {{
        {pkAttribute}[DynamoDbAttribute(""pk"")] public {pkType} Pk {{ get; set; }}{Initializer(pkType)}
        {skAttribute}[DynamoDbAttribute(""sk"")] public {skType} Sk {{ get; set; }}{Initializer(skType)}
    }}
}}";

    private static string Initializer(string type) => type == "string" ? " = string.Empty;" : string.Empty;

    public static TheoryData<string> NonStringKeyTypes => new()
    {
        "int", "long", "decimal", "double", "float", "bool", "Guid", "DateTime", "DateTimeOffset", "DateOnly", "TimeOnly", "Shade",
    };

    [Theory]
    [MemberData(nameof(NonStringKeyTypes))]
    public void PrefixOnATypedPartitionKey_IsReportedAsDyndb129(string type)
    {
        var (_, diagnostics) = Generate(Source("[PartitionKey(Prefix = \"K\")]", type, "[SortKey]", "string"));

        var error = Errors(diagnostics).Should().ContainSingle().Subject;
        error.Id.Should().Be("DYNDB129");
        error.GetMessage().Should().Contain("'Pk'").And.Contain(type).And.Contain("cannot have a Prefix");
    }

    [Theory]
    [MemberData(nameof(NonStringKeyTypes))]
    public void PrefixOnATypedSortKey_IsReportedAsDyndb129(string type)
    {
        var (_, diagnostics) = Generate(Source("[PartitionKey]", "string", "[SortKey(Prefix = \"K\")]", type));

        var error = Errors(diagnostics).Should().ContainSingle().Subject;
        error.Id.Should().Be("DYNDB129");
        error.GetMessage().Should().Contain("'Sk'").And.Contain(type).And.Contain("cannot have a Prefix");
    }

    [Theory]
    [InlineData("int?")]
    [InlineData("Guid?")]
    [InlineData("DateTime?")]
    [InlineData("Shade?")]
    [InlineData("byte[]")]
    public void PrefixOnANullableOrByteArrayKey_IsReportedAsDyndb129(string type)
    {
        var (_, diagnostics) = Generate(Source("[PartitionKey(Prefix = \"K\")]", type, "[SortKey]", "string"));

        var errors = Errors(diagnostics).ToList();
        errors.Select(d => d.Id).Should().Contain("DYNDB129");
        errors.Where(d => d.Id == "DYNDB129").Select(d => d.GetMessage()).Should().ContainMatch("*'Pk'*");
    }

    [Fact]
    public void PrefixOnBothKeys_ReportsOneErrorPerKey()
    {
        var (_, diagnostics) = Generate(Source("[PartitionKey(Prefix = \"A\")]", "int", "[SortKey(Prefix = \"B\")]", "Guid"));

        var errors = Errors(diagnostics).ToList();
        errors.Should().HaveCount(2).And.OnlyContain(d => d.Id == "DYNDB129");
        errors.Select(d => d.GetMessage()).Should().Contain(m => m.Contains("'Pk'")).And.Contain(m => m.Contains("'Sk'"));
    }

    [Fact]
    public void PrefixOnATypedKeyOfAnEntityThatHasIndexKeys_IsReportedAsDyndb129()
    {
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Kpfxi")}
{{
    [DynamoDbTable(""keys"")]
    public partial class Indexed
    {{
        [PartitionKey(Prefix = ""K"")] [GsiPartitionKey(""by-pk"")] [DynamoDbAttribute(""pk"")] public int Pk {{ get; set; }}
        [SortKey] [LsiSortKey(""by-sk"")] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
    }}
}}";

        var (_, diagnostics) = Generate(source);

        Errors(diagnostics).Should().ContainSingle().Which.Id.Should().Be("DYNDB129");
    }

    [Fact]
    public void TypedIndexKeysWithoutAPrefix_AreNotReported()
    {
        // The index key attributes have no Prefix setting, so a typed index key stays valid
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Kpfxg")}
{{
    [DynamoDbTable(""keys"")]
    public partial class Indexed
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
        [GsiPartitionKey(""by-n"")] [DynamoDbAttribute(""n"")] public int N {{ get; set; }}
        [GsiSortKey(""by-n"")] [DynamoDbAttribute(""d"")] public DateTime D {{ get; set; }}
        [LsiSortKey(""by-g"")] [DynamoDbAttribute(""g"")] public Guid G {{ get; set; }}
    }}
}}";

        var (_, diagnostics) = Generate(source);

        diagnostics.Should().NotContain(d => d.Id == "DYNDB129");
        Errors(diagnostics).Should().BeEmpty();
    }

    [Theory]
    [InlineData("string")]
    [InlineData("string?")]
    public void PrefixOnAStringKey_StillCompiles(string type)
    {
        var (generated, diagnostics) = Generate(Source("[PartitionKey(Prefix = \"K\")]", type, "[SortKey(Prefix = \"S\", Separator = \"_\")]", type));

        Errors(diagnostics).Should().BeEmpty();
        diagnostics.Should().NotContain(d => d.Id == "DYNDB129");
        generated.Should().Contain(g => g.Contains("\"K\"") && g.Contains("\"S\""));
    }

    [Fact]
    public void ComputedKeyWithThePrefixInTheFormat_StillCompiles()
    {
        // The migration from a prefixed typed key: a string key built from the value
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Kpfxc")}
{{
    [DynamoDbTable(""keys"")]
    public partial class Computed
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""C#{{CustomerId}}"")] public string Pk {{ get; set; }} = string.Empty;
        [Extracted(""Pk"", 0)] public int CustomerId {{ get; set; }}
        [SortKey] [DynamoDbAttribute(""sk"")] [Computed(""D#{{Day:yyyy-MM-dd}}"")] public string Sk {{ get; set; }} = string.Empty;
        [Extracted(""Sk"", 0)] public DateTime Day {{ get; set; }}
    }}
}}";

        var (generated, diagnostics) = Generate(source);

        Errors(diagnostics).Should().BeEmpty();
        diagnostics.Should().NotContain(d => d.Id == "DYNDB129");
        generated.Should().Contain(g => g.Contains("C#"));
    }

    [Fact]
    public void PrefixDiagnostic_MessageSatisfiesRs1032()
    {
        var descriptor = Oproto.FluentDynamoDb.SourceGenerator.Diagnostics.DiagnosticDescriptors.PrefixNotSupportedForNonStringKey;
        var message = descriptor.MessageFormat.ToString();

        message.Should().NotContain("\n").And.NotContain("\r");
        message.Should().Be(message.Trim());
        message.Should().NotEndWith(".");
        message.Should().NotContain(". ");
        descriptor.Id.Should().Be("DYNDB129");
        descriptor.DefaultSeverity.Should().Be(DiagnosticSeverity.Error);
    }
}
