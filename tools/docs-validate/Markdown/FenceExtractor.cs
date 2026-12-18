using System.Text.RegularExpressions;

namespace DocsValidate.Markdown;

/// <summary>A fenced code block found in a markdown file.</summary>
/// <param name="File">Path relative to the repository root when inside it, otherwise absolute. Always uses '/'.</param>
/// <param name="FenceLine">1-based line of the opening fence.</param>
/// <param name="StartLine">1-based line of the first code line.</param>
/// <param name="Lang">First token of the info string, lower-cased (empty when absent).</param>
/// <param name="Skip">True when flagged <c>skip</c> (info string or HTML comment).</param>
/// <param name="Fixture">Value of <c>fixture=&lt;name&gt;</c>, or null for the default fixture.</param>
/// <param name="Code">The block content with the fence's indentation removed, LF line endings.</param>
/// <param name="Unclosed">True when the file ended before a closing fence was found.</param>
public sealed record Block(
    string File, int FenceLine, int StartLine, string Lang, bool Skip, string? Fixture, string Code, bool Unclosed = false)
{
    public bool IsCSharp => Lang is "csharp" or "cs" or "c#";
    public bool IsJson => Lang is "json" or "jsonc";
}

/// <summary>
/// Extracts fenced code blocks following CommonMark fence rules (backtick and tilde fences, closer at least as long
/// as the opener, nested fences inside longer fences stay content). Supports the flags <c>skip</c> and
/// <c>fixture=&lt;name&gt;</c> on the info string, or an HTML comment <c>&lt;!-- docs-test: skip --&gt;</c> on the nearest
/// preceding non-blank line. Any other flag is a tool error.
/// </summary>
public static class FenceExtractor
{
    static readonly Regex OpenFence = new(@"^(?<indent>[ \t]*)(?<fence>`{3,}|~{3,})(?<info>.*)$", RegexOptions.Compiled);
    static readonly Regex ListItem = new(@"^[ \t]*([-*+]|\d{1,9}[.)])([ \t]|$)", RegexOptions.Compiled);
    static readonly Regex FlagComment = new(@"^\s*<!--\s*docs-test:\s*(?<flags>.*?)\s*-->\s*$", RegexOptions.Compiled);

    /// <summary>Default scan set: docs/**/*.md, README.md and .kiro/steering/*.md.</summary>
    public static List<string> DefaultFiles(string root)
    {
        var files = new List<string>();
        var docs = Path.Combine(root, "docs");
        if (Directory.Exists(docs)) files.AddRange(Directory.EnumerateFiles(docs, "*.md", SearchOption.AllDirectories));
        var readme = Path.Combine(root, "README.md");
        if (File.Exists(readme)) files.Add(readme);
        var steering = Path.Combine(root, ".kiro", "steering");
        if (Directory.Exists(steering)) files.AddRange(Directory.EnumerateFiles(steering, "*.md", SearchOption.TopDirectoryOnly));
        return files.OrderBy(f => f, StringComparer.Ordinal).ToList();
    }

    /// <summary>Expands --paths entries (files or directories) into markdown files.</summary>
    public static List<string> ExpandPaths(IEnumerable<string> paths)
    {
        var files = new List<string>();
        foreach (var p in paths)
        {
            var full = Path.GetFullPath(p);
            if (Directory.Exists(full)) files.AddRange(Directory.EnumerateFiles(full, "*.md", SearchOption.AllDirectories));
            else if (File.Exists(full)) files.Add(full);
            else throw new DocsToolException($"--paths entry not found: {p}");
        }
        return files.OrderBy(f => f, StringComparer.Ordinal).ToList();
    }

