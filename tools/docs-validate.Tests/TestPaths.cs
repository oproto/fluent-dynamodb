using DocsValidate.Harness;

namespace DocsValidate.Tests;

static class TestPaths
{
    public static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "Samples", name);

    /// <summary>One harness per test run: the fixtures are compiled once and shared.</summary>
    public static readonly HarnessBuilder Harness = new();
}
