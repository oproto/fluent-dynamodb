using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// GitHub issue #326: for a computed key that uses a <c>Format</c>, the entity mapper (the text stored on Put) and the
/// generated <c>Keys.Pk/Sk</c> builder (the text every typed Get, Update and Delete looks up) must write the same
/// text. These tests need no DynamoDB; <see cref="ComputedKeyTextRoundTripIntegrationTests"/> covers the round trip.
/// Every test runs under en-US, de-DE and en-GB.
///
/// Cases whose text already agrees (string, int, the Separator form, decimal outside de-DE) pin the text that must
/// stay byte-identical. DateTime in the <c>Format</c> forms without a specifier (fmt) and with a mixed specifier
/// (fmtmix) is the bug: the mapper adopts the builder text <c>yyyy-MM-ddTHH:mm:ss.fffZ</c>. The de-DE decimal texts
/// are culture-bound and are pinned as they are today; changing them is a separate breaking change.
/// </summary>
[Trait("Category", "Unit")]
[Trait("Feature", "ComputedKeyText")]
public class ComputedKeyTextConsistencyTests
{
    private static readonly DateTime Day = new(2024, 12, 25, 14, 30, 45, 123, DateTimeKind.Utc);
    // 4 March: day and month swap to 3 April when the text is read in the wrong order.
    private static readonly DateTime InvoiceDate = new(2024, 3, 4, 9, 5, 6, 7, DateTimeKind.Utc);
    private const string DayText = "2024-12-25T14:30:45.123Z";
    private const string InvoiceDateText = "2024-03-04T09:05:06.007Z";
    private const string Marker = "alpha";

    private static readonly string[] CultureNames = { "en-US", "de-DE", "en-GB" };

    /// <summary>One computed key of one entity: how to get the stored text, the lookup text and the components back.</summary>
    private sealed record KeyCase(
        string Name,
        Func<string> MapperText,
        Func<string> BuilderText,
        Func<string, string> ExpectedText,
        bool PinBuilderText,
        Func<string, string> ExtractComponents,
        Func<string> HydratedComponents,
        string ExpectedComponents,
        string[] CulturesThatRead);

    private static string Of(DateTime date, string other) => $"{date.Ticks}|{other}";
    private static string Of(decimal value, string other) => $"{value.ToString(System.Globalization.CultureInfo.InvariantCulture)}|{other}";

    private static KeyTextDateTimeAItem NewA() => new() { Day = Day, Marker = Marker, InvoiceDate = InvoiceDate, LineNumber = 7 };
    private static KeyTextDateTimeBItem NewB() => new() { Day = Day, Marker = Marker, InvoiceDate = InvoiceDate, LineNumber = 7 };
    private static KeyTextDateTimeSeparatorItem NewSeparator() => new() { Day = Day, Marker = Marker, InvoiceDate = InvoiceDate, LineNumber = 7 };
    private static KeyTextInvariantItem NewInvariant() => new() { Count = 1234567, Marker = Marker, Label = "beta", Seq = 7 };
    private static KeyTextDecimalItem NewDecimal() => new() { Amount = 1234.5m, Seq = 7, Price = 99.25m, Marker = Marker };

