using System.Text.RegularExpressions;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #282 review finding B1: the type that a <c>[RelatedEntity]</c> property relates to (the single value, the
/// element of the collection, or the explicit <c>EntityType</c>) must be an entity. A plain class has no generated
/// <c>FromDynamoDb</c>, so the mapper did not compile (CS0117). The shape is error DYNDB141 on the property and generates
/// no code for the entity.
/// </summary>
[Trait("Category", "Unit")]
public class RelatedEntityTypeValidationTests
{
    private static string Source(string ns, string relatedMembers, string extraTypes = "") => $@"
#nullable enable
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    public class PlainChild {{ public string A {{ get; set; }} = string.Empty; }}
    [DynamoDbTable(""holders"")]
    public partial class Child
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey(Prefix = ""CHILD"")] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
    }}
    [DynamoDbTable(""holders"", IsDefault = true)]
    public partial class Holder
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
{relatedMembers}
    }}
{extraTypes}
}}";

    private static IEnumerable<Diagnostic> Errors(IEnumerable<Diagnostic> diagnostics) =>
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error);

    public static TheoryData<string, string, string> NotEntityShapes => new()
    {
        { "exact single", "        [RelatedEntity(\"CHILD\")] public PlainChild? Item { get; set; }", "PlainChild" },
        { "exact single, not nullable", "        [RelatedEntity(\"CHILD\")] public PlainChild Item { get; set; } = new();", "PlainChild" },
        { "exact collection", "        [RelatedEntity(\"CHILD#*\")] public List<PlainChild> Items { get; set; } = new();", "PlainChild" },
        { "explicit EntityType, single", "        [RelatedEntity(\"CHILD\", EntityType = typeof(PlainChild))] public PlainChild? Item { get; set; }", "PlainChild" },
        { "explicit EntityType, collection", "        [RelatedEntity(\"CHILD#*\", EntityType = typeof(PlainChild))] public List<PlainChild> Items { get; set; } = new();", "PlainChild" },
        { "a string", "        [RelatedEntity(\"CHILD\")] public string? Item { get; set; }", "string" },
    };

    [Theory]
    [MemberData(nameof(NotEntityShapes))]
    public void RelatedTypeThatIsNotAnEntity_IsDyndb141_AndGeneratesNoCodeForTheEntity(string label, string members, string typeName)
    {
        var (generated, diagnostics) = Generate(Source(NextNamespace("RelType"), members));

        var errors = Errors(diagnostics).ToList();
        errors.Should().ContainSingle($"{label} is reported once and no CS error follows").Which.Id.Should().Be("DYNDB141");
        var message = errors[0].GetMessage();
        message.Should().Contain("'Item");
        message.Should().Contain($"'{typeName}'").And.NotEndWith(".");
        generated.Should().NotContain(g => Regex.IsMatch(g, @"\bclass Holder\b"), $"{label} generates no code for the entity");
    }

    [Theory]
    [InlineData("        [RelatedEntity] public PlainChild? Item { get; set; }")]
    [InlineData("        [RelatedEntity] public List<PlainChild> Items { get; set; } = new();")]
    public void BareRelatedEntityOfAPlainType_IsFddb130_NotDyndb141_AndTheRelationshipIsLeftOut(string members)
    {
        // The pattern resolution pass reports a bare [RelatedEntity] whose type is not an entity of the table
        var (generated, diagnostics) = Generate(Source(NextNamespace("RelBare"), members));

        Errors(diagnostics).Select(e => e.Id).Should().Equal("FDDB130");
        generated.Should().Contain(g => Regex.IsMatch(g, @"\bpartial class Holder\b"));
    }

    public static TheoryData<string, string> EntityShapes => new()
    {
        { "exact single", "        [RelatedEntity(\"CHILD\")] public Child? Item { get; set; }" },
        { "exact collection", "        [RelatedEntity(\"CHILD#*\")] public List<Child> Items { get; set; } = new();" },
        { "bare single", "        [RelatedEntity] public Child? Item { get; set; }" },
        { "bare collection", "        [RelatedEntity] public List<Child> Items { get; set; } = new();" },
        { "explicit EntityType, single", "        [RelatedEntity(\"CHILD\", EntityType = typeof(Child))] public Child? Item { get; set; }" },
        { "explicit EntityType, collection", "        [RelatedEntity(\"CHILD#*\", EntityType = typeof(Child))] public List<Child> Items { get; set; } = new();" },
    };

    [Theory]
    [MemberData(nameof(EntityShapes))]
    public void RelatedTypeThatIsAnEntity_IsNotReported_AndTheGeneratedCodeCompiles(string label, string members)
    {
        var (generated, diagnostics) = Generate(Source(NextNamespace("RelOk"), members));

        Errors(diagnostics).Select(e => e.ToString()).Should().BeEmpty($"{label} is a valid related entity");
        generated.Should().Contain(g => Regex.IsMatch(g, @"\bpartial class Holder\b"));
    }
}