    public static string RelativeName(string root, string fullPath)
    {
        var rel = Path.GetRelativePath(root, fullPath);
        if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel)) rel = fullPath;
        return rel.Replace('\\', '/');
    }

    public static List<Block> ExtractFiles(string root, IEnumerable<string> files)
    {
        var all = new List<Block>();
        foreach (var f in files) all.AddRange(Extract(RelativeName(root, f), System.IO.File.ReadAllText(f)));
        return all;
    }

    public static List<Block> Extract(string fileName, string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var blocks = new List<Block>();
        var inList = false;
        var i = 0;
        while (i < lines.Length)
        {
            var line = lines[i];
            var m = OpenFence.Match(line);
            if (m.Success && IsFenceOpener(m, inList))
            {
                var fence = m.Groups["fence"].Value;
                var indent = IndentWidth(m.Groups["indent"].Value);
                var info = m.Groups["info"].Value.Trim();
                var (lang, skip, fixture) = ParseInfo(fileName, i + 1, info);
                var (cSkip, cFixture) = CommentFlags(fileName, lines, i);
                skip |= cSkip;
                fixture ??= cFixture;

                var body = new List<string>();
                var closed = false;
                var j = i + 1;
                for (; j < lines.Length; j++)
                {
                    if (IsCloser(lines[j], fence, indent)) { closed = true; break; }
                    body.Add(StripIndent(lines[j], indent));
                }
                blocks.Add(new Block(fileName, i + 1, i + 2, lang, skip, fixture, string.Join("\n", body), !closed));
                i = closed ? j + 1 : lines.Length;
                continue;
            }

            if (ListItem.IsMatch(line)) inList = true;
            else if (line.Length > 0 && line.Trim().Length > 0 && !char.IsWhiteSpace(line[0])) inList = false;
            i++;
        }
        return blocks;
    }

    static bool IsFenceOpener(Match m, bool inList)
    {
        var indent = IndentWidth(m.Groups["indent"].Value);
        if (indent > 3 && !inList) return false; // indented code block, not a fence
        // A backtick fence's info string cannot contain a backtick (that is inline code such as ```x```)
        if (m.Groups["fence"].Value[0] == '`' && m.Groups["info"].Value.Contains('`')) return false;
        return true;
    }

    static bool IsCloser(string line, string openFence, int openIndent)
    {
        var trimmed = line.TrimStart(' ', '\t');
        var indent = IndentWidth(line[..(line.Length - trimmed.Length)]);
        if (indent > 3 && openIndent <= 3) return false;
        if (trimmed.Length < openFence.Length || trimmed[0] != openFence[0]) return false;
        var run = 0;
        while (run < trimmed.Length && trimmed[run] == openFence[0]) run++;
        return run >= openFence.Length && trimmed[run..].Trim().Length == 0;
    }

    static int IndentWidth(string ws)
    {
        var w = 0;
        foreach (var c in ws) w += c == '\t' ? 4 : 1;
        return w;
    }

    static string StripIndent(string line, int indent)
    {
        var removed = 0;
        var k = 0;
        while (k < line.Length && removed < indent && (line[k] == ' ' || line[k] == '\t'))
        {
            removed += line[k] == '\t' ? 4 : 1;
            k++;
        }
        return line[k..];
    }

    static (string lang, bool skip, string? fixture) ParseInfo(string file, int line, string info)
    {
        if (info.Length == 0) return (string.Empty, false, null);
        var tokens = info.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var lang = tokens[0].ToLowerInvariant();
        var (skip, fixture) = ParseFlags(file, line, tokens.Skip(1));
        return (lang, skip, fixture);
    }

    static (bool skip, string? fixture) ParseFlags(string file, int line, IEnumerable<string> tokens)
    {
        var skip = false;
        string? fixture = null;
        foreach (var t in tokens)
        {
            if (t == "skip") skip = true;
            else if (t.StartsWith("fixture=", StringComparison.Ordinal) && t.Length > "fixture=".Length) fixture = t["fixture=".Length..];
            else throw new DocsToolException($"{file}:{line}: unknown fence flag '{t}' (allowed: skip, fixture=<name>)");
        }
        return (skip, fixture);
    }

    static (bool skip, string? fixture) CommentFlags(string file, string[] lines, int fenceIndex)
    {
        for (var k = fenceIndex - 1; k >= 0; k--)
        {
            if (lines[k].Trim().Length == 0) continue;
            var m = FlagComment.Match(lines[k]);
            if (!m.Success) return (false, null);
            var tokens = m.Groups["flags"].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            return ParseFlags(file, k + 1, tokens);
        }
        return (false, null);
    }
}
