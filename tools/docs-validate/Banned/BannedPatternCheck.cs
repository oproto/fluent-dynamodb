using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using DocsValidate.Markdown;
using DocsValidate.Ratchet;
namespace DocsValidate.Banned;
/// <summary>One entry of banned-patterns.json.</summary>
public sealed class BannedRule
{
    public string Id { get; set; } = "";
    public string Regex { get; set; } = "";
    public string Description { get; set; } = "";
    public string Evidence { get; set; } = "";
    public string Replacement { get; set; } = "";
}
/// <summary>A banned pattern found in a fenced block.</summary>
/// <param name="Line">1-based line in the markdown file where the match starts.</param>
/// <param name="MatchedLine">The trimmed text of that line.</param>
public sealed record BannedHit(string File, int Line, string RuleId, string MatchedLine)
{
    public string Hash => BannedPatternCheck.LineHash(MatchedLine);
    /// <summary>Ratchet key: <c>file|ruleId|hash(matched line)</c>. Line numbers are not part of it.</summary>
    public string Key => $"{File}|{RuleId}|{Hash}";
}
/// <summary>
/// Finds patterns that the documentation corrected away from (removed or never-existing API) inside fenced code.
/// Exempt: fences flagged <c>skip</c>, matches that touch a line containing the cross mark, and
/// <c>docs/DOCUMENTATION_CHANGELOG.md</c>, which quotes old patterns by design.
/// </summary>
public static class BannedPatternCheck
{
    public const string CrossMark = "\u274C";
    /// <summary>Files that quote old patterns on purpose.</summary>
    public static readonly IReadOnlyList<string> ExcludedFiles = new[] { "docs/DOCUMENTATION_CHANGELOG.md" };
    /// <summary>The validated API reference. A hit in it is always a new failure and can never be allowlisted.</summary>
    public static readonly IReadOnlyList<string> ReferenceFiles = new[] { ".kiro/steering/fluentdynamodb.md" };
    static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(5);
    static readonly JsonSerializerOptions RuleJson = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };
    sealed class RuleFile
    {
        public int Version { get; set; }
        public List<BannedRule> Rules { get; set; } = new();
    }
    public static string DefaultRulesPath(string root) => Path.Combine(root, "tools", "docs-validate", "banned-patterns.json");
    public static List<BannedRule> LoadRules(string path)
    {
        if (!File.Exists(path)) throw new DocsToolException($"Banned pattern file not found: {path}");
        RuleFile? file;
        try { file = JsonSerializer.Deserialize<RuleFile>(File.ReadAllText(path), RuleJson); }
        catch (JsonException e) { throw new DocsToolException($"{path} is not valid JSON: {e.Message}"); }
        if (file == null || file.Rules.Count == 0) throw new DocsToolException($"{path} defines no rules");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in file.Rules)
        {
            if (string.IsNullOrWhiteSpace(r.Id) || string.IsNullOrWhiteSpace(r.Regex))
                throw new DocsToolException($"{path}: every rule needs an id and a regex");
            if (!seen.Add(r.Id)) throw new DocsToolException($"{path}: duplicate rule id '{r.Id}'");
            if (string.IsNullOrWhiteSpace(r.Evidence)) throw new DocsToolException($"{path}: rule '{r.Id}' has no evidence");
        }
        return file.Rules;
    }
    public static bool IsExcludedFile(string relativeName) =>
        ExcludedFiles.Contains(relativeName, StringComparer.OrdinalIgnoreCase);
    public static bool IsReferenceFile(string relativeName) =>
        ReferenceFiles.Contains(relativeName, StringComparer.OrdinalIgnoreCase);
    /// <summary>Scans the blocks of non-excluded files. Output is sorted by file, line and rule.</summary>
    public static List<BannedHit> Scan(IEnumerable<Block> blocks, IReadOnlyList<BannedRule> rules)
    {
        var compiled = new List<(BannedRule Rule, Regex Regex)>();
        foreach (var r in rules)
        {
            try { compiled.Add((r, new Regex(r.Regex, RegexOptions.Multiline | RegexOptions.CultureInvariant, MatchTimeout))); }
            catch (ArgumentException e) { throw new DocsToolException($"Rule '{r.Id}' has an invalid regex: {e.Message}"); }
        }
        var hits = new List<BannedHit>();
        foreach (var block in blocks)
        {
            if (block.Skip || IsExcludedFile(block.File)) continue;
            var lines = block.Code.Split('\n');
            var lineStarts = LineStarts(block.Code);
            foreach (var (rule, regex) in compiled)
            {
                MatchCollection matches;
                try { matches = regex.Matches(block.Code); }
                catch (RegexMatchTimeoutException) { throw new DocsToolException($"Rule '{rule.Id}' timed out on {block.File}:{block.FenceLine}. Simplify its regex."); }
                foreach (Match m in matches)
                {
                    var first = LineIndex(lineStarts, m.Index);
                    var last = LineIndex(lineStarts, Math.Max(m.Index, m.Index + m.Length - 1));
                    if (Enumerable.Range(first, last - first + 1).Any(i => lines[i].Contains(CrossMark, StringComparison.Ordinal))) continue;
                    hits.Add(new BannedHit(block.File, block.StartLine + first, rule.Id, lines[first].Trim()));
                }
            }
        }
        return hits
            .OrderBy(h => h.File, StringComparer.Ordinal).ThenBy(h => h.Line).ThenBy(h => h.RuleId, StringComparer.Ordinal)
            .ToList();
    }
    static List<int> LineStarts(string code)
    {
        var starts = new List<int> { 0 };
        for (var i = 0; i < code.Length; i++) if (code[i] == '\n') starts.Add(i + 1);
        return starts;
    }
    static int LineIndex(List<int> starts, int offset)
    {
        var i = starts.BinarySearch(offset);
        return i >= 0 ? i : ~i - 1;
    }
    public static string LineHash(string line)
    {
        var normalised = line.Trim();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalised)))[..12].ToLowerInvariant();
    }
    public static Failure ToFailure(BannedHit h, IReadOnlyList<BannedRule> rules)
    {
        var rule = rules.First(r => r.Id == h.RuleId);
        return new Failure(h.Key, h.Line, h.RuleId, h.MatchedLine);
    }
}
