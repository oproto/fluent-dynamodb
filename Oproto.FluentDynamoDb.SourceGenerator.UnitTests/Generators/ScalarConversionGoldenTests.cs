namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Pins the exact scalar conversion code that the source generator emits, for every combination of type,
/// nullability, collection, <c>DateTimeKind</c> and <c>Format</c> in each place where a conversion appears: the
/// DynamoDB attribute value, key text, encrypted plaintext text, the stream mapper, the keys-only record and the
/// table class key code. The expected text lives in <see cref="ScalarConversionGoldenCases"/>. A change of the
/// generated conversion code must change a row there, so a fix of one conversion shows as an edit of its rows.
/// </summary>
[Trait("Category", "Unit")]
public class ScalarConversionGoldenTests
{
    private static readonly IReadOnlyList<ScalarConversionGoldenCase> Cases = ScalarConversionGoldenCases.All;

    // One compilation for the whole table: the generator runs once and every case reads its own entity.
    private static readonly Lazy<IReadOnlyList<string>> Actual = new(() => ScalarConversionProbe.Extract(Cases));

    public static IEnumerable<object[]> CaseIds() => Cases.Select(c => new object[] { c.Id });

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void GeneratedConversion_MatchesGoldenRow(string id)
    {
        var index = IndexOf(id);

        var actual = Actual.Value[index];

        actual.Should().Be(Normalize(Cases[index].Expected), because: $"the golden row '{id}' pins the generated conversion");
    }

    [Fact]
    public void GoldenTable_HasUniqueIds()
    {
        var duplicates = Cases.GroupBy(c => c.Id).Where(g => g.Count() > 1).Select(g => g.Key).ToList();

        duplicates.Should().BeEmpty();
    }

    [Fact]
    public void GoldenTable_HasNoEmptyExpectation()
    {
        var empty = Cases.Where(c => string.IsNullOrWhiteSpace(c.Expected)).Select(c => c.Id).ToList();

        empty.Should().BeEmpty("a row must pin a conversion line or the explicit no-conversion marker");
    }

    [Fact]
    public void GoldenTable_CoversEveryForm()
    {
        var missing = Enum.GetValues<ScalarConversionForm>().Where(f => Cases.All(c => c.Form != f)).ToList();

        missing.Should().BeEmpty();
    }

    [Fact]
    public void GoldenTable_PinsEveryRowToAConversionOrToTheNoConversionMarker()
    {
        var offenders = Cases
            .Where(c => Normalize(c.Expected) != ScalarConversionProbe.NoConversion)
            .Where(c => !Normalize(c.Expected).Split('\n').All(l => l.Contains(" | ")))
            .Select(c => c.Id)
            .ToList();

        offenders.Should().BeEmpty("every expected line has the form '{file}.{method} | {line}'");
    }

    private static int IndexOf(string id)
    {
        for (var i = 0; i < Cases.Count; i++)
        {
            if (Cases[i].Id == id)
            {
                return i;
            }
        }
        throw new InvalidOperationException($"No golden case with id '{id}'.");
    }

    private static string Normalize(string text) => text.Replace("\r\n", "\n");
}
