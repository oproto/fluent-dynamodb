using DocsValidate.Cli;
using DocsValidate.Links;
namespace DocsValidate.Tests;
[Collection("Environment")]
public sealed class LinkCheckTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory("docs-validate-links").FullName;
    public void Dispose() => Directory.Delete(_dir, true);
    string Json(string file, string target, string reason = "File not found. Check if file exists and path is correct", int line = 7) => $$"""
        {
          "total": 3, "successful": 2, "errors": 1, "excludes": 4,
          "error_map": {
            "{{file}}": [ { "url": "{{target}}", "status": { "text": "{{reason}}" }, "span": { "line": {{line}}, "column": 5 } } ]
          }
        }
        """;
    [Fact]
    public void ParseReport_TurnsAbsoluteFileUrlsIntoRepositoryRelativeTargets()
    {
        var root = Path.GetFullPath(_dir);
        var json = Json("docs/a.md", $"file://{root}/docs/missing.md#frag");
        var report = LinkCheck.ParseReport(json, root);
        Assert.Equal(3, report.Total);
        Assert.Equal(4, report.Excluded);
        var f = Assert.Single(report.Failures);
        Assert.Equal("docs/a.md|docs/missing.md#frag", f.Key);
        Assert.Equal(7, f.Line);
    }
    [Fact]
    public void ParseReport_LeavesExternalUrlsAlone()
    {
        var f = Assert.Single(LinkCheck.ParseReport(Json("README.md", "https://example.invalid/x", "404"), _dir).Failures);
        Assert.Equal("README.md|https://example.invalid/x", f.Key);
        Assert.Equal("404", f.Reason);
    }
    [Fact]
    public void ParseReport_RejectsGarbage() => Assert.Throws<DocsToolException>(() => LinkCheck.ParseReport("not json", _dir));
    [Fact]
    public void MissingLychee_IsSkippedWithExit0_AndAnErrorWithRequireLychee()
    {
        var oldPath = Environment.GetEnvironmentVariable("PATH");
        var oldVar = Environment.GetEnvironmentVariable("DOCS_VALIDATE_LYCHEE");
        try
        {
            Environment.SetEnvironmentVariable("PATH", _dir);
            Environment.SetEnvironmentVariable("DOCS_VALIDATE_LYCHEE", null);
            var skipped = new StringWriter();
            Assert.Equal(0, LinksCommand.Run(new LinksRequest { Root = _dir }, skipped));
            Assert.Contains("SKIPPED, install lychee", skipped.ToString());
            var required = new StringWriter();
            Assert.Equal(2, LinksCommand.Run(new LinksRequest { Root = _dir, RequireLychee = true }, required));
            Assert.Contains("--require-lychee", required.ToString());
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", oldPath);
            Environment.SetEnvironmentVariable("DOCS_VALIDATE_LYCHEE", oldVar);
        }
    }
    [Fact]
    public void Ratchet_WithAFakeLychee_NewKnownAndStale()
    {
        if (OperatingSystem.IsWindows()) return;
        var root = Path.GetFullPath(_dir);
        File.WriteAllText(Path.Combine(_dir, "a.md"), "# A\n");
        File.WriteAllText(Path.Combine(_dir, "lychee.toml"), "");
        var report = Path.Combine(_dir, "fake-report.json");
        var fake = Path.Combine(_dir, "fake-lychee.sh");
        // A stand-in for lychee: copies the canned report to the file given after --output and exits 2 like lychee does on broken links.
        File.WriteAllText(fake, "#!/bin/sh\nif [ \"$1\" = \"--version\" ]; then echo 'lychee fake'; exit 0; fi\nwhile [ $# -gt 0 ]; do if [ \"$1\" = \"--output\" ]; then out=\"$2\"; fi; shift; done\ncp \"" + report + "\" \"$out\"\nexit 2\n");
        File.SetUnixFileMode(fake, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        LinksRequest Req(bool update = false) => new()
        {
            Root = root, Paths = new[] { Path.Combine(_dir, "a.md") }, LycheePath = fake, ConfigPath = Path.Combine(_dir, "lychee.toml"),
            AllowlistPath = Path.Combine(_dir, "links-allow.json"), ResultsPath = Path.Combine(_dir, "links-results.json"), UpdateAllowlist = update,
        };
        (int, string) Go(LinksRequest r) { var w = new StringWriter(); return (LinksCommand.Run(r, w), w.ToString()); }
        File.WriteAllText(report, Json("a.md", $"file://{root}/gone.md"));
        var (exit, output) = Go(Req());
        Assert.Equal(1, exit);
        Assert.Contains("NEW a.md:7: File not found", output);
        Assert.Equal(0, Go(Req(update: true)).Item1);
        Assert.Equal(0, Go(Req()).Item1);
        File.WriteAllText(report, Json("a.md", $"file://{root}/other-gone.md"));
        Assert.Equal(1, Go(Req()).Item1);
        File.WriteAllText(report, "{ \"total\": 1, \"successful\": 1, \"errors\": 0, \"excludes\": 0, \"error_map\": {} }");
        var (exit3, output3) = Go(Req());
        Assert.Equal(0, exit3);
        Assert.Contains("1 stale", output3);
        // --external reports failures with exit 1 but never uses the allowlist
        File.WriteAllText(report, Json("a.md", "https://example.invalid/x", "404"));
        var ext = Req() ; 
        var (exit4, output4) = Go(new LinksRequest { Root = root, Paths = ext.Paths, LycheePath = fake, ConfigPath = ext.ConfigPath, External = true, ResultsPath = Path.Combine(_dir, "ext.json"), AllowlistPath = ext.AllowlistPath });
        Assert.Equal(1, exit4);
        Assert.Contains("https://example.invalid/x", output4);
    }
}
