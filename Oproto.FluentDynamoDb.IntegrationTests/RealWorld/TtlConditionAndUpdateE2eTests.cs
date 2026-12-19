using System.Linq.Expressions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// GitHub issue #391: a lambda condition, filter or update value on a <c>[TimeToLive]</c> property is the number that a Put
/// writes (the Unix seconds of the UTC instant, in an <c>N</c>), for <c>DateTime</c>, <c>DateTime?</c>, <c>DateTimeOffset</c> and
/// <c>DateTimeOffset?</c>. Before the fix the translators wrote ISO text in an <c>S</c>, so a condition never matched and an update
/// replaced the number with text that the DynamoDB TTL sweeper ignores. The tests store with a Put and then find and update the item
/// with DynamoDB Local, under the zones UTC, America/Chicago and Asia/Tokyo (see <see cref="ProcessTimeZone"/>).
/// </summary>
[Collection("DynamoDB Local TimeZone")]
[Trait("Category", "Integration")]
[Trait("Feature", "TimeToLive")]
[Trait("Category", "TimeZone")]
public class TtlConditionAndUpdateE2eTests : IntegrationTestBase
{
    private TtlDateTimeE2eTable _dateTime = null!;
    private TtlNullableDateTimeE2eTable _nullableDateTime = null!;
    private TtlDateTimeOffsetE2eTable _dateTimeOffset = null!;
    private TtlNullableDateTimeOffsetE2eTable _nullableDateTimeOffset = null!;
    private TtlFormattedE2eTable _formatted = null!;
    private readonly List<string> _tables = new();

    public TtlConditionAndUpdateE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    private readonly TableCreationOptions _creation = new() { WaitForActive = true };

    // Each test creates only the tables it uses: a table takes about a second to create.
    private async Task UseDateTimeAsync() =>
        _dateTime = new TtlDateTimeE2eTable(DynamoDb, await CreateAsync("a", name => TtlDateTimeE2eTable.CreateTableAsync(DynamoDb, name, _creation)).ConfigureAwait(false), options: null);

    private async Task UseNullableDateTimeAsync() =>
        _nullableDateTime = new TtlNullableDateTimeE2eTable(DynamoDb, await CreateAsync("b", name => TtlNullableDateTimeE2eTable.CreateTableAsync(DynamoDb, name, _creation)).ConfigureAwait(false), options: null);

    private async Task UseDateTimeOffsetAsync()
    {
        _dateTimeOffset = new TtlDateTimeOffsetE2eTable(DynamoDb, await CreateAsync("c", name => TtlDateTimeOffsetE2eTable.CreateTableAsync(DynamoDb, name, _creation)).ConfigureAwait(false), options: null);
        _nullableDateTimeOffset = new TtlNullableDateTimeOffsetE2eTable(DynamoDb, await CreateAsync("d", name => TtlNullableDateTimeOffsetE2eTable.CreateTableAsync(DynamoDb, name, _creation)).ConfigureAwait(false), options: null);
    }

    private async Task UseFormattedAsync() =>
        _formatted = new TtlFormattedE2eTable(DynamoDb, await CreateAsync("e", name => TtlFormattedE2eTable.CreateTableAsync(DynamoDb, name, _creation)).ConfigureAwait(false), options: null);

    private async Task<string> CreateAsync(string suffix, Func<string, Task> create)
    {
        var name = $"{TableName}_{suffix}";
        await create(name);
        _tables.Add(name);
        return name;
    }

    public override async Task DisposeAsync()
    {
        foreach (var name in _tables)
        {
            try { await DynamoDb.DeleteTableAsync(name); }
            catch (ResourceNotFoundException) { }
        }
        await base.DisposeAsync();
    }

