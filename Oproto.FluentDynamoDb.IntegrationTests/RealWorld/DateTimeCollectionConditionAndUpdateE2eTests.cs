using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// The merge of #378 (the condition and update VALUES of a lambda apply the declared <c>DateTimeKind</c> and <c>Format</c>)
/// with #380 and #385 (a Put and a whole-value update apply them to the elements of a <c>List&lt;DateTime&gt;</c> and to the
/// values of a <c>Dictionary&lt;string, DateTime&gt;</c>). A whole list or dictionary that a lambda condition compares with a
/// property, or that an update assigns to it, must be the attribute that a Put writes for the same value, whatever the
/// process time zone and whatever <c>Kind</c> the elements have. The zone is set in process through <c>TZ</c>.
/// </summary>
[Collection("DynamoDB Local TimeZone")]
[Trait("Category", "Integration")]
[Trait("Feature", "DateTimeKind")]
[Trait("Category", "TimeZone")]
public class DateTimeCollectionConditionAndUpdateE2eTests : IntegrationTestBase
{
    private readonly string _formatTableName;
    private readonly string _dictionaryTableName;
    private DateTimeListE2eTable _lists = null!;
    private DateTimeListFormatE2eTable _formatLists = null!;
    private DateTimeDictionaryE2eTable _dictionaries = null!;

