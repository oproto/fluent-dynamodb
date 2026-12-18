using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// End-to-end proof of GitHub issue #319: the generated keys-only record of an index reads an index key of any
/// type the way the entity mapper does. Each test writes an item, queries each keys-only index by its key and
/// asserts that the key property of the record equals the value that was written. The tests run under en-US,
/// de-DE and sv-SE (sv-SE writes a minus sign that is not a hyphen), so a read that depends on the current
/// culture fails.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ProjectionE2e")]
public class KeysOnlyIndexKeyTypeE2eTests : IntegrationTestBase
{
    public KeysOnlyIndexKeyTypeE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    // Proves: the record of an index with a Guid, DateTime, DateTimeOffset, DateOnly, TimeOnly, enum, char or
    // TimeSpan key (a nullable form of three of them, a GSI sort key and an LSI sort key) holds the value that was
    // written.
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public async Task KeysOnlyRecord_OfAnIndexKeyOfEachNonNumericType_HoldsTheWrittenValue(string culture)
    {
        await KeysOnlyKeyTypeTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        var table = new KeysOnlyKeyTypeTable(DynamoDb, TableName, options: null);
        var sut = new Checks(culture);

        var item = new KeysOnlyKeyTypeItem
        {
            Pk = "p1",
            Sk = "s1",
            GuidKey = new Guid("0f8fad5b-d9cb-469f-a165-70867728950e"),
            DateTimeKey = new DateTime(2024, 12, 25, 14, 30, 45).AddTicks(1234567),
            DateTimeOffsetKey = new DateTimeOffset(2024, 12, 25, 23, 15, 5, TimeSpan.FromHours(5.5)).AddTicks(1234567),
            DateOnlyKey = new DateOnly(2024, 12, 25),
            TimeOnlyKey = new TimeOnly(14, 30, 45).Add(TimeSpan.FromTicks(1234567)),
            ColorKey = KeysOnlyKeyColor.Green,
            CharKey = 'ä',
            TimeSpanKey = TimeSpan.FromTicks(-123456789012),
            GuidNullableKey = new Guid("1b4e28ba-2fa1-11d2-883f-0016d3cca427"),
            DateTimeNullableKey = new DateTime(2023, 1, 31, 2, 3, 4),
            ColorNullableKey = KeysOnlyKeyColor.Blue,
            MixedPartition = "mixed",
            MixedSort = new Guid("6ba7b810-9dad-11d1-80b4-00c04fd430c8"),
            LsiDateKey = new DateOnly(2021, 7, 28)
        };

        using (new CurrentCultureScope(culture))
        {
            await table.KeysOnlyKeyTypeItems.Put(item).PutAsync();

            await sut.CheckAsync("Guid", async () =>
            {
                var r = (await table.GuidIndex.Query<KeysOnlyKeyTypeTable.GuidIndexKeysProjection>(x => x.GuidKey == item.GuidKey).ToListAsync()).Single();
                sut.Equal("Guid", r.GuidKey, item.GuidKey);
                sut.Equal("Guid Pk", r.Pk, item.Pk);
            });
            await sut.CheckAsync("DateTime", async () =>
            {
                var r = (await table.DateTimeIndex.Query<KeysOnlyKeyTypeTable.DateTimeIndexKeysProjection>(x => x.DateTimeKey == item.DateTimeKey).ToListAsync()).Single();
                sut.Equal("DateTime", r.DateTimeKey, item.DateTimeKey);
                sut.Equal("DateTime ticks", r.DateTimeKey.Ticks, item.DateTimeKey.Ticks);
            });
            await sut.CheckAsync("DateTimeOffset", async () =>
            {
                var r = (await table.DateTimeOffsetIndex.Query<KeysOnlyKeyTypeTable.DateTimeOffsetIndexKeysProjection>(x => x.DateTimeOffsetKey == item.DateTimeOffsetKey).ToListAsync()).Single();
                sut.Equal("DateTimeOffset", r.DateTimeOffsetKey, item.DateTimeOffsetKey);
                sut.Equal("DateTimeOffset ticks", r.DateTimeOffsetKey.UtcTicks, item.DateTimeOffsetKey.UtcTicks);
            });
            await sut.CheckAsync("DateOnly", async () =>
            {
                var r = (await table.DateOnlyIndex.Query<KeysOnlyKeyTypeTable.DateOnlyIndexKeysProjection>(x => x.DateOnlyKey == item.DateOnlyKey).ToListAsync()).Single();
                sut.Equal("DateOnly", r.DateOnlyKey, item.DateOnlyKey);
            });
            await sut.CheckAsync("TimeOnly", async () =>
            {
                var r = (await table.TimeOnlyIndex.Query<KeysOnlyKeyTypeTable.TimeOnlyIndexKeysProjection>(x => x.TimeOnlyKey == item.TimeOnlyKey).ToListAsync()).Single();
                sut.Equal("TimeOnly", r.TimeOnlyKey, item.TimeOnlyKey);
            });
            await sut.CheckAsync("enum", async () =>
            {
                var r = (await table.ColorIndex.Query<KeysOnlyKeyTypeTable.ColorIndexKeysProjection>(x => x.ColorKey == item.ColorKey).ToListAsync()).Single();
                sut.Equal("enum", r.ColorKey, item.ColorKey);
            });
            await sut.CheckAsync("char", async () =>
            {
                var r = (await table.CharIndex.Query<KeysOnlyKeyTypeTable.CharIndexKeysProjection>(x => x.CharKey == item.CharKey).ToListAsync()).Single();
                sut.Equal("char", r.CharKey, item.CharKey);
            });
            await sut.CheckAsync("TimeSpan", async () =>
            {
                var r = (await table.TimeSpanIndex.Query<KeysOnlyKeyTypeTable.TimeSpanIndexKeysProjection>(x => x.TimeSpanKey == item.TimeSpanKey).ToListAsync()).Single();
                sut.Equal("TimeSpan", r.TimeSpanKey, item.TimeSpanKey);
            });
            await sut.CheckAsync("Guid?", async () =>
            {
                var r = (await table.GuidNIndex.Query<KeysOnlyKeyTypeTable.GuidNIndexKeysProjection>(x => x.GuidNullableKey == item.GuidNullableKey).ToListAsync()).Single();
                sut.Equal("Guid?", r.GuidNullableKey, item.GuidNullableKey);
            });
            await sut.CheckAsync("DateTime?", async () =>
            {
                var r = (await table.DateTimeNIndex.Query<KeysOnlyKeyTypeTable.DateTimeNIndexKeysProjection>(x => x.DateTimeNullableKey == item.DateTimeNullableKey).ToListAsync()).Single();
                sut.Equal("DateTime?", r.DateTimeNullableKey, item.DateTimeNullableKey);
            });
            await sut.CheckAsync("enum?", async () =>
            {
                var r = (await table.ColorNIndex.Query<KeysOnlyKeyTypeTable.ColorNIndexKeysProjection>(x => x.ColorNullableKey == item.ColorNullableKey).ToListAsync()).Single();
                sut.Equal("enum?", r.ColorNullableKey, item.ColorNullableKey);
            });
            await sut.CheckAsync("GSI sort key Guid", async () =>
            {
                var r = (await table.MixedIndex.Query<KeysOnlyKeyTypeTable.MixedIndexKeysProjection>(x => x.MixedPartition == item.MixedPartition).ToListAsync()).Single();
                sut.Equal("GSI sort key Guid", r.MixedSort, item.MixedSort);
            });
            await sut.CheckAsync("LSI sort key DateOnly", async () =>
            {
                var r = (await table.LsiDateIndex.Query<KeysOnlyKeyTypeTable.LsiDateIndexKeysProjection>(x => x.Pk == item.Pk).ToListAsync()).Single();
                sut.Equal("LSI sort key DateOnly", r.LsiDateKey, item.LsiDateKey);
            });
        }

        sut.Failures.Should().BeEmpty();
    }

