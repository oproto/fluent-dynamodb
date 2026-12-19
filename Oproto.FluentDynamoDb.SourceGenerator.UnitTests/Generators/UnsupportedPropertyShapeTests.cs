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
        // Interface collections are supported since issue #339 (see InterfaceCollectionPropertyTests); an element
        // that has no conversion is rejected like the element of a List<T> or HashSet<T>
        { "DYNDB134", "IList<Plain>", Mapped("IList<Plain>"), "a list element must be" },
        { "DYNDB134", "IEnumerable<int?>", Mapped("IEnumerable<int?>"), "a nullable element or value is not supported" },
        { "DYNDB134", "IReadOnlyList<List<string>>", Mapped("IReadOnlyList<List<string>>"), "a list element must be" },
        { "DYNDB135", "IList<Addr>", Mapped("IList<Addr>"), "[DynamoDbMap]" },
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

    // ---- required members: new T() is legal when the constructor sets them --------------------------------------------

    [Theory]
    [InlineData("        [DynamoDbAttribute(\"v\")] public required string V { get; set; }")]
    [InlineData("        public required string V { get; set; }")]
    public void RequiredProperty_WithASetsRequiredMembersConstructor_IsNotReported_AndCompiles(string members)
    {
        var constructors = "        [System.Diagnostics.CodeAnalysis.SetsRequiredMembers] public Holder() { V = string.Empty; }";
        var (generated, diagnostics) = Generate(Source(NextNamespace("Shp248Req"), members, constructors: constructors));

        Errors(diagnostics).Select(e => e.ToString()).Should().BeEmpty();
        generated.Should().Contain(g => g.Contains("partial class Holder"));
    }

    [Fact]
    public void InitOnlyRequiredProperty_WithASetsRequiredMembersConstructor_IsStillReportedAsInitOnly()
    {
        var constructors = "        [System.Diagnostics.CodeAnalysis.SetsRequiredMembers] public Holder() { V = string.Empty; }";
        var members = "        [DynamoDbAttribute(\"v\")] public required string V { get; init; }";
        var (_, diagnostics) = Generate(Source(NextNamespace("Shp248ReqI"), members, constructors: constructors));

        var error = Errors(diagnostics).Should().ContainSingle().Subject;
        error.Id.Should().Be("DYNDB136");
        error.GetMessage().Should().Contain("its setter is init-only");
    }

    [Fact]
    public void RequiredProperty_WithASetsRequiredMembersConstructorThatNeedsArguments_IsStillReported()
    {
        var constructors = "        public Holder() { }\n        [System.Diagnostics.CodeAnalysis.SetsRequiredMembers] public Holder(string v) { V = v; }";
        var members = "        [DynamoDbAttribute(\"v\")] public required string V { get; set; }";
        var (_, diagnostics) = Generate(Source(NextNamespace("Shp248ReqA"), members, constructors: constructors));

        Errors(diagnostics).Should().ContainSingle().Which.Id.Should().Be("DYNDB136");
    }

    // ---- A rejected entity that another entity uses ---------------------------------------------------------------------

    [Fact]
    public void ExplicitRelatedEntityChildThatIsRejected_IsReported_AndTheParentGeneratesNoCode()
    {
        var source = $@"
#nullable enable
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Shp248Dep")}
{{
    [DynamoDbTable(""holders"", IsDefault = true)]
    public partial class Parent
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
        [RelatedEntity(""CHILD#*"", EntityType = typeof(Child))]
        public List<Child> Kids {{ get; set; }} = new();
    }}
    [DynamoDbTable(""holders"")]
    public partial class Child
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""v"")] public List<int?> V {{ get; set; }} = new();
    }}
}}";
        var (generated, diagnostics) = Generate(source);

        var errors = Errors(diagnostics).ToList();
        errors.Select(e => e.Id).Should().Equal("DYNDB134", "DYNDB139");
        errors[1].GetMessage().Should().Contain("'Parent'").And.Contain("'Child'");
        generated.Should().NotContain(g => g.Contains("class Parent") || g.Contains("class Child"));
    }

    [Theory]
    [InlineData("[DynamoDbMap] public Inner Item { get; set; } = new();", "[DynamoDbAttribute(\"item\")]")]
    [InlineData("[DynamoDbMap] public List<Inner> Items { get; set; } = new();", "[DynamoDbAttribute(\"items\")]")]
    public void NestedEntityThatIsRejected_IsReported_AndTheEntityThatUsesItGeneratesNoCode(string property, string attribute)
    {
        var source = $@"
#nullable enable
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Shp248Map")}
{{
    [DynamoDbEntity]
    public partial class Inner
    {{
        [DynamoDbAttribute(""n"")] public string N {{ get; init; }} = string.Empty;
    }}
    [DynamoDbEntity]
    public partial class Middle
    {{
        {attribute} [DynamoDbMap] public Inner Deep {{ get; set; }} = new();
    }}
    [DynamoDbTable(""holders"")]
    public partial class Parent
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        {attribute} {property}
        [DynamoDbAttribute(""middle"")] [DynamoDbMap] public Middle Mid {{ get; set; }} = new();
    }}
}}";
        var (generated, diagnostics) = Generate(source);

        var errors = Errors(diagnostics).ToList();
        errors.Select(e => e.Id).Should().Equal("DYNDB136", "DYNDB139", "DYNDB139");
        generated.Should().NotContain(g => g.Contains("class Parent") || g.Contains("class Middle") || g.Contains("class Inner"));
    }

    [Theory]
    [InlineData("[DynamoDbAttribute(\"item\")] [DynamoDbMap] public Inner? Item { get; set; }")]
    [InlineData("[DynamoDbAttribute(\"items\")] [DynamoDbMap] public List<Inner?> Items { get; set; } = new();")]
    [InlineData("[DynamoDbAttribute(\"items\")] [DynamoDbMap] public List<Inner>? Items { get; set; }")]
    [InlineData("[RelatedEntity(\"INNER\")] public Inner? Item { get; set; }")]
    [InlineData("[RelatedEntity(\"INNER\")] public List<Inner?> Items { get; set; } = new();")]
    public void NullableAnnotatedReferenceToARejectedEntity_IsReported_AndTheParentGeneratesNoCode(string property)
    {
        var source = $@"
#nullable enable
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Shp248Nullable")}
{{
    [DynamoDbEntity]
    public partial class Inner
    {{
        [DynamoDbAttribute(""n"")] public string N {{ get; init; }} = string.Empty;
    }}
    [DynamoDbTable(""holders"")]
    public partial class Parent
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
        {property}
    }}
}}";
        var (generated, diagnostics) = Generate(source);
        var errors = Errors(diagnostics).ToList();
        errors.Select(e => e.Id).Should().Equal("DYNDB136", "DYNDB139");
        errors[1].GetMessage().Should().Contain("'Parent'").And.Contain("'Inner'");
        generated.Should().NotContain(g => g.Contains("class Parent") || g.Contains("class Inner"));
    }
    [Theory]
    [InlineData("[JsonBlob] public Payload Data { get; set; } = new();")]
    [InlineData("[JsonBlob] public List<Payload> Data { get; set; } = new();")]
    public void RejectedEntityUsedOnlyThroughJsonBlob_DoesNotRejectTheParent(string property)
    {
        // The JSON path serializes the payload and never calls its mapper, so the payload's own error is not the parent's.
        var source = $@"
#nullable enable
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Shp248Json")}
{{
    [DynamoDbEntity]
    public partial class Payload
    {{
        [DynamoDbAttribute(""n"")] public string N {{ get; init; }} = string.Empty;
    }}
    [DynamoDbTable(""holders"")]
    public partial class Parent
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""data"")] {property}
    }}
}}";
        var (generated, diagnostics) = Generate(source, withSystemTextJson: true);

        var errors = Errors(diagnostics).ToList();
        errors.Select(e => e.Id).Should().Equal("DYNDB136");
        errors[0].GetMessage().Should().Contain("'N'");
        generated.Should().Contain(g => g.Contains("partial class Parent"));
        generated.Should().NotContain(g => g.Contains("partial class Payload"));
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
    public void UnmappedPropertyOfAnUnknownType_IsNotValidated_AndGenerates()
    {
        // An unmapped property is never read or written by the generated mapper, so its type is not checked (issue #361).
        // Before, DYNDB009 (an error) was reported for it although the entity compiled and worked.
        var (generated, diagnostics) = Generate(Source(NextNamespace("Shp248U"), "        public Plain? Cache { get; set; }"));
        Errors(diagnostics).Select(e => e.ToString()).Should().BeEmpty();
        diagnostics.Should().NotContain(d => d.Id == "DYNDB009");
        generated.Should().Contain(g => g.Contains("partial class Holder"));
    }
}
