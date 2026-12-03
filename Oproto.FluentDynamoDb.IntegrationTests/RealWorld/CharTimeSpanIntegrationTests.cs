using System.Globalization;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// End-to-end proof of GitHub issue #285: <see cref="char"/> and <see cref="TimeSpan"/> properties (scalar,
/// nullable and in lists) round-trip, a char filter matches, and a TimeSpan sorts and compares in time order for
/// range filters and sort-key queries, including negative, zero, one-tick and multi-day values. A char is stored
/// as a one-character string, a TimeSpan as its tick count (N). Every test runs under de-DE, whose number and
/// date formats differ from the invariant culture. Runs against DynamoDB Local.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "CharTimeSpan")]
public class CharTimeSpanIntegrationTests : IntegrationTestBase
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    private CharTimeSpanE2eTable _table = null!;

    public CharTimeSpanIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await CharTimeSpanE2eTable.CreateTableAsync(DynamoDb, TableName,
            new TableCreationOptions { WaitForActive = true });
        _table = new CharTimeSpanE2eTable(DynamoDb, TableName, options: null);
    }

    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    // Time spans that cover the orderings a text form gets wrong: negative with days and ticks, minus one tick,
    // zero, one tick, minutes, one, two, ten and twenty-five days, and the extremes. Deliberately unsorted.
    private static readonly TimeSpan[] Spans =
    {
        TimeSpan.FromDays(10),
        TimeSpan.Zero,
        TimeSpan.FromTicks(1),
        TimeSpan.MaxValue,
        -(TimeSpan.FromDays(2) + TimeSpan.FromHours(3) + TimeSpan.FromTicks(7)),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromDays(2),
        TimeSpan.FromTicks(-1),
        TimeSpan.MinValue,
        TimeSpan.FromDays(25),
        -TimeSpan.FromDays(1),
        TimeSpan.FromDays(1),
    };

    private static readonly char[] Chars = { 'x', 'a', 'z', '\0', ' ', 'ä', '#', '\uFFFF', 'M', '5', 'b', 'y' };

    private static IDisposable UseCulture(CultureInfo culture) => new CultureScope(culture);

    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _culture;
        private readonly CultureInfo _uiCulture;

        public CultureScope(CultureInfo culture)
        {
            _culture = CultureInfo.CurrentCulture;
            _uiCulture = CultureInfo.CurrentUICulture;
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }

        public void Dispose()
        {
            CultureInfo.CurrentCulture = _culture;
            CultureInfo.CurrentUICulture = _uiCulture;
        }
    }

    // One item per span: the sort key, Ts and the nullable TsN carry the span, the char shapes cycle through Chars.
    private static CharTimeSpanE2eItem[] SeedItems(string pk) => Spans.Select((span, i) => new CharTimeSpanE2eItem
    {
        Pk = pk,
        At = span,
        C = Chars[i % Chars.Length],
        CN = i % 2 == 0 ? Chars[(i + 1) % Chars.Length] : null,
        Ts = span,
        TsN = i % 2 == 0 ? span : null,
    }).ToArray();

    private async Task SeedAsync(string pk)
    {
        foreach (var item in SeedItems(pk))
        {
            await _table.CharTimeSpanE2eItems.Put(item).PutAsync();
        }
    }

    private static TimeSpan[] ExpectedAt(string pk, Func<TimeSpan, bool> predicate) =>
        SeedItems(pk).Select(i => i.At).Where(predicate).OrderBy(t => t.Ticks).ToArray();

    // Proves: every char and TimeSpan shape comes back as written, including null nullables, '\0', space, a
    // negative multi-day span with a tick remainder, one tick, MinValue and MaxValue.
    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public async Task RoundTrip_AllShapes_AndEdgeValues(string cultureName)
    {
        using var _ = UseCulture(CultureInfo.GetCultureInfo(cultureName));
        var negative = -(TimeSpan.FromDays(2) + TimeSpan.FromHours(3) + TimeSpan.FromTicks(7));
        var full = new CharTimeSpanE2eItem
        {
            Pk = "full",
            At = negative,
            C = '\0',
            CN = ' ',
            Ts = TimeSpan.MinValue,
            TsN = TimeSpan.MaxValue,
            CList = new List<char> { 'a', '\0', ' ', 'ä', '#', '\n', '\uFFFF' },
            TsList = new List<TimeSpan> { negative, TimeSpan.Zero, TimeSpan.FromTicks(1), TimeSpan.FromTicks(-1), TimeSpan.FromDays(25), TimeSpan.MinValue, TimeSpan.MaxValue },
        };
        var sparse = new CharTimeSpanE2eItem
        {
            Pk = "sparse",
            At = TimeSpan.Zero,
            C = 'q',
            CN = null,
            Ts = TimeSpan.FromTicks(1),
            TsN = null,
        };
        await _table.CharTimeSpanE2eItems.Put(full).PutAsync();
        await _table.CharTimeSpanE2eItems.Put(sparse).PutAsync();

        var loadedFull = await _table.CharTimeSpanE2eItems.Get("full", negative).GetItemAsync();
        var loadedSparse = await _table.CharTimeSpanE2eItems.Get("sparse", TimeSpan.Zero).GetItemAsync();

        loadedFull.Should().BeEquivalentTo(full, options => options.WithStrictOrdering());
        loadedFull!.At.Ticks.Should().Be(negative.Ticks);
        loadedFull.C.Should().Be('\0');
        loadedFull.CN.Should().Be(' ');
        loadedFull.Ts.Should().Be(TimeSpan.MinValue);
        loadedFull.TsN.Should().Be(TimeSpan.MaxValue);
        loadedSparse.Should().BeEquivalentTo(sparse);
        loadedSparse!.CN.Should().BeNull();
        loadedSparse.TsN.Should().BeNull();
        loadedSparse.CList.Should().BeEmpty();
        loadedSparse.TsList.Should().BeEmpty();
    }

    // Proves the stored form: a char is one S character, a TimeSpan (scalar, nullable, list element, sort key) is
    // N with the invariant tick count, and a null nullable is absent.
    [Fact]
    public async Task StoredForm_IsOneCharacterStringAndInvariantTickNumber()
    {
        using var _ = UseCulture(German);
        var negative = -(TimeSpan.FromDays(2) + TimeSpan.FromTicks(7));
        await _table.CharTimeSpanE2eItems.Put(new CharTimeSpanE2eItem
        {
            Pk = "raw",
            At = negative,
            C = 'ä',
            CN = null,
            Ts = TimeSpan.MaxValue,
            TsN = null,
            CList = new List<char> { 'x', ' ' },
            TsList = new List<TimeSpan> { TimeSpan.MinValue, TimeSpan.FromTicks(1) },
        }).PutAsync();

        var raw = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "raw" },
            ["tk"] = new() { N = negative.Ticks.ToString(CultureInfo.InvariantCulture) },
        })).Item;

        raw.Should().NotBeEmpty("the key built from the tick count addresses the stored item");
        raw["c"].S.Should().Be("ä");
        raw.Should().NotContainKey("cN");
        raw["ts"].N.Should().Be("9223372036854775807");
        raw.Should().NotContainKey("tsN");
        raw["tk"].N.Should().Be("-1728000000007");
        raw["cList"].L.Select(v => v.S).Should().Equal("x", " ");
        raw["tsList"].L.Select(v => v.N).Should().Equal("-9223372036854775808", "1");
    }

    // Proves: a sort-key query over negative, zero, one-tick and multi-day values returns time order, ascending and
    // descending. Written as text, "10.00:00:00" would sort before "2.00:00:00" and "-2.00:00:00" after "-1.00:00:00".
    [Fact]
    public async Task Query_SortKey_ReturnsTimeOrder()
    {
        using var _ = UseCulture(German);
        await SeedAsync("order");

        var ascending = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "order").ToListAsync();
        var descending = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "order").ScanIndexForward(false).ToListAsync();

        var expected = Spans.OrderBy(t => t.Ticks).ToArray();
        ascending.Select(i => i.At).Should().Equal(expected);
        descending.Select(i => i.At).Should().Equal(expected.Reverse());
    }

    // Proves: sort-key conditions >, >=, <, <= and Between select by time across negative, zero and multi-day values.
    [Fact]
    public async Task Query_SortKeyRangeConditions_SelectByTime()
    {
        using var _ = UseCulture(German);
        await SeedAsync("range");
        var minusOneDay = -TimeSpan.FromDays(1);
        var twoDays = TimeSpan.FromDays(2);
        var zero = TimeSpan.Zero;

        var greaterThanMinusOneDay = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "range" && x.At > minusOneDay).ToListAsync();
        var atLeastZero = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "range" && x.At >= zero).ToListAsync();
        var lessThanZero = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "range" && x.At < zero).ToListAsync();
        var atMostTwoDays = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "range" && x.At <= twoDays).ToListAsync();
        var between = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "range" && x.At.Between(minusOneDay, twoDays)).ToListAsync();

        greaterThanMinusOneDay.Select(i => i.At).Should().Equal(ExpectedAt("range", t => t > minusOneDay));
        atLeastZero.Select(i => i.At).Should().Equal(ExpectedAt("range", t => t >= zero));
        lessThanZero.Select(i => i.At).Should().Equal(ExpectedAt("range", t => t < zero));
        atMostTwoDays.Select(i => i.At).Should().Equal(ExpectedAt("range", t => t <= twoDays));
        between.Select(i => i.At).Should().Equal(ExpectedAt("range", t => t >= minusOneDay && t <= twoDays));
        // The expected sets are not trivial.
        between.Should().HaveCountGreaterThan(3).And.HaveCountLessThan(Spans.Length);
        lessThanZero.Should().Contain(i => i.At == TimeSpan.FromTicks(-1));
    }

    // Proves: a non-key TimeSpan attribute filters by time, not by text.
    [Fact]
    public async Task Filter_TimeSpanAttribute_ComparesByTime()
    {
        using var _ = UseCulture(German);
        await SeedAsync("filter");
        var minusOneDay = -TimeSpan.FromDays(1);
        var tenDays = TimeSpan.FromDays(10);
        var fiveMinutes = TimeSpan.FromMinutes(5);

        var greater = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "filter").WithFilter(x => x.Ts > fiveMinutes).ToListAsync();
        var less = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "filter").WithFilter(x => x.Ts < minusOneDay).ToListAsync();
        var between = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "filter").WithFilter(x => x.Ts.Between(minusOneDay, tenDays)).ToListAsync();
        var equal = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "filter").WithFilter(x => x.Ts == fiveMinutes).ToListAsync();
        var nullable = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "filter").WithFilter(x => x.TsN > fiveMinutes).ToListAsync();

        var items = SeedItems("filter");
        greater.Select(i => i.At).Should().BeEquivalentTo(items.Where(i => i.Ts > fiveMinutes).Select(i => i.At));
        less.Select(i => i.At).Should().BeEquivalentTo(items.Where(i => i.Ts < minusOneDay).Select(i => i.At));
        between.Select(i => i.At).Should().BeEquivalentTo(items.Where(i => i.Ts >= minusOneDay && i.Ts <= tenDays).Select(i => i.At));
        equal.Select(i => i.At).Should().Equal(fiveMinutes);
        nullable.Select(i => i.At).Should().BeEquivalentTo(items.Where(i => i.TsN > fiveMinutes).Select(i => i.At));
        nullable.Should().NotBeEmpty();
        less.Should().HaveCountGreaterThan(1);
    }

    // Proves #285: a filter on a char property sends the one-character string (the expression tree widens a char
    // to int, which would send the number 122 and match nothing). Covers '\0', a space and a non-ASCII char.
    [Fact]
    public async Task Filter_CharAttribute_MatchesTheStoredCharacter()
    {
        using var _ = UseCulture(German);
        await SeedAsync("chars");
        var items = SeedItems("chars");

        foreach (var wanted in new[] { 'z', 'a', '\0', ' ', 'ä', '\uFFFF' })
        {
            var captured = wanted;
            var constant = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "chars").WithFilter(x => x.C == captured).ToListAsync();
            constant.Select(i => i.At).Should().BeEquivalentTo(items.Where(i => i.C == wanted).Select(i => i.At),
                $"a filter on char '\\u{(int)wanted:X4}' matches the items that store it");
            constant.Should().NotBeEmpty();
        }

        var literal = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "chars").WithFilter(x => x.C == 'z').ToListAsync();
        var notEqual = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "chars").WithFilter(x => x.C != 'z').ToListAsync();
        var nullable = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "chars").WithFilter(x => x.CN == 'y').ToListAsync();
        var greaterThan = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "chars").WithFilter(x => x.C.CompareTo('m') > 0).ToListAsync();

        literal.Select(i => i.At).Should().BeEquivalentTo(items.Where(i => i.C == 'z').Select(i => i.At));
        notEqual.Select(i => i.At).Should().BeEquivalentTo(items.Where(i => i.C != 'z').Select(i => i.At));
        nullable.Select(i => i.At).Should().BeEquivalentTo(items.Where(i => i.CN == 'y').Select(i => i.At));
        greaterThan.Select(i => i.At).Should().BeEquivalentTo(items.Where(i => i.C.CompareTo('m') > 0).Select(i => i.At));
        notEqual.Should().HaveCount(items.Length - 1);
    }

    // Proves the format-string API converts a TimeSpan and a char the same way as the lambda API.
    [Fact]
    public async Task Filter_FormatString_UsesTheStoredForms()
    {
        using var _ = UseCulture(German);
        await SeedAsync("fmt");
        var items = SeedItems("fmt");
        var fiveMinutes = TimeSpan.FromMinutes(5);

        var byTime = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "fmt").WithFilter("#ts > {0}", fiveMinutes)
            .WithAttribute("#ts", "ts").ToListAsync();
        var byChar = await _table.CharTimeSpanE2eItems.Query(x => x.Pk == "fmt").WithFilter("#c = {0}", 'z')
            .WithAttribute("#c", "c").ToListAsync();

        byTime.Select(i => i.At).Should().BeEquivalentTo(items.Where(i => i.Ts > fiveMinutes).Select(i => i.At));
        byChar.Select(i => i.At).Should().BeEquivalentTo(items.Where(i => i.C == 'z').Select(i => i.At));
        byChar.Should().NotBeEmpty();
    }

    // Proves: Update Set writes char, char?, TimeSpan, TimeSpan? and the list shapes in the stored form, a null
    // nullable becomes DynamoDB NULL and reads back as null, and TimeSpan arithmetic adds ticks on the server.
    [Fact]
    public async Task Update_Set_WritesTheStoredForms()
    {
        using var _ = UseCulture(German);
        var at = TimeSpan.FromHours(1);
        await _table.CharTimeSpanE2eItems.Put(new CharTimeSpanE2eItem
        {
            Pk = "upd",
            At = at,
            C = 'a',
            CN = 'b',
            Ts = TimeSpan.FromMinutes(5),
            TsN = TimeSpan.FromDays(1),
        }).PutAsync();

        var newTs = -TimeSpan.FromDays(3) - TimeSpan.FromTicks(5);
        await _table.CharTimeSpanE2eItems.Update("upd", at)
            .Set(x => new CharTimeSpanE2eItemUpdateModel
            {
                C = 'z',
                CN = null,
                Ts = newTs,
                TsN = TimeSpan.MaxValue,
                CList = new List<char> { 'q', '\0' },
                TsList = new List<TimeSpan> { newTs, TimeSpan.Zero },
            })
            .UpdateAsync();

        var updated = await _table.CharTimeSpanE2eItems.Get("upd", at).GetItemAsync();
        updated!.C.Should().Be('z');
        updated.CN.Should().BeNull();
        updated.Ts.Should().Be(newTs);
        updated.TsN.Should().Be(TimeSpan.MaxValue);
        updated.CList.Should().Equal('q', '\0');
        updated.TsList.Should().Equal(newTs, TimeSpan.Zero);

        var extra = TimeSpan.FromDays(3);
        await _table.CharTimeSpanE2eItems.Update("upd", at)
            .Set(x => new CharTimeSpanE2eItemUpdateModel { Ts = x.Ts + extra })
            .UpdateAsync();

        var added = await _table.CharTimeSpanE2eItems.Get("upd", at).GetItemAsync();
        added!.Ts.Should().Be(newTs + extra);

        var raw = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "upd" },
            ["tk"] = new() { N = at.Ticks.ToString(CultureInfo.InvariantCulture) },
        })).Item;
        raw["c"].S.Should().Be("z");
        raw["ts"].N.Should().Be((newTs + extra).Ticks.ToString(CultureInfo.InvariantCulture));
    }

    // Proves: a condition on a char and on a TimeSpan is evaluated against the stored forms.
    [Fact]
    public async Task Update_Condition_ComparesCharAndTimeSpan()
    {
        using var _ = UseCulture(German);
        var at = TimeSpan.FromMinutes(1);
        await _table.CharTimeSpanE2eItems.Put(new CharTimeSpanE2eItem { Pk = "cond", At = at, C = 'k', Ts = TimeSpan.FromDays(2) }).PutAsync();
        var minimum = TimeSpan.FromDays(1);

        var rejected = async () => await _table.CharTimeSpanE2eItems.Update("cond", at)
            .Set(x => new CharTimeSpanE2eItemUpdateModel { Ts = TimeSpan.Zero })
            .Where(x => x.C == 'x')
            .UpdateAsync();
        // The library wraps AWS exceptions in DynamoDbMappingException
        var exception = await rejected.Should().ThrowAsync<DynamoDbMappingException>();
        exception.Which.InnerException.Should().BeOfType<ConditionalCheckFailedException>();

        await _table.CharTimeSpanE2eItems.Update("cond", at)
            .Set(x => new CharTimeSpanE2eItemUpdateModel { Ts = TimeSpan.Zero })
            .Where(x => x.C == 'k' && x.Ts > minimum)
            .UpdateAsync();

        (await _table.CharTimeSpanE2eItems.Get("cond", at).GetItemAsync())!.Ts.Should().Be(TimeSpan.Zero);
    }

    // Proves: a Scan with a filter over the same attributes also compares by time.
    [Fact]
    public async Task Scan_Filter_ComparesTimeSpanByTime()
    {
        using var _ = UseCulture(German);
        await SeedAsync("scan");
        var tenDays = TimeSpan.FromDays(10);

        var found = await _table.CharTimeSpanE2eItems.Scan().WithFilter(x => x.Ts >= tenDays).ToListAsync();

        found.Select(i => i.At).Should().BeEquivalentTo(Spans.Where(t => t >= tenDays));
    }
}
