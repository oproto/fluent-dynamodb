using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// End-to-end proof of GitHub issue #293: the keys-only record of an index compiles and works when the base table
/// partition key or sort key is not a string. Each test puts an item whose table keys have the types in the entity
/// name, queries the keys-only index, and checks that
/// <list type="bullet">
/// <item>the key properties of the record hold the values that were written,</item>
/// <item>the instance <c>GetPartitionKey()</c> and <c>GetSortKey()</c> return the canonical key text of the values
/// (ISO invariant forms, a <c>DateTimeOffset</c> as its UTC instant),</item>
/// <item>the static <c>GetPartitionKey(item)</c> reads the stored attribute and returns the same text, and</item>
/// <item>the entity is found again with <c>Get</c>: a key that is a string is passed as the text the record returns, and a
/// key of another type as the typed value of the record, because the generated <c>Get</c> of a typed key takes that
/// type.</item>
/// </list>
/// The tests run under en-US, de-DE and sv-SE (sv-SE writes a minus sign that is not a hyphen), so a key text or a
/// read that depends on the current culture fails.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ProjectionE2e")]
public class KeysOnlyBaseKeyTypeE2eTests : IntegrationTestBase
{
    public KeysOnlyBaseKeyTypeE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    private static readonly TableCreationOptions Creation = new() { WaitForActive = true };
    /// <summary>The only item of the table as DynamoDB stores it.</summary>
    private async Task<Dictionary<string, AttributeValue>> StoredItemAsync()
    {
        var scan = await DynamoDb.ScanAsync(new ScanRequest { TableName = TableName });
        return scan.Items.Single();
    }
    private static void AssertKeys<TPk, TSk>(
        Checks sut, string name, TPk pk, TPk expectedPk, TSk sk, TSk expectedSk,
        string pkText, string expectedPkText, string? skText, string expectedSkText, string staticPkText)
    {
        sut.Equal($"{name} Pk", pk, expectedPk);
        sut.Equal($"{name} Sk", sk, expectedSk);
        sut.Equal($"{name} GetPartitionKey()", pkText, expectedPkText);
        sut.Equal($"{name} GetSortKey()", skText, expectedSkText);
        sut.Equal($"{name} static GetPartitionKey(item)", staticPkText, expectedPkText);
    }
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public async Task Guid_DateOnly(string culture)
    {
        await KeysOnlyGuidDateOnlyTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var table = new KeysOnlyGuidDateOnlyTable(DynamoDb, TableName, options: null);
        var item = new KeysOnlyGuidDateOnlyItem { Pk = new Guid("0f8fad5b-d9cb-469f-a165-70867728950e"), Sk = new DateOnly(2024, 12, 25), Group = "g", Note = "found" };
        var sut = new Checks(culture);
        using (new CurrentCultureScope(culture))
        {
            await table.KeysOnlyGuidDateOnlyItems.Put(item).PutAsync();
            var r = (await table.GroupIndex.Query<KeysOnlyGuidDateOnlyTable.GroupIndexKeysProjection>(x => x.Group == "g").ToListAsync()).Single();
            AssertKeys(sut, "Guid/DateOnly", r.Pk, item.Pk, r.Sk, item.Sk,
                r.GetPartitionKey(), "0f8fad5b-d9cb-469f-a165-70867728950e", r.GetSortKey(), "2024-12-25",
                KeysOnlyGuidDateOnlyTable.GroupIndexKeysProjection.GetPartitionKey(await StoredItemAsync()));
            var loaded = await table.KeysOnlyGuidDateOnlyItems.Get(r.Pk, r.Sk).GetItemAsync();
            sut.Equal("Guid/DateOnly Get", loaded?.Note, "found");
        }
        sut.Failures.Should().BeEmpty();
    }
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public async Task Int_Decimal(string culture)
    {
        await KeysOnlyIntDecimalTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var table = new KeysOnlyIntDecimalTable(DynamoDb, TableName, options: null);
        var item = new KeysOnlyIntDecimalItem { Pk = -1234567, Sk = -1234.5m, Group = "g", Note = "found" };
        var sut = new Checks(culture);
        using (new CurrentCultureScope(culture))
        {
            await table.KeysOnlyIntDecimalItems.Put(item).PutAsync();
            var r = (await table.GroupIndex.Query<KeysOnlyIntDecimalTable.GroupIndexKeysProjection>(x => x.Group == "g").ToListAsync()).Single();
            AssertKeys(sut, "int/decimal", r.Pk, item.Pk, r.Sk, item.Sk,
                r.GetPartitionKey(), "-1234567", r.GetSortKey(), "-1234.5",
                KeysOnlyIntDecimalTable.GroupIndexKeysProjection.GetPartitionKey(await StoredItemAsync()));
            var loaded = await table.KeysOnlyIntDecimalItems.Get(r.Pk, r.Sk).GetItemAsync();
            sut.Equal("int/decimal Get", loaded?.Note, "found");
        }
        sut.Failures.Should().BeEmpty();
    }
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public async Task Long_TimeSpan(string culture)
    {
        await KeysOnlyLongTimeSpanTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var table = new KeysOnlyLongTimeSpanTable(DynamoDb, TableName, options: null);
        var item = new KeysOnlyLongTimeSpanItem { Pk = -1234567890123L, Sk = TimeSpan.FromTicks(-123456789012), Group = "g", Note = "found" };
        var sut = new Checks(culture);
        using (new CurrentCultureScope(culture))
        {
            await table.KeysOnlyLongTimeSpanItems.Put(item).PutAsync();
            var r = (await table.GroupIndex.Query<KeysOnlyLongTimeSpanTable.GroupIndexKeysProjection>(x => x.Group == "g").ToListAsync()).Single();
            AssertKeys(sut, "long/TimeSpan", r.Pk, item.Pk, r.Sk, item.Sk,
                r.GetPartitionKey(), "-1234567890123", r.GetSortKey(), "-123456789012",
                KeysOnlyLongTimeSpanTable.GroupIndexKeysProjection.GetPartitionKey(await StoredItemAsync()));
            var loaded = await table.KeysOnlyLongTimeSpanItems.Get(r.Pk, r.Sk).GetItemAsync();
            sut.Equal("long/TimeSpan Get", loaded?.Note, "found");
        }
        sut.Failures.Should().BeEmpty();
    }
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public async Task DateTime_DateTimeOffset(string culture)
    {
        await KeysOnlyDateTimeOffsetTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var table = new KeysOnlyDateTimeOffsetTable(DynamoDb, TableName, options: null);
        // 23:15:05 at +05:30 is 17:45:05 UTC
        var item = new KeysOnlyDateTimeOffsetItem
        {
            Pk = new DateTime(2024, 12, 25, 14, 30, 45, 123),
            Sk = new DateTimeOffset(2024, 12, 25, 23, 15, 5, 123, TimeSpan.FromHours(5.5)),
            Group = "g", Note = "found"
        };
        var sut = new Checks(culture);
        using (new CurrentCultureScope(culture))
        {
            await table.KeysOnlyDateTimeOffsetItems.Put(item).PutAsync();
            var r = (await table.GroupIndex.Query<KeysOnlyDateTimeOffsetTable.GroupIndexKeysProjection>(x => x.Group == "g").ToListAsync()).Single();
            AssertKeys(sut, "DateTime/DateTimeOffset", r.Pk, item.Pk, r.Sk, item.Sk,
                r.GetPartitionKey(), "2024-12-25T14:30:45.123Z", r.GetSortKey(), "2024-12-25T17:45:05.123Z",
                KeysOnlyDateTimeOffsetTable.GroupIndexKeysProjection.GetPartitionKey(await StoredItemAsync()));
            var loaded = await table.KeysOnlyDateTimeOffsetItems.Get(r.Pk, r.Sk).GetItemAsync();
            sut.Equal("DateTime/DateTimeOffset Get", loaded?.Note, "found");
        }
        sut.Failures.Should().BeEmpty();
    }
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public async Task Enum_Char(string culture)
    {
        await KeysOnlyEnumCharTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var table = new KeysOnlyEnumCharTable(DynamoDb, TableName, options: null);
        var item = new KeysOnlyEnumCharItem { Pk = KeysOnlyKeyColor.Green, Sk = 'ä', Group = "g", Note = "found" };
        var sut = new Checks(culture);
        using (new CurrentCultureScope(culture))
        {
            await table.KeysOnlyEnumCharItems.Put(item).PutAsync();
            var r = (await table.GroupIndex.Query<KeysOnlyEnumCharTable.GroupIndexKeysProjection>(x => x.Group == "g").ToListAsync()).Single();
            AssertKeys(sut, "enum/char", r.Pk, item.Pk, r.Sk, item.Sk,
                r.GetPartitionKey(), "Green", r.GetSortKey(), "ä",
                KeysOnlyEnumCharTable.GroupIndexKeysProjection.GetPartitionKey(await StoredItemAsync()));
            var loaded = await table.KeysOnlyEnumCharItems.Get(r.Pk, r.Sk).GetItemAsync();
            sut.Equal("enum/char Get", loaded?.Note, "found");
        }
        sut.Failures.Should().BeEmpty();
    }
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public async Task TimeOnly_ULong(string culture)
    {
        await KeysOnlyTimeOnlyULongTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var table = new KeysOnlyTimeOnlyULongTable(DynamoDb, TableName, options: null);
        var item = new KeysOnlyTimeOnlyULongItem { Pk = new TimeOnly(14, 30, 45).Add(TimeSpan.FromTicks(1234567)), Sk = 18000000000000000000UL, Group = "g", Note = "found" };
        var sut = new Checks(culture);
        using (new CurrentCultureScope(culture))
        {
            await table.KeysOnlyTimeOnlyULongItems.Put(item).PutAsync();
            var r = (await table.GroupIndex.Query<KeysOnlyTimeOnlyULongTable.GroupIndexKeysProjection>(x => x.Group == "g").ToListAsync()).Single();
            AssertKeys(sut, "TimeOnly/ulong", r.Pk, item.Pk, r.Sk, item.Sk,
                r.GetPartitionKey(), "14:30:45.1234567", r.GetSortKey(), "18000000000000000000",
                KeysOnlyTimeOnlyULongTable.GroupIndexKeysProjection.GetPartitionKey(await StoredItemAsync()));
            var loaded = await table.KeysOnlyTimeOnlyULongItems.Get(r.Pk, r.Sk).GetItemAsync();
            sut.Equal("TimeOnly/ulong Get", loaded?.Note, "found");
        }
        sut.Failures.Should().BeEmpty();
    }
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public async Task UShort_Byte(string culture)
    {
        await KeysOnlyUShortByteTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var table = new KeysOnlyUShortByteTable(DynamoDb, TableName, options: null);
        var item = new KeysOnlyUShortByteItem { Pk = 65000, Sk = 250, Group = "g", Note = "found" };
        var sut = new Checks(culture);
        using (new CurrentCultureScope(culture))
        {
            await table.KeysOnlyUShortByteItems.Put(item).PutAsync();
            var r = (await table.GroupIndex.Query<KeysOnlyUShortByteTable.GroupIndexKeysProjection>(x => x.Group == "g").ToListAsync()).Single();
            AssertKeys(sut, "ushort/byte", r.Pk, item.Pk, r.Sk, item.Sk,
                r.GetPartitionKey(), "65000", r.GetSortKey(), "250",
                KeysOnlyUShortByteTable.GroupIndexKeysProjection.GetPartitionKey(await StoredItemAsync()));
            var loaded = await table.KeysOnlyUShortByteItems.Get(r.Pk, r.Sk).GetItemAsync();
            sut.Equal("ushort/byte Get", loaded?.Note, "found");
        }
        sut.Failures.Should().BeEmpty();
    }
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public async Task UInt_Double(string culture)
    {
        await KeysOnlyUIntDoubleTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var table = new KeysOnlyUIntDoubleTable(DynamoDb, TableName, options: null);
        var item = new KeysOnlyUIntDoubleItem { Pk = 4000000000u, Sk = -1234.75, Group = "g", Note = "found" };
        var sut = new Checks(culture);
        using (new CurrentCultureScope(culture))
        {
            await table.KeysOnlyUIntDoubleItems.Put(item).PutAsync();
            var r = (await table.GroupIndex.Query<KeysOnlyUIntDoubleTable.GroupIndexKeysProjection>(x => x.Group == "g").ToListAsync()).Single();
            AssertKeys(sut, "uint/double", r.Pk, item.Pk, r.Sk, item.Sk,
                r.GetPartitionKey(), "4000000000", r.GetSortKey(), "-1234.75",
                KeysOnlyUIntDoubleTable.GroupIndexKeysProjection.GetPartitionKey(await StoredItemAsync()));
            var loaded = await table.KeysOnlyUIntDoubleItems.Get(r.Pk, r.Sk).GetItemAsync();
            sut.Equal("uint/double Get", loaded?.Note, "found");
        }
        sut.Failures.Should().BeEmpty();
    }
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public async Task String_Float_TheStringKeyTextIsPassedToGet(string culture)
    {
        await KeysOnlyStringFloatTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var table = new KeysOnlyStringFloatTable(DynamoDb, TableName, options: null);
        var item = new KeysOnlyStringFloatItem { Pk = "partition-1", Sk = -3.25f, Group = "g", Note = "found" };
        var sut = new Checks(culture);
        using (new CurrentCultureScope(culture))
        {
            await table.KeysOnlyStringFloatItems.Put(item).PutAsync();
            var r = (await table.GroupIndex.Query<KeysOnlyStringFloatTable.GroupIndexKeysProjection>(x => x.Group == "g").ToListAsync()).Single();
            AssertKeys(sut, "string/float", r.Pk, item.Pk, r.Sk, item.Sk,
                r.GetPartitionKey(), "partition-1", r.GetSortKey(), "-3.25",
                KeysOnlyStringFloatTable.GroupIndexKeysProjection.GetPartitionKey(await StoredItemAsync()));
            // the string key of the record is the value that Get takes
            var loaded = await table.KeysOnlyStringFloatItems.Get(r.GetPartitionKey(), r.Sk).GetItemAsync();
            sut.Equal("string/float Get", loaded?.Note, "found");
        }
        sut.Failures.Should().BeEmpty();
    }
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public async Task Short_String_TheStringKeyTextIsPassedToGet(string culture)
    {
        await KeysOnlyShortStringTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var table = new KeysOnlyShortStringTable(DynamoDb, TableName, options: null);
        var item = new KeysOnlyShortStringItem { Pk = -1234, Sk = "sort-1", Group = "g", Note = "found" };
        var sut = new Checks(culture);
        using (new CurrentCultureScope(culture))
        {
            await table.KeysOnlyShortStringItems.Put(item).PutAsync();
            var r = (await table.GroupIndex.Query<KeysOnlyShortStringTable.GroupIndexKeysProjection>(x => x.Group == "g").ToListAsync()).Single();
            AssertKeys(sut, "short/string", r.Pk, item.Pk, r.Sk, item.Sk,
                r.GetPartitionKey(), "-1234", r.GetSortKey(), "sort-1",
                KeysOnlyShortStringTable.GroupIndexKeysProjection.GetPartitionKey(await StoredItemAsync()));
            // the string key of the record is the value that Get takes
            var loaded = await table.KeysOnlyShortStringItems.Get(r.Pk, r.GetSortKey()!).GetItemAsync();
            sut.Equal("short/string Get", loaded?.Note, "found");
        }
        sut.Failures.Should().BeEmpty();
    }
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public async Task GsiWithTypedKeys_OnATableWithTypedKeys(string culture)
    {
        await KeysOnlyGsiTypedKeysTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var table = new KeysOnlyGsiTypedKeysTable(DynamoDb, TableName, options: null);
        var item = new KeysOnlyGsiTypedKeysItem
        {
            Pk = new Guid("6ba7b810-9dad-11d1-80b4-00c04fd430c8"), Sk = -42,
            Day = new DateOnly(2021, 7, 28), Amount = -0.125m, Note = "found"
        };
        var sut = new Checks(culture);
        using (new CurrentCultureScope(culture))
        {
            await table.KeysOnlyGsiTypedKeysItems.Put(item).PutAsync();
            var r = (await table.DayIndex.Query<KeysOnlyGsiTypedKeysTable.DayIndexKeysProjection>(x => x.Day == item.Day).ToListAsync()).Single();
            sut.Equal("Day", r.Day, item.Day);
            sut.Equal("Amount", r.Amount, item.Amount);
            AssertKeys(sut, "Guid/int with a typed GSI", r.Pk, item.Pk, r.Sk, item.Sk,
                r.GetPartitionKey(), "6ba7b810-9dad-11d1-80b4-00c04fd430c8", r.GetSortKey(), "-42",
                KeysOnlyGsiTypedKeysTable.DayIndexKeysProjection.GetPartitionKey(await StoredItemAsync()));
            var loaded = await table.KeysOnlyGsiTypedKeysItems.Get(r.Pk, r.Sk).GetItemAsync();
            sut.Equal("Guid/int Get", loaded?.Note, "found");
        }
        sut.Failures.Should().BeEmpty();
    }
    /// <summary>Collects one failure per check, so that a run reports every check that fails.</summary>
    private sealed class Checks
    {
        private readonly string _culture;
        public List<string> Failures { get; } = new();
        public Checks(string culture) => _culture = culture;
        public void Equal<T>(string name, T actual, T expected)
        {
            if (!EqualityComparer<T>.Default.Equals(actual, expected))
            {
                Failures.Add($"[{_culture}] {name}: expected {expected} but was {actual}");
            }
        }
    }
}
