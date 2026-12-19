using System.Diagnostics;
using System.Text.Json;
using DocsValidate.Ratchet;
namespace DocsValidate.Links;
/// <summary>A link that lychee reported as failing.</summary>
/// <param name="File">Markdown file that contains the link, relative to the repository root.</param>
/// <param name="Target">Link target. Local targets are relative to the repository root, with their #fragment kept.</param>
public sealed record LinkFailure(string File, string Target, int Line, string Reason)
{
    public string Key => $"{File}|{Target}";
}
/// <summary>Runs lychee and turns its JSON report into <see cref="LinkFailure"/>s.</summary>
public static class LinkCheck
{
    public const string InstallHint = "Install lychee: https://lychee.cli.rs/installation/ (cargo install lychee, brew install lychee, or a release binary on PATH).";
    static readonly string[] FailureMaps = { "error_map", "fail_map", "timeout_map" };
    public static string DefaultConfigPath(string root) => Path.Combine(root, "tools", "docs-validate", "lychee.toml");
    /// <summary>Directories and files lychee checks by default. Only existing ones are returned.</summary>
    public static List<string> DefaultInputs(string root) =>
        new[] { "docs", "README.md", Path.Combine(".kiro", "steering") }
            .Where(p => File.Exists(Path.Combine(root, p)) || Directory.Exists(Path.Combine(root, p)))
            .ToList();
    /// <summary>Finds lychee: an explicit path, else the DOCS_VALIDATE_LYCHEE variable, else PATH. Null when absent.</summary>
    public static string? FindLychee(string? explicitPath)
    {
        var candidate = explicitPath ?? Environment.GetEnvironmentVariable("DOCS_VALIDATE_LYCHEE");
        if (!string.IsNullOrWhiteSpace(candidate))
            return File.Exists(candidate) ? Path.GetFullPath(candidate) : throw new DocsToolException($"lychee not found at '{candidate}'");
        var names = OperatingSystem.IsWindows() ? new[] { "lychee.exe", "lychee.cmd", "lychee.bat" } : new[] { "lychee" };
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            foreach (var n in names)
            {
                var full = Path.Combine(dir, n);
                if (File.Exists(full)) return full;
            }
        return null;
    }
    public static string Version(string lychee)
    {
        var (_, stdout, _) = Exec(lychee, new[] { "--version" }, Directory.GetCurrentDirectory());
        return stdout.Trim();
    }
    /// <summary>Runs lychee and writes its JSON report to <paramref name="jsonPath"/>. Exit codes 0 and 2 (link errors) are both normal.</summary>
    public static void Run(string lychee, string root, string configPath, IEnumerable<string> inputs, bool offline, string jsonPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(jsonPath)!);
        if (File.Exists(jsonPath)) File.Delete(jsonPath);
        var args = new List<string> { "--config", configPath };
        if (offline) args.Add("--offline");
        args.AddRange(new[] { "--include-fragments", "--format", "json", "--output", jsonPath, "--root-dir", root, "--no-progress" });
        args.AddRange(inputs);
        var (exit, _, stderr) = Exec(lychee, args, root);
        if (exit is not (0 or 2))
            throw new DocsToolException($"lychee failed with exit code {exit}: {stderr.Trim()}");
        if (!File.Exists(jsonPath)) throw new DocsToolException($"lychee wrote no report to {jsonPath}: {stderr.Trim()}");
    }
    static (int Exit, string Stdout, string Stderr) Exec(string exe, IEnumerable<string> args, string cwd)
    {
        var psi = new ProcessStartInfo(exe)
        {
            WorkingDirectory = cwd,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new DocsToolException($"Could not start {exe}");
        var stderrTask = p.StandardError.ReadToEndAsync();
        var stdout = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, stdout, stderrTask.GetAwaiter().GetResult());
    }
    public sealed record Report(int Total, int Successful, int Errors, int Excluded, List<LinkFailure> Failures);
    public static Report ParseReport(string json, string root)
    {
        JsonDocument doc;
        try { doc = JsonDocument.Parse(json); }
        catch (JsonException e) { throw new DocsToolException($"Could not parse the lychee report: {e.Message}"); }
        using (doc)
        {
            var r = doc.RootElement;
            int Num(string n) => r.TryGetProperty(n, out var v) && v.TryGetInt32(out var i) ? i : 0;
            var failures = new List<LinkFailure>();
            foreach (var mapName in FailureMaps)
            {
                if (!r.TryGetProperty(mapName, out var map) || map.ValueKind != JsonValueKind.Object) continue;
                foreach (var file in map.EnumerateObject())
                {
                    var rel = RelativeFile(root, file.Name);
                    foreach (var item in file.Value.EnumerateArray())
                    {
                        var url = item.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
                        var line = item.TryGetProperty("span", out var span) && span.ValueKind == JsonValueKind.Object
                            && span.TryGetProperty("line", out var l) && l.TryGetInt32(out var li) ? li : 0;
                        var reason = item.TryGetProperty("status", out var st) && st.TryGetProperty("text", out var t) ? t.GetString() ?? "" : "failed";
                        failures.Add(new LinkFailure(rel, Normalise(root, url), line, reason));
                    }
                }
            }
            failures = failures.OrderBy(f => f.File, StringComparer.Ordinal).ThenBy(f => f.Line).ThenBy(f => f.Target, StringComparer.Ordinal).ToList();
            return new Report(Num("total"), Num("successful"), Num("errors"), Num("excludes"), failures);
        }
    }
    static string RelativeFile(string root, string name)
    {
        var full = Path.GetFullPath(name, root);
        var rel = Path.GetRelativePath(root, full);
        if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel)) rel = full;
        return rel.Replace('\\', '/');
    }
    /// <summary>Turns lychee's absolute file:// URLs into repository-relative paths, so allowlist keys do not depend on the checkout location.</summary>
    public static string Normalise(string root, string url)
    {
        if (!url.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) return url;
        var rest = url["file://".Length..];
        var hash = rest.IndexOf('#');
        var path = hash < 0 ? rest : rest[..hash];
        var fragment = hash < 0 ? "" : rest[hash..];
        if (OperatingSystem.IsWindows() && path.StartsWith('/') && path.Length > 2 && path[2] == ':') path = path[1..];
        var rootFull = Path.GetFullPath(root);
        var rel = Path.GetRelativePath(rootFull, path);
        if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel)) return url;
        return rel.Replace('\\', '/') + fragment;
    }
}