    private async Task<Dictionary<string, AttributeValue>> StoredAsync(string table, string pk) =>
        (await DynamoDb.GetItemAsync(table, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } }).ConfigureAwait(false)).Item;

    /// <summary>The number that the generated mapper writes for a value: the rule a Put applies.</summary>
    private static string PutSeconds(DateTime value) => TtlDateTimeE2eItem.ToDynamoDb(new TtlDateTimeE2eItem { Pk = "p", Ttl = value })["ttl"].N;

    private static string PutSeconds(DateTimeOffset value) => TtlDateTimeOffsetE2eItem.ToDynamoDb(new TtlDateTimeOffsetE2eItem { Pk = "p", Ttl = value })["ttl"].N;

    /// <summary>Every captured value of a request that is not the partition key: the text or number of the TTL conditions.</summary>
    private static IEnumerable<AttributeValue> TtlValues(IDictionary<string, AttributeValue> values, params string[] except) =>
        values.Values.Where(v => v.S == null || !except.Contains(v.S));

    private static async Task ShouldFailTheConditionAsync(Func<Task> act) =>
        (await act.Should().ThrowAsync<Exception>()).Which.ToString().Should().Contain("ConditionalCheckFailedException");

    // Proves (DynamoDB Local): an item written with a Put is found by a filter on its [TimeToLive] DateTime, and the range filters
    // order by instant, for a value of every Kind in every zone. Before the fix every filter sent an S and matched nothing.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.ZonesAndKinds), MemberType = typeof(ProcessTimeZone))]
    public async Task DateTime_PutThenFilter_FindsTheItem(string zone, DateTimeKind kind)
    {
        await UseDateTimeAsync();
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var value = ProcessTimeZone.ClockValue(kind);
            var earlier = ProcessTimeZone.ClockValue(kind, hour: 7);
            var later = ProcessTimeZone.ClockValue(kind, hour: 11);
            await _dateTime.TtlDateTimeE2eItems.Put(new TtlDateTimeE2eItem { Pk = "find", Ttl = value }).PutAsync().ConfigureAwait(false);
            (await StoredAsync(_dateTime.Name, "find").ConfigureAwait(false))["ttl"].N.Should().Be(PutSeconds(value));

            async Task<int> CountAsync(Expression<Func<TtlDateTimeE2eItem, bool>> filter) =>
                (await _dateTime.TtlDateTimeE2eItems.Query(x => x.Pk == "find").WithFilter(filter).ToListAsync().ConfigureAwait(false)).Count;

            (await CountAsync(x => x.Ttl == value).ConfigureAwait(false)).Should().Be(1, "== the stored value");
            (await CountAsync(x => x.Ttl != value).ConfigureAwait(false)).Should().Be(0, "!= the stored value");
            (await CountAsync(x => x.Ttl >= value).ConfigureAwait(false)).Should().Be(1, ">= the stored value");
            (await CountAsync(x => x.Ttl < value).ConfigureAwait(false)).Should().Be(0, "< the stored value");
            (await CountAsync(x => x.Ttl > earlier).ConfigureAwait(false)).Should().Be(1, "> an earlier value");
            (await CountAsync(x => x.Ttl < later).ConfigureAwait(false)).Should().Be(1, "< a later value");
            (await CountAsync(x => x.Ttl < earlier).ConfigureAwait(false)).Should().Be(0, "< an earlier value");
            (await CountAsync(x => x.Ttl.Between(earlier, later)).ConfigureAwait(false)).Should().Be(1, "Between an earlier and a later value");
            (await CountAsync(x => x.Ttl.Between(later, later.AddHours(1))).ConfigureAwait(false)).Should().Be(0, "Between two later values");
        });
    }

    // Proves (DynamoDB Local): the condition of a Put and of an Update matches the stored number.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.ZonesAndKinds), MemberType = typeof(ProcessTimeZone))]
    public async Task DateTime_PutAndUpdateConditions_MatchTheStoredNumber(string zone, DateTimeKind kind)
    {
        await UseDateTimeAsync();
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var value = ProcessTimeZone.ClockValue(kind);
            var earlier = ProcessTimeZone.ClockValue(kind, hour: 7);
            await _dateTime.TtlDateTimeE2eItems.Put(new TtlDateTimeE2eItem { Pk = "cond", Ttl = value }).PutAsync().ConfigureAwait(false);

            await _dateTime.TtlDateTimeE2eItems.Put(new TtlDateTimeE2eItem { Pk = "cond", Ttl = value, Note = "put" }).Where(x => x.Ttl == value).PutAsync().ConfigureAwait(false);
            await ShouldFailTheConditionAsync(() => _dateTime.TtlDateTimeE2eItems.Put(new TtlDateTimeE2eItem { Pk = "cond", Ttl = value, Note = "no" }).Where(x => x.Ttl < earlier).PutAsync()).ConfigureAwait(false);

            await _dateTime.TtlDateTimeE2eItems.Update("cond").Set(x => new TtlDateTimeE2eItemUpdateModel { Note = "updated" }).Where(x => x.Ttl >= value).UpdateAsync().ConfigureAwait(false);
            await ShouldFailTheConditionAsync(() => _dateTime.TtlDateTimeE2eItems.Update("cond").Set(x => new TtlDateTimeE2eItemUpdateModel { Note = "no" }).Where(x => x.Ttl < earlier).UpdateAsync()).ConfigureAwait(false);

            var stored = await StoredAsync(_dateTime.Name, "cond").ConfigureAwait(false);
            stored["note"].S.Should().Be("updated");
            stored["ttl"].N.Should().Be(PutSeconds(value));
        });
    }

    // Proves (DynamoDB Local): an update writes the number a Put writes, so the stored attribute keeps the type that the TTL sweeper reads.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.ZonesAndKinds), MemberType = typeof(ProcessTimeZone))]
    public async Task DateTime_Update_StoresTheNumberAPutWrites(string zone, DateTimeKind kind)
    {
        await UseDateTimeAsync();
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var original = ProcessTimeZone.ClockValue(kind, hour: 7);
            var value = ProcessTimeZone.ClockValue(kind, hour: 11);
            await _dateTime.TtlDateTimeE2eItems.Put(new TtlDateTimeE2eItem { Pk = "upd", Ttl = original }).PutAsync().ConfigureAwait(false);

            await _dateTime.TtlDateTimeE2eItems.Update("upd").Set(x => new TtlDateTimeE2eItemUpdateModel { Ttl = value }).UpdateAsync().ConfigureAwait(false);
            var stored = await StoredAsync(_dateTime.Name, "upd").ConfigureAwait(false);
            stored["ttl"].S.Should().BeNull("the TTL attribute stays a number");
            stored["ttl"].N.Should().Be(PutSeconds(value));
            (await _dateTime.TtlDateTimeE2eItems.GetAsync("upd").ConfigureAwait(false))!.Ttl.Should().Be(value.ToUniversalTime().AddTicks(-(value.ToUniversalTime().Ticks % TimeSpan.TicksPerSecond)));

            // IfNotExists writes the number as well, on an item that has no TTL attribute yet
            await _dateTime.TtlDateTimeE2eItems.Update("ine").Set(x => new TtlDateTimeE2eItemUpdateModel { Ttl = x.Ttl.IfNotExists(value) }).UpdateAsync().ConfigureAwait(false);
            (await StoredAsync(_dateTime.Name, "ine").ConfigureAwait(false))["ttl"].N.Should().Be(PutSeconds(value));
        });
    }

    // Proves: the values of every request path are the number a Put writes (no S), whatever the zone and the Kind of the value.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.ZonesAndKinds), MemberType = typeof(ProcessTimeZone))]
    public async Task DateTime_RequestValues_AreTheNumberAPutWrites(string zone, DateTimeKind kind)
    {
        _dateTime = new TtlDateTimeE2eTable(DynamoDb, TableName + "_req", options: null);
        await ProcessTimeZone.RunAsync(zone, () =>
        {
            var value = ProcessTimeZone.ClockValue(kind);
            var expected = PutSeconds(value);
            var items = _dateTime.TtlDateTimeE2eItems;
            var requests = new List<(string Path, IDictionary<string, AttributeValue> Values)>
            {
                ("filter ==", items.Query(x => x.Pk == "p").WithFilter(x => x.Ttl == value).ToQueryRequest().ExpressionAttributeValues),
                ("filter <", items.Query(x => x.Pk == "p").WithFilter(x => x.Ttl < value).ToQueryRequest().ExpressionAttributeValues),
                ("filter >=", items.Query(x => x.Pk == "p").WithFilter(x => x.Ttl >= value).ToQueryRequest().ExpressionAttributeValues),
                ("filter value on the left", items.Query(x => x.Pk == "p").WithFilter(x => value > x.Ttl).ToQueryRequest().ExpressionAttributeValues),
                ("put condition", items.Put(new TtlDateTimeE2eItem { Pk = "p", Ttl = value }).Where(x => x.Ttl == value).ToPutItemRequest().ExpressionAttributeValues),
                ("update condition", items.Update("p").Set(x => new TtlDateTimeE2eItemUpdateModel { Note = "n" }).Where(x => x.Ttl == value).ToUpdateItemRequest().ExpressionAttributeValues),
                ("update set", items.Update("p").Set(x => new TtlDateTimeE2eItemUpdateModel { Ttl = value }).ToUpdateItemRequest().ExpressionAttributeValues),
                ("update if_not_exists", items.Update("p").Set(x => new TtlDateTimeE2eItemUpdateModel { Ttl = x.Ttl.IfNotExists(value) }).ToUpdateItemRequest().ExpressionAttributeValues),
            };
            foreach (var (path, values) in requests)
            {
                var ttlValues = TtlValues(values, "p", "n").ToList();
                ttlValues.Should().ContainSingle($"{path} under {zone} with a {kind} value");
                ttlValues[0].S.Should().BeNull($"{path} sends a number");
                ttlValues[0].N.Should().Be(expected, $"{path} under {zone} with a {kind} value");
            }
            return Task.CompletedTask;
        });
    }

    // Proves (DynamoDB Local): the nullable forms, a DateTime? value and a DateTime? property, behave like the non-nullable one.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.ZonesAndKinds), MemberType = typeof(ProcessTimeZone))]
    public async Task NullableDateTime_PutFilterAndUpdate_UseTheNumber(string zone, DateTimeKind kind)
    {
        await UseNullableDateTimeAsync();
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            DateTime value = ProcessTimeZone.ClockValue(kind);
            DateTime? maybe = value;
            var later = ProcessTimeZone.ClockValue(kind, hour: 11);
            await _nullableDateTime.TtlNullableDateTimeE2eItems.Put(new TtlNullableDateTimeE2eItem { Pk = "n", Ttl = value }).PutAsync().ConfigureAwait(false);

            async Task<int> CountAsync(Expression<Func<TtlNullableDateTimeE2eItem, bool>> filter) =>
                (await _nullableDateTime.TtlNullableDateTimeE2eItems.Query(x => x.Pk == "n").WithFilter(filter).ToListAsync().ConfigureAwait(false)).Count;

            (await CountAsync(x => x.Ttl == value).ConfigureAwait(false)).Should().Be(1, "== a DateTime value");
            (await CountAsync(x => x.Ttl == maybe).ConfigureAwait(false)).Should().Be(1, "== a DateTime? value");
            (await CountAsync(x => x.Ttl >= maybe).ConfigureAwait(false)).Should().Be(1, ">= a DateTime? value");
            (await CountAsync(x => x.Ttl < maybe).ConfigureAwait(false)).Should().Be(0, "< a DateTime? value");
            (await CountAsync(x => x.Ttl >= value && x.Ttl <= later).ConfigureAwait(false)).Should().Be(1, "in the range");

            await _nullableDateTime.TtlNullableDateTimeE2eItems.Update("n").Set(x => new TtlNullableDateTimeE2eItemUpdateModel { Ttl = later }).Where(x => x.Ttl == maybe).UpdateAsync().ConfigureAwait(false);
            var stored = await StoredAsync(_nullableDateTime.Name, "n").ConfigureAwait(false);
            stored["ttl"].S.Should().BeNull();
            stored["ttl"].N.Should().Be(PutSeconds(later));

            DateTime? assigned = value;
            await _nullableDateTime.TtlNullableDateTimeE2eItems.Update("n").Set(x => new TtlNullableDateTimeE2eItemUpdateModel { Ttl = assigned }).UpdateAsync().ConfigureAwait(false);
            (await StoredAsync(_nullableDateTime.Name, "n").ConfigureAwait(false))["ttl"].N.Should().Be(PutSeconds(value), "a DateTime? value is written like a DateTime");
        });
    }

    // Proves (DynamoDB Local): a [TimeToLive] DateTimeOffset is compared and written as Unix seconds, for offsets that differ from the process zone.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.Zones), MemberType = typeof(ProcessTimeZone))]
    public async Task DateTimeOffset_PutFilterAndUpdate_UseTheNumber(string zone)
    {
        await UseDateTimeOffsetAsync();
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var value = new DateTimeOffset(2025, 3, 4, 9, 30, 0, 123, TimeSpan.FromHours(5.5));
            var earlier = value.AddHours(-2);
            var later = value.AddHours(2);
            DateTimeOffset? maybe = value;
            await _dateTimeOffset.TtlDateTimeOffsetE2eItems.Put(new TtlDateTimeOffsetE2eItem { Pk = "o", Ttl = value }).PutAsync().ConfigureAwait(false);
            await _nullableDateTimeOffset.TtlNullableDateTimeOffsetE2eItems.Put(new TtlNullableDateTimeOffsetE2eItem { Pk = "o", Ttl = value }).PutAsync().ConfigureAwait(false);

            async Task<int> CountAsync(Expression<Func<TtlDateTimeOffsetE2eItem, bool>> filter) =>
                (await _dateTimeOffset.TtlDateTimeOffsetE2eItems.Query(x => x.Pk == "o").WithFilter(filter).ToListAsync().ConfigureAwait(false)).Count;
            async Task<int> CountNullableAsync(Expression<Func<TtlNullableDateTimeOffsetE2eItem, bool>> filter) =>
                (await _nullableDateTimeOffset.TtlNullableDateTimeOffsetE2eItems.Query(x => x.Pk == "o").WithFilter(filter).ToListAsync().ConfigureAwait(false)).Count;

            (await CountAsync(x => x.Ttl == value).ConfigureAwait(false)).Should().Be(1);
            (await CountAsync(x => x.Ttl == value.ToUniversalTime()).ConfigureAwait(false)).Should().Be(1, "the same instant at another offset");
            (await CountAsync(x => x.Ttl == maybe).ConfigureAwait(false)).Should().Be(1, "a DateTimeOffset? value");
            (await CountAsync(x => x.Ttl > earlier && x.Ttl < later).ConfigureAwait(false)).Should().Be(1);
            (await CountAsync(x => x.Ttl.Between(earlier, later)).ConfigureAwait(false)).Should().Be(1);
            (await CountAsync(x => x.Ttl < earlier).ConfigureAwait(false)).Should().Be(0);
            (await CountNullableAsync(x => x.Ttl == value).ConfigureAwait(false)).Should().Be(1);
            (await CountNullableAsync(x => x.Ttl == maybe).ConfigureAwait(false)).Should().Be(1);
            (await CountNullableAsync(x => x.Ttl >= earlier && x.Ttl <= later).ConfigureAwait(false)).Should().Be(1);

            await _dateTimeOffset.TtlDateTimeOffsetE2eItems.Update("o").Set(x => new TtlDateTimeOffsetE2eItemUpdateModel { Ttl = later }).Where(x => x.Ttl == value).UpdateAsync().ConfigureAwait(false);
            var stored = await StoredAsync(_dateTimeOffset.Name, "o").ConfigureAwait(false);
            stored["ttl"].S.Should().BeNull();
            stored["ttl"].N.Should().Be(PutSeconds(later));
            await _nullableDateTimeOffset.TtlNullableDateTimeOffsetE2eItems.Update("o").Set(x => new TtlNullableDateTimeOffsetE2eItemUpdateModel { Ttl = later }).Where(x => x.Ttl == maybe).UpdateAsync().ConfigureAwait(false);
            var storedNullable = await StoredAsync(_nullableDateTimeOffset.Name, "o").ConfigureAwait(false);
            storedNullable["ttl"].S.Should().BeNull();
            storedNullable["ttl"].N.Should().Be(PutSeconds(later));
            await _dateTimeOffset.TtlDateTimeOffsetE2eItems.Update("ine").Set(x => new TtlDateTimeOffsetE2eItemUpdateModel { Ttl = x.Ttl.IfNotExists(value) }).UpdateAsync().ConfigureAwait(false);
            (await StoredAsync(_dateTimeOffset.Name, "ine").ConfigureAwait(false))["ttl"].N.Should().Be(PutSeconds(value));
        });
    }

    // Proves (DynamoDB Local): the Format and DateTimeKind that a [TimeToLive] property also declares are ignored, as the mapper ignores them.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.Zones), MemberType = typeof(ProcessTimeZone))]
    public async Task FormattedTtl_IgnoresFormatAndKind_LikeThePut(string zone)
    {
        await UseFormattedAsync();
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var value = new DateTime(2025, 3, 4, 22, 30, 0, DateTimeKind.Utc);
            var later = value.AddHours(3);
            await _formatted.TtlFormattedE2eItems.Put(new TtlFormattedE2eItem { Pk = "f", Ttl = value }).PutAsync().ConfigureAwait(false);
            var seconds = (await StoredAsync(_formatted.Name, "f").ConfigureAwait(false))["ttl"].N;
            seconds.Should().NotBeNull("a Put writes a number although a Format is declared");

            (await _formatted.TtlFormattedE2eItems.Query(x => x.Pk == "f").WithFilter(x => x.Ttl == value).ToListAsync().ConfigureAwait(false)).Should().HaveCount(1);
            (await _formatted.TtlFormattedE2eItems.Query(x => x.Pk == "f").WithFilter(x => x.Ttl < later).ToListAsync().ConfigureAwait(false)).Should().HaveCount(1);
            await _formatted.TtlFormattedE2eItems.Update("f").Set(x => new TtlFormattedE2eItemUpdateModel { Ttl = later }).UpdateAsync().ConfigureAwait(false);
            var stored = await StoredAsync(_formatted.Name, "f").ConfigureAwait(false);
            stored["ttl"].S.Should().BeNull();
            long.Parse(stored["ttl"].N).Should().Be(long.Parse(seconds) + 3 * 3600);
        });
    }

    // Proves (DynamoDB Local): the job of docs/reference/DataMigration.md (group 7) finds an item whose TTL attribute an old update wrote as
    // ISO text, writes the Unix seconds, and leaves an item that holds a number alone. The item is then found by a condition on its value.
    [Fact]
    public async Task LegacyTextTtl_IsRepairedByTheDocumentedJob()
    {
        await UseDateTimeAsync();
        var value = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc);
        var table = _dateTime.Name;
        await DynamoDb.PutItemAsync(table, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "old" },
            ["ttl"] = new() { S = value.ToString("o", System.Globalization.CultureInfo.InvariantCulture) },
        });
        await _dateTime.TtlDateTimeE2eItems.Put(new TtlDateTimeE2eItem { Pk = "new", Ttl = value }).PutAsync();

        // the job of the documentation, with the table name of this test
        var scan = new ScanRequest
        {
            TableName = table,
            FilterExpression = "attribute_type(#ttl, :string)",
            ExpressionAttributeNames = new() { ["#ttl"] = "ttl" },
            ExpressionAttributeValues = new() { [":string"] = new AttributeValue { S = "S" } }
        };
        var repaired = new List<string>();
        ScanResponse page;
        do
        {
            page = await DynamoDb.ScanAsync(scan);
            foreach (var item in page.Items)
            {
                var text = item["ttl"].S;
                var seconds = DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal).ToUnixTimeSeconds();
                await DynamoDb.UpdateItemAsync(new UpdateItemRequest
                {
                    TableName = table,
                    Key = new() { ["pk"] = item["pk"] },
                    UpdateExpression = "SET #ttl = :seconds",
                    ConditionExpression = "#ttl = :old",
                    ExpressionAttributeNames = new() { ["#ttl"] = "ttl" },
                    ExpressionAttributeValues = new()
                    {
                        [":seconds"] = new AttributeValue { N = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture) },
                        [":old"] = new AttributeValue { S = text }
                    }
                });
                repaired.Add(item["pk"].S);
            }
            scan.ExclusiveStartKey = page.LastEvaluatedKey;
        } while (page.LastEvaluatedKey is { Count: > 0 });

        repaired.Should().Equal("old");
        (await StoredAsync(table, "old"))["ttl"].N.Should().Be(PutSeconds(value));
        (await _dateTime.TtlDateTimeE2eItems.Query(x => x.Pk == "old").WithFilter(x => x.Ttl == value).ToListAsync()).Should().HaveCount(1);
    }
}
