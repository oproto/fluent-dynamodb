using System.Text.Json;
using DocsValidate.Markdown;

namespace DocsValidate.Compile;

/// <summary>Syntax check for <c>json</c> blocks. Comments and trailing commas are allowed, since docs use them as annotations.</summary>
public static class JsonCheck
{
    static readonly JsonDocumentOptions Options = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

    /// <summary>Returns null when the block is valid JSON, otherwise the diagnostic.</summary>
    public static SnippetDiagnostic? Check(Block block)
    {
        try
        {
            using var _ = JsonDocument.Parse(block.Code, Options);
            return null;
        }
        catch (JsonException e)
        {
            var line = block.StartLine + (int)(e.LineNumber ?? 0);
            var column = (int)(e.BytePositionInLine ?? 0) + 1;
            return new SnippetDiagnostic("JSON001", e.Message, line, column, false);
        }
    }
}
