using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using Xunit;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #424: the generated typed index classes hid members of <c>DynamoDbIndex</c> without <c>new</c>, so every
/// project with a <c>[GsiPartitionKey]</c>, <c>[GsiSortKey]</c> or <c>[LsiSortKey]</c> got compiler warning CS0108 in the
/// generated table file, and a build with <c>TreatWarningsAsErrors</c> failed. These tests compile generated output of
/// single-entity and multi-entity tables with every warning an error (<c>TreatWarningsAsErrors</c>) and with CS0108 as an
/// error of its own, and report every CS0108 and every other warning or error in a generated file.
/// </summary>
[Trait("Category", "Unit")]
public class GeneratedCodeWarningTests
{
    // One entity, one table: a GSI with a partition key only, a GSI with both keys, a GSI with a custom name and an LSI.
    private const string SingleEntityTable = """
        #nullable enable
        using System;
        using Oproto.FluentDynamoDb.Attributes;
        namespace Warn.Single;

        [DynamoDbTable("orders")]
        public partial class Order
        {
            [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
            [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
            [GsiPartitionKey("status-index")] [DynamoDbAttribute("status")] public string Status { get; set; } = string.Empty;
            [GsiPartitionKey("customer-index", Name = "ByCustomer")] [DynamoDbAttribute("customer")] public string Customer { get; set; } = string.Empty;
            [GsiSortKey("customer-index")] [DynamoDbAttribute("placed")] public DateTime Placed { get; set; }
            [LsiSortKey("created-lsi")] [DynamoDbAttribute("created")] public DateTime Created { get; set; }
        }
        """;

    // One entity with an index that returns a projection ([UseProjection]) and an index with a keys-only projection.
    private const string SingleEntityProjectionTable = """
        #nullable enable
        using System;
        using Oproto.FluentDynamoDb.Attributes;
        using Oproto.FluentDynamoDb.Metadata;
        namespace Warn.Projection;

        [DynamoDbTable("invoices")]
        public partial class Invoice
        {
            [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
            [GsiPartitionKey("customer-index")] [UseProjection(typeof(InvoiceSummary))] [DynamoDbAttribute("customer")] public string Customer { get; set; } = string.Empty;
            [GsiPartitionKey("state-index", ProjectionType = ProjectionType.KeysOnly)] [DynamoDbAttribute("state")] public string State { get; set; } = string.Empty;
            [DynamoDbAttribute("total")] public decimal Total { get; set; }
        }

        [DynamoDbProjection(typeof(Invoice))]
        public partial class InvoiceSummary
        {
            public string Pk { get; set; } = string.Empty;
            public string Customer { get; set; } = string.Empty;
        }
        """;

    // Two entities in one table: indexes from both entities are consolidated onto the table class.
    private const string MultiEntityTable = """
        #nullable enable
        using System;
        using Oproto.FluentDynamoDb.Attributes;
        namespace Warn.Multi;

        [DynamoDbTable("shared", IsDefault = true)]
        public partial class Order
        {
            [PartitionKey(Prefix = "ORDER")] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
            [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
            [GsiPartitionKey("status-index")] [GsiSortKey("status-index")] [DynamoDbAttribute("status")] public string Status { get; set; } = string.Empty;
            [GsiPartitionKey("shared-index")] [DynamoDbAttribute("gsi1pk")] public string Gsi1Pk { get; set; } = string.Empty;
            [LsiSortKey("created-lsi")] [DynamoDbAttribute("created")] public DateTime Created { get; set; }
        }

        [DynamoDbTable("shared")]
        public partial class Customer
        {
            [PartitionKey(Prefix = "CUSTOMER")] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
            [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
            [GsiPartitionKey("email-index")] [DynamoDbAttribute("email")] public string Email { get; set; } = string.Empty;
            [GsiPartitionKey("shared-index")] [DynamoDbAttribute("gsi1pk")] public string Gsi1Pk { get; set; } = string.Empty;
        }
        """;

