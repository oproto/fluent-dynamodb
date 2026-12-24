using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using DocsValidate.Harness;
using DocsValidate.Markdown;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace DocsValidate.Compile;

/// <summary>An error from the compiler, the generator, or a syntax check, mapped to a markdown line.</summary>
public sealed record SnippetDiagnostic(string Id, string Message, int Line, int Column, bool InGenerated);

public static class Causes
{
    public const string Syntax = "syntax";
    public const string WrongApi = "wrong-api";
    public const string MissingType = "missing-type";
    public const string MissingName = "missing-name";
    public const string Generator = "generator";
    /// <summary>The block compiles with the harness's usings but not with only its own usings.</summary>
    public const string MissingUsing = "missing-using";
    public const string Other = "other";
}

/// <summary>Result for one fenced block.</summary>
public sealed class SnippetResult
{
    public string File { get; init; } = "";
    /// <summary>First code line (1-based).</summary>
    public int Line { get; init; }
    public int FenceLine { get; init; }
    public string Lang { get; init; } = "";
    public string Fixture { get; init; } = "default";
    /// <summary>statements | types | members | expression | syntax | json | unclosed | skip</summary>
    public string Kind { get; init; } = "";
    /// <summary>pass | fail | skip</summary>
    public string Status { get; init; } = "pass";
    public string Hash { get; init; } = "";
    public string? Cause { get; init; }
    /// <summary>True when every error is a missing name or type that is declared in another block of the same file.</summary>
    public bool MissingContext { get; init; }
    public List<string> ContextIdentifiers { get; init; } = new();
    public List<SnippetDiagnostic> Diagnostics { get; init; } = new();
    /// <summary>For a <c>missing-using</c> failure: the namespaces the block uses without importing them.</summary>
    public List<string> MissingUsings { get; init; } = new();
    public string Head { get; init; } = "";

    public bool Failed => Status == "fail";
    public string Key => $"{File}|{Hash}";
}

/// <summary>One compile of a block: its errors, the tables the snippet declares, and the compilation for semantic queries.</summary>
public sealed record CompileOutcome(List<SnippetDiagnostic> Errors, List<string> OwnTables, Compilation Compilation, SyntaxTree Snippet);

public sealed class CompileOptions
{
    /// <summary>Compile every block with only the SDK's implicit usings, whether or not it has usings of its own.</summary>
    public bool StrictUsings { get; init; }
    /// <summary>
    /// A block that has at least one <c>using</c> directive presents itself as a complete sample. After it compiles with the
    /// harness's usings it is compiled again with only the implicit usings and must still compile (cause <c>missing-using</c>).
    /// </summary>
    public bool CheckOwnUsings { get; init; } = true;
    public int Parallelism { get; init; } = Environment.ProcessorCount;
}

/// <summary>
/// Compiles every csharp block in its own small compilation, against the fixture assembly, with a fresh instance of the
/// repository's source generator. A block fails on any Error-severity diagnostic from the compiler or the generator,
/// including errors inside generated <c>*.g.cs</c> files.
/// </summary>
public sealed class SnippetCompiler
{
    static readonly Regex Quoted = new("'([^']+)'", RegexOptions.Compiled);
    static readonly HashSet<string> WrongApiIds = new() { "CS1061", "CS0117", "CS1501", "CS1503", "CS7036" };
    static readonly string[] GeneratorPrefixes = { "FDDB", "DYNDB", "DISC", "PROJ", "SEC" };

    readonly HarnessBuilder _harnesses;
    readonly CompileOptions _options;
    readonly SyntaxTree _globalUsings;
    readonly SyntaxTree _strictGlobalUsings;

    public SnippetCompiler(HarnessBuilder harnesses, CompileOptions options)
    {
        _harnesses = harnesses;
        _options = options;
        _globalUsings = CSharpSyntaxTree.ParseText(
            Prelude.GlobalUsings(options.StrictUsings, HarnessBuilder.LibraryNamespaces), GeneratorRunner.ParseOptions, "GlobalUsings.cs");
        _strictGlobalUsings = options.StrictUsings ? _globalUsings : CSharpSyntaxTree.ParseText(
            Prelude.GlobalUsings(true, HarnessBuilder.LibraryNamespaces), GeneratorRunner.ParseOptions, "GlobalUsings.cs");
    }

