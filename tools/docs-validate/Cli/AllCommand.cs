using System.Diagnostics;
namespace DocsValidate.Cli;
/// <summary>
/// The <c>all</c> command: snippets, banned and links, one after the other. A tool error in one check does not stop the others.
/// The combined exit code is 2 if any check had a tool error, else 1 if any check had new failures, else 0.
/// </summary>
public static class AllCommand
{
    public static int Run(Options options, TextWriter output)
    {
        var watch = Stopwatch.StartNew();
        var results = new List<(string Name, int Exit, TimeSpan Time, string? Error)>();
        Step("snippets", () => SnippetsCommand.Run(SnippetsRequest.FromOptions(options), output));
        Step("banned", () => BannedCommand.Run(BannedRequest.FromOptions(options), output));
        Step("links", () => LinksCommand.Run(LinksRequest.FromOptions(options), output));
        output.WriteLine();
        output.WriteLine("==== docs-validate summary ====");
        foreach (var r in results)
            output.WriteLine($"  {r.Name,-9} {Describe(r.Exit),-26} {r.Time.TotalSeconds,6:F1}s{(r.Error == null ? "" : "  " + r.Error)}");
        var combined = results.Any(r => r.Exit == 2) ? 2 : results.Any(r => r.Exit == 1) ? 1 : 0;
        output.WriteLine($"Combined exit code: {combined}  (total {watch.Elapsed.TotalSeconds:F1}s)");
        return combined;

        void Step(string name, Func<int> run)
        {
            output.WriteLine();
            output.WriteLine($"==== {name} ====");
            var sw = Stopwatch.StartNew();
            try { results.Add((name, run(), sw.Elapsed, null)); }
            catch (DocsToolException e)
            {
                output.WriteLine("error: " + e.Message);
                results.Add((name, 2, sw.Elapsed, e.Message));
            }
        }
    }
    static string Describe(int exit) => exit switch
    {
        0 => "pass (0)",
        1 => "new failures (1)",
        _ => "tool error (2)",
    };
}
