using System.Text;
using System.Text.RegularExpressions;
using DocsValidate.Harness;
using DocsValidate.Markdown;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DocsValidate.Compile;

/// <summary>The outcome of wrapping a code block so that it can be compiled.</summary>
/// <param name="Kind">statements | types | members | expression | syntax</param>
/// <param name="Text">Source text with <c>#line</c> directives mapping back to the markdown file. Null for <c>syntax</c>.</param>
/// <param name="ParseErrors">Parse errors of the block (set when Kind is syntax, and kept for information otherwise).</param>
public sealed record WrappedSnippet(string Kind, string? Text, IReadOnlyList<Diagnostic> ParseErrors);

/// <summary>
/// Classifies a code block and wraps it. The block is first parsed as a compilation unit: usings are hoisted, type and
/// namespace declarations stay at file level, and global statements go into <c>static async Task __Run()</c> of a class
/// that derives from the fixture's prelude. If the block holds class members (fields, properties, methods with
/// accessibility modifiers) or does not parse as a compilation unit, it is retried as members of a class. A block that
/// only lacks a trailing semicolon is retried as a statement. Otherwise it is a syntax failure.
/// </summary>
public static class SnippetWrapper
{
    static readonly Regex LeadingUsing = new(@"^\s*using\s+(static\s+)?[\w.]+(\s*=\s*[\w.<>,\s?\[\]]+)?\s*;\s*$", RegexOptions.Compiled);

    public static WrappedSnippet Wrap(Block b)
    {
        var parse = GeneratorRunner.ParseOptions;
        var tree = CSharpSyntaxTree.ParseText(b.Code, parse);
        var errors = ParseErrors(tree);

        if (errors.Count == 0) return FromCompilationUnit(b, tree, b.Code);

        // Class members (property-only blocks, attributes plus properties, ...)
        var (usingLines, membersCode) = SplitLeadingUsings(b.Code);
        var asMembers = CSharpSyntaxTree.ParseText("class __W {\n" + membersCode + "\n}", parse);
        if (ParseErrors(asMembers).Count == 0)
        {
            var sb = new StringBuilder();
            foreach (var (text, offset) in usingLines) sb.Append(Line(b, offset)).Append(text).Append('\n');
            sb.Append("namespace DocSnippets;\n");
            sb.Append("#pragma warning disable\n");
            sb.Append("partial class __Members : ").Append(Prelude.BaseClass).Append(" {\n");
            sb.Append(Line(b, 0)).Append(membersCode).Append("\n}\n");
            return new WrappedSnippet("members", sb.ToString(), errors);
        }

        // A statement or builder chain without its terminating semicolon
        var withSemicolon = b.Code.TrimEnd() + "\n;";
        var semicolonTree = CSharpSyntaxTree.ParseText(withSemicolon, parse);
        if (ParseErrors(semicolonTree).Count == 0)
        {
            var wrapped = FromCompilationUnit(b, semicolonTree, withSemicolon);
            return wrapped with { Kind = "expression", ParseErrors = errors };
        }

        return new WrappedSnippet("syntax", null, errors);
    }

    /// <summary>
    /// Parse errors that make a block unusable. CS8803 (statements after type declarations) is ignored: the wrapper
    /// moves statements into a method, so the order a doc shows them in does not matter.
    /// </summary>
    static List<Diagnostic> ParseErrors(SyntaxTree tree) =>
        tree.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error && d.Id != "CS8803").ToList();

    static WrappedSnippet FromCompilationUnit(Block b, SyntaxTree tree, string code)
    {
        var root = tree.GetCompilationUnitRoot();
        var hasNamespace = root.Members.Any(m => m is BaseNamespaceDeclarationSyntax);
        var classMembers = new List<MemberDeclarationSyntax>();
        var statements = new List<MemberDeclarationSyntax>();
        var types = new List<MemberDeclarationSyntax>();
        foreach (var m in root.Members)
        {
            switch (m)
            {
                case GlobalStatementSyntax: statements.Add(m); break;
                case BaseTypeDeclarationSyntax or DelegateDeclarationSyntax or BaseNamespaceDeclarationSyntax: types.Add(m); break;
                case MethodDeclarationSyntax method when !HasMemberModifier(method): statements.Add(m); break; // local function
                default: classMembers.Add(m); break;
            }
        }

        var sb = new StringBuilder();
        foreach (var u in root.Usings) sb.Append(LineAt(b, tree, u)).Append(u.ToFullString()).Append('\n');
        foreach (var a in root.AttributeLists) sb.Append(LineAt(b, tree, a)).Append(a.ToFullString()).Append('\n');
        if (!hasNamespace) sb.Append("namespace DocSnippets;\n");
        sb.Append("#pragma warning disable\n");

        if (classMembers.Count > 0)
        {
            sb.Append("partial class __Members : ").Append(Prelude.BaseClass).Append(" {\n");
            foreach (var m in root.Members) sb.Append(LineAt(b, tree, m)).Append(m.ToFullString()).Append('\n');
            sb.Append("}\n");
            return new WrappedSnippet("members", sb.ToString(), Array.Empty<Diagnostic>());
        }

        foreach (var t in types) sb.Append(LineAt(b, tree, t)).Append(t.ToFullString()).Append('\n');
        if (statements.Count > 0 || types.Count == 0)
        {
            sb.Append("#line hidden\n");
            sb.Append("partial class __Snippet : ").Append(Prelude.BaseClass).Append(" {\n");
            sb.Append("static async global::System.Threading.Tasks.Task<object?> __Run() {\n");
            foreach (var s in statements) sb.Append(LineAt(b, tree, s)).Append(s.ToFullString()).Append('\n');
            sb.Append("#line hidden\n");
            sb.Append("return null;\n}\n}\n");
        }
        var kind = statements.Count > 0 ? "statements" : "types";
        return new WrappedSnippet(kind, sb.ToString(), Array.Empty<Diagnostic>());
    }

    static bool HasMemberModifier(MethodDeclarationSyntax m) =>
        m.Modifiers.Any(t => t.Kind() is SyntaxKind.PublicKeyword or SyntaxKind.PrivateKeyword or SyntaxKind.ProtectedKeyword
            or SyntaxKind.InternalKeyword or SyntaxKind.OverrideKeyword or SyntaxKind.VirtualKeyword or SyntaxKind.AbstractKeyword
            or SyntaxKind.SealedKeyword or SyntaxKind.NewKeyword or SyntaxKind.PartialKeyword);

    /// <summary>Moves leading <c>using X;</c> lines out of a block that is retried as class members. Lines are blanked to keep numbering.</summary>
    static (List<(string Text, int Offset)> Usings, string Remaining) SplitLeadingUsings(string code)
    {
        var lines = code.Split('\n');
        var usings = new List<(string, int)>();
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].Trim().Length == 0) continue;
            if (!LeadingUsing.IsMatch(lines[i])) break;
            usings.Add((lines[i], i));
            lines[i] = string.Empty;
        }
        return (usings, string.Join("\n", lines));
    }

    static string LineAt(Block b, SyntaxTree tree, SyntaxNode node) =>
        Line(b, tree.GetLineSpan(node.FullSpan).StartLinePosition.Line);

    static string Line(Block b, int zeroBasedOffset) =>
        $"#line {Math.Max(1, b.StartLine + zeroBasedOffset)} \"{b.File.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"\n";
}
