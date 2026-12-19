namespace DocsValidate.Cli;

/// <summary>Minimal option parser: <c>command [--flag] [--name value] [--paths a b c]</c>.</summary>
public sealed class Options
{
    static readonly HashSet<string> MultiValue = new() { "--paths" };
    static readonly HashSet<string> SingleValue = new()
    {
        "--root", "--fixture-dir", "--results", "--allowlist", "--show-new", "--parallelism", "--rules", "--lychee", "--config",
    };
    static readonly HashSet<string> Flags = new()
    {
        "--help", "-h", "--list", "--check", "--strict-usings", "--update-allowlist", "--fail-on-stale", "--ci", "--quiet",
        "--external", "--require-lychee",
    };

    readonly Dictionary<string, List<string>> _values = new(StringComparer.Ordinal);
    readonly HashSet<string> _flags = new(StringComparer.Ordinal);

    public string? Command { get; private set; }

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (MultiValue.Contains(a))
            {
                var list = new List<string>();
                while (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal)) list.Add(args[++i]);
                if (list.Count == 0) throw new DocsToolException($"{a} needs at least one value");
                o._values[a] = list;
            }
            else if (SingleValue.Contains(a))
            {
                if (i + 1 >= args.Length) throw new DocsToolException($"{a} needs a value");
                o._values[a] = new List<string> { args[++i] };
            }
            else if (Flags.Contains(a)) o._flags.Add(a);
            else if (a.StartsWith('-')) throw new DocsToolException($"Unknown option '{a}'. Use --help.");
            else if (o.Command == null) o.Command = a;
            else throw new DocsToolException($"Unexpected argument '{a}'. Use --help.");
        }
        return o;
    }

    public bool Has(string flag) => _flags.Contains(flag);
    public string? Get(string name) => _values.TryGetValue(name, out var v) ? v[0] : null;
    public IReadOnlyList<string>? GetMany(string name) => _values.TryGetValue(name, out var v) ? v : null;

    public int GetInt(string name, int fallback)
    {
        var s = Get(name);
        if (s == null) return fallback;
        return int.TryParse(s, out var n) && n > 0 ? n : throw new DocsToolException($"{name} must be a positive integer, got '{s}'");
    }

    /// <summary>Repository root: --root, else the nearest ancestor of the working directory (then of the tool) that holds the solution file.</summary>
    public string ResolveRoot()
    {
        var explicitRoot = Get("--root");
        if (explicitRoot != null)
        {
            var full = Path.GetFullPath(explicitRoot);
            return Directory.Exists(full) ? full : throw new DocsToolException($"--root not found: {explicitRoot}");
        }
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, "Oproto.FluentDynamoDb.sln"))) return d.FullName;
        }
        throw new DocsToolException("Could not find the repository root (Oproto.FluentDynamoDb.sln). Run from inside the repository or pass --root.");
    }
}