    // The 1.1.1 trigger: a multi-entity table whose index returns a projection.
    private const string MultiEntityProjectionTable = """
        #nullable enable
        using System;
        using Oproto.FluentDynamoDb.Attributes;
        namespace Warn.MultiProjection;

        [DynamoDbTable("txns", IsDefault = true)]
        public partial class Transaction
        {
            [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
            [GsiPartitionKey("status-index")] [UseProjection(typeof(TransactionSummary))] [DynamoDbAttribute("status")] public string Status { get; set; } = string.Empty;
        }

        [DynamoDbTable("txns")]
        public partial class Refund
        {
            [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
        }

        [DynamoDbProjection(typeof(Transaction))]
        public partial class TransactionSummary
        {
            public string Pk { get; set; } = string.Empty;
            public string Status { get; set; } = string.Empty;
        }
        """;

    // Result-returning variants and entity accessors on top of a typed index.
    private const string FluentResultsTable = """
        #nullable enable
        using System;
        using Oproto.FluentDynamoDb.Attributes;
        namespace Warn.Results;

        [DynamoDbTable("accounts")]
        [UseFluentResults]
        public partial class Account
        {
            [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
            [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
            [GsiPartitionKey("owner-index")] [GsiSortKey("owner-index")] [DynamoDbAttribute("owner")] public string Owner { get; set; } = string.Empty;
            [LsiSortKey("opened-lsi")] [DynamoDbAttribute("opened")] public DateTime Opened { get; set; }
        }
        """;

    public static TheoryData<string, string> Tables => new()
    {
        { "single-entity table with GSI and LSI", SingleEntityTable },
        { "single-entity table with projection and keys-only indexes", SingleEntityProjectionTable },
        { "multi-entity table with consolidated indexes", MultiEntityTable },
        { "multi-entity table with a projection index", MultiEntityProjectionTable },
        { "single-entity table with [UseFluentResults]", FluentResultsTable },
    };

    [Theory]
    [MemberData(nameof(Tables))]
    public void GeneratedCode_HidesNoBaseMember_Cs0108(string name, string source)
    {
        var diagnostics = Compile(source);

        diagnostics.Where(d => d.Id == "CS0108")
            .Select(Describe)
            .Should().BeEmpty($"the generated code of a {name} must not hide an inherited member without 'new'");
    }

