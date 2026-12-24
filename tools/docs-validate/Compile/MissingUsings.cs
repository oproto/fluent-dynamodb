using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DocsValidate.Compile;

/// <summary>
/// Names the namespaces a snippet uses without importing them. Used to tell the author which <c>using</c> lines to add
/// when a block compiles with the harness's usings but not with its own.
/// </summary>
public static class MissingUsings
{
    /// <param name="lenient">The compile of the block with the harness's usings.</param>
    /// <param name="harnessNamespaces">The namespaces the harness imports on its own (the library's and the AWS SDK's).</param>
    public static List<string> Find(CompileOutcome lenient, IEnumerable<string> harnessNamespaces)
    {
        var harness = new HashSet<string>(harnessNamespaces, StringComparer.Ordinal);
        var root = lenient.Snippet.GetRoot();
        var imported = new HashSet<string>(
            root.DescendantNodes().OfType<UsingDirectiveSyntax>()
                .Where(u => u.Alias == null && u.StaticKeyword.IsKind(SyntaxKind.None) && u.Name != null)
                .Select(u => u.Name!.ToString().Replace("global::", "")),
            StringComparer.Ordinal);
        var model = lenient.Compilation.GetSemanticModel(lenient.Snippet);
        var found = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var name in root.DescendantNodes().OfType<SimpleNameSyntax>())
        {
            if (IsQualifiedByNamespace(model, name)) continue;
            var info = model.GetSymbolInfo(name);
            var symbol = info.Symbol ?? info.CandidateSymbols.FirstOrDefault();
            var ns = symbol switch
            {
                INamedTypeSymbol t => t.ContainingNamespace,
                IMethodSymbol { MethodKind: MethodKind.Constructor } c => c.ContainingType.ContainingNamespace,
                IMethodSymbol { IsExtensionMethod: true } m => (m.ReducedFrom ?? m).ContainingNamespace,
                _ => null,
            };
            if (ns == null || ns.IsGlobalNamespace) continue;
            var text = ns.ToDisplayString();
            if (!harness.Contains(text) || imported.Contains(text) || IsInside(name, text)) continue;
            found.Add(text);
        }
        return found.ToList();
    }

    /// <summary>The right side of <c>Amazon.DynamoDBv2.Model.Foo</c> names its namespace and needs no using.</summary>
    static bool IsQualifiedByNamespace(SemanticModel model, SimpleNameSyntax name) => name.Parent switch
    {
        QualifiedNameSyntax q when q.Right == name => model.GetSymbolInfo(q.Left).Symbol is INamespaceSymbol,
        MemberAccessExpressionSyntax m when m.Name == name => model.GetSymbolInfo(m.Expression).Symbol is INamespaceSymbol,
        AliasQualifiedNameSyntax => true,
        _ => false,
    };

    /// <summary>A name inside <c>namespace X</c> sees the types of X and of its parents without a using.</summary>
    static bool IsInside(SyntaxNode node, string ns) =>
        node.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().Any(n =>
        {
            var current = n.Name.ToString();
            return current == ns || current.StartsWith(ns + ".", StringComparison.Ordinal);
        });
}
