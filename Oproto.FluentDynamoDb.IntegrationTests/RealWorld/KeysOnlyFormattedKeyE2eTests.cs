using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// End-to-end proof that the generated keys-only record reads a key that has a <c>Format</c> on its property the way the
/// entity mapper does (review of the fixes for issues #319 and #293). The entity mapper stores such a key as formatted
/// text in <c>S</c> (<c>"20241225"</c>, <c>"12/25/2024"</c>); the record parses that text with the format in the
/// invariant culture. The tests run under en-US, de-DE and sv-SE.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ProjectionE2e")]
public class KeysOnlyFormattedKeyE2eTests : IntegrationTestBase
{
    public KeysOnlyFormattedKeyE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    // Proves: the record of an index with a formatted DateTime, DateTimeOffset, DateOnly or TimeOnly key (and a formatted
    // GSI sort key) holds the value that was written, and the stored attribute is the formatted text.
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public async Task KeysOnlyRecord_OfAFormattedIndexKey_HoldsTheWrittenValue(string culture)
    {
        await KeysOnlyFormattedKeyTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        var table = new KeysOnlyFormattedKeyTable(DynamoDb, TableName, options: null);
        var sut = new FormattedKeyChecks(culture);
        var item = new KeysOnlyFormattedKeyItem
        {
            Pk = "p1",
            Sk = "s1",
            FormattedDateTimeKey = new DateTime(2024, 12, 25),
            FormattedDateTimeOffsetKey = new DateTimeOffset(2024, 12, 25, 23, 15, 5, TimeSpan.FromHours(5.5)),
            FormattedDateOnlyKey = new DateOnly(2024, 12, 25),
            FormattedTimeOnlyKey = new TimeOnly(14, 30, 45),
            FormattedMixedPartition = "mixed",
            FormattedMixedSort = new DateOnly(2021, 7, 28)
        };
        using (new CurrentCultureScope(culture))
        {
            await table.KeysOnlyFormattedKeyItems.Put(item).PutAsync();

            var stored = (await DynamoDb.ScanAsync(new ScanRequest { TableName = TableName })).Items.Single();
            sut.Equal("stored DateTime", stored["k_fdt"].S, "20241225");
            sut.Equal("stored DateTimeOffset", stored["k_fdto"].S, "2024-12-25 23:15:05 +05:30");
            sut.Equal("stored DateOnly", stored["k_fdo"].S, "12/25/2024");
            sut.Equal("stored TimeOnly", stored["k_fto"].S, "143045");

            await sut.CheckAsync("DateTime", async () =>
            {
                var r = (await table.FormattedDateTimeIndex.Query<KeysOnlyFormattedKeyTable.FormattedDateTimeIndexKeysProjection>(x => x.FormattedDateTimeKey == item.FormattedDateTimeKey).ToListAsync()).Single();
                sut.Equal("DateTime", r.FormattedDateTimeKey, item.FormattedDateTimeKey);
            });
            await sut.CheckAsync("DateTimeOffset", async () =>
            {
                var r = (await table.FormattedDateTimeOffsetIndex.Query<KeysOnlyFormattedKeyTable.FormattedDateTimeOffsetIndexKeysProjection>(x => x.FormattedDateTimeOffsetKey == item.FormattedDateTimeOffsetKey).ToListAsync()).Single();
                sut.Equal("DateTimeOffset", r.FormattedDateTimeOffsetKey, item.FormattedDateTimeOffsetKey);
                sut.Equal("DateTimeOffset offset", r.FormattedDateTimeOffsetKey.Offset, item.FormattedDateTimeOffsetKey.Offset);
            });
            await sut.CheckAsync("DateOnly", async () =>
            {
                var r = (await table.FormattedDateOnlyIndex.Query<KeysOnlyFormattedKeyTable.FormattedDateOnlyIndexKeysProjection>(x => x.FormattedDateOnlyKey == item.FormattedDateOnlyKey).ToListAsync()).Single();
                sut.Equal("DateOnly", r.FormattedDateOnlyKey, item.FormattedDateOnlyKey);
            });
            await sut.CheckAsync("TimeOnly", async () =>
            {
                var r = (await table.FormattedTimeOnlyIndex.Query<KeysOnlyFormattedKeyTable.FormattedTimeOnlyIndexKeysProjection>(x => x.FormattedTimeOnlyKey == item.FormattedTimeOnlyKey).ToListAsync()).Single();
                sut.Equal("TimeOnly", r.FormattedTimeOnlyKey, item.FormattedTimeOnlyKey);
            });
            await sut.CheckAsync("GSI sort key DateOnly", async () =>
            {
                var r = (await table.FormattedMixedIndex.Query<KeysOnlyFormattedKeyTable.FormattedMixedIndexKeysProjection>(x => x.FormattedMixedPartition == item.FormattedMixedPartition).ToListAsync()).Single();
                sut.Equal("GSI sort key DateOnly", r.FormattedMixedSort, item.FormattedMixedSort);
            });
        }
        sut.Failures.Should().BeEmpty();
    }

    /// <summary>Collects one failure per check, so that a run reports every key that fails.</summary>
    internal sealed class FormattedKeyChecks
    {
        private readonly string _culture;
        public List<string> Failures { get; } = new();
        public FormattedKeyChecks(string culture) => _culture = culture;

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
