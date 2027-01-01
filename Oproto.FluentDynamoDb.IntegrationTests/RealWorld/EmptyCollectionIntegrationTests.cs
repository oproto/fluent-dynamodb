using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// End-to-end proof of GitHub issue #471 on DynamoDB Local: an empty (not null) dictionary is stored as an empty map and an empty list
/// as an empty list, by a Put and by a whole-value update, so that <c>ADD #uct.#type :n</c> with the condition
/// <c>attribute_exists(#uct)</c> succeeds. Null still drops the attribute (a Put) or stores NULL (an update), and an empty set is not
/// written (DynamoDB rejects an empty set).
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "EmptyCollections")]
public class EmptyCollectionIntegrationTests : IntegrationTestBase
{
    private EmptyCollectionE2eTable _table = null!;
    public EmptyCollectionIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await EmptyCollectionE2eTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        _table = new EmptyCollectionE2eTable(DynamoDb, TableName, options: null);
    }
    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    private async Task<Dictionary<string, AttributeValue>> RawAsync(string pk) =>
        (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } })).Item;
    // The ADD of the issue: the counters of a tag, guarded by the existence of both attributes
    private Task AddUsageAsync(string pk, string type) =>
        _table.EmptyCollectionE2eItems.Update(pk)
            .Set("ADD #uc :n, #uct.#type :n")
            .WithAttribute("#uc", "uc")
            .WithAttribute("#uct", "uct")
            .WithAttribute("#type", type)
            .WithValue(":n", 1)
            .Where("attribute_exists(#uc) AND attribute_exists(#uct)")
            .UpdateAsync();
    [Fact]
    public async Task Put_OfAnEmptyDictionary_StoresAnEmptyMap_AndTheAddOfTheIssueSucceeds()
    {
        await _table.EmptyCollectionE2eItems.Put(new EmptyCollectionE2eItem { Pk = "tag", UsageByType = new() }).IfNotExists().PutAsync();
        var raw = await RawAsync("tag");
        raw["uct"].IsMSet.Should().BeTrue();
        raw["uct"].M.Should().BeEmpty();
        raw["uc"].N.Should().Be("0");
        await AddUsageAsync("tag", "kind");
        var after = await RawAsync("tag");
        after["uc"].N.Should().Be("1");
        after["uct"].M["kind"].N.Should().Be("1");
    }
    [Fact]
    public async Task Put_OfANullDictionary_DropsTheAttribute_AndTheAddIsRefused()
    {
        await _table.EmptyCollectionE2eItems.Put(new EmptyCollectionE2eItem { Pk = "tag", UsageByType = null }).PutAsync();
        (await RawAsync("tag")).Should().NotContainKey("uct");
        var act = () => AddUsageAsync("tag", "kind");
        (await act.Should().ThrowAsync<Exception>()).Which.ToString().Should().Contain("ConditionalCheckFailedException");
    }
    [Fact]
    public async Task Update_OfAnEmptyDictionary_WithTheConditionOfTheIssue_StoresAnEmptyMap_AndTheAddSucceeds()
    {
        await _table.EmptyCollectionE2eItems.Put(new EmptyCollectionE2eItem { Pk = "tag", UsageByType = null }).PutAsync();
        // SET #uc = :total, #uct = :byType, with an empty map when there are no entries, if one of the two attributes is missing
        await _table.EmptyCollectionE2eItems.Update("tag")
            .Set(x => new EmptyCollectionE2eItemUpdateModel { UsageCount = 0, UsageByType = new Dictionary<string, int>() })
            .Where("attribute_exists(pk) AND (attribute_not_exists(#uc) OR attribute_not_exists(#uct))")
            .WithAttribute("#uc", "uc")
            .WithAttribute("#uct", "uct")
            .UpdateAsync();
        var raw = await RawAsync("tag");
        raw["uct"].IsMSet.Should().BeTrue("an empty dictionary is an empty map, not NULL");
        raw["uct"].M.Should().BeEmpty();
        await AddUsageAsync("tag", "kind");
        var after = await RawAsync("tag");
        after["uc"].N.Should().Be("1");
        after["uct"].M["kind"].N.Should().Be("1");
        // The same condition now holds nothing to do: both attributes exist
        var again = () => _table.EmptyCollectionE2eItems.Update("tag")
            .Set(x => new EmptyCollectionE2eItemUpdateModel { UsageCount = 0, UsageByType = new Dictionary<string, int>() })
            .Where("attribute_exists(pk) AND (attribute_not_exists(#uc) OR attribute_not_exists(#uct))")
            .WithAttribute("#uc", "uc")
            .WithAttribute("#uct", "uct")
            .UpdateAsync();
        (await again.Should().ThrowAsync<Exception>()).Which.ToString().Should().Contain("ConditionalCheckFailedException");
    }
    [Fact]
    public async Task Put_ThenGet_ReadsEmptyCollectionsAsEmpty_AndAbsentOnesAsNull()
    {
        await _table.EmptyCollectionE2eItems.Put(new EmptyCollectionE2eItem
        {
            Pk = "empty",
            UsageByType = new(),
            Labels = new(),
            Names = new(),
            Sequence = new List<int>(),
            Slots = new(),
            TagSet = new(),
            Meta = new EmptyCollectionE2eMeta { Counts = new(), Tags = new() },
        }).PutAsync();
        await _table.EmptyCollectionE2eItems.Put(new EmptyCollectionE2eItem { Pk = "absent" }).PutAsync();
        var raw = await RawAsync("empty");
        raw["names"].L.Should().BeEmpty();
        raw["names"].IsLSet.Should().BeTrue();
        raw["sequence"].L.Should().BeEmpty();
        raw["slots"].L.Should().BeEmpty();
        raw["labels"].M.Should().BeEmpty();
        raw.Should().NotContainKey("tagset", "DynamoDB rejects an empty set, so it is not written");
        raw["meta"].M["counts"].M.Should().BeEmpty();
        raw["meta"].M["tags"].L.Should().BeEmpty();
        var empty = (await _table.EmptyCollectionE2eItems.Get("empty").GetItemAsync())!;
        empty.UsageByType.Should().NotBeNull().And.BeEmpty();
        empty.Labels.Should().NotBeNull().And.BeEmpty();
        empty.Names.Should().NotBeNull().And.BeEmpty();
        empty.Sequence.Should().NotBeNull().And.BeEmpty();
        empty.Slots.Should().NotBeNull().And.BeEmpty();
        empty.TagSet.Should().BeNull();
        empty.Meta.Should().NotBeNull();
        empty.Meta!.Counts.Should().NotBeNull().And.BeEmpty();
        empty.Meta.Tags.Should().NotBeNull().And.BeEmpty();
        var absent = (await _table.EmptyCollectionE2eItems.Get("absent").GetItemAsync())!;
        absent.UsageByType.Should().BeNull();
        absent.Names.Should().BeNull();
        absent.Slots.Should().BeNull();
        absent.Meta.Should().BeNull();
        (await RawAsync("absent")).Keys.Should().BeEquivalentTo(new[] { "pk", "uc" });
    }
    [Fact]
    public async Task Update_OfAnEmptyList_StoresAnEmptyList_AndNullStoresNull_AndAnEmptySetStoresNull()
    {
        await _table.EmptyCollectionE2eItems.Put(new EmptyCollectionE2eItem { Pk = "u", Names = new() { "a" }, TagSet = new() { "t" }, Labels = new() { ["k"] = "v" } }).PutAsync();
        await _table.EmptyCollectionE2eItems.Update("u")
            .Set(x => new EmptyCollectionE2eItemUpdateModel
            {
                Names = new List<string>(),
                Slots = new List<DateTime>(),
                Labels = null,
                TagSet = new HashSet<string>(),
            })
            .UpdateAsync();
        var raw = await RawAsync("u");
        raw["names"].L.Should().BeEmpty();
        raw["names"].IsLSet.Should().BeTrue();
        raw["slots"].L.Should().BeEmpty();
        raw["labels"].NULL.Should().BeTrue("null keeps its meaning: SET attr = NULL");
        raw["tagset"].NULL.Should().BeTrue("DynamoDB rejects an empty set, so it stays NULL");
        var read = (await _table.EmptyCollectionE2eItems.Get("u").GetItemAsync())!;
        read.Names.Should().NotBeNull().And.BeEmpty();
        read.Slots.Should().NotBeNull().And.BeEmpty();
    }
    [Fact]
    public async Task Update_OfAnEmptyDictionaryAndListInANestedMap_StoresAnEmptyMapAndAnEmptyList()
    {
        await _table.EmptyCollectionE2eItems.Put(new EmptyCollectionE2eItem { Pk = "n", Meta = new EmptyCollectionE2eMeta { Label = "x" } }).PutAsync();
        await _table.EmptyCollectionE2eItems.Update("n")
            .Set(x => new EmptyCollectionE2eItemUpdateModel
            {
                Meta = new EmptyCollectionE2eMetaUpdateModel { Counts = new Dictionary<string, int>(), Tags = new List<string>() }
            })
            .UpdateAsync();
        var meta = (await RawAsync("n"))["meta"].M;
        meta["label"].S.Should().Be("x");
        meta["counts"].IsMSet.Should().BeTrue();
        meta["counts"].M.Should().BeEmpty();
        meta["tags"].IsLSet.Should().BeTrue();
        meta["tags"].L.Should().BeEmpty();
        // The counter of a nested map can now be added to
        await _table.EmptyCollectionE2eItems.Update("n")
            .Set("ADD #meta.#counts.#type :n")
            .WithAttribute("#meta", "meta")
            .WithAttribute("#counts", "counts")
            .WithAttribute("#type", "kind")
            .WithValue(":n", 2)
            .Where("attribute_exists(#meta.#counts)")
            .UpdateAsync();
        (await RawAsync("n"))["meta"].M["counts"].M["kind"].N.Should().Be("2");
    }
    [Fact]
    public async Task ACollectionThatTheUpdateAssignsWithElements_IsUnchanged()
    {
        await _table.EmptyCollectionE2eItems.Put(new EmptyCollectionE2eItem { Pk = "f" }).PutAsync();
        // An expression tree cannot contain a dictionary initializer: build the dictionary first
        var usage = new Dictionary<string, int> { ["a"] = 1 };
        await _table.EmptyCollectionE2eItems.Update("f")
            .Set(x => new EmptyCollectionE2eItemUpdateModel { UsageByType = usage, Names = new List<string> { "x" } })
            .UpdateAsync();
        var raw = await RawAsync("f");
        raw["uct"].M["a"].N.Should().Be("1");
        raw["names"].L.Select(v => v.S).Should().Equal("x");
    }
}
