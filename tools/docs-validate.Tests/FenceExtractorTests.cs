using DocsValidate;
using DocsValidate.Markdown;

namespace DocsValidate.Tests;

public class FenceExtractorTests
{
    static List<Block> Extract(string md) => FenceExtractor.Extract("test.md", md);

    [Fact]
    public void PlainFence_YieldsLanguageCodeAndLines()
    {
        var blocks = Extract("# T\n\n```csharp\nvar a = 1;\nvar b = 2;\n```\n");
        var b = Assert.Single(blocks);
        Assert.Equal("csharp", b.Lang);
        Assert.Equal(3, b.FenceLine);
        Assert.Equal(4, b.StartLine);
        Assert.Equal("var a = 1;\nvar b = 2;", b.Code);
        Assert.False(b.Skip);
        Assert.Null(b.Fixture);
        Assert.False(b.Unclosed);
    }

    [Fact]
    public void InfoStringFlags_SkipAndFixture()
    {
        var blocks = Extract("```csharp skip\na\n```\n\n```csharp fixture=computed-keys\nb\n```\n\n```cs skip fixture=x\nc\n```\n");
        Assert.True(blocks[0].Skip);
        Assert.Null(blocks[0].Fixture);
        Assert.False(blocks[1].Skip);
        Assert.Equal("computed-keys", blocks[1].Fixture);
        Assert.True(blocks[2].Skip);
        Assert.Equal("x", blocks[2].Fixture);
        Assert.True(blocks[2].IsCSharp);
    }

    [Fact]
    public void HtmlCommentFlags_ApplyToNextFence()
    {
        var md = "<!-- docs-test: skip -->\n```csharp\na\n```\n\n<!-- docs-test: fixture=computed-keys -->\n\n```csharp\nb\n```\n\ntext\n```csharp\nc\n```\n";
        var blocks = Extract(md);
        Assert.True(blocks[0].Skip);
        Assert.Equal("computed-keys", blocks[1].Fixture); // a blank line between comment and fence is fine
        Assert.False(blocks[2].Skip);
        Assert.Null(blocks[2].Fixture);
    }

    [Fact]
    public void CommentThatIsNotImmediatelyPrecedingDoesNotApply()
    {
        var blocks = Extract("<!-- docs-test: skip -->\nsome prose\n```csharp\na\n```\n");
        Assert.False(blocks[0].Skip);
    }

    [Fact]
    public void NestedFence_InsideLongerMarkdownFence_IsContentNotASnippet()
    {
        var md = "````markdown\nExample:\n\n```csharp\nvar a = 1;\n```\n\nDone\n````\n\n```csharp\nvar real = 2;\n```\n";
        var blocks = Extract(md);
        Assert.Equal(2, blocks.Count);
        Assert.Equal("markdown", blocks[0].Lang);
        Assert.Contains("```csharp", blocks[0].Code);
        Assert.Equal("csharp", blocks[1].Lang);
        Assert.Equal("var real = 2;", blocks[1].Code);
    }

    [Fact]
    public void ShorterFenceDoesNotCloseALongerOne()
    {
        var blocks = Extract("````csharp\nvar s = \"```\";\n```\nstill code\n````\n");
        var b = Assert.Single(blocks);
        Assert.Equal("var s = \"```\";\n```\nstill code", b.Code);
    }

    [Fact]
    public void ListIndentedFence_IsExtractedAndDeindented()
    {
        var md = "1. Step one:\n\n   ```csharp\n   var a = 1;\n   if (a > 0)\n   {\n       a++;\n   }\n   ```\n\n2. Step two\n";
        var b = Assert.Single(Extract(md));
        Assert.Equal("var a = 1;\nif (a > 0)\n{\n    a++;\n}", b.Code);
    }

    [Fact]
    public void DeeplyIndentedFenceInList_IsExtracted()
    {
        var md = "- item\n    - nested\n\n        ```csharp\n        var a = 1;\n        ```\n";
        var b = Assert.Single(Extract(md));
        Assert.Equal("var a = 1;", b.Code);
    }

    [Fact]
    public void FourSpaceIndentOutsideList_IsAnIndentedCodeBlockNotAFence()
    {
        Assert.Empty(Extract("text\n\n    ```csharp\n    var a = 1;\n    ```\n"));
    }

    [Fact]
    public void TildeFence_IsExtracted()
    {
        var b = Assert.Single(Extract("~~~csharp\nvar a = 1;\n~~~\n"));
        Assert.Equal("csharp", b.Lang);
        Assert.Equal("var a = 1;", b.Code);
    }

    [Fact]
    public void TildeFence_IsNotClosedByBackticks()
    {
        var b = Assert.Single(Extract("~~~csharp\na\n```\nb\n~~~\n"));
        Assert.Equal("a\n```\nb", b.Code);
    }

    [Fact]
    public void UnclosedFence_RunsToEndOfFileAndIsMarked()
    {
        var blocks = Extract("```csharp\nvar a = 1;\nmore\n");
        var b = Assert.Single(blocks);
        Assert.True(b.Unclosed);
        Assert.Equal("var a = 1;\nmore\n", b.Code);
    }

    [Fact]
    public void InlineTripleBacktickCode_IsNotAFence()
    {
        Assert.Empty(Extract("Use ```code``` inline.\n"));
    }

    [Fact]
    public void FenceWithoutLanguage_HasEmptyLang()
    {
        var b = Assert.Single(Extract("```\nplain\n```\n"));
        Assert.Equal("", b.Lang);
    }

    [Fact]
    public void WindowsLineEndings_AreNormalised()
    {
        var b = Assert.Single(Extract("```csharp\r\nvar a = 1;\r\nvar b = 2;\r\n```\r\n"));
        Assert.Equal("var a = 1;\nvar b = 2;", b.Code);
    }

    [Theory]
    [InlineData("```csharp nocompile\na\n```\n", "unknown fence flag 'nocompile'")]
    [InlineData("```csharp fixture=\na\n```\n", "unknown fence flag 'fixture='")]
    [InlineData("<!-- docs-test: nocompile -->\n```csharp\na\n```\n", "unknown fence flag 'nocompile'")]
    public void UnknownFlag_IsAToolErrorNamingFileAndLine(string md, string expected)
    {
        var e = Assert.Throws<DocsToolException>(() => Extract(md));
        Assert.Contains("test.md:", e.Message);
        Assert.Contains(expected, e.Message);
    }

    [Fact]
    public void UnknownFlag_ExitCodeIs2()
    {
        var dir = Directory.CreateTempSubdirectory("docs-validate-tests").FullName;
        try
        {
            var file = Path.Combine(dir, "bad.md");
            File.Copy(TestPaths.Sample("unknown-flag.md"), file);
            var output = new StringWriter();
            var error = new StringWriter();
            var exit = App.Run(new[] { "snippets", "--list", "--root", dir, "--paths", file }, output, error);
            Assert.Equal(2, exit);
            Assert.Contains("nocompile", error.ToString());
        }
        finally { Directory.Delete(dir, true); }
    }
}
