using DocsValidate.Compile;
using DocsValidate.Markdown;

namespace DocsValidate.Tests;

public class SnippetCompilerTests
{
    static List<SnippetResult> CompileSample(string name, bool strictUsings = false)
    {
        var blocks = FenceExtractor.Extract(name, File.ReadAllText(TestPaths.Sample(name)));
        return new SnippetCompiler(TestPaths.Harness, new CompileOptions { StrictUsings = strictUsings }).Run(blocks);
    }

    static string Describe(SnippetResult r) =>
        $"{r.File}:{r.Line} [{r.Kind}] " + string.Join("; ", r.Diagnostics.Select(d => $"{d.Id}@{d.Line}: {d.Message}"));

    [Fact]
    public void PassingSamples_AllCompile()
    {
        var results = CompileSample("passing.md");
        Assert.Equal(7, results.Count);
        Assert.All(results, r => Assert.True(r.Status == "pass", Describe(r)));
    }

    [Fact]
    public void PassingSamples_AreWrappedAsTheExpectedKinds()
    {
        var kinds = CompileSample("passing.md").Select(r => r.Kind).ToList();
        Assert.Equal(new[] { "statements", "statements", "types", "members", "statements", "expression", "json" }, kinds);
    }

    [Fact]
    public void SnippetDeclaringItsOwnUser_DoesNotCollideWithHarnessUser()
    {
        var result = CompileSample("passing.md").Single(r => r.Head.Contains("class User"));
        Assert.True(result.Status == "pass", Describe(result));
        Assert.Equal("statements", result.Kind); // the entity plus a statement that uses the snippet's own property PersonId
    }

    [Fact]
    public void WrongMethodName_FailsWithCS1061_OnTheMarkdownLine()
    {
        var failing = CompileSample("failing.md").First();
        Assert.Equal("fail", failing.Status);
        var d = failing.Diagnostics.First();
        Assert.Equal("CS1061", d.Id);
        Assert.Contains("UseConsistentRead", d.Message);
        Assert.Equal(5, d.Line); // `.UseConsistentRead(false)` is line 5 of failing.md
        Assert.Equal("wrong-api", failing.Cause);
    }

    [Fact]
    public void UnknownName_IsMissingName_AndSyntaxErrorsAreSyntax()
    {
        var results = CompileSample("failing.md");
        Assert.Equal("missing-name", results[1].Cause);
        Assert.Equal("CS0103", results[1].Diagnostics[0].Id);
        Assert.Equal(12, results[1].Diagnostics[0].Line);
        Assert.Equal("syntax", results[2].Kind);
        Assert.Equal("syntax", results[2].Cause);
        Assert.Equal("json", results[3].Kind);
        Assert.Equal("fail", results[3].Status);
    }

    [Fact]
    public void SkippedBlocks_AreNotCompiled()
    {
        var results = CompileSample("skipped.md");
        Assert.Equal(3, results.Count);
        Assert.All(results, r =>
        {
            Assert.Equal("skip", r.Status);
            Assert.Empty(r.Diagnostics);
        });
    }

    [Fact]
    public void FixtureFlag_SelectsTheNamedFixture()
    {
        var results = CompileSample("fixture.md");
        Assert.Equal("computed-keys", results[0].Fixture);
        Assert.True(results[0].Status == "pass", Describe(results[0]));
        Assert.Equal("computed-keys", results[1].Fixture);
        Assert.Equal("fail", results[1].Status);
        Assert.Equal("CS1061", results[1].Diagnostics[0].Id);
        Assert.Equal("default", results[2].Fixture);
        Assert.True(results[2].Status == "pass", Describe(results[2]));
    }

    [Fact]
    public void UnknownFixture_IsAToolError()
    {
        var blocks = FenceExtractor.Extract("x.md", "```csharp fixture=nope\nvar a = 1;\n```\n");
        var e = Assert.Throws<DocsToolException>(() => new SnippetCompiler(TestPaths.Harness, new CompileOptions()).Run(blocks));
        Assert.Contains("nope", e.Message);
    }

    [Fact]
    public void StrictUsings_RejectsSnippetsThatRelyOnLibraryNamespaces()
    {
        var md = "```csharp\n[DynamoDbTable(\"t\")]\npublic partial class Thing\n{\n    [PartitionKey]\n    [DynamoDbAttribute(\"pk\")]\n    public string Id { get; set; } = \"\";\n}\n```\n";
        var blocks = FenceExtractor.Extract("strict.md", md);
        var lenient = new SnippetCompiler(TestPaths.Harness, new CompileOptions()).Run(blocks);
        var strict = new SnippetCompiler(TestPaths.Harness, new CompileOptions { StrictUsings = true }).Run(blocks);
        Assert.Equal("pass", lenient[0].Status);
        Assert.Equal("fail", strict[0].Status);
        Assert.Equal("missing-type", strict[0].Cause);
    }