    public static string NormalisedHash(string code)
    {
        var lines = code.Replace("\r\n", "\n").Split('\n').Select(l => l.Trim());
        var text = string.Join("\n", lines).Trim('\n');
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Convert.ToHexString(bytes)[..12].ToLowerInvariant();
    }

    public List<SnippetResult> Run(IReadOnlyList<Block> blocks)
    {
        var checkable = blocks.Where(b => b.IsCSharp || b.IsJson).ToList();

        // Build every needed fixture up front: a broken fixture is a tool error, not a docs failure
        foreach (var name in checkable.Where(b => b.IsCSharp && !b.Skip).Select(b => b.Fixture ?? "default").Distinct().OrderBy(n => n, StringComparer.Ordinal))
            _harnesses.Get(name);

        var declared = DeclaredIdentifiersByBlock(checkable);
        var results = new SnippetResult[checkable.Count];
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, _options.Parallelism) };
        Parallel.For(0, checkable.Count, parallel, i =>
        {
            var b = checkable[i];
            try
            {
                results[i] = CompileBlock(b, declared);
            }
            catch (Exception e) when (e is not DocsToolException)
            {
                throw new DocsToolException($"Unexpected error compiling {b.File}:{b.StartLine}: {e}");
            }
        });
        return results.OrderBy(r => r.File, StringComparer.Ordinal).ThenBy(r => r.Line).ToList();
    }

    SnippetResult CompileBlock(Block b, DeclaredIndex declared)
    {
        var hash = NormalisedHash(b.Code);
        var head = string.Join("\n", b.Code.Split('\n').Where(l => l.Trim().Length > 0).Take(3).Select(l => l.TrimEnd()));
        SnippetResult Make(string kind, string status, List<SnippetDiagnostic>? diags = null, string? cause = null,
            bool missingContext = false, List<string>? ctx = null) => new()
        {
            File = b.File, Line = b.StartLine, FenceLine = b.FenceLine, Lang = b.Lang, Fixture = b.Fixture ?? "default",
            Kind = kind, Status = status, Hash = hash, Cause = cause, MissingContext = missingContext,
            ContextIdentifiers = ctx ?? new(), Diagnostics = diags ?? new(), Head = head,
        };

        if (b.Skip) return Make("skip", "skip");

        if (b.Unclosed)
            return Make("unclosed", "fail", new() { new("MD001", "Code fence is never closed", b.FenceLine, 1, false) }, Causes.Syntax);

        if (b.IsJson)
        {
            var d = JsonCheck.Check(b);
            return d == null ? Make("json", "pass") : Make("json", "fail", new() { d }, Causes.Syntax);
        }

        var wrapped = SnippetWrapper.Wrap(b);
        if (wrapped.Text == null)
        {
            var diags = wrapped.ParseErrors.Take(5).Select(e =>
            {
                var pos = e.Location.GetLineSpan().StartLinePosition;
                return new SnippetDiagnostic(e.Id, e.GetMessage(), b.StartLine + pos.Line, pos.Character + 1, false);
            }).ToList();
            return Make("syntax", "fail", diags, Causes.Syntax);
        }

        var lenient = CompileText(b, wrapped.Text, _globalUsings);
        if (lenient.Errors.Count > 0)
        {
            var (cause, missing, ctx) = Classify(b, lenient.Errors, declared);
            return Make(wrapped.Kind, "fail", lenient.Errors, cause, missing, ctx);
        }

        // A block with usings of its own shows itself as a complete sample: it must not need the harness's usings.
        if (_options.CheckOwnUsings && !_options.StrictUsings && HasOwnUsings(wrapped.Text))
        {
            var strict = CompileText(b, wrapped.Text, _strictGlobalUsings);
            if (strict.Errors.Count > 0)
            {
                var missingUsings = MissingUsings.Find(lenient, HarnessBuilder.LibraryNamespaces.Concat(Prelude.LenientUsings));
                var summary = missingUsings.Count > 0
                    ? "The block compiles only because the harness imports namespaces it does not: add " + string.Join(" ", missingUsings.Select(u => $"`using {u};`"))
                    : "The block compiles only because the harness imports namespaces it does not (could not tell which)";
                var first = strict.Errors[0];
                var diags = new List<SnippetDiagnostic> { new("DOCS001", summary, first.Line, first.Column, false) };
                diags.AddRange(strict.Errors);
                var result = Make(wrapped.Kind, "fail", diags, Causes.MissingUsing);
                result.MissingUsings.AddRange(missingUsings);
                return result;
            }
        }
        return Make(wrapped.Kind, "pass");
    }

    /// <summary>True when the wrapped block holds a <c>using</c> directive (alias and static usings included). A <c>using</c> statement is not one.</summary>
    static bool HasOwnUsings(string wrappedText) =>
        CSharpSyntaxTree.ParseText(wrappedText, GeneratorRunner.ParseOptions).GetRoot().DescendantNodes().OfType<UsingDirectiveSyntax>().Any();

    /// <summary>Prelude variables that hold the harness table; they are rebound to the snippet's own generated table.</summary>
    static readonly string[] TableVariables = { "table", "userTable", "orderTable", "_table" };

    CompileOutcome CompileText(Block b, string text, SyntaxTree globalUsings)
    {
        var first = CompileOnce(b, text, globalUsings);
        if (first.Errors.Count == 0 || first.OwnTables.Count != 1) return first;

        // The snippet declares its own entities, so the table class the generator made from them is the one the
        // snippet means by `table`. Compile again with the prelude's table variables bound to it, and keep that
        // result only when it has fewer errors.
        var rebound = text.Replace(": " + Prelude.BaseClass, ": __SnippetPrelude") + "\n"
            + "abstract class __SnippetPrelude : " + Prelude.BaseClass + " {\n"
            + string.Concat(TableVariables.Select(v => $" public static new {first.OwnTables[0]} {v} = null!;\n")) + "}\n";
        var second = CompileOnce(b, rebound, globalUsings);
        return second.Errors.Count < first.Errors.Count ? second : first;
    }

    CompileOutcome CompileOnce(Block b, string text, SyntaxTree globalUsings)
    {
        var harness = _harnesses.Get(b.Fixture ?? "default");
        var snippetTree = CSharpSyntaxTree.ParseText(text, GeneratorRunner.ParseOptions, "snippet.cs");
        var references = new List<MetadataReference>(HarnessBuilder.BaseReferences) { harness.Reference };
        var compilation = CSharpCompilation.Create(
            Prelude.SnippetAssemblyName, new[] { globalUsings, snippetTree }, references, GeneratorRunner.CompilationOptions());
        var output = GeneratorRunner.Run(compilation);
        var generated = new HashSet<SyntaxTree>(output.GeneratedTrees);

        var result = new List<SnippetDiagnostic>();
        foreach (var d in output.GeneratorDiagnostics.Concat(output.Compilation.GetDiagnostics()))
        {
            if (d.Severity != DiagnosticSeverity.Error) continue;
            var inGenerated = d.Location.SourceTree != null && generated.Contains(d.Location.SourceTree);
            var line = b.StartLine;
            var column = 1;
            if (d.Location.SourceTree == snippetTree)
            {
                var mapped = d.Location.GetMappedLineSpan();
                if (mapped.HasMappedPath)
                {
                    line = mapped.StartLinePosition.Line + 1;
                    column = mapped.StartLinePosition.Character + 1;
                }
            }
            var message = d.GetMessage();
            if (inGenerated) message = $"[{Path.GetFileName(d.Location.SourceTree!.FilePath)}] {message}";
            result.Add(new SnippetDiagnostic(d.Id, message, line, column, inGenerated));
        }
        var errors = result
            .DistinctBy(d => (d.Id, d.Message, d.Line, d.Column))
            .OrderBy(d => d.InGenerated ? 1 : 0).ThenBy(d => d.Line).ThenBy(d => d.Column)
            .ToList();

        var tables = new List<string>();
        if (errors.Count > 0 && text.Contains("DynamoDbTable", StringComparison.Ordinal)) CollectTables(output.Compilation.Assembly.GlobalNamespace, tables);
        return new CompileOutcome(errors, tables, output.Compilation, snippetTree);
    }

    static void CollectTables(INamespaceSymbol ns, List<string> tables)
    {
        foreach (var type in ns.GetTypeMembers())
            if (type.Locations.Any(l => l.IsInSource) && type.AllInterfaces.Any(i => i.Name == "IDynamoDbTable"))
                tables.Add(type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat));
        foreach (var child in ns.GetNamespaceMembers()) CollectTables(child, tables);
    }

    static bool IsGeneratorError(SnippetDiagnostic d) =>
        d.InGenerated || d.Id == "CS8785" || GeneratorPrefixes.Any(p => d.Id.StartsWith(p, StringComparison.Ordinal));

    (string Cause, bool MissingContext, List<string> Context) Classify(Block b, List<SnippetDiagnostic> errors, DeclaredIndex declared)
    {
        string cause;
        if (errors.Any(IsGeneratorError)) cause = Causes.Generator;
        else
        {
            var first = errors[0].Id;
            cause = first switch
            {
                _ when WrongApiIds.Contains(first) => Causes.WrongApi,
                "CS0246" or "CS0234" => Causes.MissingType,
                "CS0103" => Causes.MissingName,
                _ => Causes.Other,
            };
        }

        // Missing context: every error is an unresolved name or type that another block of the same page declares
        var ctx = new List<string>();
        var allExplained = errors.Count > 0;
        foreach (var e in errors)
        {
            if (e.Id is not ("CS0246" or "CS0234" or "CS0103")) { allExplained = false; continue; }
            var m = Quoted.Match(e.Message);
            var name = m.Success ? m.Groups[1].Value.Split('.').Last() : "";
            if (name.Length > 0 && declared.DeclaredElsewhere(b, name)) ctx.Add(name);
            else allExplained = false;
        }
        return (cause, allExplained, ctx.Distinct().OrderBy(n => n, StringComparer.Ordinal).ToList());
    }

    // ---- same-page declarations -------------------------------------------------------------------------

    sealed class DeclaredIndex
    {
        public readonly Dictionary<string, List<(int Line, HashSet<string> Names)>> ByFile = new();

        public bool DeclaredElsewhere(Block b, string name) =>
            ByFile.TryGetValue(b.File, out var list) && list.Any(x => x.Line != b.StartLine && x.Names.Contains(name));
    }

    static DeclaredIndex DeclaredIdentifiersByBlock(IEnumerable<Block> blocks)
    {
        var index = new DeclaredIndex();
        foreach (var b in blocks.Where(b => b.IsCSharp))
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            var root = CSharpSyntaxTree.ParseText(b.Code, GeneratorRunner.ParseOptions).GetRoot();
            foreach (var n in root.DescendantNodes())
            {
                switch (n)
                {
                    case BaseTypeDeclarationSyntax t: names.Add(t.Identifier.Text); break;
                    case DelegateDeclarationSyntax d: names.Add(d.Identifier.Text); break;
                    case VariableDeclaratorSyntax v: names.Add(v.Identifier.Text); break;
                    case PropertyDeclarationSyntax p: names.Add(p.Identifier.Text); break;
                    case MethodDeclarationSyntax m: names.Add(m.Identifier.Text); break;
                    case LocalFunctionStatementSyntax l: names.Add(l.Identifier.Text); break;
                    case ParameterSyntax p: names.Add(p.Identifier.Text); break;
                    case SingleVariableDesignationSyntax s: names.Add(s.Identifier.Text); break;
                    case EnumMemberDeclarationSyntax e: names.Add(e.Identifier.Text); break;
                }
            }
            if (names.Count == 0) continue;
            if (!index.ByFile.TryGetValue(b.File, out var list)) index.ByFile[b.File] = list = new();
            list.Add((b.StartLine, names));
        }
        return index;
    }
}