    public DateTimeCollectionConditionAndUpdateE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
        _formatTableName = TableName + "_f";
        _dictionaryTableName = TableName + "_d";
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        var options = new TableCreationOptions { WaitForActive = true };
        await DateTimeListE2eTable.CreateTableAsync(DynamoDb, TableName, options);
        await DateTimeListFormatE2eTable.CreateTableAsync(DynamoDb, _formatTableName, options);
        await DateTimeDictionaryE2eTable.CreateTableAsync(DynamoDb, _dictionaryTableName, options);
        _lists = new DateTimeListE2eTable(DynamoDb, TableName, options: null);
        _formatLists = new DateTimeListFormatE2eTable(DynamoDb, _formatTableName, options: null);
        _dictionaries = new DateTimeDictionaryE2eTable(DynamoDb, _dictionaryTableName, options: null);
    }

    public override async Task DisposeAsync()
    {
        foreach (var name in new[] { TableName, _formatTableName, _dictionaryTableName })
        {
            try { await DynamoDb.DeleteTableAsync(name); }
            catch (ResourceNotFoundException) { }
        }
        await base.DisposeAsync();
    }

    public static IEnumerable<object[]> Zones() => ProcessTimeZone.Zones();

    /// <summary>A Utc, a Local and an Unspecified element of the same clock time.</summary>
    private static List<DateTime> Elements() => new()
    {
        ProcessTimeZone.ClockValue(DateTimeKind.Utc),
        ProcessTimeZone.ClockValue(DateTimeKind.Local, hour: 11),
        ProcessTimeZone.ClockValue(DateTimeKind.Unspecified, hour: 13),
    };

    private static Dictionary<string, DateTime> Entries() => new()
    {
        ["utc"] = ProcessTimeZone.ClockValue(DateTimeKind.Utc),
        ["local"] = ProcessTimeZone.ClockValue(DateTimeKind.Local, hour: 11),
        ["unspecified"] = ProcessTimeZone.ClockValue(DateTimeKind.Unspecified, hour: 13),
    };

    private async Task<Dictionary<string, AttributeValue>> RawAsync(string tableName, string pk) =>
        (await DynamoDb.GetItemAsync(tableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } })).Item;

    private static string Describe(AttributeValue value) =>
        value.IsMSet ? "{" + string.Join(",", value.M.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + Describe(p.Value))) + "}"
        : value.IsLSet ? "[" + string.Join(",", value.L.Select(Describe)) + "]"
        : value.S ?? value.N ?? (value.NULL == true ? "NULL" : "?");

    private async Task<string?> MarkerAsync(string tableName, string pk) =>
        (await RawAsync(tableName, pk)).TryGetValue("marker", out var marker) ? marker.S : null;

    // Proves: a whole list in an update condition is the attribute a Put wrote, for a declared Utc and Local kind.
    [Theory]
    [MemberData(nameof(Zones))]
    public async Task WholeListCondition_FindsTheItemThatAPutWrote(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var elements = Elements();
            await _lists.DateTimeListE2eItems.Put(new DateTimeListE2eItem { Pk = "a", SlotsUtc = elements, SlotsLocal = elements }).PutAsync();

            await _lists.DateTimeListE2eItems.Update("a")
                .Set(x => new DateTimeListE2eItemUpdateModel { Marker = "utc" })
                .Where(x => x.SlotsUtc == elements)
                .UpdateAsync();
            (await MarkerAsync(TableName, "a")).Should().Be("utc", $"the whole SlotsUtc list must compare as the Put wrote it ({zone})");

            await _lists.DateTimeListE2eItems.Update("a")
                .Set(x => new DateTimeListE2eItemUpdateModel { Marker = "local" })
                .Where(x => x.SlotsLocal == elements)
                .UpdateAsync();
            (await MarkerAsync(TableName, "a")).Should().Be("local", $"the whole SlotsLocal list must compare as the Put wrote it ({zone})");

            var other = elements.Select(e => e.AddDays(1)).ToList();
            var act = async () => await _lists.DateTimeListE2eItems.Update("a")
                .Set(x => new DateTimeListE2eItemUpdateModel { Marker = "never" })
                .Where(x => x.SlotsUtc == other)
                .UpdateAsync();
            (await act.Should().ThrowAsync<Exception>("a different list must not match"))
                .Which.ToString().Should().Contain("ConditionalCheckFailedException");
        });
    }

    // Proves: a whole list in an update condition with a Format is the attribute a Put wrote.
    [Theory]
    [MemberData(nameof(Zones))]
    public async Task WholeListCondition_WithAFormat_FindsTheItemThatAPutWrote(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var elements = Elements();
            await _formatLists.DateTimeListFormatE2eItems.Put(new DateTimeListFormatE2eItem { Pk = "a", SlotsFormat = elements, SlotsNone = elements }).PutAsync();

            await _formatLists.DateTimeListFormatE2eItems.Update("a")
                .Set(x => new DateTimeListFormatE2eItemUpdateModel { Marker = "fmt" })
                .Where(x => x.SlotsFormat == elements)
                .UpdateAsync();
            (await MarkerAsync(_formatTableName, "a")).Should().Be("fmt", $"({zone})");

            await _formatLists.DateTimeListFormatE2eItems.Update("a")
                .Set(x => new DateTimeListFormatE2eItemUpdateModel { Marker = "none" })
                .Where(x => x.SlotsNone == elements)
                .UpdateAsync();
            (await MarkerAsync(_formatTableName, "a")).Should().Be("none", $"({zone})");
        });
    }

    // Proves: a whole dictionary in an update condition is the attribute a Put wrote.
    [Theory]
    [MemberData(nameof(Zones))]
    public async Task WholeDictionaryCondition_FindsTheItemThatAPutWrote(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var entries = Entries();
            await _dictionaries.DateTimeDictionaryE2eItems.Put(new DateTimeDictionaryE2eItem { Pk = "a", MomentsUtc = entries, MomentsLocalFormat = entries }).PutAsync();

            await _dictionaries.DateTimeDictionaryE2eItems.Update("a")
                .Set(x => new DateTimeDictionaryE2eItemUpdateModel { Marker = "utc" })
                .Where(x => x.MomentsUtc == entries)
                .UpdateAsync();
            (await MarkerAsync(_dictionaryTableName, "a")).Should().Be("utc", $"({zone})");

            await _dictionaries.DateTimeDictionaryE2eItems.Update("a")
                .Set(x => new DateTimeDictionaryE2eItemUpdateModel { Marker = "local" })
                .Where(x => x.MomentsLocalFormat == entries)
                .UpdateAsync();
            (await MarkerAsync(_dictionaryTableName, "a")).Should().Be("local", $"({zone})");
        });
    }

    // Proves: an update that assigns a whole list or dictionary stores the attribute a Put stores, with this PR's translator in between.
    [Theory]
    [MemberData(nameof(Zones))]
    public async Task WholeValueUpdate_StoresWhatAPutStores(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var elements = Elements();
            var entries = Entries();
            await _lists.DateTimeListE2eItems.Put(new DateTimeListE2eItem { Pk = "put", SlotsUtc = elements, SlotsLocal = elements }).PutAsync();
            await _lists.DateTimeListE2eItems.Put(new DateTimeListE2eItem { Pk = "set" }).PutAsync();
            await _lists.DateTimeListE2eItems.Update("set")
                .Set(x => new DateTimeListE2eItemUpdateModel { SlotsUtc = elements, SlotsLocal = elements })
                .UpdateAsync();
            foreach (var attribute in new[] { "slots_utc", "slots_local" })
            {
                Describe((await RawAsync(TableName, "set"))[attribute]).Should().Be(Describe((await RawAsync(TableName, "put"))[attribute]), $"{attribute} ({zone})");
            }

            await _formatLists.DateTimeListFormatE2eItems.Put(new DateTimeListFormatE2eItem { Pk = "put", SlotsFormat = elements, SlotsNone = elements }).PutAsync();
            await _formatLists.DateTimeListFormatE2eItems.Put(new DateTimeListFormatE2eItem { Pk = "set" }).PutAsync();
            await _formatLists.DateTimeListFormatE2eItems.Update("set")
                .Set(x => new DateTimeListFormatE2eItemUpdateModel { SlotsFormat = elements, SlotsNone = elements })
                .UpdateAsync();
            foreach (var attribute in new[] { "slots_fmt", "slots_none" })
            {
                Describe((await RawAsync(_formatTableName, "set"))[attribute]).Should().Be(Describe((await RawAsync(_formatTableName, "put"))[attribute]), $"{attribute} ({zone})");
            }

            await _dictionaries.DateTimeDictionaryE2eItems.Put(new DateTimeDictionaryE2eItem { Pk = "put", MomentsUtc = entries, MomentsLocalFormat = entries }).PutAsync();
            await _dictionaries.DateTimeDictionaryE2eItems.Put(new DateTimeDictionaryE2eItem { Pk = "set" }).PutAsync();
            await _dictionaries.DateTimeDictionaryE2eItems.Update("set")
                .Set(x => new DateTimeDictionaryE2eItemUpdateModel { MomentsUtc = entries, MomentsLocalFormat = entries })
                .UpdateAsync();
            foreach (var attribute in new[] { "moments_utc", "moments_local_fmt" })
            {
                Describe((await RawAsync(_dictionaryTableName, "set"))[attribute]).Should().Be(Describe((await RawAsync(_dictionaryTableName, "put"))[attribute]), $"{attribute} ({zone})");
            }
        });
    }
}
