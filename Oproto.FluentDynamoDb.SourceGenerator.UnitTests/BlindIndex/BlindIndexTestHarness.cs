using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Oproto.FluentDynamoDb.SourceGenerator.Analysis;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.BlindIndex;
/// <summary>
/// Builds small entities with <c>[BlindIndex]</c> properties and runs the analysis or the whole generator on them.
/// </summary>
internal static class BlindIndexTestHarness
{
    public const string Pk = "[PartitionKey] [DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = string.Empty;";
    public const string EncryptedSsn = "[Encrypted] [DynamoDbAttribute(\"ssn\")] public string? Ssn { get; set; }";
    /// <summary>A valid bound index of <c>Ssn</c> that is the key of a GSI.</summary>
    public const string SsnIndex =
        "[BlindIndex(Source = nameof(Ssn))] [GsiPartitionKey(\"ssn-index\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }";
    private const string Constants = @"
public static class C
{
    public const string SsnName = ""Ssn"";
    public const string ProviderName = ""local"";
    public const int Two = 2;
    public const int Bits64 = 64;
    public static readonly string NotConstSource = ""Ssn"";
    public static readonly int NotConstInt = 64;
    public static readonly Oproto.FluentDynamoDb.Attributes.BlindIndexNormalization NotConstNormalization = Oproto.FluentDynamoDb.Attributes.BlindIndexNormalization.Email;
}";
    /// <summary>The source of a file with one table entity <c>E</c> that has the given members, and the given extra types.</summary>
    public static string Source(string members, string extraTypes = "", string tableAttribute = "[DynamoDbTable(\"employees\")]") => $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Metadata;
using static Oproto.FluentDynamoDb.Attributes.BlindIndexNormalization;
using BI = Oproto.FluentDynamoDb.Attributes.BlindIndexAttribute;
using static TestNamespace.C;
namespace TestNamespace
{{
    {Constants}
    {tableAttribute}
    public partial class E
    {{
        {Pk}
        {members}
    }}
    {extraTypes}
}}";
    public static (EntityModel? Model, IReadOnlyList<Diagnostic> Diagnostics) Analyze(string members, string extraTypes = "")
    {
        var tree = CSharpSyntaxTree.ParseText(Source(members, extraTypes));
        var compilation = CSharpCompilation.Create(
            "TestAssembly", new[] { tree }, DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary).WithNullableContextOptions(NullableContextOptions.Enable));
        var model = compilation.GetSemanticModel(tree);
        var entity = tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "E");
        var analyzer = new EntityAnalyzer();
        var result = analyzer.AnalyzeEntity(entity, model);
        return (result, analyzer.Diagnostics.ToArray());
    }
    public sealed record GeneratorRun(
        ImmutableArray<Diagnostic> Diagnostics, Diagnostic[] CompilationErrors, IReadOnlyList<(string Path, string Text)> Files);
    /// <summary>Runs the generator on the compilation and returns its diagnostics and files.</summary>
    public static GeneratorRun Generate(string members, string extraTypes = "", string tableAttribute = "[DynamoDbTable(\"employees\")]")
    {
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            new[]
            {
                CSharpSyntaxTree.ParseText(Source(members, extraTypes, tableAttribute)),
                CSharpSyntaxTree.ParseText("[assembly: Oproto.FluentDynamoDb.Attributes.FluentDynamoDbSchemaVersion(1, 0)]")
            },
            DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary).WithNullableContextOptions(NullableContextOptions.Enable));
        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        var result = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        return new GeneratorRun(
            diagnostics,
            output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray(),
            result.GetRunResult().GeneratedTrees.Select(t => (t.FilePath, t.GetText().ToString())).ToArray());
    }
    public static string[] Ids(IEnumerable<Diagnostic> diagnostics, string prefix = "BIDX") =>
        diagnostics.Where(d => d.Id.StartsWith(prefix, StringComparison.Ordinal)).Select(d => d.Id).ToArray();
}