    [Theory]
    [MemberData(nameof(Tables))]
    public void GeneratedCode_CompilesUnderTreatWarningsAsErrors(string name, string source)
    {
        var diagnostics = Compile(source);

        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error && IsInGeneratedFile(d))
            .Select(Describe)
            .Should().BeEmpty($"the generated code of a {name} must build with TreatWarningsAsErrors");
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error && !IsInGeneratedFile(d))
            .Select(Describe)
            .Should().BeEmpty($"the test source of the {name} must compile");
    }

    // The four generic Query<T> overloads of a typed index class are declared by the class itself (with 'new'), so a call on the
    // class binds to the generated member and not to the inherited DynamoDbIndex member. The calls of this source are the
    // forms of the documentation: no argument, a key condition string with values, a key condition lambda, and key
    // condition and filter lambdas.
    private const string BindingSource = """
        #nullable enable
        using System;
        using Oproto.FluentDynamoDb.Attributes;
        namespace Warn.Binding;

        [DynamoDbTable("orders")]
        public partial class Order
        {
            [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
            [GsiPartitionKey("status-index")] [DynamoDbAttribute("status")] public string Status { get; set; } = string.Empty;
        }

        [DynamoDbTable("txns", IsDefault = true)]
        public partial class Transaction
        {
            [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
            [GsiPartitionKey("status-index")] [UseProjection(typeof(TransactionSummary))] [DynamoDbAttribute("status")] public string Status { get; set; } = string.Empty;
        }

        [DynamoDbTable("txns")]
        public partial class Refund
        {
            [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
        }

        [DynamoDbProjection(typeof(Transaction))]
        public partial class TransactionSummary
        {
            public string Pk { get; set; } = string.Empty;
            public string Status { get; set; } = string.Empty;
        }

        public static class Calls
        {
            public static void Single(OrdersTable table)
            {
                _ = table.StatusIndex.Query<Order>();
                _ = table.StatusIndex.Query<Order>("status = {0}", "open");
                _ = table.StatusIndex.Query<Order>(x => x.Status == "open");
                _ = table.StatusIndex.Query<Order>(x => x.Status == "open", x => x.Pk == "p");
            }

            public static void Aggregated(TxnsTable table)
            {
                _ = table.StatusIndex.Query<Transaction>();
                _ = table.StatusIndex.Query<Transaction>("status = {0}", "open");
                _ = table.StatusIndex.Query<Transaction>(x => x.Status == "open");
                _ = table.StatusIndex.Query<Transaction>(x => x.Status == "open", x => x.Pk == "p");
            }
        }
        """;

    [Fact]
    public void QueryCalls_OnATypedIndexClass_BindToTheGeneratedMembers()
    {
        var compilation = Generate(BindingSource, warningsAsErrors: false);
        compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(Describe).Should().BeEmpty();

        var tree = compilation.SyntaxTrees.Single(t => !IsGeneratedTree(t));
        var model = compilation.GetSemanticModel(tree);
        var bound = tree.GetRoot().DescendantNodes()
            .OfType<Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax>()
            .Select(call => (call, symbol: model.GetSymbolInfo(call).Symbol as IMethodSymbol))
            .Where(x => x.symbol is { Name: "Query" })
            .ToList();

        bound.Should().HaveCount(8);
        bound.Select(x => $"{x.call.ToString().Split('(')[0]} -> {x.symbol!.ContainingType.Name}.{x.symbol.Name}({x.symbol.Parameters.Length})")
            .Should().Equal(
                "table.StatusIndex.Query<Order> -> StatusIndexIndex.Query(0)",
                "table.StatusIndex.Query<Order> -> StatusIndexIndex.Query(2)",
                "table.StatusIndex.Query<Order> -> StatusIndexIndex.Query(1)",
                "table.StatusIndex.Query<Order> -> StatusIndexIndex.Query(2)",
                "table.StatusIndex.Query<Transaction> -> StatusIndexIndex.Query(0)",
                "table.StatusIndex.Query<Transaction> -> StatusIndexIndex.Query(2)",
                "table.StatusIndex.Query<Transaction> -> StatusIndexIndex.Query(1)",
                "table.StatusIndex.Query<Transaction> -> StatusIndexIndex.Query(2)");
    }

    private static bool IsGeneratedTree(SyntaxTree tree) =>
        tree.FilePath is { Length: > 0 } path && path.EndsWith(".g.cs", StringComparison.Ordinal);

    private static List<Diagnostic> Compile(string source)
    {
        var compilation = Generate(source);
        return compilation.GetDiagnostics()
            .Where(d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning)
            .ToList();
    }

    private static Compilation Generate(string source, bool warningsAsErrors = true)
    {
        var references = DynamicCompilationHelper.GetFluentDynamoDbReferences().ToList();
        references.Add(DynamicCompilationHelper.CreateReferenceFromType(typeof(global::FluentResults.Result)));
        references.Add(DynamicCompilationHelper.CreateReferenceFromType(typeof(Oproto.FluentDynamoDb.FluentResults.DynamoDbError)));

        // TreatWarningsAsErrors and WarningsAsErrors=CS0108 of a consumer project: every warning is an error, CS0108 by id.
        var options = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
            .WithNullableContextOptions(NullableContextOptions.Enable);
        if (warningsAsErrors)
        {
            options = options
                .WithGeneralDiagnosticOption(ReportDiagnostic.Error)
                .WithSpecificDiagnosticOptions(new Dictionary<string, ReportDiagnostic> { ["CS0108"] = ReportDiagnostic.Error });
        }

        var compilation = CSharpCompilation.Create(
            $"GeneratedCodeWarnings_{Guid.NewGuid():N}",
            new[] { CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest)) },
            references,
            options);

        CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator())
            .RunGeneratorsAndUpdateCompilation(compilation, out var output, out _);
        return output;
    }

    private static bool IsInGeneratedFile(Diagnostic diagnostic) =>
        diagnostic.Location.SourceTree?.FilePath is { Length: > 0 } path
        && path.EndsWith(".g.cs", StringComparison.Ordinal);

    private static string Describe(Diagnostic diagnostic)
    {
        var file = diagnostic.Location.SourceTree?.FilePath?.Replace('\\', '/') ?? "(no file)";
        var line = diagnostic.Location.GetLineSpan().StartLinePosition.Line + 1;
        return $"{System.IO.Path.GetFileName(file)}({line}): {diagnostic.Id}: {diagnostic.GetMessage()}";
    }
}
