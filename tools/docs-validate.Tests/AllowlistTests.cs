using DocsValidate.Cli;
using DocsValidate.Ratchet;

namespace DocsValidate.Tests;

public sealed class AllowlistTests : IDisposable
{
    const string BadSnippet = "```csharp\nvar users = await table.Users.Query(x => x.UserId == userId)\n    .UseConsistentRead(false)\n    .ToListAsync();\n```\n";
    const string GoodSnippet = "```csharp\nvar users = await table.Users.Query(x => x.UserId == userId)\n    .UsingConsistentRead(false)\n    .ToListAsync();\n```\n";

    readonly string _dir = Directory.CreateTempSubdirectory("docs-validate-tests").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    string Path_(string name) => Path.Combine(_dir, name);

    SnippetsRequest Request(IEnumerable<string> files, bool update = false, bool failOnStale = false) => new()
    {
        Root = _dir,
        Paths = files.Select(Path_).ToList(),
        AllowlistPath = Path_("allow.json"),
        ResultsPath = Path_("results.json"),
        UpdateAllowlist = update,
        FailOnStale = failOnStale,
        FixtureDir = null,
    };

    (int Exit, string Output) Run(SnippetsRequest req)
    {
        var output = new StringWriter();
        var exit = SnippetsCommand.Run(req, output);
        return (exit, output.ToString());
    }

    [Fact]
    public void NewFailure_FailsTheRun_AndNamesFileAndLine()
    {
        File.WriteAllText(Path_("a.md"), "# A\n\n" + BadSnippet);
        var (exit, output) = Run(Request(new[] { "a.md" }));
        Assert.Equal(1, exit);
        Assert.Contains("NEW a.md:5", output);
        Assert.Contains("CS1061", output);
        Assert.Contains("UseConsistentRead", output);
    }

    [Fact]
    public void DocumentationChangelog_IsNotCompiled()
    {
        Directory.CreateDirectory(Path_("docs"));
        File.WriteAllText(Path_("docs/DOCUMENTATION_CHANGELOG.md"), BadSnippet);
        var (exit, output) = Run(Request(new[] { "docs/DOCUMENTATION_CHANGELOG.md" }));
        Assert.Equal(0, exit);
        Assert.Contains("0 known, 0 new, 0 stale", output);
    }

    [Fact]
    public void KnownFailure_Passes()
    {
        File.WriteAllText(Path_("a.md"), BadSnippet);
        Assert.Equal(0, Run(Request(new[] { "a.md" }, update: true)).Exit);
        var (exit, output) = Run(Request(new[] { "a.md" }));
        Assert.Equal(0, exit);
        Assert.Contains("1 known, 0 new, 0 stale", output);
    }

    [Fact]
    public void KnownFailure_SurvivesEditsElsewhereInTheFile()
    {
        File.WriteAllText(Path_("a.md"), BadSnippet);
        Run(Request(new[] { "a.md" }, update: true));
        File.WriteAllText(Path_("a.md"), "# New heading\n\nSome new prose that shifts every line.\n\n" + BadSnippet);
        Assert.Equal(0, Run(Request(new[] { "a.md" })).Exit);
    }

    [Fact]
    public void EditingAFailingSnippetWithoutFixingIt_IsANewFailure()
    {
        File.WriteAllText(Path_("a.md"), BadSnippet);
        Run(Request(new[] { "a.md" }, update: true));
        File.WriteAllText(Path_("a.md"), BadSnippet.Replace("userId", "customerId"));
        var (exit, output) = Run(Request(new[] { "a.md" }));
        Assert.Equal(1, exit);
        Assert.Contains("1 new", output);
        Assert.Contains("1 stale", output);
    }

    [Fact]
    public void FixedSnippet_IsStale_WarnsButPasses_AndFailsWithFailOnStale()
    {
        File.WriteAllText(Path_("a.md"), BadSnippet);
        Run(Request(new[] { "a.md" }, update: true));
        File.WriteAllText(Path_("a.md"), GoodSnippet);

        var (exit, output) = Run(Request(new[] { "a.md" }));
        Assert.Equal(0, exit);
        Assert.Contains("STALE", output);

        Assert.Equal(1, Run(Request(new[] { "a.md" }, failOnStale: true)).Exit);
    }

