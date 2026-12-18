using DocsValidate.Harness;

namespace DocsValidate.Cli;

/// <summary><c>harness --check</c>: builds every fixture with the real generator and prints the generated accessor names.</summary>
public static class HarnessCommand
{
    public static int Check(string? fixtureDir, TextWriter output)
    {
        var harnesses = new HarnessBuilder(fixtureDir);
        output.WriteLine($"Fixture directory: {harnesses.FixtureDirectory}");
        var names = harnesses.FixtureNames;
        if (names.Count == 0) throw new DocsToolException("No fixtures found");
        foreach (var name in names)
        {
            var info = harnesses.Get(name); // throws DocsToolException with diagnostics on any compile error
            output.WriteLine($"fixture '{name}': 0 errors, {info.GeneratedFileCount} generated files");
            foreach (var t in info.TableMembers) output.WriteLine($"  {t}");
        }
        return 0;
    }
}
