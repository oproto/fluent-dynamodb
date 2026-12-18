namespace DocsValidate.Ratchet;
/// <summary>Shared ratchet flow for the banned-pattern and link checks (the snippets command has its own, older copy).</summary>
public static class RatchetReport
{
    /// <param name="alwaysNew">Failures that can never be allowlisted. They are reported as new and block <c>--update-allowlist</c>.</param>
    /// <returns>0 pass, 1 new failures (or stale with <paramref name="failOnStale"/>).</returns>
    public static int Apply(
        string label, string allowlistPath, IReadOnlyList<Failure> failures, IReadOnlyList<Failure> alwaysNew,
        IReadOnlySet<string>? scopedFiles, bool update, bool failOnStale, int showNew, TextWriter output)
    {
        var allowlist = Allowlist.Load(allowlistPath, label);
        if (update)
        {
            if (alwaysNew.Count > 0)
            {
                output.WriteLine($"Refusing to write the {label} allowlist: {alwaysNew.Count} failure(s) in files that must stay clean:");
                foreach (var f in alwaysNew.Take(showNew)) output.WriteLine($"  {f.File}:{f.Line}: {f.Detail}\n      | {f.Head}");
                return 1;
            }
            allowlist.Updated(failures, scopedFiles).Save(allowlistPath);
            output.WriteLine($"Allowlist written: {allowlistPath} ({failures.Select(f => f.Key).Distinct().Count()} entries from this run)");
            return 0;
        }
        var ratchet = allowlist.Compare(failures, scopedFiles);
        var allNew = ratchet.New.Concat(alwaysNew).ToList();
        output.WriteLine();
        output.WriteLine($"Ratchet ({label}): {ratchet.Known.Count} known, {allNew.Count} new, {ratchet.Stale.Count} stale (allowlist: {allowlistPath})");
        foreach (var f in allNew.OrderBy(f => f.File, StringComparer.Ordinal).ThenBy(f => f.Line).Take(showNew))
        {
            output.WriteLine($"  NEW {f.File}:{f.Line}: {f.Detail}");
            foreach (var l in f.Head.Split('\n')) output.WriteLine($"      | {l}");
        }
        if (allNew.Count > showNew) output.WriteLine($"  ... and {allNew.Count - showNew} more new failures");
        foreach (var s in ratchet.Stale.Take(showNew))
            output.WriteLine($"  STALE {s.Key} (was line {s.Line}): fixed or removed, regenerate with --update-allowlist");
        if (ratchet.Stale.Count > showNew) output.WriteLine($"  ... and {ratchet.Stale.Count - showNew} more stale entries");
        if (allNew.Count > 0) return 1;
        if (failOnStale && ratchet.Stale.Count > 0) return 1;
        return 0;
    }
}
