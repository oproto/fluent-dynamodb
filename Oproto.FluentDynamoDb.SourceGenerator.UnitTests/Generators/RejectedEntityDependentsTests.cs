using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #366: an entity that is rejected by an error generates no code. The shapes that depend on it (a
/// projection, a parent that uses it through [DynamoDbMap] or [RelatedEntity], a keys-only record of an index) report
/// one clear error that names the root cause and cause no error in a generated file.
/// </summary>
[Trait("Category", "Unit")]
public class RejectedEntityDependentsTests
{
    private static IReadOnlyList<Diagnostic> Errors(IEnumerable<Diagnostic> diagnostics) =>
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();

    private static string Describe(IEnumerable<Diagnostic> errors) =>
        string.Join(Environment.NewLine, errors.Select(e => e.ToString()));

    [Fact]
    public void ProjectionOfARejectedEntity_ReportsDyndb160AndNoFddb060()
    {
        var source = $@"
#nullable enable
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Rej366P")}
{{
    [DynamoDbTable(""orders"")]
    public partial class Order
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""status"")] public string Status {{ get; init; }} = string.Empty;
    }}
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {{
        public string Pk {{ get; set; }} = string.Empty;
    }}
}}";
        var (generated, diagnostics) = Generate(source);

        var errors = Errors(diagnostics);
        errors.Select(e => e.Id).Should().Equal(new[] { "DYNDB136", "DYNDB160" }, Describe(errors));
        errors[1].GetMessage().Should().Contain("'OrderSummary'").And.Contain("'Order'");
        generated.Should().NotContain(g => g.Contains("class OrderSummary") || g.Contains("class Order"));
    }

    [Fact]
    public void ProjectionOfAnEntityThatUsesARejectedEntity_ReportsDyndb160AndNoFddb060()
    {
        var source = $@"
#nullable enable
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Rej366PC")}
{{
    [DynamoDbEntity]
    public partial class Address
    {{
        [DynamoDbAttribute(""street"")] public string Street {{ get; init; }} = string.Empty;
    }}
    [DynamoDbTable(""orders"")]
    public partial class Order
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbMap] [DynamoDbAttribute(""shipping"")] public Address Shipping {{ get; set; }} = new();
    }}
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {{
        public string Pk {{ get; set; }} = string.Empty;
    }}
}}";
        var (generated, diagnostics) = Generate(source);

        var errors = Errors(diagnostics);
        errors.Select(e => e.Id).Should().Equal(new[] { "DYNDB136", "DYNDB139", "DYNDB160" }, Describe(errors));
        errors[2].GetMessage().Should().Contain("'OrderSummary'").And.Contain("'Order'");
        generated.Should().NotContain(g => g.Contains("class OrderSummary"));
    }

    [Fact]
    public void ParentThatUsesARejectedEntityThroughDynamoDbMap_ReportsDyndb139AndNoGeneratedCodeErrors()
    {
        var source = $@"
#nullable enable
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Rej366M")}
{{
    [DynamoDbEntity]
    public partial class Address
    {{
        [DynamoDbAttribute(""street"")] public string Street {{ get; init; }} = string.Empty;
    }}
    [DynamoDbTable(""customers"")]
    public partial class Customer
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbMap] [DynamoDbAttribute(""shipping"")] public Address Shipping {{ get; set; }} = new();
        [DynamoDbMap] [DynamoDbAttribute(""others"")] public List<Address> Others {{ get; set; }} = new();
    }}
}}";
        var (generated, diagnostics) = Generate(source);

        var errors = Errors(diagnostics);
        errors.Select(e => e.Id).Should().Equal(new[] { "DYNDB136", "DYNDB139" }, Describe(errors));
        generated.Should().NotContain(g => g.Contains("class Customer") || g.Contains("class Address"));
    }

    [Theory]
    [InlineData("[RelatedEntity] public List<Line> Lines { get; set; } = new();")]
    [InlineData("[RelatedEntity] public Line? First { get; set; }")]
    [InlineData("[RelatedEntity(\"LINE#*\")] public List<Line> Lines { get; set; } = new();")]
    [InlineData("[RelatedEntity(\"LINE#*\", EntityType = typeof(Line))] public List<Line> Lines { get; set; } = new();")]
    public void ParentThatUsesARejectedEntityThroughRelatedEntity_ReportsDyndb139AndNoGeneratedCodeErrors(string property)
    {
        var source = $@"
#nullable enable
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Rej366R")}
{{
    [DynamoDbTable(""invoices"")]
    public partial class Line
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey(Prefix = ""LINE"")] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""amount"")] public decimal Amount {{ get; init; }}
    }}
    [DynamoDbTable(""invoices"", IsDefault = true)]
    public partial class Invoice
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey(Prefix = ""INVOICE"")] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
        {property}
    }}
}}";
        var (generated, diagnostics) = Generate(source);

        var errors = Errors(diagnostics);
        errors.Select(e => e.Id).Should().Equal(new[] { "DYNDB136", "DYNDB139" }, Describe(errors));
        errors[1].GetMessage().Should().Contain("'Invoice'").And.Contain("'Line'");
        generated.Should().NotContain(g => g.Contains("class Invoice") || g.Contains("class Line"));
    }

    [Fact]
    public void KeysOnlyIndexOfARejectedEntity_ReportsNoErrorInAGeneratedFile()
    {
        var source = $@"
#nullable enable
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Metadata;
namespace {NextNamespace("Rej366K")}
{{
    [DynamoDbTable(""orders"")]
    public partial class Order
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [GsiPartitionKey(""state-index"", ProjectionType = ProjectionType.KeysOnly)] [DynamoDbAttribute(""state"")] public string State {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""total"")] public decimal Total {{ get; init; }}
    }}
}}";
        var (generated, diagnostics) = Generate(source);

        var errors = Errors(diagnostics);
        errors.Select(e => e.Id).Should().Equal(new[] { "DYNDB136" }, Describe(errors));
        generated.Should().NotContain(g => g.Contains("KeysProjection"));
    }

    [Fact]
    public void KeysOnlyIndexOfAValidEntity_InATableWithARejectedEntity_ReportsNoErrorInAGeneratedFile()
    {
        var source = $@"
#nullable enable
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Metadata;
namespace {NextNamespace("Rej366K2")}
{{
    [DynamoDbTable(""shared"", IsDefault = true)]
    public partial class Order
    {{
        [PartitionKey(Prefix = ""ORDER"")] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [GsiPartitionKey(""state-index"", ProjectionType = ProjectionType.KeysOnly)] [DynamoDbAttribute(""state"")] public string State {{ get; set; }} = string.Empty;
    }}
    [DynamoDbTable(""shared"")]
    public partial class Customer
    {{
        [PartitionKey(Prefix = ""CUSTOMER"")] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [GsiPartitionKey(""state-index"", ProjectionType = ProjectionType.KeysOnly)] [DynamoDbAttribute(""state"")] public string State {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""n"")] public string N {{ get; init; }} = string.Empty;
    }}
}}";
        var (generated, diagnostics) = Generate(source);

        var errors = Errors(diagnostics);
        errors.Select(e => e.Id).Should().Equal(new[] { "DYNDB136" }, Describe(errors));
    }

    [Theory]
    [InlineData("public string Missing { get; set; } = string.Empty;", "PROJ001")]
    [InlineData("public int Pk { get; set; }", "PROJ002")]
    public void IndexThatUsesARejectedProjection_ReportsNoErrorInAGeneratedFile(string projectionMembers, string projectionError)
    {
        var source = $@"
#nullable enable
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Rej366I")}
{{
    [DynamoDbTable(""orders"")]
    public partial class Order
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [GsiPartitionKey(""state-index"")] [UseProjection(typeof(OrderSummary))] [DynamoDbAttribute(""state"")] public string State {{ get; set; }} = string.Empty;
    }}
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {{
        {projectionMembers}
    }}
}}";
        var (_, diagnostics) = Generate(source);

        var errors = Errors(diagnostics);
        errors.Select(e => e.Id).Should().Equal(new[] { projectionError, "DYNDB161" }, Describe(errors));
        errors[1].GetMessage().Should().Contain("'state-index'").And.Contain("'Order'").And.Contain("'OrderSummary'");
    }

    [Fact]
    public void IndexThatUsesTheProjectionOfARejectedEntity_ReportsTheRootCauseOnceAndNoErrorInAGeneratedFile()
    {
        var source = $@"
#nullable enable
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Rej366IP")}
{{
    [DynamoDbTable(""legacy"")]
    public partial class Legacy
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""v"")] public string V {{ get; init; }} = string.Empty;
    }}
    [DynamoDbProjection(typeof(Legacy))]
    public partial class LegacyView
    {{
        public string Pk {{ get; set; }} = string.Empty;
    }}
    [DynamoDbTable(""orders"")]
    public partial class Order
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [GsiPartitionKey(""state-index"")] [UseProjection(typeof(LegacyView))] [DynamoDbAttribute(""state"")] public string State {{ get; set; }} = string.Empty;
    }}
}}";
        var (generated, diagnostics) = Generate(source);

        var errors = Errors(diagnostics);
        errors.Select(e => e.Id).Should().Equal(new[] { "DYNDB136", "DYNDB160", "DYNDB161" }, Describe(errors));
        generated.Should().Contain(g => g.Contains("partial class Order"));
    }
}
