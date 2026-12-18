using System.Globalization;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// GitHub issues #295 and #304: the key text of a computed or prefixed key component is one canonical, culture
/// independent text per type, and the mapper (the text stored on Put), the generated <c>Keys.Pk/Sk</c> builder (the
/// text every typed Get, Update and Delete looks up), <c>Keys.Extract*Components</c> and the <c>[Extracted]</c> read all
/// agree on it. These tests need no DynamoDB; <see cref="CanonicalKeyTextRoundTripIntegrationTests"/> covers the round
/// trip. Every test runs under en-US, de-DE, en-GB, sv-SE (non-ASCII minus sign), th-TH (Buddhist calendar) and fi-FI
/// (<c>.</c> time separator); the DateTime cases also run under ar-SA and fa-IR (other calendars).
///
/// Canonical text per type: <c>DateTime</c> <c>yyyy-MM-ddTHH:mm:ss.fffZ</c> (clock time, no conversion),
/// <c>DateTimeOffset</c> the same format of the UTC instant, <c>DateOnly</c> <c>yyyy-MM-dd</c>, <c>TimeOnly</c>
/// <c>HH:mm:ss.fffffff</c>, numbers <c>ToString(InvariantCulture)</c>. The case tables are generated (see
/// <c>CanonicalKeyTextConsistencyTests.Cases.cs</c>).
/// </summary>
[Trait("Category", "Unit")]
[Trait("Feature", "CanonicalKeyText")]
public partial class CanonicalKeyTextConsistencyTests
{
    // Properties and not fields: the field initializers of the generated partial file run in an undefined order relative to this file.
    internal static string[] BaseCultures => new[] { "en-US", "de-DE", "en-GB", "sv-SE", "th-TH", "fi-FI" };
    internal static string[] DateTimeCultures => new[] { "en-US", "de-DE", "en-GB", "sv-SE", "th-TH", "fi-FI", "ar-SA", "fa-IR" };

    /// <summary>One key of one entity: the stored text, the lookup text, the canonical text and the reads (null for a key that cannot be read back).</summary>
    internal sealed record KeyCase(
        string Name,
        string[] Cultures,
        Func<string> MapperText,
        Func<string> BuilderText,
        string Canonical,
        Func<string, string>? ExtractComponents,
        Func<string>? HydratedComponents,
        string? ExpectedComponents);

    /// <summary>A key text written by an older version under a culture, as the text of one key, and how to read it with the library.</summary>
    internal sealed record OldTextCase(
        string Name,
        Func<object> ExtractOld,
        Func<object> HydrateOld,
        string KeyAttribute,
        string OldKeyText);

    // The components come back as text: an instant, a day number or a tick count identifies the value exactly and does
    // not depend on the culture that formats the assertion message.
    private static string Show(DateTime v) => v.Ticks.ToString(CultureInfo.InvariantCulture);
    private static string Show(DateTimeOffset v) => $"{v.UtcTicks.ToString(CultureInfo.InvariantCulture)}@{v.Offset.ToString("c", CultureInfo.InvariantCulture)}";
    private static string Show(DateOnly v) => v.DayNumber.ToString(CultureInfo.InvariantCulture);
    private static string Show(TimeOnly v) => v.Ticks.ToString(CultureInfo.InvariantCulture);
    // 1234.50m and 1234.5m are the same number
    private static string Show(decimal v) => v.ToString("G29", CultureInfo.InvariantCulture);
    private static string Show(double v) => v.ToString("R", CultureInfo.InvariantCulture);
    private static string Show(float v) => v.ToString("R", CultureInfo.InvariantCulture);
    private static string Show(int v) => v.ToString(CultureInfo.InvariantCulture);
    private static string Show(long v) => v.ToString(CultureInfo.InvariantCulture);

    // A DateTimeOffset key identifies an instant: it reads back as the same instant at offset +00:00.
    private static string Expect(DateTimeOffset v) => Show(v.ToUniversalTime());
    private static string Expect(DateTime v) => Show(v);
    private static string Expect(DateOnly v) => Show(v);
    private static string Expect(TimeOnly v) => Show(v);
    private static string Expect(decimal v) => Show(v);
    private static string Expect(double v) => Show(v);
    private static string Expect(float v) => Show(v);
    private static string Expect(int v) => Show(v);
    private static string Expect(long v) => Show(v);

    private static Dictionary<string, AttributeValue> WithKey(Dictionary<string, AttributeValue> item, string attribute, string text)
    {
        item[attribute] = new AttributeValue { S = text };
        return item;
    }