    // Proves: the record of an index with an int, long, decimal, double, float, short, byte, ushort, uint or
    // ulong key (and a nullable int and decimal) holds the value that was written, including negative and
    // fractional values whose text differs between cultures.
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public async Task KeysOnlyRecord_OfAnIndexKeyOfEachNumberType_HoldsTheWrittenValue(string culture)
    {
        await KeysOnlyNumberKeyTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        var table = new KeysOnlyNumberKeyTable(DynamoDb, TableName, options: null);
        var sut = new Checks(culture);

        var item = new KeysOnlyNumberKeyItem
        {
            Pk = "p1",
            Sk = "s1",
            IntKey = -1234567,
            LongKey = -1234567890123L,
            DecimalKey = -1234.5m,
            DoubleKey = -1234.75,
            FloatKey = -3.25f,
            ShortKey = -1234,
            ByteKey = 250,
            UShortKey = 65000,
            UIntKey = 4000000000,
            ULongKey = 18000000000000000000,
            IntNullableKey = -42,
            DecimalNullableKey = 0.125m
        };

        using (new CurrentCultureScope(culture))
        {
            await table.KeysOnlyNumberKeyItems.Put(item).PutAsync();

            await sut.CheckAsync("int", async () =>
            {
                var r = (await table.IntIndex.Query<KeysOnlyNumberKeyTable.IntIndexKeysProjection>(x => x.IntKey == item.IntKey).ToListAsync()).Single();
                sut.Equal("int", r.IntKey, item.IntKey);
            });
            await sut.CheckAsync("long", async () =>
            {
                var r = (await table.LongIndex.Query<KeysOnlyNumberKeyTable.LongIndexKeysProjection>(x => x.LongKey == item.LongKey).ToListAsync()).Single();
                sut.Equal("long", r.LongKey, item.LongKey);
            });
            await sut.CheckAsync("decimal", async () =>
            {
                var r = (await table.DecimalIndex.Query<KeysOnlyNumberKeyTable.DecimalIndexKeysProjection>(x => x.DecimalKey == item.DecimalKey).ToListAsync()).Single();
                sut.Equal("decimal", r.DecimalKey, item.DecimalKey);
            });
            await sut.CheckAsync("double", async () =>
            {
                var r = (await table.DoubleIndex.Query<KeysOnlyNumberKeyTable.DoubleIndexKeysProjection>(x => x.DoubleKey == item.DoubleKey).ToListAsync()).Single();
                sut.Equal("double", r.DoubleKey, item.DoubleKey);
            });
            await sut.CheckAsync("float", async () =>
            {
                var r = (await table.FloatIndex.Query<KeysOnlyNumberKeyTable.FloatIndexKeysProjection>(x => x.FloatKey == item.FloatKey).ToListAsync()).Single();
                sut.Equal("float", r.FloatKey, item.FloatKey);
            });
            await sut.CheckAsync("short", async () =>
            {
                var r = (await table.ShortIndex.Query<KeysOnlyNumberKeyTable.ShortIndexKeysProjection>(x => x.ShortKey == item.ShortKey).ToListAsync()).Single();
                sut.Equal("short", r.ShortKey, item.ShortKey);
            });
            await sut.CheckAsync("byte", async () =>
            {
                var r = (await table.ByteIndex.Query<KeysOnlyNumberKeyTable.ByteIndexKeysProjection>(x => x.ByteKey == item.ByteKey).ToListAsync()).Single();
                sut.Equal("byte", r.ByteKey, item.ByteKey);
            });
            await sut.CheckAsync("ushort", async () =>
            {
                var r = (await table.UShortIndex.Query<KeysOnlyNumberKeyTable.UShortIndexKeysProjection>(x => x.UShortKey == item.UShortKey).ToListAsync()).Single();
                sut.Equal("ushort", r.UShortKey, item.UShortKey);
            });
            await sut.CheckAsync("uint", async () =>
            {
                var r = (await table.UIntIndex.Query<KeysOnlyNumberKeyTable.UIntIndexKeysProjection>(x => x.UIntKey == item.UIntKey).ToListAsync()).Single();
                sut.Equal("uint", r.UIntKey, item.UIntKey);
            });
            await sut.CheckAsync("ulong", async () =>
            {
                var r = (await table.ULongIndex.Query<KeysOnlyNumberKeyTable.ULongIndexKeysProjection>(x => x.ULongKey == item.ULongKey).ToListAsync()).Single();
                sut.Equal("ulong", r.ULongKey, item.ULongKey);
            });
            await sut.CheckAsync("int?", async () =>
            {
                var r = (await table.IntNIndex.Query<KeysOnlyNumberKeyTable.IntNIndexKeysProjection>(x => x.IntNullableKey == item.IntNullableKey).ToListAsync()).Single();
                sut.Equal("int?", r.IntNullableKey, item.IntNullableKey);
            });
            await sut.CheckAsync("decimal?", async () =>
            {
                var r = (await table.DecimalNIndex.Query<KeysOnlyNumberKeyTable.DecimalNIndexKeysProjection>(x => x.DecimalNullableKey == item.DecimalNullableKey).ToListAsync()).Single();
                sut.Equal("decimal?", r.DecimalNullableKey, item.DecimalNullableKey);
            });
        }

        sut.Failures.Should().BeEmpty();
    }

    /// <summary>Collects one failure per check, so that a run reports every key type that fails.</summary>
    private sealed class Checks
    {
        private readonly string _culture;
        public List<string> Failures { get; } = new();

        public Checks(string culture) => _culture = culture;

        public async Task CheckAsync(string name, Func<Task> body)
        {
            try
            {
                await body();
            }
            catch (Exception ex)
            {
                Failures.Add($"[{_culture}] {name}: {ex.GetType().Name}: {ex.Message}");
            }
        }

        public void Equal<T>(string name, T actual, T expected)
        {
            if (!EqualityComparer<T>.Default.Equals(actual, expected))
            {
                Failures.Add($"[{_culture}] {name}: expected {expected} but was {actual}");
            }
        }
    }
}
