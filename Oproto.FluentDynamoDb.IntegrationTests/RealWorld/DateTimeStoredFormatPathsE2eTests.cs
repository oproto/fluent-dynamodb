using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using System.Globalization;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// Characterization (GitHub issue #306, spec of #330, PR 1) on DynamoDB Local of the stored text of a <c>DateTime</c> and of what each
/// public path returns for it, in three process time zones (UTC hides the defects, Chicago and Tokyo show them): the same value written by
/// <c>Put</c>, a batch write, a transaction write and a transaction update is stored as the same text, and the same item read by
/// <c>GetAsync</c>, a batch get, a transaction get and PartiQL is returned with the same kind and clock. The literal text of a <c>Local</c>
/// value is pinned per zone on Linux and macOS (the zone cannot be changed in process on Windows; the other assertions hold in any zone). No library code is touched by these tests.
/// </summary>
[Collection("DynamoDB Local TimeZone")]
[Trait("Category", "Integration")]
[Trait("Feature", "DateTimeKind")]
[Trait("Category", "TimeZone")]
public class DateTimeStoredFormatPathsE2eTests : IntegrationTestBase
{
    private DateTimeConditionE2eTable _table = null!;
    public DateTimeStoredFormatPathsE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await DateTimeConditionE2eTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        _table = new DateTimeConditionE2eTable(DynamoDb, TableName, options: null);
    }
    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    private static readonly DateTime SortKey = new(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static DateTimeConditionE2eItem NewItem(string pk, DateTime value) => new()
    {
        Pk = pk,
        Sk = SortKey,
        AtUtc = value,
        AtLocal = value,
        AtNone = value,
    };
    private async Task<Dictionary<string, AttributeValue>> StoredAsync(string pk) =>
        (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = pk },
            ["sk"] = new() { S = DateTimeConditionE2eItem.ToDynamoDb(NewItem(pk, SortKey))["sk"].S },
        }).ConfigureAwait(false)).Item;
    private static string Texts(Dictionary<string, AttributeValue> item) => string.Join(" ", new[] { "at_utc", "at_none", "at_local" }.Select(a => a + "=" + item[a].S));
    // The literal text of the Local value 2025-03-04 09:30:00.123 per zone: at_utc is converted to UTC, at_none (no declared kind) keeps the offset of
    // the value, at_local (declared Local) is the local clock with the offset of the machine.
    public static readonly Dictionary<string, string> LiteralOfALocalValue = new()
    {
        ["UTC"] = "at_utc=2025-03-04T09:30:00.1230000Z at_none=2025-03-04T09:30:00.1230000+00:00 at_local=2025-03-04T09:30:00.1230000+00:00",
        ["America/Chicago"] = "at_utc=2025-03-04T15:30:00.1230000Z at_none=2025-03-04T09:30:00.1230000-06:00 at_local=2025-03-04T09:30:00.1230000-06:00",
        ["Asia/Tokyo"] = "at_utc=2025-03-04T00:30:00.1230000Z at_none=2025-03-04T09:30:00.1230000+09:00 at_local=2025-03-04T09:30:00.1230000+09:00",
    };
    // Proves: Put, a batch write and a transaction write store the same text for the same value, and an update in a transaction writes the text a Put writes
    // for a declared-Utc property (since #378). The Local value's literal text is pinned per zone.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.ZonesAndKinds), MemberType = typeof(ProcessTimeZone))]
    public async Task PutBatchWriteAndTransactionWrite_StoreTheSameText(string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var value = ProcessTimeZone.ClockValue(kind);
            var expected = Texts(DateTimeConditionE2eItem.ToDynamoDb(NewItem("put", value)));
            await _table.DateTimeConditionE2eItems.Put(NewItem("put", value)).PutAsync().ConfigureAwait(false);
            await DynamoDbBatch.Write.Add(_table.DateTimeConditionE2eItems.Put(NewItem("batch", value))).ExecuteAsync().ConfigureAwait(false);
            await DynamoDbTransactions.Write.Add(_table.DateTimeConditionE2eItems.Put(NewItem("tx", value))).ExecuteAsync().ConfigureAwait(false);
            foreach (var pk in new[] { "put", "batch", "tx" })
            {
                Texts(await StoredAsync(pk).ConfigureAwait(false)).Should().Be(expected, $"stored by {pk} under {zone} with a {kind} value");
            }
            if (kind == DateTimeKind.Local && !OperatingSystem.IsWindows())
            {
                expected.Should().Be(LiteralOfALocalValue[zone], $"the Local value under {zone}");
            }
            // an update in a transaction: the declared-Utc column gets the Put text, not the text of the value's own kind
            await DynamoDbTransactions.Write.Add(_table.DateTimeConditionE2eItems.Update("tx", SortKey)
                .Set(x => new DateTimeConditionE2eItemUpdateModel { AtUtc = value })).ExecuteAsync().ConfigureAwait(false);
            (await StoredAsync("tx").ConfigureAwait(false))["at_utc"].S.Should().Be(DateTimeConditionE2eItem.ToDynamoDb(NewItem("x", value))["at_utc"].S, $"transaction update under {zone} with a {kind} value");
        });
    }
    private static string Describe(DateTime d) => d.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", CultureInfo.InvariantCulture) + "[" + d.Kind + "]";
    // Proves: every read path returns the same kind and clock: a declared Utc property is Utc, a property with no declared kind returns the clock of the
    // stored text with Unspecified (the offset is not applied, since #381), a declared Local property is Local. The Local value's literal result is pinned per zone.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.ZonesAndKinds), MemberType = typeof(ProcessTimeZone))]
    public async Task GetBatchGetTransactionGetAndPartiQL_ReturnTheSameKindAndClock(string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var value = ProcessTimeZone.ClockValue(kind);
            await _table.DateTimeConditionE2eItems.Put(NewItem("read", value)).PutAsync().ConfigureAwait(false);

            var viaGet = await _table.DateTimeConditionE2eItems.Get("read", SortKey).GetItemAsync().ConfigureAwait(false);
            var batch = await DynamoDbBatch.Get.Add(_table.DateTimeConditionE2eItems.Get("read", SortKey)).ExecuteAsync().ConfigureAwait(false);
            var viaBatch = await batch.GetItemAsync<DateTimeConditionE2eItem>(0).ConfigureAwait(false);
            var transaction = await DynamoDbTransactions.Get.Add(_table.DateTimeConditionE2eItems.Get("read", SortKey)).ExecuteAsync().ConfigureAwait(false);
            var viaTransaction = await transaction.GetItemAsync<DateTimeConditionE2eItem>(0).ConfigureAwait(false);
            var viaPartiQl = (await _table.ExecutePartiQL<DateTimeConditionE2eItem>($"SELECT * FROM \"{TableName}\" WHERE pk = {{0}}", "read").ToListAsync().ConfigureAwait(false)).Single();

            string Line(DateTimeConditionE2eItem e) => $"AtUtc={Describe(e.AtUtc)} AtNone={Describe(e.AtNone)} AtLocal={Describe(e.AtLocal)}";
            var expected = Line(viaGet!);
            Line(viaBatch!).Should().Be(expected, $"batch get under {zone} with a {kind} value");
            Line(viaTransaction!).Should().Be(expected, $"transaction get under {zone} with a {kind} value");
            Line(viaPartiQl).Should().Be(expected, $"PartiQL under {zone} with a {kind} value");

            // what the rules say, written out: declared Utc is the UTC clock of the value (an Unspecified value is taken as local); no declared kind is the clock of the
            // value as it was written; declared Local is the local clock of the instant (an Unspecified value is taken as UTC)
            var offset = TimeZoneInfo.Local.GetUtcOffset(value);
            var utcClock = kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value - offset, DateTimeKind.Utc);
            viaGet!.AtUtc.Kind.Should().Be(DateTimeKind.Utc);
            viaGet.AtUtc.Ticks.Should().Be(utcClock.Ticks, $"declared Utc under {zone} with a {kind} value");
            viaGet.AtNone.Kind.Should().Be(DateTimeKind.Unspecified);
            viaGet.AtNone.Ticks.Should().Be(value.Ticks, $"no declared kind keeps the clock of the text under {zone} with a {kind} value");
            viaGet.AtLocal.Kind.Should().Be(DateTimeKind.Local);
            if (kind == DateTimeKind.Local && !OperatingSystem.IsWindows())
            {
                viaGet.AtLocal.Ticks.Should().Be(value.Ticks, $"declared Local, Local value, under {zone}");
                Line(viaGet).Should().Be(LiteralReadOfALocalValue[zone]);
            }
        });
    }
    public static readonly Dictionary<string, string> LiteralReadOfALocalValue = new()
    {
        ["UTC"] = "AtUtc=2025-03-04T09:30:00.1230000[Utc] AtNone=2025-03-04T09:30:00.1230000[Unspecified] AtLocal=2025-03-04T09:30:00.1230000[Local]",
        ["America/Chicago"] = "AtUtc=2025-03-04T15:30:00.1230000[Utc] AtNone=2025-03-04T09:30:00.1230000[Unspecified] AtLocal=2025-03-04T09:30:00.1230000[Local]",
        ["Asia/Tokyo"] = "AtUtc=2025-03-04T00:30:00.1230000[Utc] AtNone=2025-03-04T09:30:00.1230000[Unspecified] AtLocal=2025-03-04T09:30:00.1230000[Local]",
    };
    // Proves (spec 7.1): DynamoDB compares S values by their UTF-8 bytes, so a column that holds text with different zone designators does not sort by instant.
    // The item with the offset text 2025-03-04T20:30:00-06:00 (02:30Z on 5 March) comes back before the item with 2025-03-04T22:00:00Z although it is later.
    [Fact]
    public async Task SortKeyWithDifferentZoneDesignators_ComesBackInByteOrderNotInInstantOrder()
    {
        await DynamoDb.PutItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "order" }, ["sk"] = new() { S = "2025-03-04T22:00:00.0000000Z" } }).ConfigureAwait(false);
        await DynamoDb.PutItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "order" }, ["sk"] = new() { S = "2025-03-04T20:30:00.0000000-06:00" } }).ConfigureAwait(false);
        var items = await _table.DateTimeConditionE2eItems.Query(x => x.Pk == "order").ToListAsync().ConfigureAwait(false);
        items.Select(i => i.Sk).Should().Equal(
            new DateTime(2025, 3, 5, 2, 30, 0, DateTimeKind.Utc),
            new DateTime(2025, 3, 4, 22, 0, 0, DateTimeKind.Utc));
        items[0].Sk.Should().BeAfter(items[1].Sk, "the first item is the later instant");
    }
}
