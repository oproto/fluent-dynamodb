using System.Globalization;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// GitHub issues #295 and #304: a date or time component of a computed key with a format specifier is written with
/// that specifier and read back with the same specifier (<c>ParseExact</c>, invariant culture). 5 December 2024 in a
/// day-first specifier (<c>05.12.2024</c>) must come back as 5 December, never as 12 May, from
/// <c>Keys.Extract*Components</c>, from the <c>[Extracted]</c> read of the mapper and from a typed read through
/// DynamoDB Local, whatever culture is current. The days of the month are 12 or less on purpose, because a
/// month-first read of such a text succeeds and returns another date. The integer test covers the types that the key
/// text reader treated as enums.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "CanonicalKeyText")]
public class CanonicalKeyTextSpecifierTests : IntegrationTestBase
{
    private static readonly string[] Cultures = { "en-US", "de-DE", "en-GB", "sv-SE" };

    private static readonly DateOnly Day = new(2024, 12, 5);
    private static readonly DateTime Stamp = new(2024, 12, 5, 14, 30, 0, DateTimeKind.Utc);
    private static readonly DateTimeOffset StampOffset = new(2024, 12, 5, 14, 30, 0, TimeSpan.FromHours(-6));
    private static readonly TimeOnly Clock = new(9, 5);

    public CanonicalKeyTextSpecifierTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    /// <summary>One key: the stored text, the lookup text, the expected text, the reads and a typed read through DynamoDB Local.</summary>
    private sealed record SpecCase(
        string Name,
        string ExpectedSk,
        Func<string> StoredSk,
        Func<string> BuilderSk,
        Func<string, string> Extract,
        Func<string> Hydrate,
        string ExpectedComponents,
        Func<Task> CreateTable,
        Func<Task> Put,
        Func<string, Task<string?>> GetShown);

    // The components come back as text, so that a mismatch shows the value and the culture of the assertion message plays no part.
    private static string Show(DateOnly v) => v.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Show(DateTime v) => v.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
    private static string Show(DateTimeOffset v) => v.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
    private static string Show(TimeOnly v) => v.ToString("HH:mm:ss", CultureInfo.InvariantCulture);

    public static IEnumerable<object[]> AllCases() =>
        from culture in Cultures
        from name in new[] { "DayFirst", "Compact", "Stamp", "Offset", "Clock" }
        select new object[] { culture, name };

    public static IEnumerable<object[]> IntegerCultures() => Cultures.Select(c => new object[] { c });

