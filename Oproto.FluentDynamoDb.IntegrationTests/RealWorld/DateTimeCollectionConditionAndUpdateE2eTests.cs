using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.SystemTextJson;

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
    private readonly string _jsonBlobTableName;
    private readonly string _nestedTableName;
    private DateTimeListE2eTable _lists = null!;
    private DateTimeListFormatE2eTable _formatLists = null!;
    private DateTimeDictionaryE2eTable _dictionaries = null!;
    private DateTimeJsonBlobE2eTable _jsonBlobs = null!;
    private DateTimeNestedColE2eTable _nested = null!;

    public DateTimeCollectionConditionAndUpdateE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
        _formatTableName = TableName + "_f";
        _dictionaryTableName = TableName + "_d";
        _jsonBlobTableName = TableName + "_j";
        _nestedTableName = TableName + "_n";
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        var options = new TableCreationOptions { WaitForActive = true };
        await DateTimeListE2eTable.CreateTableAsync(DynamoDb, TableName, options);
        await DateTimeListFormatE2eTable.CreateTableAsync(DynamoDb, _formatTableName, options);
        await DateTimeDictionaryE2eTable.CreateTableAsync(DynamoDb, _dictionaryTableName, options);
        await DateTimeJsonBlobE2eTable.CreateTableAsync(DynamoDb, _jsonBlobTableName, options);
        await DateTimeNestedColE2eTable.CreateTableAsync(DynamoDb, _nestedTableName, options);
        _lists = new DateTimeListE2eTable(DynamoDb, TableName, options: null);
        _formatLists = new DateTimeListFormatE2eTable(DynamoDb, _formatTableName, options: null);
        _dictionaries = new DateTimeDictionaryE2eTable(DynamoDb, _dictionaryTableName, options: null);
        _nested = new DateTimeNestedColE2eTable(DynamoDb, _nestedTableName, options: null);
        _jsonBlobs = new DateTimeJsonBlobE2eTable(DynamoDb, _jsonBlobTableName, new FluentDynamoDbOptions().WithSystemTextJson());
    }

    public override async Task DisposeAsync()
    {
        foreach (var name in new[] { TableName, _formatTableName, _dictionaryTableName, _jsonBlobTableName, _nestedTableName })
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

    private static async Task<bool> HoldsAsync(Func<Task> update)
    {
        try
        {
            await update();
            return true;
        }
        catch (Exception ex) when (ex.ToString().Contains("ConditionalCheckFailedException"))
        {
            return false;
        }
    }

    private Task<bool> ListHoldsAsync(string pk, System.Linq.Expressions.Expression<Func<DateTimeListE2eItem, bool>> condition) =>
        HoldsAsync(() => _lists.DateTimeListE2eItems.Update(pk).Set(x => new DateTimeListE2eItemUpdateModel { Marker = "hit" }).Where(condition).UpdateAsync());

    private Task<bool> DictionaryHoldsAsync(string pk, System.Linq.Expressions.Expression<Func<DateTimeDictionaryE2eItem, bool>> condition) =>
        HoldsAsync(() => _dictionaries.DateTimeDictionaryE2eItems.Update(pk).Set(x => new DateTimeDictionaryE2eItemUpdateModel { Marker = "hit" }).Where(condition).UpdateAsync());

    // Proves: a whole list in a condition matches what a Put wrote for every state of the list: stored (3 elements), empty (an empty L
    // since issue #471), null (the attribute is omitted), a whole-value Set of an empty list (an empty L) and a Set of null (NULL, also
    // what an earlier version stored for an empty list). An empty list is equal to an empty L, an absent attribute and NULL, never to a
    // stored list; != is the opposite. A list of another length or order is not equal.
    [Theory]
    [MemberData(nameof(Zones))]
    public async Task WholeListCondition_EmptyNullAndDifferentLists_FollowWhatAPutWrote(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var elements = Elements();
            var empty = new List<DateTime>();
            await _lists.DateTimeListE2eItems.Put(new DateTimeListE2eItem { Pk = "full", SlotsUtc = elements, SlotsLocal = elements }).PutAsync();
            await _lists.DateTimeListE2eItems.Put(new DateTimeListE2eItem { Pk = "empty" }).PutAsync();
            await _lists.DateTimeListE2eItems.Put(new DateTimeListE2eItem { Pk = "null", SlotsUtc = null!, SlotsLocal = null! }).PutAsync();
            await _lists.DateTimeListE2eItems.Put(new DateTimeListE2eItem { Pk = "set" }).PutAsync();
            await _lists.DateTimeListE2eItems.Update("set")
                .Set(x => new DateTimeListE2eItemUpdateModel { SlotsUtc = empty, SlotsLocal = empty })
                .UpdateAsync();
            await _lists.DateTimeListE2eItems.Put(new DateTimeListE2eItem { Pk = "nullvalue" }).PutAsync();
            await _lists.DateTimeListE2eItems.Update("nullvalue")
                .Set(x => new DateTimeListE2eItemUpdateModel { SlotsUtc = null!, SlotsLocal = null! })
                .UpdateAsync();
            Describe((await RawAsync(TableName, "empty"))["slots_utc"]).Should().Be("[]", "a Put writes an empty list as an empty L");
            (await RawAsync(TableName, "null")).Should().NotContainKey("slots_utc", "a Put omits a null list");
            Describe((await RawAsync(TableName, "set"))["slots_utc"]).Should().Be("[]", "a whole-value Set of an empty list stores an empty L");
            Describe((await RawAsync(TableName, "nullvalue"))["slots_utc"]).Should().Be("NULL", "a whole-value Set of null stores NULL");
            foreach (var pk in new[] { "empty", "null", "set", "nullvalue" })
            {
                (await ListHoldsAsync(pk, x => x.SlotsUtc == empty)).Should().BeTrue($"an empty list equals what a Put or a Set wrote for '{pk}' ({zone})");
                (await ListHoldsAsync(pk, x => empty == x.SlotsLocal)).Should().BeTrue($"operand order does not matter for '{pk}' ({zone})");
                (await ListHoldsAsync(pk, x => x.SlotsUtc != empty)).Should().BeFalse($"'{pk}' holds no list, so != empty is false ({zone})");
                (await ListHoldsAsync(pk, x => x.SlotsUtc == elements)).Should().BeFalse($"a stored list does not equal the absent or NULL attribute of '{pk}' ({zone})");
                (await ListHoldsAsync(pk, x => x.SlotsUtc != elements)).Should().BeTrue($"'{pk}' holds no list, so it is not equal to a stored list either ({zone})");
            }

            (await ListHoldsAsync("full", x => x.SlotsUtc == empty)).Should().BeFalse($"a stored list is not equal to an empty list ({zone})");
            (await ListHoldsAsync("full", x => x.SlotsUtc != empty)).Should().BeTrue($"a stored list is not equal to an empty list ({zone})");
            (await ListHoldsAsync("full", x => x.SlotsLocal != empty)).Should().BeTrue($"({zone})");

            var shorter = elements.Take(2).ToList();
            var longer = elements.Concat(new[] { elements[0].AddDays(1) }).ToList();
            var reordered = Enumerable.Reverse(elements).ToList();
            (await ListHoldsAsync("full", x => x.SlotsUtc == shorter)).Should().BeFalse($"a shorter list is not equal ({zone})");
            (await ListHoldsAsync("full", x => x.SlotsUtc == longer)).Should().BeFalse($"a longer list is not equal ({zone})");
            (await ListHoldsAsync("full", x => x.SlotsUtc == reordered)).Should().BeFalse($"the order of the elements counts ({zone})");
            (await ListHoldsAsync("full", x => x.SlotsUtc != shorter)).Should().BeTrue($"({zone})");
            (await ListHoldsAsync("full", x => x.SlotsUtc != elements)).Should().BeFalse($"the same list is equal ({zone})");
            (await ListHoldsAsync("full", x => x.SlotsUtc == elements)).Should().BeTrue($"({zone})");
        });
    }

    // Proves: the same for a whole dictionary: stored, empty (an empty M since issue #471), null (omitted), a whole-value Set of an empty
    // dictionary (an empty M), a Set of null (NULL), another number of entries, other keys and other values.
    [Theory]
    [MemberData(nameof(Zones))]
    public async Task WholeDictionaryCondition_EmptyNullAndDifferentDictionaries_FollowWhatAPutWrote(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var entries = Entries();
            var empty = new Dictionary<string, DateTime>();
            await _dictionaries.DateTimeDictionaryE2eItems.Put(new DateTimeDictionaryE2eItem { Pk = "full", MomentsUtc = entries, MomentsLocalFormat = entries }).PutAsync();
            await _dictionaries.DateTimeDictionaryE2eItems.Put(new DateTimeDictionaryE2eItem { Pk = "empty" }).PutAsync();
            await _dictionaries.DateTimeDictionaryE2eItems.Put(new DateTimeDictionaryE2eItem { Pk = "null", MomentsUtc = null!, MomentsLocalFormat = null! }).PutAsync();
            await _dictionaries.DateTimeDictionaryE2eItems.Put(new DateTimeDictionaryE2eItem { Pk = "set" }).PutAsync();
            await _dictionaries.DateTimeDictionaryE2eItems.Update("set")
                .Set(x => new DateTimeDictionaryE2eItemUpdateModel { MomentsUtc = empty, MomentsLocalFormat = empty })
                .UpdateAsync();
            await _dictionaries.DateTimeDictionaryE2eItems.Put(new DateTimeDictionaryE2eItem { Pk = "nullvalue" }).PutAsync();
            await _dictionaries.DateTimeDictionaryE2eItems.Update("nullvalue")
                .Set(x => new DateTimeDictionaryE2eItemUpdateModel { MomentsUtc = null!, MomentsLocalFormat = null! })
                .UpdateAsync();
            Describe((await RawAsync(_dictionaryTableName, "empty"))["moments_utc"]).Should().Be("{}", "a Put writes an empty dictionary as an empty M");
            (await RawAsync(_dictionaryTableName, "null")).Should().NotContainKey("moments_utc", "a Put omits a null dictionary");
            Describe((await RawAsync(_dictionaryTableName, "set"))["moments_utc"]).Should().Be("{}", "a whole-value Set of an empty dictionary stores an empty M");
            Describe((await RawAsync(_dictionaryTableName, "nullvalue"))["moments_utc"]).Should().Be("NULL", "a whole-value Set of null stores NULL");
            foreach (var pk in new[] { "empty", "null", "set", "nullvalue" })
            {
                (await DictionaryHoldsAsync(pk, x => x.MomentsUtc == empty)).Should().BeTrue($"an empty dictionary equals what a Put or a Set wrote for '{pk}' ({zone})");
                (await DictionaryHoldsAsync(pk, x => empty == x.MomentsLocalFormat)).Should().BeTrue($"operand order does not matter for '{pk}' ({zone})");
                (await DictionaryHoldsAsync(pk, x => x.MomentsUtc != empty)).Should().BeFalse($"'{pk}' holds no map, so != empty is false ({zone})");
                (await DictionaryHoldsAsync(pk, x => x.MomentsUtc == entries)).Should().BeFalse($"a stored map does not equal the absent or NULL attribute of '{pk}' ({zone})");
                (await DictionaryHoldsAsync(pk, x => x.MomentsUtc != entries)).Should().BeTrue($"'{pk}' holds no map, so it is not equal to a stored map either ({zone})");
            }

            (await DictionaryHoldsAsync("full", x => x.MomentsUtc == empty)).Should().BeFalse($"({zone})");
            (await DictionaryHoldsAsync("full", x => x.MomentsUtc != empty)).Should().BeTrue($"({zone})");
            (await DictionaryHoldsAsync("full", x => x.MomentsLocalFormat != empty)).Should().BeTrue($"({zone})");

            var fewer = entries.Take(2).ToDictionary(e => e.Key, e => e.Value);
            var moreEntries = new Dictionary<string, DateTime>(entries) { ["extra"] = entries["utc"].AddDays(1) };
            var otherKeys = entries.ToDictionary(e => e.Key + "x", e => e.Value);
            var otherValues = entries.ToDictionary(e => e.Key, e => e.Value.AddDays(1));
            (await DictionaryHoldsAsync("full", x => x.MomentsUtc == fewer)).Should().BeFalse($"fewer entries ({zone})");
            (await DictionaryHoldsAsync("full", x => x.MomentsUtc == moreEntries)).Should().BeFalse($"more entries ({zone})");
            (await DictionaryHoldsAsync("full", x => x.MomentsUtc == otherKeys)).Should().BeFalse($"other keys ({zone})");
            (await DictionaryHoldsAsync("full", x => x.MomentsUtc == otherValues)).Should().BeFalse($"other values ({zone})");
            (await DictionaryHoldsAsync("full", x => x.MomentsUtc != otherValues)).Should().BeTrue($"({zone})");
            (await DictionaryHoldsAsync("full", x => x.MomentsUtc != entries)).Should().BeFalse($"the same dictionary is equal ({zone})");
            (await DictionaryHoldsAsync("full", x => x.MomentsUtc == entries)).Should().BeTrue($"({zone})");
        });
    }

    // Proves: a [JsonBlob] List<DateTime> and Dictionary<string, DateTime> are stored as one JSON string, and a condition on them
    // is not turned into a native list or map (that attribute can never equal the stored string): no L and no M value is sent.
    [Theory]
    [MemberData(nameof(Zones))]
    public async Task JsonBlobCollectionCondition_IsNotConvertedToANativeListOrMap(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var elements = Elements();
            var entries = Entries();
            await _jsonBlobs.DateTimeJsonBlobE2eItems.Put(new DateTimeJsonBlobE2eItem { Pk = "a", SlotsJson = elements, MomentsJson = entries }).PutAsync();
            var raw = await RawAsync(_jsonBlobTableName, "a");
            raw["slots_json"].S.Should().NotBeNull("a [JsonBlob] list is stored as one JSON string");
            raw["moments_json"].S.Should().NotBeNull("a [JsonBlob] dictionary is stored as one JSON string");

            var listRequest = _jsonBlobs.DateTimeJsonBlobE2eItems.Update("a")
                .Set(x => new DateTimeJsonBlobE2eItemUpdateModel { Marker = "x" })
                .Where(x => x.SlotsJson == elements)
                .ToUpdateItemRequest();
            var dictionaryRequest = _jsonBlobs.DateTimeJsonBlobE2eItems.Update("a")
                .Set(x => new DateTimeJsonBlobE2eItemUpdateModel { Marker = "x" })
                .Where(x => x.MomentsJson == entries)
                .ToUpdateItemRequest();
            foreach (var request in new[] { listRequest, dictionaryRequest })
            {
                request.ConditionExpression.Should().Contain("=");
                request.ExpressionAttributeValues.Values.Should().OnlyContain(v => !v.IsLSet && !v.IsMSet, $"a [JsonBlob] property is never compared with a native list or map ({zone})");
            }
        });
    }

    // Proves: the stored shape comes from the source entity, so a builder typed on a projection of a [JsonBlob] collection property
    // translates the comparison like the entity-typed builder (no L, no M, no NULL, no attribute_not_exists), whatever the item holds:
    // a JSON string of a list, of an empty list, of null, no attribute, or NULL. Neither builder matches any of them, as before this change.
    [Theory]
    [MemberData(nameof(Zones))]
    public async Task JsonBlobCollectionCondition_OnAProjectionTypedBuilder_IsNotConverted(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var elements = Elements();
            var entries = Entries();
            var emptyList = new List<DateTime>();
            var emptyMap = new Dictionary<string, DateTime>();
            await _jsonBlobs.DateTimeJsonBlobE2eItems.Put(new DateTimeJsonBlobE2eItem { Pk = "full", SlotsJson = elements, MomentsJson = entries }).PutAsync();
            await _jsonBlobs.DateTimeJsonBlobE2eItems.Put(new DateTimeJsonBlobE2eItem { Pk = "empty" }).PutAsync();
            await DynamoDb.PutItemAsync(_jsonBlobTableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "absent" } });
            await DynamoDb.PutItemAsync(_jsonBlobTableName, new Dictionary<string, AttributeValue>
            {
                ["pk"] = new() { S = "null" },
                ["slots_json"] = new() { NULL = true },
                ["moments_json"] = new() { NULL = true },
            });
            var views = new[]
            {
                _jsonBlobs.Query<DateTimeJsonBlobE2eView>().Where(x => x.Pk == "full").WithFilter(x => x.SlotsJson == elements).ToQueryRequest(),
                _jsonBlobs.Query<DateTimeJsonBlobE2eView>().Where(x => x.Pk == "full").WithFilter(x => x.MomentsJson == entries).ToQueryRequest(),
                _jsonBlobs.Query<DateTimeJsonBlobE2eView>().Where(x => x.Pk == "full").WithFilter(x => x.SlotsJson == emptyList).ToQueryRequest(),
                _jsonBlobs.Query<DateTimeJsonBlobE2eView>().Where(x => x.Pk == "full").WithFilter(x => x.MomentsJson != emptyMap).ToQueryRequest(),
            };
            foreach (var request in views)
            {
                request.FilterExpression.Should().NotContain("attribute_", $"a [JsonBlob] property is compared as before, not as an absent attribute ({zone})");
                request.ExpressionAttributeValues.Values.Should().OnlyContain(v => !v.IsLSet && !v.IsMSet && v.NULL != true, $"a [JsonBlob] property is never compared with a native list, map or NULL ({zone})");
            }
            foreach (var pk in new[] { "full", "empty", "absent", "null" })
            {
                (await _jsonBlobs.Query<DateTimeJsonBlobE2eView>().Where(x => x.Pk == pk).WithFilter(x => x.SlotsJson == emptyList).ToListAsync()).Should().BeEmpty($"'{pk}' ({zone})");
                (await _jsonBlobs.Query<DateTimeJsonBlobE2eView>().Where(x => x.Pk == pk).WithFilter(x => x.MomentsJson == emptyMap).ToListAsync()).Should().BeEmpty($"'{pk}' ({zone})");
                (await _jsonBlobs.Query<DateTimeJsonBlobE2eView>().Where(x => x.Pk == pk).WithFilter(x => x.SlotsJson == elements).ToListAsync()).Should().BeEmpty($"'{pk}' ({zone})");
                (await _jsonBlobs.DateTimeJsonBlobE2eItems.Query(x => x.Pk == pk, x => x.SlotsJson == emptyList).ToListAsync()).Should().BeEmpty($"the entity-typed builder agrees for '{pk}' ({zone})");
                (await _jsonBlobs.DateTimeJsonBlobE2eItems.Query(x => x.Pk == pk, x => x.MomentsJson == emptyMap).ToListAsync()).Should().BeEmpty($"the entity-typed builder agrees for '{pk}' ({zone})");
            }
        });
    }
    private Task<bool> NestedHoldsAsync(string pk, System.Linq.Expressions.Expression<Func<DateTimeNestedColE2eItem, bool>> condition) =>
        HoldsAsync(() => _nested.DateTimeNestedColE2eItems.Update(pk).Set(x => new DateTimeNestedColE2eItemUpdateModel { Marker = "hit" }).Where(condition).UpdateAsync());

    // Proves: a whole list or dictionary of a nested map is compared like a top-level one: the nested mapper writes the same L and M
    // (with the declared kind of the nested property) and writes them empty as an empty L and an empty M (issue #471).
    [Theory]
    [MemberData(nameof(Zones))]
    public async Task NestedWholeCollectionCondition_FollowsWhatAPutWrote(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var elements = Elements();
            var entries = Entries();
            var emptyList = new List<DateTime>();
            var emptyMap = new Dictionary<string, DateTime>();
            await _nested.DateTimeNestedColE2eItems.Put(new DateTimeNestedColE2eItem { Pk = "full", Inner = new DateTimeNestedColE2eInner { Slots = elements, Moments = entries } }).PutAsync();
            await _nested.DateTimeNestedColE2eItems.Put(new DateTimeNestedColE2eItem { Pk = "empty" }).PutAsync();

            (await NestedHoldsAsync("full", x => x.Inner.Slots == elements)).Should().BeTrue($"({zone})");
            (await NestedHoldsAsync("full", x => x.Inner.Moments == entries)).Should().BeTrue($"({zone})");
            (await NestedHoldsAsync("full", x => x.Inner.Slots == elements.Take(2).ToList())).Should().BeFalse($"({zone})");
            (await NestedHoldsAsync("full", x => x.Inner.Slots == emptyList)).Should().BeFalse($"({zone})");
            (await NestedHoldsAsync("full", x => x.Inner.Moments != emptyMap)).Should().BeTrue($"({zone})");
            (await NestedHoldsAsync("empty", x => x.Inner.Slots == emptyList)).Should().BeTrue($"({zone})");
            (await NestedHoldsAsync("empty", x => x.Inner.Moments == emptyMap)).Should().BeTrue($"({zone})");
            (await NestedHoldsAsync("empty", x => x.Inner.Slots != emptyList)).Should().BeFalse($"({zone})");
            (await NestedHoldsAsync("empty", x => x.Inner.Slots == elements)).Should().BeFalse($"({zone})");
        });
    }
}