    private static KeyCase Find(string name) => Cases.Single(c => c.Name == name);
    private static OldTextCase FindOld(string name) => OldTextCases.Single(c => c.Name == name);

    public static IEnumerable<object[]> AllCases() =>
        from c in Cases
        from culture in c.Cultures
        select new object[] { culture, c.Name };

    public static IEnumerable<object[]> ReadCases() =>
        from c in Cases
        where c.ExtractComponents != null
        from culture in c.Cultures
        select new object[] { culture, c.Name };

    public static IEnumerable<object[]> OldCases() =>
        from c in OldTextCases
        from culture in (c.Name.StartsWith("DateTime.", StringComparison.Ordinal) ? DateTimeCultures : BaseCultures)
        select new object[] { culture, c.Name };

    // Proves: the text the mapper stores for the key is the text Keys.Pk/Sk builds for the lookup.
    [Theory]
    [MemberData(nameof(AllCases))]
    public void MapperTextEqualsBuilderText(string culture, string caseName)
    {
        using var _ = new CurrentCultureScope(culture);
        var key = Find(caseName);

        key.MapperText().Should().Be(key.BuilderText());
    }

    // Proves: the stored text is the canonical text and does not depend on the culture.
    [Theory]
    [MemberData(nameof(AllCases))]
    public void MapperTextIsTheCanonicalText(string culture, string caseName)
    {
        using var _ = new CurrentCultureScope(culture);
        var key = Find(caseName);

        key.MapperText().Should().Be(key.Canonical);
    }

    // Proves: the lookup text from Keys.Pk/Sk is the canonical text and does not depend on the culture.
    [Theory]
    [MemberData(nameof(AllCases))]
    public void BuilderTextIsTheCanonicalText(string culture, string caseName)
    {
        using var _ = new CurrentCultureScope(culture);
        var key = Find(caseName);

        key.BuilderText().Should().Be(key.Canonical);
    }

    // Proves: Keys.Extract*Components returns the original values from the text the mapper stored (DateTimeOffset: the
    // same instant at offset +00:00). DateOnly and TimeOnly have no arm in the extraction today (issue #295).
    [Theory]
    [MemberData(nameof(ReadCases))]
    public void ExtractComponentsReadsTheMapperText(string culture, string caseName)
    {
        using var _ = new CurrentCultureScope(culture);
        var key = Find(caseName);

        key.ExtractComponents!(key.MapperText()).Should().Be(key.ExpectedComponents);
    }

    // Proves: Keys.Extract*Components reads the canonical text itself, written under no culture at all.
    [Theory]
    [MemberData(nameof(ReadCases))]
    public void ExtractComponentsReadsTheCanonicalText(string culture, string caseName)
    {
        using var _ = new CurrentCultureScope(culture);
        var key = Find(caseName);

        key.ExtractComponents!(key.Canonical).Should().Be(key.ExpectedComponents);
    }

    // Proves: the [Extracted] properties of an entity read back from its own stored item hold the original values.
    [Theory]
    [MemberData(nameof(ReadCases))]
    public void ExtractedPropertiesReadBackTheOriginalValues(string culture, string caseName)
    {
        using var _ = new CurrentCultureScope(culture);
        var key = Find(caseName);

        key.HydratedComponents!().Should().Be(key.ExpectedComponents);
    }

    // Proves: text that an older version wrote under a culture (hard switch, no read fallback) is rejected by
    // Keys.Extract*Components with the normal parse error, under every culture, and is never read as another value.
    [Theory]
    [MemberData(nameof(OldCases))]
    public void ExtractComponentsRejectsOldCultureText(string culture, string caseName)
    {
        using var _ = new CurrentCultureScope(culture);
        var old = FindOld(caseName);

        var act = () => old.ExtractOld();

        act.Should().Throw<FormatException>($"'{old.OldKeyText}' is not the canonical text and must not be read as another value");
    }

    // Proves: the same for the [Extracted] read of the mapper.
    [Theory]
    [MemberData(nameof(OldCases))]
    public void ExtractedPropertyReadRejectsOldCultureText(string culture, string caseName)
    {
        using var _ = new CurrentCultureScope(culture);
        var old = FindOld(caseName);

        var act = () => old.HydrateOld();

        act.Should().Throw<FormatException>($"'{old.OldKeyText}' is not the canonical text and must not be read as another value");
    }
}