    private SpecCase Resolve(string name)
    {
        switch (name)
        {
            case "DayFirst":
            {
                var table = new KeyTextSpecDayFirstTable(DynamoDb, TableName, options: null);
                var entity = new KeyTextSpecDayFirstItem { Pk = "p", Day = Day, Seq = 7, Note = "stored" };
                return new SpecCase(name, "D#05.12.2024#7",
                    () => KeyTextSpecDayFirstItem.ToDynamoDb(entity)["sk"].S,
                    () => KeyTextSpecDayFirstItem.Keys.Sk(Day, 7),
                    text => { var c = KeyTextSpecDayFirstItem.Keys.ExtractSkComponents(text); return $"{Show(c.Day)}|{c.Seq}"; },
                    () => { var e = KeyTextSpecDayFirstItem.FromDynamoDb<KeyTextSpecDayFirstItem>(KeyTextSpecDayFirstItem.ToDynamoDb(entity)); return $"{Show(e.Day)}|{e.Seq}"; },
                    "2024-12-05|7",
                    () => CreateTableAsync<KeyTextSpecDayFirstItem>(),
                    () => table.KeyTextSpecDayFirstItems.PutAsync(entity),
                    async sk => { var e = await table.Get<KeyTextSpecDayFirstItem>().WithKey("pk", "p", "sk", sk).GetItemAsync(); return e == null ? null : $"{Show(e.Day)}|{e.Seq}"; });
            }
            case "Compact":
            {
                var table = new KeyTextSpecCompactTable(DynamoDb, TableName, options: null);
                var entity = new KeyTextSpecCompactItem { Pk = "p", Day = Day, Seq = 7, Note = "stored" };
                return new SpecCase(name, "C#20241205#7",
                    () => KeyTextSpecCompactItem.ToDynamoDb(entity)["sk"].S,
                    () => KeyTextSpecCompactItem.Keys.Sk(Day, 7),
                    text => { var c = KeyTextSpecCompactItem.Keys.ExtractSkComponents(text); return $"{Show(c.Day)}|{c.Seq}"; },
                    () => { var e = KeyTextSpecCompactItem.FromDynamoDb<KeyTextSpecCompactItem>(KeyTextSpecCompactItem.ToDynamoDb(entity)); return $"{Show(e.Day)}|{e.Seq}"; },
                    "2024-12-05|7",
                    () => CreateTableAsync<KeyTextSpecCompactItem>(),
                    () => table.KeyTextSpecCompactItems.PutAsync(entity),
                    async sk => { var e = await table.Get<KeyTextSpecCompactItem>().WithKey("pk", "p", "sk", sk).GetItemAsync(); return e == null ? null : $"{Show(e.Day)}|{e.Seq}"; });
            }
            case "Stamp":
            {
                var table = new KeyTextSpecStampTable(DynamoDb, TableName, options: null);
                var entity = new KeyTextSpecStampItem { Pk = "p", Stamp = Stamp, Seq = 7, Note = "stored" };
                return new SpecCase(name, "T#05/12/2024 14:30#7",
                    () => KeyTextSpecStampItem.ToDynamoDb(entity)["sk"].S,
                    () => KeyTextSpecStampItem.Keys.Sk(Stamp, 7),
                    text => { var c = KeyTextSpecStampItem.Keys.ExtractSkComponents(text); return $"{Show(c.Stamp)}|{c.Seq}"; },
                    () => { var e = KeyTextSpecStampItem.FromDynamoDb<KeyTextSpecStampItem>(KeyTextSpecStampItem.ToDynamoDb(entity)); return $"{Show(e.Stamp)}|{e.Seq}"; },
                    "2024-12-05T14:30:00|7",
                    () => CreateTableAsync<KeyTextSpecStampItem>(),
                    () => table.KeyTextSpecStampItems.PutAsync(entity),
                    async sk => { var e = await table.Get<KeyTextSpecStampItem>().WithKey("pk", "p", "sk", sk).GetItemAsync(); return e == null ? null : $"{Show(e.Stamp)}|{e.Seq}"; });
            }
            case "Offset":
            {
                var table = new KeyTextSpecOffsetTable(DynamoDb, TableName, options: null);
                var entity = new KeyTextSpecOffsetItem { Pk = "p", Stamp = StampOffset, Seq = 7, Note = "stored" };
                return new SpecCase(name, "O#05/12/2024 14:30 -06:00#7",
                    () => KeyTextSpecOffsetItem.ToDynamoDb(entity)["sk"].S,
                    () => KeyTextSpecOffsetItem.Keys.Sk(StampOffset, 7),
                    text => { var c = KeyTextSpecOffsetItem.Keys.ExtractSkComponents(text); return $"{Show(c.Stamp)}|{c.Seq}"; },
                    () => { var e = KeyTextSpecOffsetItem.FromDynamoDb<KeyTextSpecOffsetItem>(KeyTextSpecOffsetItem.ToDynamoDb(entity)); return $"{Show(e.Stamp)}|{e.Seq}"; },
                    "2024-12-05T14:30:00-06:00|7",
                    () => CreateTableAsync<KeyTextSpecOffsetItem>(),
                    () => table.KeyTextSpecOffsetItems.PutAsync(entity),
                    async sk => { var e = await table.Get<KeyTextSpecOffsetItem>().WithKey("pk", "p", "sk", sk).GetItemAsync(); return e == null ? null : $"{Show(e.Stamp)}|{e.Seq}"; });
            }
            case "Clock":
            {
                var table = new KeyTextSpecClockTable(DynamoDb, TableName, options: null);
                var entity = new KeyTextSpecClockItem { Pk = "p", Clock = Clock, Seq = 7, Note = "stored" };
                return new SpecCase(name, "K#0905#7",
                    () => KeyTextSpecClockItem.ToDynamoDb(entity)["sk"].S,
                    () => KeyTextSpecClockItem.Keys.Sk(Clock, 7),
                    text => { var c = KeyTextSpecClockItem.Keys.ExtractSkComponents(text); return $"{Show(c.Clock)}|{c.Seq}"; },
                    () => { var e = KeyTextSpecClockItem.FromDynamoDb<KeyTextSpecClockItem>(KeyTextSpecClockItem.ToDynamoDb(entity)); return $"{Show(e.Clock)}|{e.Seq}"; },
                    "09:05:00|7",
                    () => CreateTableAsync<KeyTextSpecClockItem>(),
                    () => table.KeyTextSpecClockItems.PutAsync(entity),
                    async sk => { var e = await table.Get<KeyTextSpecClockItem>().WithKey("pk", "p", "sk", sk).GetItemAsync(); return e == null ? null : $"{Show(e.Clock)}|{e.Seq}"; });
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(name), name, null);
        }
    }

