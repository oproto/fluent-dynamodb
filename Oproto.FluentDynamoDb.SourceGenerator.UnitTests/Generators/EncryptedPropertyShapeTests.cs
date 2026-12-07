using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issue #314: <c>[Encrypted]</c> encrypts one value per property (the text of the value, or the raw bytes of a
/// <c>byte[]</c>). On a collection, a map, a nested entity, a GeoLocation or a JSON blob the generated mapper did not
/// compile (CS0117 <c>Parse</c>, CS1525) or stored the encryption of the type name. Each of those shapes is now the
/// error DYNDB133, which stops generation for the entity and names the property, the type and the category.
/// </summary>
[Trait("Category", "Unit")]
public class EncryptedPropertyShapeTests
{
    private static string Source(string ns, string attributes, string type) => $@"
#nullable enable
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    public enum Color {{ Red = 1, Green = 2 }}
    public struct GeoLocation {{ public double Latitude; public double Longitude; }}
    [DynamoDbEntity]
    public partial class Addr {{ [DynamoDbAttribute(""street"")] public string Street {{ get; set; }} = string.Empty; }}
    [DynamoDbTable(""secrets"")]
    public partial class Secret
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [Encrypted] {attributes} [DynamoDbAttribute(""v"")] public {type} V {{ get; set; }}
    }}
}}";

    public static TheoryData<string, string, string, string> RejectedShapes => new()
    {
        { "", "List<string>", "List<string>", "a collection" },
        { "", "HashSet<string>", "HashSet<string>", "a collection" },
        { "", "string[]", "string[]", "a collection" },
        { "", "int[]", "int[]", "a collection" },
        { "", "List<byte[]>", "List<byte[]>", "a collection" },
        { "", "List<Addr>", "List<Addr>", "a collection" },
        { "[DynamoDbMap]", "List<Addr> with DynamoDbMap", "List<Addr>", "a collection" },
        { "", "Dictionary<string, string>", "Dictionary<string, string>", "a map" },
        { "[DynamoDbMap]", "Dictionary with DynamoDbMap", "Dictionary<string, string>", "a map" },
        { "[DynamoDbMap]", "Addr with DynamoDbMap", "Addr", "a nested entity" },
        { "", "Addr", "Addr", "a nested entity" },
        { "", "GeoLocation", "GeoLocation", "a GeoLocation" },
        { "[JsonBlob]", "Addr with JsonBlob", "Addr", "a JSON blob" },
    };

    [Theory]
    [MemberData(nameof(RejectedShapes))]
    public void EncryptedOnAnUnsupportedShape_IsReportedAsDyndb133_AndGeneratesNoEntityCode(
        string attributes, string label, string type, string category)
    {
        var (generated, diagnostics) = Generate(Source(NextNamespace("Enc314"), attributes, type), withSystemTextJson: true);

        var errors = diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        errors.Should().ContainSingle($"{label} is reported once and nothing else fails").Which.Id.Should().Be("DYNDB133");
        var message = errors[0].GetMessage();
        message.Should().Contain("'V'").And.Contain("[Encrypted]").And.Contain(category);
        message.Should().NotEndWith(".", "RS1032: a message is one sentence without a trailing period");
        generated.Should().NotContain(g => g.Contains("class Secret"), $"{label} generates no code for the entity");
    }

    [Theory]
    [InlineData("string")]
    [InlineData("string?")]
    [InlineData("int")]
    [InlineData("int?")]
    [InlineData("DateTime")]
    [InlineData("Guid")]
    [InlineData("TimeSpan")]
    [InlineData("byte[]")]
    [InlineData("byte[]?")]
    [InlineData("Color")]
    [InlineData("Color?")]
    [InlineData("decimal?")]
    [InlineData("System.Version?")]
    public void EncryptedOnASingleValue_IsNotReported_AndGeneratedCodeCompiles(string type)
    {
        var (generated, diagnostics) = Generate(Source(NextNamespace("Enc314Ok"), "", type), withSystemTextJson: true);

        diagnostics.Should().NotContain(d => d.Id == "DYNDB133");
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error && d.Id.StartsWith("CS", StringComparison.Ordinal))
            .Select(d => d.ToString()).Should().BeEmpty($"[Encrypted] {type} compiles");
        generated.Should().Contain(g => g.Contains("class Secret"));
    }

    [Fact]
    public void AnEncryptedPropertyThatIsNotMapped_IsNotReported()
    {
        // No [DynamoDbAttribute]: the mapper does not read or write the property
        var source = $@"
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Enc314Un")}
{{
    [DynamoDbTable(""secrets"")]
    public partial class Secret
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [Encrypted] public List<string> Notes {{ get; set; }} = new();
    }}
}}";
        var (_, diagnostics) = Generate(source);

        diagnostics.Should().NotContain(d => d.Id == "DYNDB133");
    }

    [Fact]
    public void TheDiagnosticIsReportedOnThePropertyLocation()
    {
        var (_, diagnostics) = Generate(Source(NextNamespace("Enc314Loc"), "", "List<string>"));

        var error = diagnostics.Single(d => d.Id == "DYNDB133");
        error.Location.IsInSource.Should().BeTrue();
        error.Location.SourceTree!.GetText().ToString(error.Location.SourceSpan).Should().Be("V");
    }

    [Fact]
    public void Descriptor_HasTheDocumentedIdSeverityAndAnRs1032Message()
    {
        var descriptor = Oproto.FluentDynamoDb.SourceGenerator.Diagnostics.DiagnosticDescriptors.EncryptedPropertyTypeNotSupported;

        descriptor.Id.Should().Be("DYNDB133");
        descriptor.DefaultSeverity.Should().Be(DiagnosticSeverity.Error);
        descriptor.Title.ToString().Should().Be("[Encrypted] is not supported on this property type");
        descriptor.HelpLinkUri.Should().EndWith("DYNDB133");
        var message = descriptor.MessageFormat.ToString();
        message.Should().NotContain("\n").And.NotContain("\r").And.NotEndWith(".").And.NotContain(". ");
    }
}
