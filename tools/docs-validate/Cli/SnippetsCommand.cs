using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using DocsValidate.Banned;
using DocsValidate.Compile;
using DocsValidate.Harness;
using DocsValidate.Markdown;
using DocsValidate.Ratchet;

namespace DocsValidate.Cli;

public sealed class SnippetsRequest
{
    public required string Root { get; init; }
    /// <summary>Null scans the default set (docs/**, README.md, .kiro/steering/*.md).</summary>
    public IReadOnlyList<string>? Paths { get; init; }
    public string? FixtureDir { get; init; }
    public string? ResultsPath { get; init; }
    public string? AllowlistPath { get; init; }
    public bool StrictUsings { get; init; }
    public bool UpdateAllowlist { get; init; }
    public bool FailOnStale { get; init; }
    public bool ListOnly { get; init; }
    public int ShowNew { get; init; } = 40;
    public int? Parallelism { get; init; }

    public static SnippetsRequest FromOptions(Options o)
    {
        var root = o.ResolveRoot();
        return new SnippetsRequest
        {
            Root = root,
            Paths = o.GetMany("--paths"),
            FixtureDir = o.Get("--fixture-dir"),
            ResultsPath = o.Get("--results"),
            AllowlistPath = o.Get("--allowlist"),
            StrictUsings = o.Has("--strict-usings"),
            UpdateAllowlist = o.Has("--update-allowlist"),
            FailOnStale = o.Has("--fail-on-stale"),
            ListOnly = o.Has("--list"),
            ShowNew = o.GetInt("--show-new", 40),
            Parallelism = o.Get("--parallelism") == null ? null : o.GetInt("--parallelism", 1),
        };
    }
}

/// <summary>The <c>snippets</c> command: extract, compile, ratchet. Exit 0 pass, 1 new failures, 2 tool error.</summary>
public static class SnippetsCommand
{
    static readonly JsonSerializerOptions ResultJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string DefaultAllowlistPath(string root) => Path.Combine(root, "tools", "docs-validate", "allowlist", "snippets.json");
    public static string DefaultResultsPath(string root) => Path.Combine(root, "tools", "docs-validate", "out", "snippets-results.json");

    public static int Run(SnippetsRequest req, TextWriter output)
    {
        var watch = Stopwatch.StartNew();
        var files = req.Paths == null ? FenceExtractor.DefaultFiles(req.Root) : FenceExtractor.ExpandPaths(req.Paths);
        // Files that quote wrong code on purpose (Before/After entries) are not compiled, same list as the banned check.
        var blocks = FenceExtractor.ExtractFiles(req.Root, files).Where(b => !BannedPatternCheck.IsExcludedFile(b.File)).ToList();
        var scopedFiles = req.Paths == null ? null : files.Select(f => FenceExtractor.RelativeName(req.Root, f)).ToHashSet(StringComparer.Ordinal);

        PrintInventory(output, files.Count, blocks);
        if (req.ListOnly) return 0;

        var harnesses = new HarnessBuilder(req.FixtureDir);
        var compiler = new SnippetCompiler(harnesses, new CompileOptions
        {
            StrictUsings = req.StrictUsings,
            Parallelism = req.Parallelism ?? Environment.ProcessorCount,
        });
        var results = compiler.Run(blocks);
        var compileTime = watch.Elapsed;

        var resultsPath = Path.GetFullPath(req.ResultsPath ?? DefaultResultsPath(req.Root));
        WriteResults(resultsPath, req, files.Count, results, compileTime);

        PrintFileTable(output, results);
        PrintSummary(output, results);

        var allowlistPath = Path.GetFullPath(req.AllowlistPath ?? DefaultAllowlistPath(req.Root));
        var allowlist = Allowlist.Load(allowlistPath, "snippets");
        var failures = results.Where(r => r.Failed).Select(ToFailure).ToList();

        if (req.UpdateAllowlist)
        {
            allowlist.Updated(failures, scopedFiles).Save(allowlistPath);
            output.WriteLine($"Allowlist written: {allowlistPath} ({failures.Select(f => f.Key).Distinct().Count()} entries from this run)");
            output.WriteLine($"Results: {resultsPath}  (wall time {watch.Elapsed.TotalSeconds:F1}s)");
            return 0;
        }

        var ratchet = allowlist.Compare(failures, scopedFiles);
        output.WriteLine();
        output.WriteLine($"Ratchet: {ratchet.Known.Count} known, {ratchet.New.Count} new, {ratchet.Stale.Count} stale (allowlist: {allowlistPath})");
        foreach (var f in ratchet.New.OrderBy(f => f.File, StringComparer.Ordinal).ThenBy(f => f.Line).Take(req.ShowNew))
        {
            output.WriteLine($"  NEW {f.File}:{f.Line}: {f.Detail}");
            foreach (var l in f.Head.Split('\n')) output.WriteLine($"      | {l}");
        }
        if (ratchet.New.Count > req.ShowNew) output.WriteLine($"  ... and {ratchet.New.Count - req.ShowNew} more new failures (see {resultsPath})");
        foreach (var s in ratchet.Stale.Take(req.ShowNew))
            output.WriteLine($"  STALE {s.Key} (was line {s.Line}): fixed or removed, regenerate with --update-allowlist");
        if (ratchet.Stale.Count > req.ShowNew) output.WriteLine($"  ... and {ratchet.Stale.Count - req.ShowNew} more stale entries");

        output.WriteLine($"Results: {resultsPath}  (wall time {watch.Elapsed.TotalSeconds:F1}s)");
        if (ratchet.New.Count > 0) return 1;
        if (req.FailOnStale && ratchet.Stale.Count > 0) return 1;
        return 0;
    }

