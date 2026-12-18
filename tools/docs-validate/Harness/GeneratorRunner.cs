using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Oproto.FluentDynamoDb.SourceGenerator;

namespace DocsValidate.Harness;

/// <summary>Runs the repository's real source generator over a compilation. A new generator instance is used for every run.</summary>
public static class GeneratorRunner
{
    public static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.CSharp12);

    public sealed record Output(
        Compilation Compilation,
        IReadOnlyList<Diagnostic> GeneratorDiagnostics,
        IReadOnlyList<SyntaxTree> GeneratedTrees);

    public static CSharpCompilationOptions CompilationOptions() =>
        new(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable,
            allowUnsafe: true, concurrentBuild: false);

    public static Output Run(CSharpCompilation compilation)
    {
        var generator = new DynamoDbSourceGenerator().AsSourceGenerator();
        var driver = CSharpGeneratorDriver.Create(new[] { generator }, parseOptions: ParseOptions);
        driver = (CSharpGeneratorDriver)driver.RunGeneratorsAndUpdateCompilation(compilation, out var outCompilation, out var diagnostics);
        var input = new HashSet<SyntaxTree>(compilation.SyntaxTrees);
        var generated = outCompilation.SyntaxTrees.Where(t => !input.Contains(t)).ToList();
        return new Output(outCompilation, diagnostics, generated);
    }
}
