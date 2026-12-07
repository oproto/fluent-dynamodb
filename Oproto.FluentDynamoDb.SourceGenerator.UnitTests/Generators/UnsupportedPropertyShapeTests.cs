using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issue #248: an entity property shape that the generated mapper cannot read or write is one clear error that
/// names the property (DYNDB009 for an unknown type, DYNDB134 to DYNDB138 for the shapes below), instead of compile errors
/// in a generated file. A rejected entity generates no code. Every shape that is not in the table keeps compiling.
/// </summary>
[Trait("Category", "Unit")]
public class UnsupportedPropertyShapeTests
{
    private const string Types = @"
    public enum Color { Red = 1, Green = 2 }
    [DynamoDbEntity]
    public partial class Addr { [DynamoDbAttribute(""street"")] public string Street { get; set; } = string.Empty; }
    public class Plain { public string A { get; set; } = string.Empty; }";

    private static string Source(string ns, string members, string classDeclaration = "public partial class Holder", string constructors = "") => $@"
#nullable enable
using System;
using System.Collections.Generic;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
{Types}
    [DynamoDbTable(""holders"")]
    {classDeclaration}
    {{
{constructors}
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
{members}
    }}
}}";

    private static IEnumerable<Diagnostic> Errors(IEnumerable<Diagnostic> diagnostics) =>
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error);

    private static string Mapped(string type, string attributes = "") =>
        $"        {attributes} [DynamoDbAttribute(\"v\")] public {type} V {{ get; set; }}";

    // ---- Shapes that are rejected with one diagnostic -------------------------------------------------------------

    public static TheoryData<string, string, string, string> RejectedShapes => new()
    {
        // DYNDB134: map keys, map values, list elements
        { "DYNDB134", "Dictionary<int, string>", Mapped("Dictionary<int, string>"), "the key of a map must be a string" },
        { "DYNDB134", "Dictionary<string, Addr>", Mapped("Dictionary<string, Addr>"), "the value of a map must be" },
        { "DYNDB134", "[DynamoDbMap] Dictionary<string, Addr>", Mapped("Dictionary<string, Addr>", "[DynamoDbMap]"), "the value of a map must be" },
        { "DYNDB134", "Dictionary<string, List<string>>", Mapped("Dictionary<string, List<string>>"), "the value of a map must be" },
        { "DYNDB134", "Dictionary<string, Dictionary<string, string>>", Mapped("Dictionary<string, Dictionary<string, string>>"), "the value of a map must be" },
        { "DYNDB134", "Dictionary<string, int?>", Mapped("Dictionary<string, int?>"), "a nullable element or value is not supported" },
        { "DYNDB134", "List<Dictionary<string, AttributeValue>>", Mapped("List<Dictionary<string, AttributeValue>>"), "a list element must be" },
        { "DYNDB134", "List<List<string>>", Mapped("List<List<string>>"), "a list element must be" },
        { "DYNDB134", "List<Version>", Mapped("List<Version>"), "a list element must be" },
        { "DYNDB134", "List<Plain>", Mapped("List<Plain>"), "a list element must be" },
        { "DYNDB134", "List<int?>", Mapped("List<int?>"), "a nullable element or value is not supported" },
        { "DYNDB134", "List<DateTime?>", Mapped("List<DateTime?>"), "a nullable element or value is not supported" },
        { "DYNDB134", "List<Guid?>", Mapped("List<Guid?>"), "a nullable element or value is not supported" },
        { "DYNDB134", "List<decimal?>", Mapped("List<decimal?>"), "a nullable element or value is not supported" },
        { "DYNDB134", "List<Color?>", Mapped("List<Color?>"), "a nullable element or value is not supported" },
        // DYNDB135: a nested entity needs [DynamoDbMap]
        { "DYNDB135", "Addr", Mapped("Addr"), "[DynamoDbMap]" },
        { "DYNDB135", "Addr?", Mapped("Addr?"), "[DynamoDbMap]" },
        { "DYNDB135", "List<Addr>", Mapped("List<Addr>"), "[DynamoDbMap]" },
        // DYNDB136: the mapper assigns every mapped property
        { "DYNDB136", "init-only", "        [DynamoDbAttribute(\"v\")] public string V { get; init; } = string.Empty;", "its setter is init-only" },
        { "DYNDB136", "get-only", "        [DynamoDbAttribute(\"v\")] public string V { get; } = string.Empty;", "it has no setter" },
        { "DYNDB136", "expression-bodied", "        [DynamoDbAttribute(\"v\")] public string V => \"x\";", "it has no setter" },
        { "DYNDB136", "required", "        [DynamoDbAttribute(\"v\")] public required string V { get; set; }", "it is required" },
        { "DYNDB136", "unmapped required", "        public required string V { get; set; }", "it is required" },
        // DYNDB138: an enum Format that cannot be read back
        { "DYNDB138", "enum Format X", Mapped("Color", "").Replace("\"v\")", "\"v\", Format = \"X\")"), "'X'" },
        { "DYNDB138", "enum? Format N", Mapped("Color?", "").Replace("\"v\")", "\"v\", Format = \"N\")"), "'N'" },
        { "DYNDB138", "enum Format 00", Mapped("Color", "").Replace("\"v\")", "\"v\", Format = \"00\")"), "'00'" },
        // DYNDB009: an unknown type of a mapped property stops generation
        { "DYNDB009", "string[]", Mapped("string[]"), "'V'" },
        { "DYNDB009", "int[]", Mapped("int[]"), "'V'" },
        { "DYNDB009", "Version", Mapped("Version"), "'V'" },
        { "DYNDB009", "object", Mapped("object"), "'V'" },
        { "DYNDB009", "Plain", Mapped("Plain"), "'V'" },
        { "DYNDB009", "IDictionary<string, string>", Mapped("IDictionary<string, string>"), "'V'" },
        // Interface collections (issue #339 asks for support): reported instead of CS errors in a generated file
        { "DYNDB009", "IList<string>", Mapped("IList<string>"), "'V'" },
        { "DYNDB009", "ICollection<int>", Mapped("ICollection<int>"), "'V'" },
        { "DYNDB009", "IReadOnlyList<string>", Mapped("IReadOnlyList<string>"), "'V'" },
        { "DYNDB009", "IReadOnlyCollection<int>", Mapped("IReadOnlyCollection<int>"), "'V'" },
        { "DYNDB009", "IEnumerable<Guid>", Mapped("IEnumerable<Guid>"), "'V'" },
        { "DYNDB009", "ISet<string>", Mapped("ISet<string>"), "'V'" },
    };

    [Theory]
    [MemberData(nameof(RejectedShapes))]
    public void UnsupportedShape_IsReportedOnce_AndGeneratesNoEntityCode(string id, string label, string members, string messagePart)
    {
        var (generated, diagnostics) = Generate(Source(NextNamespace("Shp248"), members));

        var errors = Errors(diagnostics).ToList();
        errors.Should().ContainSingle($"{label} is reported once and no CS error follows").Which.Id.Should().Be(id);
        var message = errors[0].GetMessage();
        message.Should().Contain(messagePart);
        message.Should().Contain("'V'");
        generated.Should().NotContain(g => g.Contains("class Holder"), $"{label} generates no code for the entity");
    }

    // ---- DYNDB137: the entity cannot be created --------------------------------------------------------------------

    [Fact]
    public void PositionalRecord_IsReportedAsDyndb137_BeforeTheMissingPartitionKey()
    {
        var source = $@"
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Shp248R")}
{{
    [DynamoDbTable(""orders"")]
    public partial record Order([property: PartitionKey] [property: DynamoDbAttribute(""pk"")] string Id);
}}";
        var (generated, diagnostics) = Generate(source);

        var errors = Errors(diagnostics).ToList();
        errors.Select(e => e.Id).Should().Equal("DYNDB137", "DYNDB001");
        errors[0].GetMessage().Should().Contain("'Order'").And.Contain("it has no parameterless constructor");
        generated.Should().NotContain(g => g.Contains("Order"));
    }

    [Fact]
    public void ClassWithAParameterizedConstructorOnly_IsReportedAsDyndb137()
    {
        var (generated, diagnostics) = Generate(Source(NextNamespace("Shp248C"), "", constructors: "        public Holder(int size) { }"));

        var error = Errors(diagnostics).Should().ContainSingle().Subject;
        error.Id.Should().Be("DYNDB137");
        error.GetMessage().Should().Contain("it has no parameterless constructor");
        generated.Should().NotContain(g => g.Contains("Holder"));
    }

    [Fact]
    public void AbstractEntity_IsReportedAsDyndb137()
    {
        var (generated, diagnostics) = Generate(Source(NextNamespace("Shp248A"), "", classDeclaration: "public abstract partial class Holder"));

        var error = Errors(diagnostics).Should().ContainSingle().Subject;
        error.Id.Should().Be("DYNDB137");
        error.GetMessage().Should().Contain("it is abstract");
        generated.Should().NotContain(g => g.Contains("Holder"));
    }

    [Fact]
    public void RecordStruct_IsReportedAsDyndb137()
    {
        var (_, diagnostics) = Generate(Source(NextNamespace("Shp248S"), "", classDeclaration: "public partial record struct Holder"));

        var error = Errors(diagnostics).First(e => e.Id == "DYNDB137");
        error.GetMessage().Should().Contain("it is a struct");
    }

    // ---- Controls: shapes that compile and are not reported ---------------------------------------------------------

    public static TheoryData<string, string, string, string> CompilingShapes => new()
    {
        { "Dictionary<string, string>", Mapped("Dictionary<string, string>"), "public partial class Holder", "" },
        { "Dictionary<string, string>?", Mapped("Dictionary<string, string>?"), "public partial class Holder", "" },
        { "Dictionary<string, object>", Mapped("Dictionary<string, object>"), "public partial class Holder", "" },
        { "[DynamoDbMap] Addr", Mapped("Addr", "[DynamoDbMap]") + " = new();", "public partial class Holder", "" },
        { "[DynamoDbMap] List<Addr>", Mapped("List<Addr>", "[DynamoDbMap]") + " = new();", "public partial class Holder", "" },
        { "List<string>", Mapped("List<string>") + " = new();", "public partial class Holder", "" },
        { "List<int>", Mapped("List<int>") + " = new();", "public partial class Holder", "" },
        { "List<byte[]>", Mapped("List<byte[]>") + " = new();", "public partial class Holder", "" },
        { "private set", "        [DynamoDbAttribute(\"v\")] public string V { get; private set; } = string.Empty;", "public partial class Holder", "" },
        { "unmapped init-only", "        public string Skip { get; init; } = string.Empty;", "public partial class Holder", "" },
        { "unmapped get-only", "        public string Skip => \"x\";", "public partial class Holder", "" },
        { "unmapped Dictionary<string, Addr>", "        public Dictionary<string, Addr> Skip { get; set; } = new();", "public partial class Holder", "" },
        { "unmapped Dictionary<int, string>", "        public Dictionary<int, string> Skip { get; set; } = new();", "public partial class Holder", "" },
        { "unmapped byte[]", "        public byte[]? Skip { get; set; }", "public partial class Holder", "" },
        { "constructor with optional parameters", "", "public partial class Holder", "        public Holder(int size = 0) { }" },
        { "private parameterless constructor", "", "public partial class Holder", "        private Holder() { }" },
        { "record class", Mapped("string") + " = string.Empty;", "public partial record Holder", "" },
    };

    [Theory]
    [MemberData(nameof(CompilingShapes))]
    public void SupportedOrUnmappedShape_IsNotReported_AndTheGeneratedCodeCompiles(string label, string members, string classDeclaration, string constructors)
    {
        var (generated, diagnostics) = Generate(Source(NextNamespace("Shp248Ok"), members, classDeclaration, constructors));

        Errors(diagnostics).Select(e => e.ToString()).Should().BeEmpty($"{label} is not reported");
        generated.Should().Contain(g => g.Contains("partial class Holder") || g.Contains("partial record Holder"));
    }

    [Fact]
    public void UnmappedPropertyOfAnUnknownType_KeepsItsDyndb009ReportButStillGenerates()
    {
        // DYNDB009 for a property the mapper never touches is a known false positive (an unmapped property should be ignored).
        // It does not stop generation: the entity compiled before this change and still does.
        var (generated, diagnostics) = Generate(Source(NextNamespace("Shp248U"), "        public Plain? Cache { get; set; }"));

        Errors(diagnostics).Should().OnlyContain(e => e.Id == "DYNDB009");
        generated.Should().Contain(g => g.Contains("partial class Holder"));
    }
}
