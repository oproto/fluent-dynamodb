using System.Globalization;
using Oproto.FluentDynamoDb.SourceGenerator.Analysis;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Analysis;
/// <summary>
/// GitHub issue #330, PR 3: the format classifier of the specification (section 4.6). The table is the 65 cases of the reference
/// implementation <c>probe/classifier.py</c>, in the same order and with the same expected classes, followed by the cases that the
/// specification lists in prose (the backslash forms of #383, the holes of decision D24, the verdict per declared kind).
/// </summary>
[Trait("Category", "Unit")]
public class DateTimeFormatClassifierTests
{
    private const string B = "yyyy-MM-dd HH:mm ";
    // The expected class letter: K, O, C, V, N, or "-" for a text that .NET rejects (nothing is classified)
    public static IEnumerable<object[]> ReferenceCases() => new (string Id, string Pattern, string Expected)[]
    {
        ("P1", B + "'fizz'", "N"), ("P2", B + "'Butcher'", "N"), ("P3", B + "'Z'", "C"), ("P4", B + "'UTC'", "C"),
        ("P5", B + "'GMT'", "C"), ("P6", B + "'T'", "N"), ("P7", B + "'at'", "N"),
        ("B1", B + "fizz", "O"), ("B2", B + "Butcher", "N"), ("B3", B + "UTC", "C"), ("B4", B + "GMT", "N"),
        ("B5", "yyyy-MM-ddTHH:mm:ssZ", "C"),
        ("T1", B + "'utc'", "C"), ("T2", B + "'Utc'", "C"), ("T3", B + "'z'", "C"), ("T4", B + "\"UTC\"", "C"),
        ("T5", B + "'UTC+1'", "C"), ("T6", B + "'UTC1'", "C"), ("T7", B + "'U'\"TC\"", "C"), ("T8", B + "'G''MT'", "C"),
        ("T9", B + "'GMTx'", "N"), ("T10", B + "'xGMT'", "N"), ("T11", B + "'Zulu'", "N"), ("T12", B + "'Pizza'", "N"),
        ("T13", B + "'Zone Z'", "C"), ("T14", B + "'CET'", "N"), ("T15", B + "'ZZ'", "N"), ("T16", B + "'Z'", "C"),
        ("T17", B + "\\Z", "C"), ("T18", B + "\\U\\T\\C", "C"), ("T19", B + "'Z' ", "C"),
        ("T20", "yyyy-MM-dd'T'HH:mm:ss'Z'", "C"), ("T21", "yyyy-MM-dd'T'HH:mm:ss 'GMT'", "C"),
        ("T22", "yyyy-MM-dd'T'HH:mm:ss", "N"), ("T23", "yyyy-MM-ddTHH:mm:ss", "N"),
        ("T24", B + "'Äz'", "N"), ("T25", B + "'zä'", "N"), ("T26", B + "'z_z'", "C"),
        ("T27", B + "'uTc'", "C"), ("T28", B + "'gMt'", "C"),
        ("T29", B + "'\uff3a'", "N"), ("T30", B + "'\uff35\uff34\uff23'", "N"), ("T31", B + "'\u0131'", "N"),
        ("S1", "o", "K"), ("S2", "O", "K"), ("S3", "s", "N"), ("S4", "u", "C"), ("S5", "r", "C"), ("S6", "R", "C"),
        ("S7", "U", "V"), ("S8", "d", "N"),
        ("S9", "K", "-"), ("S10", "Z", "-"), ("S11", "z", "-"),
        ("S12", "%K", "K"), ("S13", "zzz", "O"), ("S14", "yyyy-MM-ddTHH:mm:ssK", "K"), ("S15", "yyyy-MM-ddTHH:mm:sszzz", "O"),
        ("S16", "yyyy-MM-dd", "N"), ("S17", B + "'", "-"), ("S18", B + "%K", "K"), ("S19", B + "'Z' zzz", "C"),
        ("S20", B + "K 'Z'", "C"), ("S21", "yyyy-MM-dd \\", "-"), ("S22", "yyyy-MM-dd %", "-")
    }.Select(c => new object[] { c.Id, c.Pattern, c.Expected });
    [Fact]
    public void ReferenceTable_HasTheSixtyFiveCasesOfTheSpecification() =>
        ReferenceCases().Should().HaveCount(65);
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void ReferenceCase_HasTheClassOfTheSpecification(string id, string pattern, string expected)
    {
        Letter(DateTimeFormatClassifier.Classify(pattern)).Should().Be(expected, $"case {id}: {pattern}");
    }
    // The verdict of section 4.6 for each class and declared kind: T truthful, F false claim, Z zone loss
    [Theory]
    [InlineData("K", "T", "T", "T")]
    [InlineData("O", "T", "T", "F")]
    [InlineData("C", "T", "F", "F")]
    [InlineData("V", "T", "Z", "F")]
    [InlineData("N", "T", "Z", "T")]
    public void Verdict_FollowsTheTableOfTheSpecification(string zoneClass, string utc, string local, string unspecified)
    {
        var parsed = ClassOf(zoneClass);
        Verdict(parsed, DateTimeKind.Utc).Should().Be(utc);
        Verdict(parsed, DateTimeKind.Local).Should().Be(local);
        Verdict(parsed, DateTimeKind.Unspecified).Should().Be(unspecified);
    }
    [Theory]
    [InlineData("o", "T", "T", "T")]
    [InlineData("yyyy-MM-ddTHH:mm:ssK", "T", "T", "T")]
    [InlineData("yyyy-MM-ddTHH:mm:sszzz", "T", "T", "F")]
    [InlineData("u", "T", "F", "F")]
    [InlineData("r", "T", "F", "F")]
    [InlineData("R", "T", "F", "F")]
    [InlineData("U", "T", "Z", "F")]
    [InlineData("yyyy-MM-ddTHH:mm:ssZ", "T", "F", "F")]
    [InlineData("yyyy-MM-dd'T'HH:mm:ss'Z'", "T", "F", "F")]
    [InlineData("yyyy-MM-dd'T'HH:mm:ss 'GMT'", "T", "F", "F")]
    [InlineData("yyyy-MM-dd", "T", "Z", "T")]
    [InlineData("s", "T", "Z", "T")]
    [InlineData("yyyy-MM-dd HH:mm 'fizz'", "T", "Z", "T")]
    [InlineData("yyyy-MM-dd HH:mm 'Butcher'", "T", "Z", "T")]
    [InlineData("yyyy-MM-dd HH:mm 'CET'", "T", "Z", "T")]
    [InlineData("yyyy-MM-dd HH:mm 'ZZ'", "T", "Z", "T")]
    [InlineData("yyyy-MM-ddTHH:mm:ss\\Z", "T", "F", "F")]
    public void Verdict_OfRealPatterns_MatchesTheStoredTextOfTheProbe(string pattern, string utc, string local, string unspecified)
    {
        var zoneClass = DateTimeFormatClassifier.Classify(pattern);
        Verdict(zoneClass, DateTimeKind.Utc).Should().Be(utc);
        Verdict(zoneClass, DateTimeKind.Local).Should().Be(local);
        Verdict(zoneClass, DateTimeKind.Unspecified).Should().Be(unspecified);
    }
    [Theory]
    [InlineData("yyyy-MM-dd HH:mm 'Zone Z'", "Z")]
    [InlineData("yyyy-MM-dd HH:mm 'utc'", "utc")]
    [InlineData("yyyy-MM-dd HH:mm 'uTc'", "uTc")]
    [InlineData("yyyy-MM-dd HH:mm 'U'\"TC\"", "UTC")]
    [InlineData("yyyy-MM-dd HH:mm 'UTC+1'", "UTC")]
    [InlineData("yyyy-MM-ddTHH:mm:ssZ", "Z")]
    [InlineData("yyyy-MM-dd HH:mm 'G''MT'", "GMT")]
    public void ZoneToken_IsTheWordAsWritten(string pattern, string expectedToken)
    {
        DateTimeFormatClassifier.Classify(pattern, out var token).Should().Be(ZoneClass.C);
        token.Should().Be(expectedToken);
    }
    [Theory]
    [InlineData("u")]
    [InlineData("r")]
    [InlineData("R")]
    public void StandardFormatsOfClassC_HaveNoToken(string pattern)
    {
        DateTimeFormatClassifier.Classify(pattern, out var token).Should().Be(ZoneClass.C);
        token.Should().BeNull();
    }
    // Section 4.6 step 4: a token is a maximal run of letters and a surrogate pair is one letter
    [Fact]
    public void AnAstralLetterNextToTheZoneWord_IsPartOfTheToken()
    {
        // U+1D400 (mathematical bold capital A) is a letter that takes two UTF-16 code units
        DateTimeFormatClassifier.Classify("yyyy 'Z\U0001D400'").Should().Be(ZoneClass.N);
        DateTimeFormatClassifier.Classify("yyyy '\U0001D400Z'").Should().Be(ZoneClass.N);
        DateTimeFormatClassifier.Classify("yyyy 'Z \U0001D400'").Should().Be(ZoneClass.C);
    }
    // R4: the zone words are compared ordinally, so a culture cannot change a class (the Turkish dotless and dotted i)
    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("en-US")]
    [InlineData("")]
    public void ReferenceTable_GivesTheSameClassesUnderAnyCulture(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);
        var previousCulture = CultureInfo.CurrentCulture;
        var previousUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
            foreach (var row in ReferenceCases())
            {
                Letter(DateTimeFormatClassifier.Classify((string)row[1])).Should().Be((string)row[2], $"{row[0]} under '{cultureName}'");
            }
            // The two cases that a culture-sensitive fold could change
            DateTimeFormatClassifier.Classify(B + "'uTc'").Should().Be(ZoneClass.C);
            DateTimeFormatClassifier.Classify(B + "'gMt'").Should().Be(ZoneClass.C);
            DateTimeFormatClassifier.Classify(B + "'\u0131'").Should().Be(ZoneClass.N);
            DateTimeFormatClassifier.Classify(B + "'\uff3a'").Should().Be(ZoneClass.N);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }
    [Fact]
    public void AnEmptyPattern_IsAClockWithNoZone() =>
        DateTimeFormatClassifier.Classify(string.Empty).Should().Be(ZoneClass.N);
    private static string Letter(ZoneClass zoneClass) => zoneClass == ZoneClass.NotClassified ? "-" : zoneClass.ToString();
    private static ZoneClass ClassOf(string letter) => (ZoneClass)Enum.Parse(typeof(ZoneClass), letter);
    private static string Verdict(ZoneClass zoneClass, DateTimeKind kind) => DateTimeFormatClassifier.Verdict(zoneClass, kind) switch
    {
        ZoneVerdict.Truthful => "T",
        ZoneVerdict.FalseClaim => "F",
        _ => "Z"
    };
}
