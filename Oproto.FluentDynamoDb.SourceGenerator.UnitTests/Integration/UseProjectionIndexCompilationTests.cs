using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Integration;

/// <summary>
/// Compiles the full source generator output for entities whose index uses <c>[UseProjection]</c>.
/// Regression tests for #234: the generated typed index class declared <c>where T : class</c>, which is
/// weaker than the <c>where TEntity : class, IReadOnlyEntity</c> constraint on <c>DynamoDbIndex.Query</c>,
/// so the generated code failed with CS0311. The existing generator tests only assert generated text.
/// </summary>
[Trait("Category", "Integration")]
public class UseProjectionIndexCompilationTests
{
    [Fact]
    public void UseProjectionOnGsi_SingleEntityTable_GeneratedCodeCompiles()
    {
        var source = @"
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

        [DynamoDbAttribute(""name"")]
        public string Name { get; set; } = string.Empty;
    }

    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary
    {
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;
    }

    public static class Usage
    {
        public static void Run(OrdersTable table)
        {
            _ = table.StatusIndex.Query<OrderSummary>();
            _ = table.StatusIndex.Query<OrderSummary>(x => x.Status == ""active"");
            _ = table.StatusIndex.Query<OrderSummary>(x => x.Status == ""active"", x => x.Status != ""x"");
            _ = table.StatusIndex.Query();
            _ = table.StatusIndex.Query(x => x.Status == ""active"");
            _ = table.StatusIndex.Query(x => x.Status == ""active"", x => x.Status != ""x"");
        }
    }
}";

        AssertNoErrors(source);
    }

    [Fact]
    public void UseProjectionOnGsi_MultiEntityTable_GeneratedCodeCompiles()
    {
        var source = @"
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
            _ = table.StatusIndex.Query<OrderSummary>(x => x.Status == ""active"");
            _ = table.StatusIndex.Query<Customer>(x => x.Status == ""active"");
            _ = table.StatusIndex.Query();
        }
    }
}";

        AssertNoErrors(source);
    }

    private const string GlobalUsings =
        "global using Oproto.FluentDynamoDb;\nglobal using Oproto.FluentDynamoDb.Mapping;\n";

    private static void AssertNoErrors(string source)
    {
        var compilation = CSharpCompilation.Create(
            $"UseProjectionIndexCompilationTest_{Guid.NewGuid():N}",
            new[]
            {
                CSharpSyntaxTree.ParseText(source),
                // Generated projection classes rely on these global usings (the same ones the
                // ApiConsistencyTests project declares); they are unrelated to the #234 constraint.
                CSharpSyntaxTree.ParseText(GlobalUsings)
            },
            DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
                .WithNullableContextOptions(NullableContextOptions.Enable));

        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out _);

        var errors = outputCompilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToList();

        errors.Should().BeEmpty(
            "generated typed index classes for [UseProjection] indexes should compile. " +
            $"Errors: {string.Join(", ", errors.Select(e => $"{e.Id}: {e.GetMessage()} ({e.Location.GetLineSpan()})"))}");
    }
}