    [Fact]
    public void UpdateAllowlist_IsDeterministic_AndSorted()
    {
        File.WriteAllText(Path_("b.md"), BadSnippet);
        File.WriteAllText(Path_("a.md"), BadSnippet.Replace("userId", "customerId"));
        var request = Request(new[] { "b.md", "a.md" }, update: true);
        Run(request);
        var first = File.ReadAllText(Path_("allow.json"));
        Run(request);
        var second = File.ReadAllText(Path_("allow.json"));
        Assert.Equal(first, second);
        Assert.DoesNotContain("\r", first);
        Assert.True(first.IndexOf("a.md|", StringComparison.Ordinal) < first.IndexOf("b.md|", StringComparison.Ordinal));
        Assert.EndsWith("\n", first);
    }

    [Fact]
    public void UpdateAllowlist_WithLimitedPaths_KeepsEntriesOfOtherFiles()
    {
        File.WriteAllText(Path_("a.md"), BadSnippet);
        File.WriteAllText(Path_("b.md"), BadSnippet.Replace("userId", "customerId"));
        Run(Request(new[] { "a.md", "b.md" }, update: true));
        Assert.Equal(2, Allowlist.Load(Path_("allow.json"), "snippets").Entries.Count);

        File.WriteAllText(Path_("a.md"), GoodSnippet);
        Run(Request(new[] { "a.md" }, update: true));
        var entries = Allowlist.Load(Path_("allow.json"), "snippets").Entries.Keys.ToList();
        Assert.Single(entries);
        Assert.StartsWith("b.md|", entries[0]);
    }

    [Fact]
    public void Skip_IsHonoured_ForCSharpAndJson()
    {
        File.WriteAllText(Path_("a.md"), BadSnippet.Replace("```csharp", "```csharp skip") + "\n```json skip\n{ \"a\": }\n```\n");
        var (exit, output) = Run(Request(new[] { "a.md" }));
        Assert.Equal(0, exit);
        Assert.Contains("0 known, 0 new, 0 stale", output);
    }

    [Fact]
    public void CommentSkip_IsHonoured()
    {
        File.WriteAllText(Path_("a.md"), "<!-- docs-test: skip -->\n" + BadSnippet);
        Assert.Equal(0, Run(Request(new[] { "a.md" })).Exit);
    }

    [Fact]
    public void ResultsJson_HasFileLineDiagnosticsAndCause()
    {
        File.WriteAllText(Path_("a.md"), "# A\n\n" + BadSnippet);
        Run(Request(new[] { "a.md" }));
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path_("results.json")));
        var r = doc.RootElement.GetProperty("results")[0];
        Assert.Equal("a.md", r.GetProperty("file").GetString());
        Assert.Equal(4, r.GetProperty("line").GetInt32());
        Assert.Equal("fail", r.GetProperty("status").GetString());
        Assert.Equal("wrong-api", r.GetProperty("cause").GetString());
        Assert.Equal("CS1061", r.GetProperty("diagnostics")[0].GetProperty("id").GetString());
    }

    [Fact]
    public void MissingAllowlistFile_IsAnEmptyAllowlist()
    {
        Assert.Empty(Allowlist.Load(Path_("does-not-exist.json"), "snippets").Entries);
    }

    [Fact]
    public void Compare_Counts_NewKnownAndStale()
    {
        var list = new Allowlist("snippets");
        list.Entries["a.md|111"] = new AllowEntry { Key = "a.md|111" };
        list.Entries["a.md|222"] = new AllowEntry { Key = "a.md|222" };
        list.Entries["b.md|333"] = new AllowEntry { Key = "b.md|333" };

        var failures = new[] { new Failure("a.md|111", 3, "x"), new Failure("a.md|999", 9, "y") };
        var all = list.Compare(failures);
        Assert.Equal(new[] { "a.md|999" }, all.New.Select(f => f.Key));
        Assert.Equal(new[] { "a.md|111" }, all.Known.Select(f => f.Key));
        Assert.Equal(new[] { "a.md|222", "b.md|333" }, all.Stale.Select(e => e.Key));

        var scoped = list.Compare(failures, new HashSet<string> { "a.md" });
        Assert.Equal(new[] { "a.md|222" }, scoped.Stale.Select(e => e.Key));
    }
}
