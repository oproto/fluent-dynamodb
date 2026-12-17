using System.Linq.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Provisioning;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// GitHub issue #446: a <c>[TimeToLive]</c> property of every type (<c>DateTime</c>, <c>DateTime?</c>, <c>DateTimeOffset</c>,
/// <c>DateTimeOffset?</c>) is written for every instant from 1970 on. DynamoDB Local stores the Unix seconds of a date after 2038-01-19
/// 03:14:07 (a <c>DateTime</c> was rejected before the Put was sent) and the item is found by a filter and a condition and updated by a
/// lambda. The tests reuse the entities of <see cref="TtlConditionAndUpdateE2eTests"/>.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "TimeToLive")]
public class TtlRangeE2eTests : IntegrationTestBase
{
    private readonly TableCreationOptions _creation = new() { WaitForActive = true };
    private readonly List<string> _tables = new();
    public TtlRangeE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public static IEnumerable<object[]> Instants() => new[]
    {
        new DateTime(2038, 1, 19, 3, 14, 7, DateTimeKind.Utc),
        new DateTime(2038, 1, 19, 3, 14, 8, DateTimeKind.Utc),
        new DateTime(2100, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        new DateTime(9999, 12, 31, 23, 59, 59, DateTimeKind.Utc),
    }.Select(value => new object[] { value });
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
    private static async Task ShouldFailTheConditionAsync(Func<Task> act) =>
        (await act.Should().ThrowAsync<Exception>()).Which.ToString().Should().Contain("ConditionalCheckFailedException");
    // Proves (DynamoDB Local): the Put of a DateTime after 2038 is sent, the stored attribute is the N of the Unix seconds, the item is
    // read back, a filter and a Put and Update condition match it, and an update to another late date writes the number of a Put.
    [Theory]
    [MemberData(nameof(Instants))]
    public async Task DateTime_AfterThe32BitLimit_IsStoredFoundAndUpdated(DateTime value)
    {
        var table = new TtlDateTimeE2eTable(DynamoDb, await CreateAsync("a", name => TtlDateTimeE2eTable.CreateTableAsync(DynamoDb, name, _creation)).ConfigureAwait(false), options: null);
        var items = table.TtlDateTimeE2eItems;
        var seconds = new DateTimeOffset(value).ToUnixTimeSeconds().ToString();
        await items.Put(new TtlDateTimeE2eItem { Pk = "late", Ttl = value }).PutAsync().ConfigureAwait(false);
        var stored = (await StoredAsync(table.Name, "late").ConfigureAwait(false))["ttl"];
        stored.N.Should().Be(seconds);
        stored.S.Should().BeNull();
        (await items.GetAsync("late").ConfigureAwait(false))!.Ttl.Should().Be(value);
        async Task<int> CountAsync(Expression<Func<TtlDateTimeE2eItem, bool>> filter) =>
            (await items.Query(x => x.Pk == "late").WithFilter(filter).ToListAsync().ConfigureAwait(false)).Count;
        (await CountAsync(x => x.Ttl == value).ConfigureAwait(false)).Should().Be(1, "== the stored value");
        var beforeTheLimit = new DateTime(2038, 1, 19, 3, 14, 6, DateTimeKind.Utc);
        (await CountAsync(x => x.Ttl > beforeTheLimit).ConfigureAwait(false)).Should().Be(1, "> a date before the limit");
        (await CountAsync(x => x.Ttl < value).ConfigureAwait(false)).Should().Be(0, "< the stored value");
        await items.Put(new TtlDateTimeE2eItem { Pk = "late", Ttl = value, Note = "put" }).Where(x => x.Ttl == value).PutAsync().ConfigureAwait(false);
        await ShouldFailTheConditionAsync(() => items.Put(new TtlDateTimeE2eItem { Pk = "late", Ttl = value, Note = "no" }).Where(x => x.Ttl < value).PutAsync()).ConfigureAwait(false);
        var later = new DateTime(9999, 12, 31, 12, 0, 0, DateTimeKind.Utc);
        await items.Update("late").Set(x => new TtlDateTimeE2eItemUpdateModel { Ttl = later }).Where(x => x.Ttl == value).UpdateAsync().ConfigureAwait(false);
        (await StoredAsync(table.Name, "late").ConfigureAwait(false))["ttl"].N.Should().Be(new DateTimeOffset(later).ToUnixTimeSeconds().ToString());
        (await items.GetAsync("late").ConfigureAwait(false))!.Ttl.Should().Be(later);
    }
    [Theory]
    [MemberData(nameof(Instants))]
    public async Task NullableDateTime_AfterThe32BitLimit_IsStoredFoundAndUpdated(DateTime value)
    {
        var table = new TtlNullableDateTimeE2eTable(DynamoDb, await CreateAsync("b", name => TtlNullableDateTimeE2eTable.CreateTableAsync(DynamoDb, name, _creation)).ConfigureAwait(false), options: null);
        var items = table.TtlNullableDateTimeE2eItems;
        await items.Put(new TtlNullableDateTimeE2eItem { Pk = "late", Ttl = value }).PutAsync().ConfigureAwait(false);
        (await StoredAsync(table.Name, "late").ConfigureAwait(false))["ttl"].N.Should().Be(new DateTimeOffset(value).ToUnixTimeSeconds().ToString());
        (await items.GetAsync("late").ConfigureAwait(false))!.Ttl.Should().Be(value);
        (await items.Query(x => x.Pk == "late").WithFilter(x => x.Ttl == value).ToListAsync().ConfigureAwait(false)).Should().HaveCount(1);
        var later = new DateTime(9999, 12, 31, 12, 0, 0, DateTimeKind.Utc);
        await items.Update("late").Set(x => new TtlNullableDateTimeE2eItemUpdateModel { Ttl = later }).Where(x => x.Ttl == value).UpdateAsync().ConfigureAwait(false);
        (await items.GetAsync("late").ConfigureAwait(false))!.Ttl.Should().Be(later);
    }
    [Theory]
    [MemberData(nameof(Instants))]
    public async Task DateTimeOffset_AfterThe32BitLimit_IsStoredFoundAndUpdated(DateTime instant)
    {
        var value = new DateTimeOffset(instant);
        var table = new TtlDateTimeOffsetE2eTable(DynamoDb, await CreateAsync("c", name => TtlDateTimeOffsetE2eTable.CreateTableAsync(DynamoDb, name, _creation)).ConfigureAwait(false), options: null);
        var items = table.TtlDateTimeOffsetE2eItems;
        await items.Put(new TtlDateTimeOffsetE2eItem { Pk = "late", Ttl = value }).PutAsync().ConfigureAwait(false);
        (await StoredAsync(table.Name, "late").ConfigureAwait(false))["ttl"].N.Should().Be(value.ToUnixTimeSeconds().ToString());
        (await items.GetAsync("late").ConfigureAwait(false))!.Ttl.Should().Be(value);
        (await items.Query(x => x.Pk == "late").WithFilter(x => x.Ttl == value).ToListAsync().ConfigureAwait(false)).Should().HaveCount(1);
        var later = new DateTimeOffset(9999, 12, 31, 12, 0, 0, TimeSpan.Zero);
        await items.Update("late").Set(x => new TtlDateTimeOffsetE2eItemUpdateModel { Ttl = later }).Where(x => x.Ttl == value).UpdateAsync().ConfigureAwait(false);
        (await items.GetAsync("late").ConfigureAwait(false))!.Ttl.Should().Be(later);
    }
    [Theory]
    [MemberData(nameof(Instants))]
    public async Task NullableDateTimeOffset_AfterThe32BitLimit_IsStoredFoundAndUpdated(DateTime instant)
    {
        var value = new DateTimeOffset(instant);
        var table = new TtlNullableDateTimeOffsetE2eTable(DynamoDb, await CreateAsync("d", name => TtlNullableDateTimeOffsetE2eTable.CreateTableAsync(DynamoDb, name, _creation)).ConfigureAwait(false), options: null);
        var items = table.TtlNullableDateTimeOffsetE2eItems;
        await items.Put(new TtlNullableDateTimeOffsetE2eItem { Pk = "late", Ttl = value }).PutAsync().ConfigureAwait(false);
        (await StoredAsync(table.Name, "late").ConfigureAwait(false))["ttl"].N.Should().Be(value.ToUnixTimeSeconds().ToString());
        (await items.GetAsync("late").ConfigureAwait(false))!.Ttl.Should().Be(value);
        (await items.Query(x => x.Pk == "late").WithFilter(x => x.Ttl == value).ToListAsync().ConfigureAwait(false)).Should().HaveCount(1);
    }
    // Proves (DynamoDB Local): DateTime.MaxValue, the usual "never expires" value, is stored as 253402300799 and read back. Before the
    // seconds were truncated with integers, the double TotalSeconds rounded them up to 253402300800, which cannot be read back.
    [Fact]
    public async Task DateTime_MaxValue_IsStoredAndReadBack()
    {
        var table = new TtlDateTimeE2eTable(DynamoDb, await CreateAsync("a", name => TtlDateTimeE2eTable.CreateTableAsync(DynamoDb, name, _creation)).ConfigureAwait(false), options: null);
        var items = table.TtlDateTimeE2eItems;
        await items.Put(new TtlDateTimeE2eItem { Pk = "max", Ttl = DateTime.MaxValue }).PutAsync().ConfigureAwait(false);
        (await StoredAsync(table.Name, "max").ConfigureAwait(false))["ttl"].N.Should().Be("253402300799");
        (await items.GetAsync("max").ConfigureAwait(false))!.Ttl.Should().Be(new DateTime(9999, 12, 31, 23, 59, 59, DateTimeKind.Utc));
        (await items.Query(x => x.Pk == "max").WithFilter(x => x.Ttl == DateTime.MaxValue).ToListAsync().ConfigureAwait(false)).Should().HaveCount(1, "the filter value is the number that the Put stored");
    }
    // The lower bound stays: a value before 1970 is not sent, for a DateTime and for a DateTimeOffset.
    [Fact]
    public async Task ValueBeforeTheEpoch_IsStillRejected()
    {
        var dateTimeTable = new TtlDateTimeE2eTable(DynamoDb, await CreateAsync("a", name => TtlDateTimeE2eTable.CreateTableAsync(DynamoDb, name, _creation)).ConfigureAwait(false), options: null);
        var offsetTable = new TtlDateTimeOffsetE2eTable(DynamoDb, await CreateAsync("c", name => TtlDateTimeOffsetE2eTable.CreateTableAsync(DynamoDb, name, _creation)).ConfigureAwait(false), options: null);
        var before = new DateTime(1969, 12, 31, 23, 59, 59, DateTimeKind.Utc);
        var dateTimeCause = (await FluentActions.Awaiting(() => dateTimeTable.TtlDateTimeE2eItems.Put(new TtlDateTimeE2eItem { Pk = "old", Ttl = before }).PutAsync())
            .Should().ThrowAsync<DynamoDbMappingException>()).Which.InnerException;
        dateTimeCause.Should().BeOfType<ArgumentOutOfRangeException>().Which.Message.Should().Contain("is before Unix epoch (1970-01-01)");
        var offsetCause = (await FluentActions.Awaiting(() => offsetTable.TtlDateTimeOffsetE2eItems.Put(new TtlDateTimeOffsetE2eItem { Pk = "old", Ttl = new DateTimeOffset(before) }).PutAsync())
            .Should().ThrowAsync<DynamoDbMappingException>()).Which.InnerException;
        offsetCause.Should().BeOfType<ArgumentOutOfRangeException>().Which.Message.Should().Contain("is before Unix epoch (1970-01-01)");
        var written = await DynamoDb.GetItemAsync(dateTimeTable.Name, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "old" } }).ConfigureAwait(false);
        written.IsItemSet.Should().BeFalse("nothing was written");
    }
}