    private static readonly KeyCase[] Cases =
    {
        // DateTime, Format without a specifier on the partition key (fmt). Broken today.
        new("DateTimeA.Pk.Fmt",
            () => KeyTextDateTimeAItem.ToDynamoDb(NewA())["pk"].S,
            () => KeyTextDateTimeAItem.Keys.Pk(Day, Marker),
            _ => $"G#{DayText}#M#{Marker}",
            true,
            text => { var c = KeyTextDateTimeAItem.Keys.ExtractPkComponents(text); return Of(c.Day, c.Marker); },
            () => { var e = KeyTextDateTimeAItem.FromDynamoDb<KeyTextDateTimeAItem>(KeyTextDateTimeAItem.ToDynamoDb(NewA())); return Of(e.Day, e.Marker); },
            Of(Day, Marker),
            CultureNames),

        // DateTime, Format with a specifier on another placeholder on the sort key (fmtmix). Broken today.
        new("DateTimeA.Sk.FmtMix",
            () => KeyTextDateTimeAItem.ToDynamoDb(NewA())["sk"].S,
            () => KeyTextDateTimeAItem.Keys.Sk(InvoiceDate, 7),
            _ => $"INVOICE#{InvoiceDateText}#LINE#0007",
            true,
            text => { var c = KeyTextDateTimeAItem.Keys.ExtractSkComponents(text); return Of(c.InvoiceDate, c.LineNumber.ToString()); },
            () => { var e = KeyTextDateTimeAItem.FromDynamoDb<KeyTextDateTimeAItem>(KeyTextDateTimeAItem.ToDynamoDb(NewA())); return Of(e.InvoiceDate, e.LineNumber.ToString()); },
            Of(InvoiceDate, "7"),
            CultureNames),

        // The same two forms with the key roles swapped, so the sort block and the partition block both carry each form.
        new("DateTimeB.Pk.FmtMix",
            () => KeyTextDateTimeBItem.ToDynamoDb(NewB())["pk"].S,
            () => KeyTextDateTimeBItem.Keys.Pk(InvoiceDate, 7),
            _ => $"INVOICE#{InvoiceDateText}#LINE#0007",
            true,
            text => { var c = KeyTextDateTimeBItem.Keys.ExtractPkComponents(text); return Of(c.InvoiceDate, c.LineNumber.ToString()); },
            () => { var e = KeyTextDateTimeBItem.FromDynamoDb<KeyTextDateTimeBItem>(KeyTextDateTimeBItem.ToDynamoDb(NewB())); return Of(e.InvoiceDate, e.LineNumber.ToString()); },
            Of(InvoiceDate, "7"),
            CultureNames),

        new("DateTimeB.Sk.Fmt",
            () => KeyTextDateTimeBItem.ToDynamoDb(NewB())["sk"].S,
            () => KeyTextDateTimeBItem.Keys.Sk(Day, Marker),
            _ => $"G#{DayText}#M#{Marker}",
            true,
            text => { var c = KeyTextDateTimeBItem.Keys.ExtractSkComponents(text); return Of(c.Day, c.Marker); },
            () => { var e = KeyTextDateTimeBItem.FromDynamoDb<KeyTextDateTimeBItem>(KeyTextDateTimeBItem.ToDynamoDb(NewB())); return Of(e.Day, e.Marker); },
            Of(Day, Marker),
            CultureNames),

        // DateTime in the Separator form. Already identical on both sides.
        new("DateTimeSeparator.Pk",
            () => KeyTextDateTimeSeparatorItem.ToDynamoDb(NewSeparator())["pk"].S,
            () => KeyTextDateTimeSeparatorItem.Keys.Pk(Day, Marker),
            _ => $"{DayText}#{Marker}",
            true,
            text => { var c = KeyTextDateTimeSeparatorItem.Keys.ExtractPkComponents(text); return Of(c.Day, c.Marker); },
            () => { var e = KeyTextDateTimeSeparatorItem.FromDynamoDb<KeyTextDateTimeSeparatorItem>(KeyTextDateTimeSeparatorItem.ToDynamoDb(NewSeparator())); return Of(e.Day, e.Marker); },
            Of(Day, Marker),
            CultureNames),

        new("DateTimeSeparator.Sk",
            () => KeyTextDateTimeSeparatorItem.ToDynamoDb(NewSeparator())["sk"].S,
            () => KeyTextDateTimeSeparatorItem.Keys.Sk(InvoiceDate, 7),
            _ => $"{InvoiceDateText}#7",
            true,
            text => { var c = KeyTextDateTimeSeparatorItem.Keys.ExtractSkComponents(text); return Of(c.InvoiceDate, c.LineNumber.ToString()); },
            () => { var e = KeyTextDateTimeSeparatorItem.FromDynamoDb<KeyTextDateTimeSeparatorItem>(KeyTextDateTimeSeparatorItem.ToDynamoDb(NewSeparator())); return Of(e.InvoiceDate, e.LineNumber.ToString()); },
            Of(InvoiceDate, "7"),
            CultureNames),

        // int and string. Identical on both sides in every culture.
        new("Invariant.Pk.Fmt",
            () => KeyTextInvariantItem.ToDynamoDb(NewInvariant())["pk"].S,
            () => KeyTextInvariantItem.Keys.Pk(1234567, Marker),
            _ => $"G#1234567#M#{Marker}",
            true,
            text => { var c = KeyTextInvariantItem.Keys.ExtractPkComponents(text); return $"{c.Count}|{c.Marker}"; },
            () => { var e = KeyTextInvariantItem.FromDynamoDb<KeyTextInvariantItem>(KeyTextInvariantItem.ToDynamoDb(NewInvariant())); return $"{e.Count}|{e.Marker}"; },
            $"1234567|{Marker}",
            CultureNames),

        new("Invariant.Sk.FmtMix",
            () => KeyTextInvariantItem.ToDynamoDb(NewInvariant())["sk"].S,
            () => KeyTextInvariantItem.Keys.Sk("beta", 7),
            _ => "H#beta#N#0007",
            true,
            text => { var c = KeyTextInvariantItem.Keys.ExtractSkComponents(text); return $"{c.Label}|{c.Seq}"; },
            () => { var e = KeyTextInvariantItem.FromDynamoDb<KeyTextInvariantItem>(KeyTextInvariantItem.ToDynamoDb(NewInvariant())); return $"{e.Label}|{e.Seq}"; },
            "beta|7",
            CultureNames),

        // decimal, Format with a mixed specifier. The mapper already stores invariant text in every culture, which
        // stays as it is. The builder writes the current culture's text for the unspecified placeholder, so it differs
        // in de-DE (1234,5). Reading that invariant text in de-DE returns a different number and is not part of this
        // change, so the read tests skip de-DE.
        new("Decimal.Pk.FmtMix",
            () => KeyTextDecimalItem.ToDynamoDb(NewDecimal())["pk"].S,
            () => KeyTextDecimalItem.Keys.Pk(1234.5m, 7),
            _ => "G#1234.5#N#0007",
            false,
            text => { var c = KeyTextDecimalItem.Keys.ExtractPkComponents(text); return Of(c.Amount, c.Seq.ToString()); },
            () => { var e = KeyTextDecimalItem.FromDynamoDb<KeyTextDecimalItem>(KeyTextDecimalItem.ToDynamoDb(NewDecimal())); return Of(e.Amount, e.Seq.ToString()); },
            Of(1234.5m, "7"),
            new[] { "en-US", "en-GB" }),

        // decimal, Format without a specifier. Both sides write the current culture's text, so de-DE stays 99,25.
        // Pinned as it is: moving to one invariant text is a separate breaking change.
        new("Decimal.Sk.Fmt",
            () => KeyTextDecimalItem.ToDynamoDb(NewDecimal())["sk"].S,
            () => KeyTextDecimalItem.Keys.Sk(99.25m, Marker),
            culture => culture == "de-DE" ? $"H#99,25#M#{Marker}" : $"H#99.25#M#{Marker}",
            true,
            text => { var c = KeyTextDecimalItem.Keys.ExtractSkComponents(text); return Of(c.Price, c.Marker); },
            () => { var e = KeyTextDecimalItem.FromDynamoDb<KeyTextDecimalItem>(KeyTextDecimalItem.ToDynamoDb(NewDecimal())); return Of(e.Price, e.Marker); },
            Of(99.25m, Marker),
            CultureNames),
    };

