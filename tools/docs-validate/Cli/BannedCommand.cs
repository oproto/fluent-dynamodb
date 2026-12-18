using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using DocsValidate.Banned;
using DocsValidate.Markdown;
using DocsValidate.Ratchet;
namespace DocsValidate.Cli;
public sealed class BannedRequest
{
    public required string Root { get; init; }
    /// <summary>Null scans the default set (docs/**, README.md, .kiro/steering/*.md).</summary>
    public IReadOnlyList<string>? Paths { get; init; }
    public string? RulesPath { get; init; }
    public string? ResultsPath { get; init; }
    public string? AllowlistPath { get; init; }
    public bool UpdateAllowlist { get; init; }
    public bool FailOnStale { get; init; }
    public int ShowNew { get; init; } = 40;
    public static BannedRequest FromOptions(Options o) => new()
    {
        Root = o.ResolveRoot(),
        Paths = o.GetMany("--paths"),
        RulesPath = o.Get("--rules"),
        ResultsPath = o.Get("--results"),
        AllowlistPath = o.Get("--allowlist"),
        UpdateAllowlist = o.Has("--update-allowlist"),
        FailOnStale = o.Has("--fail-on-stale"),
        ShowNew = o.GetInt("--show-new", 40),
    };
}
/// <summary>The <c>banned</c> command: removed or incorrect API patterns in docs code fences, with a ratchet.</summary>
public static class BannedCommand
{
    const int ListPerRule = 25;
    static readonly JsonSerializerOptions ResultJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
    public static string DefaultAllowlistPath(string root) => Path.Combine(root, "tools", "docs-validate", "allowlist", "banned.json");
    public static string DefaultResultsPath(string root) => Path.Combine(root, "tools", "docs-validate", "out", "banned-results.json");
    public static int Run(BannedRequest req, TextWriter output)
    {
        var watch = Stopwatch.StartNew();
        var rules = BannedPatternCheck.LoadRules(Path.GetFullPath(req.RulesPath ?? BannedPatternCheck.DefaultRulesPath(req.Root)));
        var files = req.Paths == null ? FenceExtractor.DefaultFiles(req.Root) : FenceExtractor.ExpandPaths(req.Paths);
        var scopedFiles = req.Paths == null ? null : files.Select(f => FenceExtractor.RelativeName(req.Root, f)).ToHashSet(StringComparer.Ordinal);
        var blocks = FenceExtractor.ExtractFiles(req.Root, files);
        var hits = BannedPatternCheck.Scan(blocks, rules);
        output.WriteLine($"Scanned {files.Count} markdown files, {blocks.Count} fenced blocks ({blocks.Count(b => b.Skip)} skipped), {rules.Count} rules");
        output.WriteLine();
        foreach (var rule in rules)
        {
            var ruleHits = hits.Where(h => h.RuleId == rule.Id).ToList();
            output.WriteLine($"{rule.Id}: {ruleHits.Count} hit(s)");
            if (ruleHits.Count == 0) continue;
            output.WriteLine($"    {rule.Description}");
            output.WriteLine($"    Use: {rule.Replacement}");
            foreach (var h in ruleHits.Take(ListPerRule)) output.WriteLine($"    {h.File}:{h.Line}: {h.MatchedLine}");
            if (ruleHits.Count > ListPerRule) output.WriteLine($"    ... and {ruleHits.Count - ListPerRule} more (see the results file)");
        }
        output.WriteLine();
        output.WriteLine($"Total: {hits.Count} hit(s) in {hits.Select(h => h.File).Distinct().Count()} file(s)");
        var resultsPath = Path.GetFullPath(req.ResultsPath ?? DefaultResultsPath(req.Root));
        WriteResults(resultsPath, req, files.Count, blocks.Count, rules, hits);
        var failures = hits.Select(h => BannedPatternCheck.ToFailure(h, rules)).ToList();
        var reference = failures.Where(f => BannedPatternCheck.IsReferenceFile(f.File)).ToList();
        var regular = failures.Where(f => !BannedPatternCheck.IsReferenceFile(f.File)).ToList();
        var allowlistPath = Path.GetFullPath(req.AllowlistPath ?? DefaultAllowlistPath(req.Root));
        var exit = RatchetReport.Apply("banned", allowlistPath, regular, reference, scopedFiles, req.UpdateAllowlist, req.FailOnStale, req.ShowNew, output);
        output.WriteLine($"Results: {resultsPath}  (wall time {watch.Elapsed.TotalSeconds:F1}s)");
        return exit;
    }
    static void WriteResults(string path, BannedRequest req, int fileCount, int blockCount, IReadOnlyList<BannedRule> rules, IReadOnlyList<BannedHit> hits)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var doc = new
        {
            root = req.Root,
            files = fileCount,
            blocks = blockCount,
            totals = new { hits = hits.Count },
            rules = rules.Select(r => new { r.Id, hits = hits.Count(h => h.RuleId == r.Id), r.Description, r.Evidence, r.Replacement }),
            hits = hits.Select(h => new { h.File, h.Line, rule = h.RuleId, text = h.MatchedLine, key = h.Key }),
        };
        File.WriteAllText(path, JsonSerializer.Serialize(doc, ResultJson).Replace("\r\n", "\n") + "\n");
    }
}
