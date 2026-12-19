using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DocsValidate.Ratchet;

/// <summary>A failure that the ratchet compares against an allowlist. <see cref="Key"/> is stable across edits elsewhere in the file.</summary>
/// <param name="Key">Starts with the file path, then '|' and a content hash (and for other checks a rule id or URL).</param>
/// <param name="Line">Current line. Informational only, it is never part of the key.</param>
/// <param name="Detail">First error message. Informational only.</param>
/// <param name="Head">First lines of the offending content, for the console report.</param>
public sealed record Failure(string Key, int Line, string Detail, string Head = "")
{
    public string File => Allowlist.FileOf(Key);
}

public sealed class AllowEntry
{
    public string Key { get; set; } = "";
    public int Line { get; set; }
    public string Detail { get; set; } = "";
}

public sealed record RatchetResult(IReadOnlyList<Failure> New, IReadOnlyList<Failure> Known, IReadOnlyList<AllowEntry> Stale);

/// <summary>
/// The ratchet: a committed JSON list of known failures. A failure that is not on the list is new and fails the run.
/// A listed entry that no longer fails is stale (a warning, or a failure with <c>--fail-on-stale</c>).
/// Only <c>--update-allowlist</c> writes the file, and it writes in sorted, stable order.
/// </summary>
public sealed class Allowlist
{
    public const int CurrentVersion = 1;

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    };

    sealed class FileModel
    {
        public int Version { get; set; } = CurrentVersion;
        public string Kind { get; set; } = "";
        public List<AllowEntry> Entries { get; set; } = new();
    }

    public string Kind { get; }
    public Dictionary<string, AllowEntry> Entries { get; } = new(StringComparer.Ordinal);

    public Allowlist(string kind) => Kind = kind;

    public static string FileOf(string key)
    {
        var i = key.IndexOf('|');
        return i < 0 ? key : key[..i];
    }

    /// <summary>A missing file is an empty allowlist.</summary>
    public static Allowlist Load(string path, string kind)
    {
        var list = new Allowlist(kind);
        if (!File.Exists(path)) return list;
        FileModel? model;
        try { model = JsonSerializer.Deserialize<FileModel>(File.ReadAllText(path), JsonOptions); }
        catch (JsonException e) { throw new DocsToolException($"Allowlist {path} is not valid JSON: {e.Message}"); }
        if (model == null) return list;
        if (model.Version != CurrentVersion) throw new DocsToolException($"Allowlist {path} has unsupported version {model.Version}");
        foreach (var e in model.Entries) list.Entries[e.Key] = e;
        return list;
    }

    /// <param name="scopedFiles">
    /// Files that were actually scanned. Entries of other files are kept as they are, so a run limited with
    /// <c>--paths</c> cannot drop the rest of the list. Null means everything was scanned.
    /// </param>
    public RatchetResult Compare(IEnumerable<Failure> failures, IReadOnlySet<string>? scopedFiles = null)
    {
        var current = failures.GroupBy(f => f.Key, StringComparer.Ordinal).Select(g => g.First()).ToList();
        var currentKeys = new HashSet<string>(current.Select(f => f.Key), StringComparer.Ordinal);
        var known = current.Where(f => Entries.ContainsKey(f.Key)).ToList();
        var @new = current.Where(f => !Entries.ContainsKey(f.Key)).ToList();
        var stale = Entries.Values
            .Where(e => !currentKeys.Contains(e.Key) && (scopedFiles == null || scopedFiles.Contains(FileOf(e.Key))))
            .OrderBy(e => e.Key, StringComparer.Ordinal).ToList();
        return new RatchetResult(@new, known, stale);
    }

    /// <summary>Builds the list that <c>--update-allowlist</c> writes: current failures, plus untouched entries of files outside the scan.</summary>
    public Allowlist Updated(IEnumerable<Failure> failures, IReadOnlySet<string>? scopedFiles = null)
    {
        var updated = new Allowlist(Kind);
        if (scopedFiles != null)
            foreach (var e in Entries.Values.Where(e => !scopedFiles.Contains(FileOf(e.Key)))) updated.Entries[e.Key] = e;
        foreach (var f in failures)
            updated.Entries[f.Key] = new AllowEntry { Key = f.Key, Line = f.Line, Detail = Trim(f.Detail) };
        return updated;
    }

    public void Save(string path)
    {
        var model = new FileModel
        {
            Kind = Kind,
            Entries = Entries.Values.OrderBy(e => e.Key, StringComparer.Ordinal).ToList(),
        };
        var json = JsonSerializer.Serialize(model, JsonOptions).Replace("\r\n", "\n") + "\n";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, json);
    }

    static string Trim(string s)
    {
        var one = s.Replace("\r", " ").Replace("\n", " ").Trim();
        return one.Length <= 200 ? one : one[..200] + "...";
    }
}
