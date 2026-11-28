using System.Diagnostics;
using System.Text.Encodings.Web;
using System.Text.Json;
using DocsValidate.Links;
using DocsValidate.Markdown;
using DocsValidate.Ratchet;
namespace DocsValidate.Cli;
public sealed class LinksRequest
{
    public required string Root { get; init; }
    /// <summary>Null checks docs/, README.md and .kiro/steering/.</summary>
    public IReadOnlyList<string>? Paths { get; init; }
    /// <summary>Check external URLs too (no --offline). Informational: never ratcheted, never written to the allowlist.</summary>
    public bool External { get; init; }
    public bool RequireLychee { get; init; }
    public string? LycheePath { get; init; }
    public string? ConfigPath { get; init; }
    public string? ResultsPath { get; init; }
    public string? AllowlistPath { get; init; }
    public bool UpdateAllowlist { get; init; }
    public bool FailOnStale { get; init; }
    public int ShowNew { get; init; } = 40;
    public static LinksRequest FromOptions(Options o) => new()
    {
        Root = o.ResolveRoot(),
        Paths = o.GetMany("--paths"),
        External = o.Has("--external"),
        RequireLychee = o.Has("--require-lychee") || o.Has("--ci"),
        LycheePath = o.Get("--lychee"),
        ConfigPath = o.Get("--config"),
        ResultsPath = o.Get("--results"),
        AllowlistPath = o.Get("--allowlist"),
        UpdateAllowlist = o.Has("--update-allowlist"),
        FailOnStale = o.Has("--fail-on-stale"),
        ShowNew = o.GetInt("--show-new", 40),
    };
}
/// <summary>
/// The <c>links</c> command. Internal files and anchors are checked offline and ratcheted. <c>--external</c> also
/// checks URLs, reports failures and exits 1 on them, but has no allowlist: callers run it as a non-blocking step.
/// </summary>
public static class LinksCommand
{
    static readonly JsonSerializerOptions ResultJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
    public static string DefaultAllowlistPath(string root) => Path.Combine(root, "tools", "docs-validate", "allowlist", "links.json");
    public static string DefaultResultsPath(string root, bool external) =>
        Path.Combine(root, "tools", "docs-validate", "out", external ? "links-external-results.json" : "links-results.json");
    public static int Run(LinksRequest req, TextWriter output)
    {
        var watch = Stopwatch.StartNew();
        var lychee = LinkCheck.FindLychee(req.LycheePath);
        if (lychee == null)
        {
            if (req.RequireLychee)
            {
                output.WriteLine("lychee not found and --require-lychee was given.");
                output.WriteLine(LinkCheck.InstallHint);
                return 2;
            }
            output.WriteLine("SKIPPED, install lychee: the link check did not run.");
            output.WriteLine(LinkCheck.InstallHint);
            output.WriteLine("Pass --require-lychee (or --ci) to make a missing lychee an error. scripts/validate-links.sh is a rough shell fallback.");
            return 0;
        }
        var config = Path.GetFullPath(req.ConfigPath ?? LinkCheck.DefaultConfigPath(req.Root));
        if (!File.Exists(config)) throw new DocsToolException($"lychee config not found: {config}");
        var inputs = req.Paths?.Select(Path.GetFullPath).ToList() ?? LinkCheck.DefaultInputs(req.Root);
        var scopedFiles = req.Paths == null ? null : FenceExtractor.ExpandPaths(req.Paths).Select(f => FenceExtractor.RelativeName(req.Root, f)).ToHashSet(StringComparer.Ordinal);
        var resultsPath = Path.GetFullPath(req.ResultsPath ?? DefaultResultsPath(req.Root, req.External));
        var lycheeJson = Path.ChangeExtension(resultsPath, ".lychee.json");
        output.WriteLine($"Link check with {LinkCheck.Version(lychee)} ({(req.External ? "internal and external, not blocking" : "offline: internal files and anchors")})");
        output.WriteLine($"Inputs: {string.Join(", ", inputs)}");
        LinkCheck.Run(lychee, req.Root, config, inputs, offline: !req.External, lycheeJson);
        var report = LinkCheck.ParseReport(File.ReadAllText(lycheeJson), req.Root);
        output.WriteLine($"Checked {report.Total} links: {report.Successful} ok, {report.Failures.Count} failing, {report.Excluded} excluded");
        output.WriteLine();
        var maxList = req.External ? req.ShowNew : 0;
        if (maxList > 0)
            foreach (var f in report.Failures.Take(maxList)) output.WriteLine($"  {f.File}:{f.Line}: {f.Target}  [{f.Reason}]");
        if (report.Failures.Count > maxList && maxList > 0) output.WriteLine($"  ... and {report.Failures.Count - maxList} more (see {resultsPath})");
        WriteResults(resultsPath, req, report);
        output.WriteLine($"Results: {resultsPath}  (wall time {watch.Elapsed.TotalSeconds:F1}s)");
        if (req.External)
        {
            if (req.UpdateAllowlist) output.WriteLine("--update-allowlist is ignored with --external: external links are not ratcheted.");
            return report.Failures.Count > 0 ? 1 : 0;
        }
        var failures = report.Failures
            .Select(f => new Failure(f.Key, f.Line, f.Reason, f.Target))
            .ToList();
        return RatchetReport.Apply("links", Path.GetFullPath(req.AllowlistPath ?? DefaultAllowlistPath(req.Root)), failures, Array.Empty<Failure>(),
            scopedFiles, req.UpdateAllowlist, req.FailOnStale, req.ShowNew, output);
    }
    static void WriteResults(string path, LinksRequest req, LinkCheck.Report report)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var doc = new
        {
            root = req.Root,
            external = req.External,
            totals = new { total = report.Total, successful = report.Successful, failing = report.Failures.Count, excluded = report.Excluded },
            failures = report.Failures.Select(f => new { f.File, f.Line, f.Target, f.Reason, key = f.Key }),
        };
        File.WriteAllText(path, JsonSerializer.Serialize(doc, ResultJson).Replace("\r\n", "\n") + "\n");
    }
}
