using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Integration;

/// <summary>
/// Projection redesign stage 4: generated projections and KeysOnly records emit <c>ProjectedAttributeNames</c>
/// (plain stored names, aliased later by the Query builder), and generated typed index classes pass no
/// projection to the base constructor. The tests run the production generator and compile its output.
/// </summary>
[Trait("Category", "Unit")]
public class ProjectedAttributeNamesGenerationTests
{
    private const string GlobalUsings =
        "global using Oproto.FluentDynamoDb;\nglobal using Oproto.FluentDynamoDb.Mapping;\n";

    private const string SingleEntityUseProjection = @"
using Oproto.FluentDynamoDb.Attributes;
[assembly: FluentDynamoDbSchemaVersion(1, 0)]
namespace TestNamespace
{
    [DynamoDbTable(""orders"")]
    public partial class Order
    {
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;
        [GsiPartitionKey(""status-index"")]
        [UseProjection(typeof(OrderSummary))]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;
        [DynamoDbAttribute(""user-name"")]
        public string UserName { get; set; } = string.Empty;
    }
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;
        [DynamoDbAttribute(""user-name"")]
        public string UserName { get; set; } = string.Empty;
    }
    public static class Usage
    {
        public static void Run(OrdersTable table)
        {
            _ = table.StatusIndex.Query<OrderSummary>();
            _ = table.StatusIndex.Query();
            _ = table.StatusIndex.Query<Order>();
        }
    }
}";

    private const string MultiEntityUseProjection = @"
