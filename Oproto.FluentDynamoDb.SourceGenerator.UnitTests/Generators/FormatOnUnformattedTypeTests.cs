using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issues #340 and #362: <c>[DynamoDbAttribute(Format = ...)]</c> on a <c>string</c>, <c>Guid</c>, <c>Ulid</c>,
/// <c>bool</c> or <c>byte[]</c> property (and the nullable forms). These types have no text format that the mapper
/// applies and reads back. The generated write cast the value to <c>IFormattable</c> (<c>CS0030</c>) and the generated
/// read assigned the string to the property (<c>CS0029</c>), so the entity did not compile. The generator reports
/// DYNDB145 on the property and generates no code for the entity, like DYNDB128 (char, TimeSpan) and DYNDB138 (enum).
/// </summary>
[Trait("Category", "Unit")]
public class FormatOnUnformattedTypeTests
{
    private const string UlidType =
        "namespace System { public readonly struct Ulid : IEquatable<Ulid> { private readonly string _v; "
        + "private Ulid(string v) { _v = v; } public static Ulid Parse(string s) => new Ulid(s); "
        + "public override string ToString() => _v; public bool Equals(Ulid o) => _v == o._v; "
        + "public override bool Equals(object? o) => o is Ulid u && Equals(u); "
        + "public override int GetHashCode() => _v?.GetHashCode() ?? 0; } }\n";
    private static string Source(string ns, string type, string format, string attributes = "") => $@"
#nullable enable
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
{UlidType}
namespace {ns}
{{
    [DynamoDbTable(""holders"")]
    public partial class Holder
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        {attributes}[DynamoDbAttribute(""v"", Format = ""{format}"")] public {type} V {{ get; set; }}
    }}
}}";
    public static TheoryData<string, string> UnformattedTypes => new()
    {
        { "string", "X" },
        { "string?", "X" },
        { "Guid", "N" },
        { "Guid?", "N" },
        { "Ulid", "N" },
        { "Ulid?", "N" },
        { "bool", "X" },
        { "bool?", "X" },
        { "byte[]", "X" },
        { "byte[]?", "X" },
        { "System.Guid", "D" },
        { "System.String", "D" },
    };
    [Theory]
    [MemberData(nameof(UnformattedTypes))]
    public void FormatOnAnUnformattedType_IsReportedOnce_AndGeneratesNoEntityCode(string type, string format)
    {
        var (generated, diagnostics) = Generate(Source(NextNamespace("Fmt340"), type, format));
        var errors = diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        var error = errors.Should().ContainSingle($"{type} with a Format is one error and no CS error in a generated file").Subject;
        error.Id.Should().Be("DYNDB145");
        var message = error.GetMessage();
        message.Should().Contain("'V'").And.Contain($"'{format}'");
        generated.Should().NotContain(g => g.Contains("class Holder"), "an entity with the error generates no code");
    }
    [Fact]
    public void FormatOnAString_ReproducesIssue340_AsDyndb145_NotAsCs0030()
    {
        var (_, diagnostics) = Generate(Source(NextNamespace("Fmt340a"), "string", "X"));
        diagnostics.Select(d => d.Id).Should().Contain("DYNDB145");
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error && d.Id.StartsWith("CS", StringComparison.Ordinal)).Should().BeEmpty();
    }
    [Fact]
    public void FormatOnAKeyProperty_OfAnUnformattedType_IsReported()
    {
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Fmt362k")}
{{
    [DynamoDbTable(""holders"")]
    public partial class Holder
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"", Format = ""N"")] public Guid Pk {{ get; set; }}
    }}
}}";
        var (generated, diagnostics) = Generate(source);
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Id).Should().Equal("DYNDB145");
        generated.Should().NotContain(g => g.Contains("class Holder"));
    }
    [Theory]
    [InlineData("public string Sk => \"PROFILE\";", "an expression-bodied constant key")]
    [InlineData("public string Sk { get; } = \"PROFILE\";", "a read-only constant key")]
    public void FormatOnAConstantStringKey_IsReported_LikeOnAnyOtherString(string declaration, string name)
    {
        // The mapper writes a constant key as the text of the constant and never applies a Format to it
        var source = $@"
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Fmt340c")}
{{
    [DynamoDbTable(""holders"")]
    public partial class Holder
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"", Format = ""X"")] {declaration}
    }}
}}";
        var (generated, diagnostics) = Generate(source);
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Id).Should().Equal(new[] { "DYNDB145" }, name);
        generated.Should().NotContain(g => g.Contains("class Holder"));
    }
    [Theory]
    [InlineData("public string Sk => \"PROFILE\";")]
    [InlineData("public string Sk { get; } = \"PROFILE\";")]
    public void ConstantStringKey_WithoutAFormat_StillCompiles(string declaration)
    {
        var source = $@"
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Fmt340d")}
{{
    [DynamoDbTable(""holders"")]
    public partial class Holder
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] {declaration}
    }}
}}";
        var (generated, diagnostics) = Generate(source);
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();
        generated.Should().Contain(g => g.Contains("class Holder"));
    }
    [Fact]
    public void FormatOnAStreamConvertedEntity_GeneratesNoStreamMapper()
    {
        var cases = new[]
        {
            new StreamCase("string format", "string", "\"text\"", AttributeArgs: ", Format = \"X\""),
            new StreamCase("Guid format", "Guid", "Guid.Empty", AttributeArgs: ", Format = \"N\""),
        };
        var compilation = StreamCompilation.Compile(StreamCompilation.BuildSource(NextNamespace("Fmt340s"), cases));
        compilation.GeneratorDiagnostics.Where(d => d.Id == "DYNDB145").Should().HaveCount(cases.Length, "one error for each entity");
        for (var i = 0; i < cases.Length; i++)
        {
            var cls = StreamCompilation.ClassName(i);
            compilation.GeneratedSources.Should().NotContainKey(cls + "StreamMapper.g.cs", $"{cases[i].Name} is an entity with an error and generates no code");
        }
    }
    [Theory]
    [InlineData("int", "D5")]
    [InlineData("long", "D8")]
    [InlineData("decimal", "F2")]
    [InlineData("double", "F3")]
    [InlineData("float", "F1")]
    [InlineData("DateTime", "yyyy-MM-dd")]
    [InlineData("DateTimeOffset", "yyyy-MM-dd")]
    [InlineData("DateOnly", "yyyy-MM-dd")]
    [InlineData("TimeOnly", "HH:mm")]
    [InlineData("int?", "D5")]
    public void FormatOnATypeThatHasOne_StillCompiles(string type, string format)
    {
        var (generated, diagnostics) = Generate(Source(NextNamespace("Fmt340ok"), type, format));
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();
        generated.Should().Contain(g => g.Contains("class Holder"));
    }
    [Fact]
    public void FormatOnAnEncryptedString_IsNotApplied_AndIsNotReported()
    {
        // [Encrypted] picks the encrypted conversion before the format: a Format on it is not applied (existing behavior)
        var (generated, diagnostics) = Generate(Source(NextNamespace("Fmt340e"), "string", "X", "[Encrypted] "));
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();
        generated.Should().Contain(g => g.Contains("class Holder"));
    }
    [Fact]
    public void FormatOnAListOfStrings_IsNotApplied_AndIsNotReported()
    {
        // A Format is not applied to the elements of a list (same as for List<enum>, DYNDB138)
        var (generated, diagnostics) = Generate(Source(NextNamespace("Fmt340l"), "List<string>", "X"));
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();
        generated.Should().Contain(g => g.Contains("class Holder"));
    }
    [Theory]
    [InlineData("string", true)]
    [InlineData("System.String", true)]
    [InlineData("Guid", true)]
    [InlineData("System.Guid", true)]
    [InlineData("Ulid", true)]
    [InlineData("System.Ulid", true)]
    [InlineData("bool", true)]
    [InlineData("System.Boolean", true)]
    [InlineData("byte[]", true)]
    [InlineData("System.Byte[]", true)]
    [InlineData("int", false)]
    [InlineData("decimal", false)]
    [InlineData("DateTime", false)]
    [InlineData("DateOnly", false)]
    [InlineData("TimeOnly", false)]
    [InlineData("DateTimeOffset", false)]
    public void ScalarConversionEmitter_KnowsWhichTypesHaveNoFormat(string baseType, bool noFormat)
    {
        ScalarConversionEmitter.HasNoFormat(baseType).Should().Be(noFormat);
    }
}
