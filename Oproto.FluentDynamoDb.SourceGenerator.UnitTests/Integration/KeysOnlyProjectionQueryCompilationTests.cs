using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Integration;

/// <summary>
/// Regression tests for GitHub issue #250: the generated KeysOnly projection record must be usable as the
/// type argument of <c>Query&lt;T&gt;()</c> followed by <c>ToListAsync()</c>, the same way a hand-written
/// <c>[DynamoDbProjection]</c> class is. Before the fix the record implemented only <c>IReadOnlyEntity</c>, so
/// <c>ToListAsync&lt;T&gt;</c> failed with CS0311.
///
/// The consumer sources use no ambient usings except the one that brings the <c>ToListAsync</c> extension
/// methods into scope, and their namespace is outside Oproto.FluentDynamoDb.
/// </summary>
[Trait("Category", "Unit")]
public class KeysOnlyProjectionQueryCompilationTests
{
    private const string QueryCalls = @"
    public static class Calls
    {
        public static async global::System.Threading.Tasks.Task Run(OrdersTable table)
        {
            // Format string key condition
            global::System.Collections.Generic.List<OrdersTable.StatusIndexKeysProjection> a =
                await table.StatusIndex.Query<OrdersTable.StatusIndexKeysProjection>(""status = {0}"", ""a"").ToListAsync();
            // Lambda key condition
            global::System.Collections.Generic.List<OrdersTable.StatusIndexKeysProjection> b =
                await table.StatusIndex.Query<OrdersTable.StatusIndexKeysProjection>(x => x.Status == ""a"").ToListAsync();
            // Where with a format string
            global::System.Collections.Generic.List<OrdersTable.StatusIndexKeysProjection> c =
                await table.StatusIndex.Query<OrdersTable.StatusIndexKeysProjection>().Where(""status = {0}"", ""a"").ToListAsync();
            // Where with a lambda
            global::System.Collections.Generic.List<OrdersTable.StatusIndexKeysProjection> d =
                await table.StatusIndex.Query<OrdersTable.StatusIndexKeysProjection>().Where(x => x.Status == ""a"").ToListAsync();
            // Manual placeholders
            global::System.Collections.Generic.List<OrdersTable.StatusIndexKeysProjection> e =
                await table.StatusIndex.Query<OrdersTable.StatusIndexKeysProjection>()
                    .Where(""#s = :s"")
                    .WithAttribute(""#s"", ""status"")
                    .WithValue("":s"", ""a"")
                    .ToListAsync();
            // Lambda key condition and lambda filter
            global::System.Collections.Generic.List<OrdersTable.StatusIndexKeysProjection> f =
                await table.StatusIndex.Query<OrdersTable.StatusIndexKeysProjection>(x => x.Status == ""a"", x => x.Pk != ""z"").ToListAsync();
        }
    }";

    private const string Usings = @"
using Oproto.FluentDynamoDb.Requests.Extensions;
";

    [Fact]
    public void GsiKeysOnlyRecord_CanBeQueriedWithEveryQueryForm()
    {
        var source = Usings + @"
namespace MyApp
{
    [global::Oproto.FluentDynamoDb.Attributes.DynamoDbTable(""orders"")]
    public partial class Order
    {
        [global::Oproto.FluentDynamoDb.Attributes.PartitionKey]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = """";
        [global::Oproto.FluentDynamoDb.Attributes.SortKey]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""sk"")]
        public string Sk { get; set; } = """";
        [global::Oproto.FluentDynamoDb.Attributes.GsiPartitionKey(""status-index"", ProjectionType = global::Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""status"")]
        public string Status { get; set; } = """";
    }
" + QueryCalls + @"
}";
        var generated = AssertCompiles(source);
        generated.Should().Contain(t => t.Contains("StatusIndexKeysProjection"));
    }

    [Fact]
    public void GsiKeysOnlyRecord_WithIndexSortKeyOnDiscriminatedEntity_CanBeQueried()
    {
        // The source entity has an entity discriminator. The KeysOnly record does not carry discriminator
        // members (a keys-only index does not project the discriminator attribute), but it must still compile
        // and be queryable.
        var source = Usings + @"
namespace MyApp
{
    [global::Oproto.FluentDynamoDb.Attributes.DynamoDbTable(""orders"", DiscriminatorProperty = ""entity_type"", DiscriminatorValue = ""ORDER"")]
    public partial class Order
    {
        [global::Oproto.FluentDynamoDb.Attributes.PartitionKey]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = """";
        [global::Oproto.FluentDynamoDb.Attributes.SortKey]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""sk"")]
        public string Sk { get; set; } = """";
        [global::Oproto.FluentDynamoDb.Attributes.GsiPartitionKey(""status-index"", ProjectionType = global::Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""status"")]
        public string Status { get; set; } = """";
        [global::Oproto.FluentDynamoDb.Attributes.GsiSortKey(""status-index"")]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""created"")]
        public string Created { get; set; } = """";
    }
" + QueryCalls + @"
}";
        AssertCompiles(source);
    }

    [Fact]
    public void LsiKeysOnlyRecord_CanBeQueried()
    {
        var source = Usings + @"
namespace MyApp
{
    [global::Oproto.FluentDynamoDb.Attributes.DynamoDbTable(""orders"")]
    public partial class Order
    {
        [global::Oproto.FluentDynamoDb.Attributes.PartitionKey]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = """";
        [global::Oproto.FluentDynamoDb.Attributes.SortKey]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""sk"")]
        public string Sk { get; set; } = """";
        [global::Oproto.FluentDynamoDb.Attributes.LsiSortKey(""status-index"", Name = ""StatusIndex"", ProjectionType = global::Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""status"")]
        public string Status { get; set; } = """";
    }