using Oproto.FluentDynamoDb.Attributes;
[assembly: FluentDynamoDbSchemaVersion(1, 0)]
namespace TestNamespace
{
    [DynamoDbTable(""shared"", IsDefault = true, DiscriminatorProperty = ""sk"", DiscriminatorPattern = ""ORDER#*"")]
    public partial class Order
    {
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;
        [SortKey]
        [DynamoDbAttribute(""sk"")]
        public string Sk { get; set; } = string.Empty;
        [GsiPartitionKey(""status-index"")]
        [UseProjection(typeof(OrderSummary))]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;
    }
    [DynamoDbTable(""shared"", DiscriminatorProperty = ""sk"", DiscriminatorPattern = ""CUSTOMER#*"")]
    public partial class Customer
    {
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;
        [SortKey]
        [DynamoDbAttribute(""sk"")]
        public string Sk { get; set; } = string.Empty;
        [GsiPartitionKey(""status-index"")]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;
    }
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;
    }
    public static class Usage
    {
        public static void Run(SharedTable table)
        {
            _ = table.StatusIndex.Query<OrderSummary>();
            _ = table.StatusIndex.Query<Order>();
            _ = table.StatusIndex.Query<Customer>();
            _ = table.StatusIndex.Query();
        }
    }
}";

    private const string KeysOnlySource = @"
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Metadata;
[assembly: FluentDynamoDbSchemaVersion(1, 0)]
namespace TestNamespace
{
    [DynamoDbTable(""orders"")]
    public partial class Order
    {
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;
        [SortKey]
        [DynamoDbAttribute(""sk"")]
        public string Sk { get; set; } = string.Empty;
        [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.KeysOnly)]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;
    }
}";

    // A discriminator attribute that is a reserved word ('type'), a hyphenated name and an [Extracted] property.
    private const string DiscriminatedSource = @"
using Oproto.FluentDynamoDb.Attributes;
[assembly: FluentDynamoDbSchemaVersion(1, 0)]
namespace Shape
{
    [DynamoDbTable(""things"", DiscriminatorProperty = ""type"", DiscriminatorValue = ""ORDER"")]
    public partial class Thing
    {
        [PartitionKey][DynamoDbAttribute(""pk"")][Computed(""Year"", ""Month"", Separator = ""#"")] public string Pk { get; set; } = """";
        [Extracted(""Pk"", 0)] public int Year { get; set; }
        [Extracted(""Pk"", 1)] public int Month { get; set; }
        [DynamoDbAttribute(""status"")] public string Status { get; set; } = """";
        [DynamoDbAttribute(""user-name"")] public string UserName { get; set; } = """";
    }
    [DynamoDbProjection(typeof(Thing))]
    public partial class ThingView
    {
        [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
        public int Year { get; set; }
        [DynamoDbAttribute(""status"")] public string Status { get; set; } = """";
        [DynamoDbAttribute(""user-name"")] public string UserName { get; set; } = """";
    }
}";

    private static (List<Diagnostic> Errors, List<string> Generated) RunGenerator(string source)
    {
        var compilation = CSharpCompilation.Create(
            $"ProjectedAttributeNamesTest_{Guid.NewGuid():N}",
            new[] { CSharpSyntaxTree.ParseText(source), CSharpSyntaxTree.ParseText(GlobalUsings) },
            DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
                .WithNullableContextOptions(NullableContextOptions.Enable));
        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out _);
        var errors = outputCompilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        var generated = outputCompilation.SyntaxTrees.Skip(2).Select(t => t.ToString()).ToList();
        return (errors, generated);
    }

    private static string FormatErrors(List<Diagnostic> errors) =>
        $"Errors: {string.Join(", ", errors.Select(e => $"{e.Id}: {e.GetMessage()} ({e.Location.GetLineSpan()})"))}";

    [Theory]
    [InlineData("single", "OrdersTable")]
    [InlineData("multi", "SharedTable")]
    public void UseProjectionIndex_TypedIndexClass_PassesNoProjection_AndCompiles(string kind, string tableClass)
    {
        var source = kind == "single" ? SingleEntityUseProjection : MultiEntityUseProjection;

        var (errors, generated) = RunGenerator(source);

        errors.Should().BeEmpty(FormatErrors(errors));
        var table = generated.Single(t => t.Contains($"class {tableClass}"));
        table.Should().Contain("public partial class StatusIndexIndex : DynamoDbIndex");
        table.Should().Contain(": base(table, \"status-index\")");
        table.Should().NotContain(": base(table, \"status-index\", ");
        table.Should().NotContain("ProjectionExpression");
    }

    [Fact]
    public void KeysOnlyIndex_RecordEmitsProjectedAttributeNamesInKeyOrder_AndIndexPassesNoProjection()
    {
        var (errors, generated) = RunGenerator(KeysOnlySource);

        errors.Should().BeEmpty(FormatErrors(errors));
        var table = generated.Single(t => t.Contains("class OrdersTable"));
        table.Should().Contain("new string[] { \"status\", \"pk\", \"sk\" }");
        table.Should().Contain("public static global::System.Collections.Generic.IReadOnlyList<string> ProjectedAttributeNames => s_projectedAttributeNames;");
        table.Should().NotContain("ProjectionExpression");
        table.Should().NotContain(", \"status-index\", ");
    }

    [Fact]
    public void Projection_EmitsProjectedAttributeNames_AndNoProjectionExpression()
    {
        var (errors, generated) = RunGenerator(SingleEntityUseProjection);

        errors.Should().BeEmpty(FormatErrors(errors));
        var projection = generated.Single(t => t.Contains("partial class OrderSummary"));
        projection.Should().Contain("new string[] { \"status\", \"user-name\" }");
        projection.Should().NotContain("string ProjectionExpression");
    }

    [Fact]
    public void ReservedHyphenatedAndDiscriminatorNames_AreEmittedAsLiteralNames_AndEqualTheKeysTheMapperReads()
    {
        var (generated, diagnostics) = Generate(DiscriminatedSource);

        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Should().BeEmpty();
        var projection = generated.Single(t => t.Contains("partial class ThingView"));
        // Discriminator attribute 'type' (reserved word) is requested; [Extracted] Month and Year are not.
        projection.Should().Contain("new string[] { \"pk\", \"status\", \"user-name\", \"type\" }");

        // Invariant I1: the names equal the attribute names the mapper reads.
        var requested = ExpressionNames(ExtractNames(projection));
        AttributeNamesReadBy(projection).Should().BeEquivalentTo(requested);
    }

    [Fact]
    public void GeneratedProjection_ProjectedAttributeNames_CompiledValuesAreTheStoredNames()
    {
        var assembly = DynamicCompilationHelper.CompileAndLoad(
            DiscriminatedSource, DynamicCompilationHelper.GetFluentDynamoDbReferences(), new DynamoDbSourceGenerator()).Assembly;

        var names = (IReadOnlyList<string>)assembly.GetType("Shape.ThingView")!
            .GetProperty("ProjectedAttributeNames")!.GetValue(null)!;

        names.Should().Equal("pk", "status", "user-name", "type");
    }

    [Fact]
    public void EmitProjectedAttributeNames_EscapesLiterals_AndEmitsAnEmptyListWithoutAllocation()
    {
        // A quote in a stored name breaks the entity mappers (a limitation that predates this change), so the
        // escaping of the shared emitter is checked on its text.
        var sb = new System.Text.StringBuilder();
        ProjectionExpressionGenerator.EmitProjectedAttributeNames(sb, new[] { "a\"b", "c\\d" }, "    ");
        sb.ToString().Should().Contain("new string[] { \"a\\\"b\", \"c\\\\d\" }");

        var empty = new System.Text.StringBuilder();
        ProjectionExpressionGenerator.EmitProjectedAttributeNames(empty, Array.Empty<string>(), "    ");
        empty.ToString().Should().Contain("= global::System.Array.Empty<string>();");
    }

    [Fact]
    public void DiscriminatorAttribute_IsRequestedOnce_WhenThePropertyListAlreadyHasIt()
    {
        var projection = ProjectionModelFactory.Create(
            "PlaceView",
            "Place",
            new[]
            {
                ProjectionModelFactory.Property("Name", "name"),
                ProjectionModelFactory.Property("Kind", "type")
            },
            discriminator: new Oproto.FluentDynamoDb.SourceGenerator.Models.DiscriminatorConfig
            {
                PropertyName = "type",
                ExactValue = "PLACE",
                Strategy = Oproto.FluentDynamoDb.SourceGenerator.Models.DiscriminatorStrategy.ExactMatch
            });

        ProjectionExpressionGenerator.GetProjectedAttributeNames(projection).Should().Equal("name", "type");
    }

    private static IEnumerable<string> ExtractNames(string projectionText)
    {
        var start = projectionText.IndexOf("new string[] { ", StringComparison.Ordinal) + "new string[] { ".Length;
        var end = projectionText.IndexOf(" };", start, StringComparison.Ordinal);
        var list = projectionText.Substring(start, end - start);
        // Literals are comma separated and may contain an escaped quote but no comma in this test.
        return list.Split(", ").Select(l => l.Trim('"').Replace("\\\"", "\""));
    }
}