    [Fact]
    public void MissingContext_IsTaggedWhenAnotherBlockOnThePageDeclaresTheName()
    {
        var md = "```csharp\npublic class Helper { public int Value => 1; }\n```\n\n```csharp\nvar h = new Helper();\nvar v = h.Value;\n```\n";
        var blocks = FenceExtractor.Extract("ctx.md", md);
        var results = new SnippetCompiler(TestPaths.Harness, new CompileOptions()).Run(blocks);
        Assert.Equal("pass", results[0].Status);
        Assert.Equal("fail", results[1].Status);
        Assert.True(results[1].MissingContext);
        Assert.Contains("Helper", results[1].ContextIdentifiers);
    }

    [Fact]
    public void GeneratorDiagnostics_AreReportedAsGeneratorFailures()
    {
        // An entity without a partition key makes the generator report DYNDB001 (an error)
        var md = "```csharp\n[DynamoDbTable(\"t\")]\npublic partial class Broken\n{\n    [DynamoDbAttribute(\"name\")]\n    public string Name { get; set; } = \"\";\n}\n```\n";
        var results = new SnippetCompiler(TestPaths.Harness, new CompileOptions()).Run(FenceExtractor.Extract("gen.md", md));
        Assert.Equal("fail", results[0].Status);
        Assert.Equal("generator", results[0].Cause);
        Assert.Contains(results[0].Diagnostics, d => d.Id == "DYNDB001");
    }

    [Fact]
    public void Hash_IgnoresIndentationAndLineEndings_ButNotContent()
    {
        var a = SnippetCompiler.NormalisedHash("var a = 1;\n    var b = 2;\n");
        var b = SnippetCompiler.NormalisedHash("var a = 1;\r\nvar b = 2;");
        var c = SnippetCompiler.NormalisedHash("var a = 1;\nvar b = 3;");
        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
        Assert.Equal(12, a.Length);
    }

    static List<SnippetResult> CompileInline(string markdown) =>
        new SnippetCompiler(TestPaths.Harness, new CompileOptions()).Run(FenceExtractor.Extract("inline.md", markdown));

    [Fact]
    public void StatementsAfterTypeDeclarations_AreAccepted()
    {
        var md = "```csharp\n[DynamoDbTable(\"gadgets\")]\npublic partial class Gadget\n{\n    [PartitionKey]\n    [DynamoDbAttribute(\"pk\")]\n    public string GadgetId { get; set; } = \"\";\n}\n\nvar g = new Gadget { GadgetId = \"g-1\" };\n```\n";
        var result = CompileInline(md).Single();
        Assert.True(result.Status == "pass", Describe(result));
    }

    [Fact]
    public void SnippetWithItsOwnEntity_UsesItsOwnGeneratedTableForTheTableVariable()
    {
        // `table` in the prelude is the harness table; a snippet that declares its own entity means its own generated table
        var md = "```csharp\n[DynamoDbTable(\"gadgets\")]\npublic partial class Gadget\n{\n    [PartitionKey]\n    [DynamoDbAttribute(\"pk\")]\n    public string GadgetId { get; set; } = \"\";\n}\n\nvar gadget = await table.Gadgets.GetAsync(\"g-1\");\n```\n";
        var result = CompileInline(md).Single();
        Assert.True(result.Status == "pass", Describe(result));
    }

    [Fact]
    public void XunitAndStsSnippets_CompileWhenTheyShowTheirUsings()
    {
        var md = "```csharp\nusing Xunit;\n\n[Fact]\npublic void Adds()\n{\n    Assert.Equal(4, 2 + 2);\n}\n```\n\n```csharp\nusing Amazon.SecurityToken;\n\nvar stsClient = new AmazonSecurityTokenServiceClient();\n```\n";
        Assert.All(CompileInline(md), r => Assert.True(r.Status == "pass", Describe(r)));
    }
    [Fact]
    public void UnclosedFence_IsReportedAsASyntaxFailure()
    {
        var result = CompileInline("```csharp\nvar a = 1;\n").Single();
        Assert.Equal("fail", result.Status);
        Assert.Equal("MD001", result.Diagnostics[0].Id);
        Assert.Equal("syntax", result.Cause);
    }

    [Fact]
    public void BlocksInOtherLanguages_AreNotCompiled()
    {
        var results = CompileInline("```bash\nthis is not C#\n```\n\n```xml\n<a>\n```\n");
        Assert.Empty(results);
    }
}
