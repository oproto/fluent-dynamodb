using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Oproto.FluentDynamoDb.SourceGenerator;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Tests that the generated entity-specific update builder keeps its own type after
/// IfExists(), IfNotExists() and WithKeyCondition(), so the lambda Set overload stays available.
/// Regression test for issue #236.
/// </summary>
[Trait("Category", "Unit")]
public class UpdateBuilderKeyConditionTests
{
    private const string EntitySource = @"
using System;
using Oproto.FluentDynamoDb.Attributes;

namespace TestNamespace
{
    [DynamoDbTable(""orders-table"")]
    public partial class Order
    {
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;

        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;
    }
}";

    [Fact]
    public void UpdateBuilder_DeclaresKeyConditionMethodsReturningEntityBuilder()
    {
        var result = GenerateCode(EntitySource);

        result.Diagnostics.Should().NotContain(d => d.Severity == DiagnosticSeverity.Error);

        var builderCode = result.GeneratedSources
            .Single(s => s.FileName.EndsWith("OrderUpdateBuilder.g.cs"))
            .SourceText.ToString();

        builderCode.Should().Contain("public new OrderUpdateBuilder IfExists()");
        builderCode.Should().Contain("public new OrderUpdateBuilder IfNotExists()");
        builderCode.Should().Contain("public new OrderUpdateBuilder WithKeyCondition(KeyCondition condition)");
    }

    [Fact]
    public void UpdateBuilder_KeyConditionMethodsChainIntoLambdaSet()
    {
        var consumer = @"
using Oproto.FluentDynamoDb;

namespace TestNamespace
{
    public static class Consumer
    {
        public static void Use(OrdersTableTable table)
        {
            table.Update(""1"").IfExists().Set(x => new OrderUpdateModel { Status = ""a"" });
            table.Update(""1"").IfNotExists().Set(x => new OrderUpdateModel { Status = ""a"" });
            table.Update(""1"")
                .WithKeyCondition(KeyCondition.MustExist)
                .Set(x => new OrderUpdateModel { Status = ""a"" })
                .Where(x => x.Status == ""b"");
        }
    }
}";

        var result = GenerateCode(EntitySource, consumer);

        result.Diagnostics.Should().NotContain(d => d.Severity == DiagnosticSeverity.Error);
        result.CompilationErrors.Should().BeEmpty();
    }

    private static Result GenerateCode(params string[] sources)
    {
        var trees = sources.Select(s => CSharpSyntaxTree.ParseText(s)).ToList();
        trees.Add(CSharpSyntaxTree.ParseText("[assembly: Oproto.FluentDynamoDb.Attributes.FluentDynamoDbSchemaVersion(1, 0)]"));

        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            trees,
            DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var generator = new DynamoDbSourceGenerator();
        var driver = CSharpGeneratorDriver.Create(generator);

        driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var diagnostics);

        var generatedSources = outputCompilation.SyntaxTrees
            .Skip(compilation.SyntaxTrees.Count())
            .Select(tree => new GeneratedSource(tree.FilePath, tree.GetText()))
            .ToArray();

        var compilationErrors = outputCompilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.ToString())
            .ToArray();

        return new Result(diagnostics, generatedSources, compilationErrors);
    }

    private sealed record Result(
        IReadOnlyList<Diagnostic> Diagnostics,
        GeneratedSource[] GeneratedSources,
        string[] CompilationErrors);
}
