using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// One discriminator pattern has one meaning in every place that evaluates it (GitHub issues #343 and #374). The places are the
/// generated <c>MatchesEntity</c>, the generated stream mapper, the generated projection mapper and the stream router
/// (<c>DiscriminatorStreamProcessorBuilder</c>). The meaning is written in <c>docs/reference/DiscriminatorPatternMatching.md</c>, and
/// <see cref="DiscriminatorReferenceMatcher"/> is a small matcher that follows that text.
/// </summary>
/// <remarks>
/// The corpus is the patterns of the documentation, the examples and the tests, shapes of patterns, and every pattern of up to four
/// characters over <c>A</c>, <c>#</c> and <c>*</c>, each with the keys that <see cref="DiscriminatorMatchingCorpus"/> makes for it. All
/// entities are generated in one compilation. Set the environment variable <c>DISCRIMINATOR_MATCHING_REPORT</c> to a file path to write
/// every disagreement, grouped, when <see cref="PlacesAgreeWithTheReference"/> runs.
/// </remarks>
[Trait("Category", "Unit")]
[Collection("OperationContext")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class DiscriminatorUnifiedMatchingTests
{
    private readonly Xunit.Abstractions.ITestOutputHelper _output;

    public DiscriminatorUnifiedMatchingTests(Xunit.Abstractions.ITestOutputHelper output) => _output = output;

    public static IEnumerable<object[]> Cultures() => DiscriminatorMatchingHarness.CultureNames.Select(c => new object[] { c });

    public static IEnumerable<object[]> CulturesAndPlaces() =>
        from culture in DiscriminatorMatchingHarness.CultureNames
        from place in DiscriminatorMatchingHarness.Places.Split(',')
        select new object[] { culture, place };

    [Fact]
    public void Corpus_GeneratesEntitiesThatCompile()
    {
        DiscriminatorMatchingHarness.Generated.CompileErrors.Select(d => d.ToString()).Take(20).Should().BeEmpty();
        DiscriminatorMatchingHarness.Generated.GeneratorDiagnostics
            .Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error && d.Id != "DISC003")
            .Select(d => d.ToString()).Take(20).Should().BeEmpty("the only error that a corpus pattern may raise is DISC003, for a pattern that the generator accepts but reports");
    }

    [Fact]
    public void Corpus_HasEveryShapeOfPattern()
    {
        var rows = DiscriminatorMatchingHarness.Rows("en-US");
        _output.WriteLine($"{DiscriminatorMatchingCorpus.Patterns.Count} patterns, {rows.Count} pairs, {rows.Count(r => r.Reference)} that the reference matches");
        DiscriminatorMatchingCorpus.Patterns.Count.Should().BeGreaterThan(250);
        rows.Count.Should().BeGreaterThan(20_000);
        rows.Count(r => r.Reference).Should().BeGreaterThan(5_000, "the corpus holds many keys that match");
        rows.Count(r => !r.Reference).Should().BeGreaterThan(15_000, "the corpus holds many keys that do not match");
    }

    /// <summary>
    /// The no-regression proof: a key that follows its pattern (the literal parts in order, without overlap) gets the answer of the
    /// reference matcher from the entity as it was before the change. Failing here means that the specification is wrong.
    /// </summary>
    [Theory]
    [MemberData(nameof(Cultures))]
    public void EntityAnswer_ForKeysThatFollowThePattern_IsTheAnswerOfTheReference(string culture)
    {
        var rows = DiscriminatorMatchingHarness.Rows(culture).Where(r => DiscriminatorReferenceMatcher.Follows(r.Pattern, r.Key)).ToList();
        _output.WriteLine($"{culture}: {rows.Count} pairs follow their pattern, {rows.Count(r => r.Reference)} of them match");
        rows.Count.Should().BeGreaterThan(5_000);
        Disagreements(rows, nameof(MatchingRow.Entity)).Should().BeEmpty();
    }

    /// <summary>Every place answers as the reference matcher does, for every pair of the corpus.</summary>
    [Theory]
    [MemberData(nameof(CulturesAndPlaces))]
    public void PlacesAgreeWithTheReference(string culture, string place)
    {
        var rows = DiscriminatorMatchingHarness.Rows(culture);
        WriteReport(culture, place, rows);
        Disagreements(rows, place).Should().BeEmpty();
    }

    /// <summary>The four places give the same answer to every pair, whatever the reference says.</summary>
    [Theory]
    [MemberData(nameof(Cultures))]
    public void PlacesAgreeWithEachOther(string culture)
    {
        var rows = DiscriminatorMatchingHarness.Rows(culture);
        var split = rows
            .Where(r => new[] { r.Entity, r.StreamMapper, r.ProjectionMapper, r.Router }.Distinct().Count() > 1)
            .ToList();
        Describe(split, r => $"entity {r.Entity}, stream mapper {r.StreamMapper}, projection mapper {r.ProjectionMapper}, router {r.Router}").Should().BeEmpty();
    }

    /// <summary>No place throws for any text: the answer is yes or no.</summary>
    [Theory]
    [MemberData(nameof(CulturesAndPlaces))]
    public void PlaceNeverThrows(string culture, string place)
    {
        var rows = DiscriminatorMatchingHarness.Rows(culture).Where(r => r.Of(place) == PlaceAnswer.Threw).ToList();
        Describe(rows, r => $"{place} threw").Should().BeEmpty();
    }

    public static IEnumerable<object[]> SpecificationRows() =>
        from culture in DiscriminatorMatchingHarness.CultureNames
        from row in DiscriminatorSpecificationTable.Rows()
        select new object[] { culture, row.Number, row.Pattern, row.Key, row.Match };

    [Fact]
    public void SpecificationTable_IsReadAndItsPatternsAreInTheCorpus()
    {
        var rows = DiscriminatorSpecificationTable.Rows();
        rows.Count.Should().BeGreaterThan(60);
        rows.Select(r => r.Number).Should().Equal(Enumerable.Range(1, rows.Count), "the rows of the page are numbered 1, 2, 3, ...");
        rows.Where(r => !DiscriminatorMatchingCorpus.Patterns.Contains(r.Pattern)).Select(r => r.Pattern).Should().BeEmpty("every pattern of the page is a pattern of the corpus");
        rows.Where(r => DiscriminatorReferenceMatcher.Matches(r.Pattern, r.Key) != r.Match).Select(r => r.ToString()).Should().BeEmpty("the reference matcher gives the answer that the page gives");
    }

    /// <summary>One test for every row of the table of examples in the specification: all four places give the answer of the page.</summary>
    [Theory]
    [MemberData(nameof(SpecificationRows))]
    public void SpecificationRow_IsTheAnswerOfEveryPlace(string culture, int number, string pattern, string key, bool expected)
    {
        var row = DiscriminatorMatchingHarness.Evaluate(culture, pattern, key);
        var wanted = expected ? PlaceAnswer.Match : PlaceAnswer.NoMatch;
        var wrong = new[]
        {
            (Place: nameof(MatchingRow.Entity), Answer: row.Entity),
            (Place: nameof(MatchingRow.StreamMapper), Answer: row.StreamMapper),
            (Place: nameof(MatchingRow.ProjectionMapper), Answer: row.ProjectionMapper),
            (Place: nameof(MatchingRow.Router), Answer: row.Router),
        }.Where(p => p.Answer != wanted).Select(p => $"{p.Place} answered {p.Answer}").ToList();
        wrong.Should().BeEmpty($"row {number} of the specification says that '{pattern}' {(expected ? "matches" : "does not match")} '{(key.Length == 0 ? "<empty>" : key)}'");
    }

    /// <summary>The group count and the first examples of every group, so that a failure shows the cause and not 10,000 lines.</summary>
    private static IEnumerable<string> Disagreements(IReadOnlyList<MatchingRow> rows, string place) =>
        Describe(rows.Where(r => r.Of(place) != (r.Reference ? PlaceAnswer.Match : PlaceAnswer.NoMatch)).ToList(),
            r => $"{place} {r.Of(place)}, reference {(r.Reference ? "Match" : "NoMatch")}");

    private static IEnumerable<string> Describe(IReadOnlyList<MatchingRow> rows, Func<MatchingRow, string> answer)
    {
        foreach (var group in Group(rows, answer).OrderByDescending(g => g.Count()).Take(30))
        {
            yield return $"{group.Count()} pairs: {group.Key}; e.g. {string.Join(" | ", group.Take(3).Select(r => $"'{r.Pattern}' / '{r.Key}'"))}";
        }
    }

    private static IEnumerable<IGrouping<string, MatchingRow>> Group(IEnumerable<MatchingRow> rows, Func<MatchingRow, string> answer) =>
        rows.GroupBy(r => $"{answer(r)}; {Shape(r)}");

    /// <summary>What the pair is, in the words of the specification, so that the groups of a report tell the cause.</summary>
    private static string Shape(MatchingRow row)
    {
        var pattern = row.Pattern;
        if (!DiscriminatorReferenceMatcher.IsPartsPattern(pattern))
        {
            return "pattern with no inner wildcard";
        }

        var inOrder = DiscriminatorReferenceMatcher.PartsAreInOrder(pattern, row.Key);
        var text = DiscriminatorReferenceMatcher.RepeatedPartsHaveTextAround(pattern, row.Key);
        var endsWithLiteral = pattern[^1] != '*';
        return $"parts in order: {inOrder}, one-plus rule holds: {text}, pattern ends with a literal: {endsWithLiteral}, pattern starts with a wildcard: {pattern[0] == '*'}";
    }

    private static void WriteReport(string culture, string place, IReadOnlyList<MatchingRow> rows)
    {
        var path = Environment.GetEnvironmentVariable("DISCRIMINATOR_MATCHING_REPORT");
        if (string.IsNullOrEmpty(path) || culture != "en-US")
        {
            return;
        }

        var wrong = rows.Where(r => r.Of(place) != (r.Reference ? PlaceAnswer.Match : PlaceAnswer.NoMatch)).ToList();
        var sb = new StringBuilder();
        sb.AppendLine($"## {place}: {wrong.Count} of {rows.Count} pairs differ from the reference");
        foreach (var group in Group(wrong, r => $"{place} {r.Of(place)}, reference {(r.Reference ? "Match" : "NoMatch")}").OrderByDescending(g => g.Count()))
        {
            sb.AppendLine();
            sb.AppendLine($"### {group.Key} ({group.Count()} pairs, {group.Select(r => r.Pattern).Distinct().Count()} patterns)");
            foreach (var pattern in group.GroupBy(r => r.Pattern).OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                sb.AppendLine($"- `{pattern.Key}`: {string.Join(", ", pattern.Take(6).Select(r => $"`{(r.Key.Length == 0 ? "<empty>" : r.Key)}`"))}{(pattern.Count() > 6 ? $", ... ({pattern.Count()} keys)" : string.Empty)}");
            }
        }

        sb.AppendLine();
        File.AppendAllText(path, sb.ToString());
    }
}