    static Failure ToFailure(SnippetResult r)
    {
        var first = r.Diagnostics.FirstOrDefault();
        var detail = first == null ? "failed" : $"{first.Id}: {first.Message}";
        return new Failure(r.Key, first?.Line ?? r.Line, detail, r.Head);
    }

    static void PrintInventory(TextWriter output, int fileCount, List<Block> blocks)
    {
        output.WriteLine($"Scanned {fileCount} markdown files, {blocks.Count} fenced blocks");
        foreach (var g in blocks.GroupBy(b => b.Lang.Length == 0 ? "(none)" : b.Lang).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
            output.WriteLine($"  {g.Key,-12} {g.Count(),5}   skip={g.Count(b => b.Skip)}");
    }

    static void PrintFileTable(TextWriter output, IReadOnlyList<SnippetResult> results)
    {
        output.WriteLine();
        output.WriteLine($"{"File",-80} {"pass",5} {"fail",5} {"skip",5}");
        foreach (var g in results.GroupBy(r => r.File).OrderBy(g => g.Key, StringComparer.Ordinal))
            output.WriteLine($"{Shorten(g.Key, 80),-80} {g.Count(r => r.Status == "pass"),5} {g.Count(r => r.Failed),5} {g.Count(r => r.Status == "skip"),5}");
    }

    static string Shorten(string s, int max) => s.Length <= max ? s : "..." + s[^(max - 3)..];

    static void PrintSummary(TextWriter output, IReadOnlyList<SnippetResult> results)
    {
        var checkedBlocks = results.Where(r => r.Status != "skip").ToList();
        var failed = checkedBlocks.Count(r => r.Failed);
        output.WriteLine();
        output.WriteLine($"Checked {checkedBlocks.Count} blocks: {checkedBlocks.Count - failed} pass, {failed} fail; {results.Count(r => r.Status == "skip")} skipped");
        foreach (var lang in results.GroupBy(r => r.Lang).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var c = lang.Where(r => r.Status != "skip").ToList();
            output.WriteLine($"  {lang.Key,-8} checked={c.Count} pass={c.Count(r => !r.Failed)} fail={c.Count(r => r.Failed)} skip={lang.Count(r => r.Status == "skip")}");
        }
        output.WriteLine("Failures by cause (first error):");
        foreach (var g in results.Where(r => r.Failed).GroupBy(r => r.Cause ?? "other").OrderByDescending(g => g.Count()))
            output.WriteLine($"  {g.Key,-14} {g.Count(),5}");
        output.WriteLine($"Failures that only miss context declared in another block of the same page: {results.Count(r => r.Failed && r.MissingContext)}");
    }

    static void WriteResults(string path, SnippetsRequest req, int fileCount, IReadOnlyList<SnippetResult> results, TimeSpan time)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var doc = new
        {
            root = req.Root,
            strictUsings = req.StrictUsings,
            files = fileCount,
            compileSeconds = Math.Round(time.TotalSeconds, 1),
            totals = new
            {
                blocks = results.Count,
                pass = results.Count(r => r.Status == "pass"),
                fail = results.Count(r => r.Failed),
                skip = results.Count(r => r.Status == "skip"),
                missingContext = results.Count(r => r.Failed && r.MissingContext),
            },
            results,
        };
        File.WriteAllText(path, JsonSerializer.Serialize(doc, ResultJson).Replace("\r\n", "\n") + "\n");
    }
}