" + QueryCalls.Replace("x.Status == \"a\"", "x.Pk == \"a\"") + @"
}";
        AssertCompiles(source);
    }

    [Fact]
    public void KeysOnlyRecord_ImplementsProjectionModelAndNotDiscriminatedProjection()
    {
        var source = @"
namespace MyApp
{
    [global::Oproto.FluentDynamoDb.Attributes.DynamoDbTable(""orders"", DiscriminatorProperty = ""entity_type"", DiscriminatorValue = ""ORDER"")]
    public partial class Order
    {
        [global::Oproto.FluentDynamoDb.Attributes.PartitionKey]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = """";
        [global::Oproto.FluentDynamoDb.Attributes.GsiPartitionKey(""status-index"", ProjectionType = global::Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
        [global::Oproto.FluentDynamoDb.Attributes.DynamoDbAttribute(""status"")]
        public string Status { get; set; } = """";
    }
}";
        var generated = AssertCompiles(source);
        var table = generated.Single(t => t.Contains("record StatusIndexKeysProjection"));
        table.Should().Contain("global::Oproto.FluentDynamoDb.Entities.IProjectionModel<StatusIndexKeysProjection>");
        table.Should().NotContain("IDiscriminatedProjection");
    }

    private static List<string> AssertCompiles(string source)
    {
        var compilation = CSharpCompilation.Create(
            $"KeysOnlyQuery_{Guid.NewGuid():N}",
            new[] { CSharpSyntaxTree.ParseText(source) },
            DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        // The consumer source can only be checked after generation (it uses generated types), so only the
        // generated files and the combined output are inspected.
        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var generatorDiagnostics);

        var generatedTrees = outputCompilation.SyntaxTrees.Where(t => !compilation.SyntaxTrees.Contains(t)).ToList();
        generatedTrees.Should().Contain(t => t.FilePath.Contains("OrdersTable"),
            "the generator must have produced the table file");

        var errors = generatorDiagnostics.Concat(outputCompilation.GetDiagnostics())
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToList();

        Assert.True(errors.Count == 0,
            $"Expected zero errors, found {errors.Count}:\n" + string.Join("\n", errors.Select(e => e.ToString())));

        return generatedTrees.Select(t => t.ToString()).ToList();
    }
}