    private static KeyCase Find(string name) => Cases.Single(c => c.Name == name);

    public static IEnumerable<object[]> AllCases() =>
        from culture in CultureNames
        from c in Cases
        select new object[] { culture, c.Name };

    public static IEnumerable<object[]> BuilderPinnedCases() =>
        from culture in CultureNames
        from c in Cases
        where c.PinBuilderText
        select new object[] { culture, c.Name };

    public static IEnumerable<object[]> ReadCases() =>
        from c in Cases
        from culture in c.CulturesThatRead
        select new object[] { culture, c.Name };

    // Proves: the text the mapper stores for the key is the text Keys.Pk/Sk builds for the lookup. Fails for DateTime
    // fmt and fmtmix in every culture and for decimal fmtmix in de-DE.
    [Theory]
    [MemberData(nameof(AllCases))]
    public void MapperTextEqualsBuilderText(string culture, string caseName)
    {
        using var _ = new CurrentCultureScope(culture);
        var key = Find(caseName);

        key.MapperText().Should().Be(key.BuilderText());
    }

    // Proves: the stored text is the documented one. DateTime fmt and fmtmix adopt the builder text, every other cell
    // keeps the text it writes today.
    [Theory]
    [MemberData(nameof(AllCases))]
    public void MapperTextIsTheStoredText(string culture, string caseName)
    {
        using var _ = new CurrentCultureScope(culture);
        var key = Find(caseName);

        key.MapperText().Should().Be(key.ExpectedText(culture));
    }

    // Proves: the lookup text from Keys.Pk/Sk does not change. Passes before and after the fix.
    [Theory]
    [MemberData(nameof(BuilderPinnedCases))]
    public void BuilderTextIsTheLookupText(string culture, string caseName)
    {
        using var _ = new CurrentCultureScope(culture);
        var key = Find(caseName);

        key.BuilderText().Should().Be(key.ExpectedText(culture));
    }

    // Proves: Keys.Extract*Components returns the original values from the text the mapper stored. Before the fix the
    // DateTime fmt text has no milliseconds, and the fmtmix text is read in the wrong order in de-DE and en-GB.
    [Theory]
    [MemberData(nameof(ReadCases))]
    public void ExtractComponentsReadsTheMapperText(string culture, string caseName)
    {
        using var _ = new CurrentCultureScope(culture);
        var key = Find(caseName);

        key.ExtractComponents(key.MapperText()).Should().Be(key.ExpectedComponents);
    }

    // Proves: the [Extracted] properties of an entity read back from its own stored item hold the original values.
    [Theory]
    [MemberData(nameof(ReadCases))]
    public void ExtractedPropertiesReadBackTheOriginalValues(string culture, string caseName)
    {
        using var _ = new CurrentCultureScope(culture);
        var key = Find(caseName);

        key.HydratedComponents().Should().Be(key.ExpectedComponents);
    }
}
