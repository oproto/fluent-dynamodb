using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #282: a single-valued <c>[RelatedEntity]</c> property is allowed (it was rejected with DYNDB009, although
/// <c>CompositeEntities.md</c> and the attribute documentation use it). The mapper fills it from the first item that
/// matches the sort key pattern, in the synchronous and the asynchronous mapper.
/// </summary>
[Trait("Category", "Unit")]
public class SingleRelatedEntityTests
{
    private static string Source(string ns, string headerMembers, string headerExtras = "") => $@"
#nullable enable
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    public partial class OrdersTable {{ }}

    [DynamoDbTable(typeof(OrdersTable), IsDefault = true)]
    public partial class Header
    {{
        [PartitionKey(Prefix = ""ORDER"")][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = ""META"";
        {headerExtras}
        {headerMembers}
    }}

    [DynamoDbTable(typeof(OrdersTable))]
    public partial class Shipping
    {{
        [PartitionKey(Prefix = ""ORDER"")][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = ""SHIPPING"";
        [DynamoDbAttribute(""carrier"")] public string Carrier {{ get; set; }} = """";
    }}

    [DynamoDbTable(typeof(OrdersTable))]
    public partial class Billing
    {{
        [PartitionKey(Prefix = ""ORDER"")][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey(Prefix = ""BILLING"")][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [DynamoDbAttribute(""card_last4"")] public string CardLast4 {{ get; set; }} = """";
    }}

    [DynamoDbTable(typeof(OrdersTable))]
    public partial class Line
    {{
        [PartitionKey(Prefix = ""ORDER"")][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey(Prefix = ""LINE"")][DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [DynamoDbAttribute(""qty"")] public int Qty {{ get; set; }}
    }}
}}";

    private static IEnumerable<Diagnostic> Errors(IEnumerable<Diagnostic> diagnostics) =>
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error);

    public static IEnumerable<object[]> Shapes() => new[]
    {
        new object[] { "exact pattern", "[RelatedEntity(\"SHIPPING\")] public Shipping? Ship { get; set; }" },
        new object[] { "bare form", "[RelatedEntity] public Billing? Ship { get; set; }" },
        new object[] { "explicit entity type", "[RelatedEntity(\"SHIPPING\", EntityType = typeof(Shipping))] public Shipping Ship { get; set; } = new();" },
        new object[] { "two properties of one type", "[RelatedEntity(\"SHIPPING\")] public Shipping? Ship { get; set; }\n        [RelatedEntity(\"RETURN\")] public Shipping? ReturnShip { get; set; }" },
        new object[] { "next to a collection", "[RelatedEntity(\"SHIPPING\")] public Shipping? Ship { get; set; }\n        [RelatedEntity(\"LINE#*\", EntityType = typeof(Line))] public List<Line> Lines { get; set; } = new();" },
    };

    [Theory]
    [MemberData(nameof(Shapes))]
    public void SingleValuedRelatedEntity_CompilesWithoutErrors(string shape, string members)
    {
        var (generated, diagnostics) = Generate(Source(NextNamespace("Sr"), members));

        Errors(diagnostics).Select(d => d.ToString()).Should().BeEmpty($"the {shape} form is allowed");
        diagnostics.Should().NotContain(d => d.Id == "DYNDB009");
        generated.Should().Contain(g => g.Contains("class Header") && g.Contains("entity.Ship ="));
    }

    [Fact]
    public void SingleValuedRelatedEntity_SynchronousMapperReadsTheMatchingItem()
    {
        var (generated, _) = Generate(Source(NextNamespace("SrSync"),
            "[RelatedEntity(\"SHIPPING\")] public Shipping? Ship { get; set; }"));

        var header = generated.Single(g => g.Contains("partial class Header") && g.Contains("sortKey =="));
        header.Should().Contain("sortKey == \"SHIPPING\"");
        header.Should().MatchRegex(@"entity\.Ship = [\w.]*Shipping\.FromDynamoDb<[\w.]*Shipping>\(item, options\);");
    }

    [Fact]
    public void SingleValuedRelatedEntity_AsyncMapperReadsTheMatchingItemInsteadOfAssigningAnEmptyInstance()
    {
        // An [Encrypted] property makes the entity use the async mapper. Without an explicit EntityType it used to
        // assign `new Shipping()`, which dropped the item without an error
        var (generated, diagnostics) = Generate(Source(NextNamespace("SrAsync"),
            "[RelatedEntity(\"SHIPPING\")] public Shipping? Ship { get; set; }",
            "[Encrypted][DynamoDbAttribute(\"secret_note\")] public string SecretNote { get; set; } = \"\";"));

        Errors(diagnostics).Select(d => d.ToString()).Should().BeEmpty();
        var header = generated.Single(g => g.Contains("partial class Header") && g.Contains("sortKey =="));
        header.Should().MatchRegex(@"entity\.Ship = await [\w.]*Shipping\.FromDynamoDbAsync<[\w.]*Shipping>\(item, blobProvider, fieldEncryptor, options, cancellationToken\)\.ConfigureAwait\(false\);");
        header.Should().NotMatchRegex(@"entity\.Ship = new [\w.]*Shipping\(\);");
    }
}
