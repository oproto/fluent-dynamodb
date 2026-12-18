using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Integration;

/// <summary>
/// Runs the real incremental generator (the production entry point, which calls
/// <c>TableGenerator.GenerateTableClassWithDiagnostics</c>) on tables with a plain GSI.
/// Regression tests for #238: single-entity tables are documented to get a typed index whose
/// non-generic <c>Query()</c> returns the entity, but the production path generated a plain
/// <c>DynamoDbIndex</c>, so <c>table.StatusIndex.Query(x => x.Status == "pending")</c> did not compile.
/// </summary>
[Trait("Category", "Integration")]
public class SingleEntityTypedIndexCompilationTests
{
    private const string SingleEntitySource = @"
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;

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
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;

        [DynamoDbAttribute(""name"")]
        public string Name { get; set; } = string.Empty;
    }

    public static class Usage
    {
        public static void Run(OrdersTable table)
        {
            Oproto.FluentDynamoDb.Requests.QueryRequestBuilder<Order> a =
                table.StatusIndex.Query(x => x.Status == ""pending"");
            Oproto.FluentDynamoDb.Requests.QueryRequestBuilder<Order> b =
                table.StatusIndex.Query(x => x.Status == ""pending"", x => x.Name != ""x"");
            Oproto.FluentDynamoDb.Requests.QueryRequestBuilder<Order> c =
                table.StatusIndex.Query().Where(x => x.Status == ""pending"");
            // The generic overloads stay available.
            _ = table.StatusIndex.Query<Order>(x => x.Status == ""pending"");
        }
    }
}";

    private const string MultiEntitySource = @"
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

    public static class Usage
    {
        public static void Run(SharedTable table)
        {
            _ = table.StatusIndex.Query<Order>(x => x.Status == ""pending"");
            _ = table.StatusIndex.Query<Customer>(x => x.Status == ""pending"");
        }
    }
}";

    [Fact]
    public void SingleEntityTable_PlainGsi_TypedQueryCompiles()
    {
        var (errors, _) = RunGenerator(SingleEntitySource);

        errors.Should().BeEmpty(FormatErrors(errors));
    }

    [Fact]
    public void SingleEntityTable_PlainGsi_GeneratesTypedIndexWithoutProjectionExpression()
    {
        var (_, generated) = RunGenerator(SingleEntitySource);
        var table = generated.Single(t => t.Contains("class OrdersTable"));

        table.Should().Contain("public StatusIndexIndex StatusIndex => new StatusIndexIndex(this);");
        table.Should().Contain("public partial class StatusIndexIndex : DynamoDbIndex");
        // Whole items must come back, so the base constructor gets no projection expression.
        table.Should().Contain(": base(table, \"status-index\")");
        table.Should().NotContain(": base(table, \"status-index\", ");
        table.Should().Contain("public QueryRequestBuilder<global::TestNamespace.Order> Query()");
    }

    [Fact]
    public void MultiEntityTable_PlainGsi_KeepsPlainDynamoDbIndexWithoutNonGenericQuery()
    {
        var (errors, generated) = RunGenerator(MultiEntitySource);
        var table = generated.Single(t => t.Contains("class SharedTable"));

        errors.Should().BeEmpty(FormatErrors(errors));
        table.Should().Contain("public DynamoDbIndex StatusIndex => new DynamoDbIndex(this, \"status-index\");");
        table.Should().NotContain("class StatusIndexIndex");
        table.Should().NotContain("StatusIndexIndex");
    }

    [Fact]
    public void SingleEntityTable_KeysOnlyGsi_KeepsKeysOnlyProjectionAndCompiles()
    {
        var source = @"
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

        [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.KeysOnly)]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;

        [DynamoDbAttribute(""name"")]
        public string Name { get; set; } = string.Empty;
    }
}";
        var (errors, generated) = RunGenerator(source);
        var table = generated.Single(t => t.Contains("class OrdersTable"));

        errors.Should().BeEmpty(FormatErrors(errors));
        // KeysOnly must not be replaced by the full entity as the default projection.
        table.Should().NotContain("QueryRequestBuilder<global::TestNamespace.Order> Query()");
        generated.Should().Contain(t => t.Contains("StatusIndexKeysProjection"));
    }

    [Fact]
    public void SingleEntityTable_IncludeGsi_TypedQueryCompilesAndKeepsProjectedProperties()
    {
        var source = @"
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

        [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.Include)]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;

        [DynamoDbAttribute(""name"")]
        public string Name { get; set; } = string.Empty;
    }

    public static class Usage
    {
        public static void Run(OrdersTable table)
        {
            _ = table.StatusIndex.Query(x => x.Status == ""pending"");
        }
    }
}";
        var (errors, _) = RunGenerator(source);

        errors.Should().BeEmpty(FormatErrors(errors));
    }

    private const string GlobalUsings =
        "global using Oproto.FluentDynamoDb;\nglobal using Oproto.FluentDynamoDb.Mapping;\n";

    private static (List<Diagnostic> Errors, List<string> Generated) RunGenerator(string source)
    {
        var compilation = CSharpCompilation.Create(
            $"SingleEntityTypedIndexTest_{Guid.NewGuid():N}",
            new[]
            {
                CSharpSyntaxTree.ParseText(source),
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
        var generated = outputCompilation.SyntaxTrees
            .Skip(2)
            .Select(t => t.ToString())
            .ToList();
        return (errors, generated);
    }

    private static string FormatErrors(List<Diagnostic> errors) =>
        $"Errors: {string.Join(", ", errors.Select(e => $"{e.Id}: {e.GetMessage()} ({e.Location.GetLineSpan()})"))}";
}
