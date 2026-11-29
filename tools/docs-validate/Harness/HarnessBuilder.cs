using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DocsValidate.Harness;

/// <summary>A compiled fixture: an in-memory assembly holding sample entities, the generated table class and the prelude.</summary>
public sealed record HarnessInfo(string Name, MetadataReference Reference, int GeneratedFileCount, IReadOnlyList<string> TableMembers);

/// <summary>
/// Compiles each fixture (<c>Fixtures/&lt;name&gt;/*.cs</c>) once, with the real source generator, into an in-memory
/// assembly. Every snippet is then compiled in its own small compilation that references that assembly, so the
/// generator's <c>{ClassName}.g.cs</c> hint names can never collide with a snippet that declares its own <c>User</c>.
/// </summary>
public sealed class HarnessBuilder
{
    static readonly string[] ExcludedReferencePrefixes =
    {
        "Microsoft.CodeAnalysis", "docs-validate", "Oproto.FluentDynamoDb.SourceGenerator", "xunit.runner", "xunit.abstractions", "xunit.execution", "testhost", "Microsoft.TestPlatform",
        "Microsoft.VisualStudio", "NSubstitute", "Castle.Core", "AwesomeAssertions", "coverlet", "Microsoft.Testing", "Newtonsoft.Json.Bson",
    };

    static readonly Lazy<IReadOnlyList<(string Path, MetadataReference Reference)>> BaseReferenceList = new(() =>
    {
        var tpa = (string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? throw new DocsToolException("TRUSTED_PLATFORM_ASSEMBLIES is not available");
        var list = new List<(string, MetadataReference)>();
        foreach (var path in tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).OrderBy(p => p, StringComparer.Ordinal))
        {
            var name = Path.GetFileName(path);
            if (ExcludedReferencePrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase))) continue;
            list.Add((path, MetadataReference.CreateFromFile(path)));
        }
        return list;
    });

    static readonly Lazy<IReadOnlyList<string>> LibraryNamespaceList = new(() =>
    {
        var refs = BaseReferenceList.Value.Where(r => Path.GetFileName(r.Path).StartsWith("Oproto.FluentDynamoDb", StringComparison.Ordinal)).ToList();
        var comp = CSharpCompilation.Create("ns", references: BaseReferenceList.Value.Select(r => r.Reference));
        var set = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (_, reference) in refs)
        {
            if (comp.GetAssemblyOrModuleSymbol(reference) is not IAssemblySymbol asm) continue;
            Walk(asm.GlobalNamespace);
        }
        return set.ToList();

        void Walk(INamespaceSymbol ns)
        {
            if (ns.GetTypeMembers().Any(t => t.DeclaredAccessibility == Accessibility.Public))
            {
                var name = ns.ToDisplayString();
                // Generated/internal namespaces are never something a doc would import
                if (name.StartsWith("Oproto.FluentDynamoDb", StringComparison.Ordinal) && !name.Contains("Generated", StringComparison.Ordinal)) set.Add(name);
            }
            foreach (var child in ns.GetNamespaceMembers()) Walk(child);
        }
    });

    readonly string _fixtureDir;
    readonly ConcurrentDictionary<string, Lazy<HarnessInfo>> _cache = new();

    public HarnessBuilder(string? fixtureDir = null)
    {
        _fixtureDir = Path.GetFullPath(fixtureDir ?? Path.Combine(AppContext.BaseDirectory, "Fixtures"));
        if (!Directory.Exists(_fixtureDir)) throw new DocsToolException($"Fixture directory not found: {_fixtureDir}");
    }

    public static IReadOnlyList<MetadataReference> BaseReferences => BaseReferenceList.Value.Select(r => r.Reference).ToList();
    public static IReadOnlyList<string> LibraryNamespaces => LibraryNamespaceList.Value;
    public string FixtureDirectory => _fixtureDir;

    public IReadOnlyList<string> FixtureNames =>
        Directory.EnumerateDirectories(_fixtureDir).Select(d => Path.GetFileName(d)!).OrderBy(n => n, StringComparer.Ordinal).ToList();

    public HarnessInfo Get(string name)
    {
        if (!Directory.Exists(Path.Combine(_fixtureDir, name)))
            throw new DocsToolException($"Unknown fixture '{name}'. Available: {string.Join(", ", FixtureNames)} (looked in {_fixtureDir})");
        return _cache.GetOrAdd(name, n => new Lazy<HarnessInfo>(() => Build(n))).Value;
    }

    HarnessInfo Build(string name)
    {
        var dir = Path.Combine(_fixtureDir, name);
        var parse = GeneratorRunner.ParseOptions;
        var trees = new List<SyntaxTree>
        {
            CSharpSyntaxTree.ParseText(Prelude.FixtureGlobalUsings(LibraryNamespaces), parse, "GlobalUsings.cs"),
            CSharpSyntaxTree.ParseText(
                $"[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"{Prelude.SnippetAssemblyName}\")]\n", parse, "AssemblyInfo.cs"),
        };
        var files = Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal).ToList();
        if (files.Count == 0) throw new DocsToolException($"Fixture '{name}' has no .cs files in {dir}");
        foreach (var f in files) trees.Add(CSharpSyntaxTree.ParseText(File.ReadAllText(f), parse, f));

        var compilation = CSharpCompilation.Create(
            "DocsHarness." + name.Replace('-', '_'), trees, BaseReferences, GeneratorRunner.CompilationOptions());
        var output = GeneratorRunner.Run(compilation);

        var errors = output.GeneratorDiagnostics.Concat(output.Compilation.GetDiagnostics())
            .Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        using var ms = new MemoryStream();
        if (errors.Count == 0)
        {
            var emit = output.Compilation.Emit(ms);
            if (!emit.Success) errors.AddRange(emit.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        }
        if (errors.Count > 0)
            throw new DocsToolException($"Harness fixture '{name}' failed to compile:\n" + string.Join("\n", errors.Take(30).Select(e => "  " + e)));

        ms.Position = 0;
        var reference = MetadataReference.CreateFromImage(ms.ToArray());
        return new HarnessInfo(name, reference, output.GeneratedTrees.Count, DescribeTables(output.Compilation));
    }

    static IReadOnlyList<string> DescribeTables(Compilation compilation)
    {
        var result = new List<string>();
        var ns = compilation.GlobalNamespace.GetNamespaceMembers().FirstOrDefault(n => n.Name == Prelude.HarnessNamespace);
        if (ns == null) return result;
        foreach (var type in ns.GetTypeMembers().Where(t => t.Name.EndsWith("Table", StringComparison.Ordinal)).OrderBy(t => t.Name, StringComparer.Ordinal))
        {
            var members = type.GetMembers().OfType<IPropertySymbol>()
                .Where(p => p.DeclaredAccessibility == Accessibility.Public && !p.IsImplicitlyDeclared)
                .Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal);
            result.Add($"{type.Name}: {string.Join(", ", members)}");
        }
        return result;
    }
}