    // Proves: the text written for a specifier is the specifier's text, the same in every culture, and equal to the lookup text of Keys.Sk.
    [Theory]
    [MemberData(nameof(AllCases))]
    public void WrittenTextIsTheSpecifierTextInEveryCulture(string culture, string name)
    {
        using var _ = new CurrentCultureScope(culture);
        var c = Resolve(name);
        c.StoredSk().Should().Be(c.ExpectedSk);
        c.BuilderSk().Should().Be(c.ExpectedSk);
    }

    // Proves: Keys.Extract*Components reads the text back with the specifier, to the day that was written (never 12 May for 5 December).
    [Theory]
    [MemberData(nameof(AllCases))]
    public void ExtractComponentsReadsTheValueThatWasWritten(string culture, string name)
    {
        using var _ = new CurrentCultureScope(culture);
        var c = Resolve(name);
        c.Extract(c.StoredSk()).Should().Be(c.ExpectedComponents);
    }

    // Proves: the [Extracted] read of the mapper agrees with Keys.Extract*Components.
    [Theory]
    [MemberData(nameof(AllCases))]
    public void ExtractedPropertiesReadTheValueThatWasWritten(string culture, string name)
    {
        using var _ = new CurrentCultureScope(culture);
        var c = Resolve(name);
        c.Hydrate().Should().Be(c.ExpectedComponents);
    }

    // Proves: through DynamoDB Local, the item that Put wrote is found by the lookup text and reads back the value that was written.
    [Theory]
    [MemberData(nameof(AllCases))]
    public async Task ItemReadsBackTheValueThatWasWritten(string culture, string name)
    {
        using var _ = new CurrentCultureScope(culture);
        var c = Resolve(name);
        await c.CreateTable();
        await c.Put();
        var stored = (await DynamoDb.ScanAsync(new ScanRequest { TableName = TableName })).Items.Should().ContainSingle().Subject;
        stored["sk"].S.Should().Be(c.ExpectedSk);
        (await c.GetShown(c.BuilderSk())).Should().Be(c.ExpectedComponents);
    }

    // Proves: a text that does not match the specifier is rejected with a FormatException and never read as another value.
    [Theory]
    [MemberData(nameof(IntegerCultures))]
    public void TextThatDoesNotMatchTheSpecifierIsRejected(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        // A month-first text where the specifier is day-first: 25 is not a month.
        var act = () => KeyTextSpecDayFirstItem.Keys.ExtractSkComponents("D#12/25/2024#7");
        act.Should().Throw<FormatException>();
        var compact = () => KeyTextSpecCompactItem.Keys.ExtractSkComponents("C#2024-12-05#7");
        compact.Should().Throw<FormatException>();
    }

    // Proves: short, ushort, uint, ulong, byte and sbyte components were read as enums and threw for every value. They read back now.
    [Theory]
    [MemberData(nameof(IntegerCultures))]
    public void OtherIntegerTypesReadBack(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        var entity = new KeyTextSpecIntegersItem
        {
            Pk = "p", A = -1234, B = 65535, C = 4000000000u, D = 18446744073709551615ul, E = 255, F = -128, Note = "stored"
        };
        var sk = KeyTextSpecIntegersItem.ToDynamoDb(entity)["sk"].S;
        sk.Should().Be("N#-1234#65535#4000000000#18446744073709551615#255#-128");
        KeyTextSpecIntegersItem.Keys.Sk(entity.A, entity.B, entity.C, entity.D, entity.E, entity.F).Should().Be(sk);
        var c = KeyTextSpecIntegersItem.Keys.ExtractSkComponents(sk);
        (c.A, c.B, c.C, c.D, c.E, c.F).Should().Be((entity.A, entity.B, entity.C, entity.D, entity.E, entity.F));
        var e = KeyTextSpecIntegersItem.FromDynamoDb<KeyTextSpecIntegersItem>(KeyTextSpecIntegersItem.ToDynamoDb(entity));
        (e.A, e.B, e.C, e.D, e.E, e.F).Should().Be((entity.A, entity.B, entity.C, entity.D, entity.E, entity.F));
    }
}
