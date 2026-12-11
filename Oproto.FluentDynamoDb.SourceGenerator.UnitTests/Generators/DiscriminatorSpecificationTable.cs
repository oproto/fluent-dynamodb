using System.Text.RegularExpressions;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>One row of the table of examples in <c>docs/reference/DiscriminatorPatternMatching.md</c>.</summary>
internal sealed record SpecificationRow(int Number, string Pattern, string Key, bool Match, string Rule)
{
    public override string ToString() => $"#{Number} {Pattern} / {(Key.Length == 0 ? "<empty>" : Key)} = {(Match ? "yes" : "no")}";
}

/// <summary>Reads the table of examples of the specification page, so that every row of the page is a test.</summary>
internal static class DiscriminatorSpecificationTable
{
    private const string RelativePath = "docs/reference/DiscriminatorPatternMatching.md";

    private static readonly Regex Row = new(
        @"^\|\s*(?<n>\d+)\s*\|\s*`(?<pattern>[^`]+)`\s*\|\s*`(?<key>[^`]+)`\s*\|\s*(?<match>yes|no)\s*\|\s*(?<rule>[^|]*?)\s*\|\s*$",
        RegexOptions.CultureInvariant);

    public static string Path()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            var candidate = System.IO.Path.Combine(directory.FullName, RelativePath);
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException($"{RelativePath} was not found above {AppContext.BaseDirectory}");
    }

    public static IReadOnlyList<SpecificationRow> Rows() =>
        File.ReadAllLines(Path())
            .Select(line => Row.Match(line))
            .Where(m => m.Success)
            .Select(m => new SpecificationRow(
                int.Parse(m.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture),
                m.Groups["pattern"].Value,
                m.Groups["key"].Value == "<empty>" ? string.Empty : m.Groups["key"].Value,
                m.Groups["match"].Value == "yes",
                m.Groups["rule"].Value))
            .ToList();
}
