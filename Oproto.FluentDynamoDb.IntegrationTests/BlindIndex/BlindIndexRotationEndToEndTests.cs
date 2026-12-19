using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.IntegrationTests.BlindIndex;

/// <summary>
/// The rotation recipe of specification 5.10 as an application runs it, on one table and one default provider: the entity
/// declares <c>SsnIndex</c> (key version 1), then both <c>SsnIndex</c> and <c>SsnIndexV2</c> (key version 2, its own GSI), the
/// application's backfill loop reads each item and puts it back, searches switch to <c>x.SsnIndexV2 == v</c> (one hash, one
/// request) and the old index is removed from the entity. The three deploys are three entity classes that map the same table.
/// Each stored text is compared with <see cref="SpecVector"/> (master key 1 for version 1, master key 2 for version 2).
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "BlindIndex")]
public class BlindIndexRotationEndToEndTests : IntegrationTestBase
{
    private const string Ssn = "123-45-6789";

    private readonly BiE2eXorEncryptor _encryptor = new();

    public BlindIndexRotationEndToEndTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    private string RotName => TableName + "_rot";

    public override async Task InitializeAsync()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = null;
        // the table is created from the "both" entity: it has both GSIs
        await BiE2eRotBothTable.CreateTableAsync(DynamoDb, RotName, new TableCreationOptions { WaitForActive = true });
    }

    public override async Task DisposeAsync()
    {
        DynamoDbOperationContext.Clear();
        try { await DynamoDb.DeleteTableAsync(RotName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    // The key versions that the deployed hasher offers: {1} before, {1, 2} while both are declared, {2} after.
    private static LocalBlindIndexHasher Hasher(params int[] versions)
    {
        var keys = new Dictionary<int, byte[]>();
        foreach (var version in versions)
        {
            keys[version] = version == 1 ? SpecVector.Mk1 : SpecVector.Mk2;
        }
        return new LocalBlindIndexHasher(keys);
    }

    private FluentDynamoDbOptions Options(IBlindIndexHasher hasher) =>
        new FluentDynamoDbOptions().WithEncryption(_encryptor).WithBlindIndex(hasher);

    private BiE2eRotV1Table Before(IAmazonDynamoDB? client = null, IBlindIndexHasher? hasher = null) => new(client ?? DynamoDb, RotName, Options(hasher ?? Hasher(1)));
    private BiE2eRotBothTable Both(IAmazonDynamoDB? client = null, IBlindIndexHasher? hasher = null) => new(client ?? DynamoDb, RotName, Options(hasher ?? Hasher(1, 2)));
    private BiE2eRotV2Table After(IAmazonDynamoDB? client = null, IBlindIndexHasher? hasher = null) => new(client ?? DynamoDb, RotName, Options(hasher ?? Hasher(2)));

    private static string? Old(string? input, string? tenant = null) => SpecVector.Stored(SpecVector.Mk1, tenant, "ssn_idx", "DigitsOnly", 256, input);
    private static string? New(string? input, string? tenant = null) => SpecVector.Stored(SpecVector.Mk2, tenant, "ssn_idx_v2", "DigitsOnly", 256, input);

    private async Task<Dictionary<string, AttributeValue>> RawAsync(string pk) =>
        (await DynamoDb.GetItemAsync(new GetItemRequest
        {
            TableName = RotName,
            Key = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } },
            ConsistentRead = true,
        })).Item;

    private static void AssertAttribute(Dictionary<string, AttributeValue> raw, string attribute, string? expected)
    {
        if (expected == null)
        {
            raw.Should().NotContainKey(attribute);
        }
        else
        {
            raw.Should().ContainKey(attribute);
            raw[attribute].S.Should().Be(expected, $"'{attribute}' equals the recomputation from the specification");
        }
    }

    private async Task AssertBothAsync(string pk, string? ssn, string? tenant = null)
    {
        var raw = await RawAsync(pk);
        AssertAttribute(raw, "ssn_idx", Old(ssn, tenant));
        AssertAttribute(raw, "ssn_idx_v2", New(ssn, tenant));
    }

    /// <summary>The documented scan of the backfill: an item with a stored (binary) source and no <c>ssn_idx_v2</c>. Pages until the table is exhausted.</summary>
    private async Task<List<string>> ItemsWithoutTheNewIndexAsync()
    {
        var pks = new List<string>();
        Dictionary<string, AttributeValue>? startKey = null;
        do
        {
            var response = await DynamoDb.ScanAsync(new ScanRequest
            {
                TableName = RotName,
                FilterExpression = "attribute_type(#src, :b) AND attribute_not_exists(#idx)",
                ExpressionAttributeNames = new() { ["#src"] = "ssn", ["#idx"] = "ssn_idx_v2" },
                ExpressionAttributeValues = new() { [":b"] = new() { S = "B" } },
                ExclusiveStartKey = startKey,
            });
            pks.AddRange(response.Items.Select(i => i["pk"].S));
            startKey = response.LastEvaluatedKey is { Count: > 0 } key ? key : null;
        }
        while (startKey != null);
        return pks.OrderBy(p => p, StringComparer.Ordinal).ToList();
    }

    /// <summary>The application's backfill loop (specification 5.10, step 6): read the item with the "both" entity and put it back.</summary>
    private static async Task BackfillAsync(BiE2eRotBothTable both, IEnumerable<string> pks)
    {
        foreach (var pk in pks)
        {
            var item = await both.BiE2eRotBothItems.Get(pk).GetItemAsync();
            await both.BiE2eRotBothItems.Put(item!).PutAsync();
        }
    }

    // ----- the whole recipe -----

    [Fact]
    public async Task TheRotationRecipe_FromOneIndexToTheNew_EndToEnd()
    {
        // step 1: before. Six items under the entity with one index.
        var before = Before();
        for (var i = 0; i < 6; i++)
        {
            await before.BiE2eRotV1Items.Put(new BiE2eRotV1Item { Pk = "r" + i, Ssn = "100-00-000" + i }).PutAsync();
        }
        foreach (var pk in new[] { "r0", "r1", "r2", "r3", "r4", "r5" })
        {
            (await RawAsync(pk)).Should().NotContainKey("ssn_idx_v2");
        }

        // steps 2 to 4: deploy the entity with both indexes. New writes carry both.
        var both = Both();
        await both.BiE2eRotBothItems.Put(new BiE2eRotBothItem { Pk = "r6", Ssn = "100-00-0006" }).PutAsync();
        await both.BiE2eRotBothItems.Update("r1").Set(x => new BiE2eRotBothItemUpdateModel { Ssn = "200-00-0001" }).UpdateAsync();
        await AssertBothAsync("r6", "100-00-0006");
        await AssertBothAsync("r1", "200-00-0001");

        // step 5: the backfill finds the items that lack the new index
        (await ItemsWithoutTheNewIndexAsync()).Should().Equal("r0", "r2", "r3", "r4", "r5");

        // step 6: the loop puts each item back
        await BackfillAsync(both, await ItemsWithoutTheNewIndexAsync());

        (await ItemsWithoutTheNewIndexAsync()).Should().BeEmpty("the scan finds no item that lacks the new index");
        foreach (var (pk, ssn) in new[] { ("r0", "100-00-0000"), ("r2", "100-00-0002"), ("r3", "100-00-0003"), ("r4", "100-00-0004"), ("r5", "100-00-0005"), ("r6", "100-00-0006"), ("r1", "200-00-0001") })
        {
            await AssertBothAsync(pk, ssn);
        }

        // step 7: searches switch to the new index: one query through its GSI finds every item
        foreach (var (pk, ssn) in new[] { ("r0", "100-00-0000"), ("r1", "200-00-0001"), ("r6", "100-00-0006") })
        {
            var found = await both.SsnIndexV2.Query<BiE2eRotBothItem>(x => x.SsnIndexV2 == ssn).ToListAsync();
            found.Should().ContainSingle().Which.Pk.Should().Be(pk);
            found[0].Ssn.Should().Be(ssn);
        }

        // step 8: the old index is removed from the entity and from the hasher: old values are ignored
        var after = After();
        await after.BiE2eRotV2Items.Put(new BiE2eRotV2Item { Pk = "r7", Ssn = "100-00-0007" }).PutAsync();
        var raw7 = await RawAsync("r7");
        raw7.Should().NotContainKey("ssn_idx", "the old index is no longer written");
        AssertAttribute(raw7, "ssn_idx_v2", New("100-00-0007"));
        (await RawAsync("r0")).Should().ContainKey("ssn_idx", "an item that was not rewritten keeps its orphan, which is ignored");
        var viaAfter = await after.BiE2eRotV2Items.Scan().WithFilter(x => x.SsnIndexV2 == "100-00-0000").ToListAsync();
        viaAfter.Should().ContainSingle().Which.Pk.Should().Be("r0");
        (await after.BiE2eRotV2Items.Get("r0").GetItemAsync())!.Ssn.Should().Be("100-00-0000");
    }

    // ----- before -----

    [Fact]
    public async Task Before_OnlyTheV1IndexIsWritten()
    {
        await Before().BiE2eRotV1Items.Put(new BiE2eRotV1Item { Pk = "p1", Ssn = Ssn }).PutAsync();

        var raw = await RawAsync("p1");
        raw["ssn_idx"].S.Should().Be(Old(Ssn));
        raw.Should().NotContainKey("ssn_idx_v2");
    }

    // ----- both: every write path, each index hashed once -----

    [Fact]
    public async Task WhileBothAreDeclared_EveryWritePathWritesBothIndexes_EachHashedOnce()
    {
        var counting = new CountingBlindIndexHasher(Hasher(1, 2));
        var both = Both(hasher: counting);
        var items = both.BiE2eRotBothItems;

        async Task CheckPath(string name, string pk, Func<Task> write)
        {
            counting.Reset();
            await write();
            counting.Calls.OrderBy(v => v).Should().Equal(new[] { 1, 2 }, $"{name}: one MAC per index, no value is hashed twice");
            await AssertBothAsync(pk, Ssn);
        }

        await CheckPath("Put", "put", () => items.Put(new BiE2eRotBothItem { Pk = "put", Ssn = Ssn }).PutAsync());
        await CheckPath("batch put", "batch", () => DynamoDbBatch.Write.Add(items.Put(new BiE2eRotBothItem { Pk = "batch", Ssn = Ssn })).ExecuteAsync());
        await CheckPath("transaction put", "tx-put", () => DynamoDbTransactions.Write.Add(items.Put(new BiE2eRotBothItem { Pk = "tx-put", Ssn = Ssn })).ExecuteAsync());
        await CheckPath("update", "update", () => items.Update("update").Set(x => new BiE2eRotBothItemUpdateModel { Ssn = Ssn }).UpdateAsync());
        await CheckPath("transaction update", "tx-update", () => DynamoDbTransactions.Write.Add(items.Update("tx-update").Set(x => new BiE2eRotBothItemUpdateModel { Ssn = Ssn })).ExecuteAsync());
        await CheckPath("read-modify-Put", "rmp", async () =>
        {
            await items.Put(new BiE2eRotBothItem { Pk = "rmp", Ssn = "000-00-0000" }).PutAsync();
            counting.Reset();
            var read = await items.Get("rmp").GetItemAsync();
            read!.Ssn = Ssn;
            await items.Put(read).PutAsync();
        });
        foreach (var pk in new[] { "put", "batch", "tx-put", "update", "tx-update", "rmp" })
        {
            (await RawAsync(pk))["ssn_idx"].S.Should().Be(Old(Ssn));
            (await RawAsync(pk))["ssn_idx_v2"].S.Should().Be(New(Ssn));
        }
    }

    [Fact]
    public async Task WhileBothAreDeclared_NullAndRemove_RemoveBothIndexes()
    {
        var items = Both().BiE2eRotBothItems;
        await items.Put(new BiE2eRotBothItem { Pk = "null", Ssn = Ssn }).PutAsync();
        await items.Put(new BiE2eRotBothItem { Pk = "remove", Ssn = Ssn }).PutAsync();
        await items.Put(new BiE2eRotBothItem { Pk = "empty", Ssn = Ssn }).PutAsync();

        await items.Update("null").Set(x => new BiE2eRotBothItemUpdateModel { Ssn = null }).UpdateAsync();
        await items.Update("remove").Set(x => new BiE2eRotBothItemUpdateModel { Ssn = x.Ssn.Remove() }).UpdateAsync();
        await items.Update("empty").Set(x => new BiE2eRotBothItemUpdateModel { Ssn = "n/a" }).UpdateAsync();

        var raw = await RawAsync("null");
        raw["ssn"].NULL.Should().BeTrue();
        raw.Should().NotContainKey("ssn_idx").And.NotContainKey("ssn_idx_v2");
        (await RawAsync("remove")).Should().NotContainKey("ssn").And.NotContainKey("ssn_idx").And.NotContainKey("ssn_idx_v2");
        var empty = await RawAsync("empty");
        empty.Should().ContainKey("ssn").And.NotContainKey("ssn_idx", "DigitsOnly of 'n/a' is empty for both indexes").And.NotContainKey("ssn_idx_v2");
    }

    // ----- both: the search -----

    [Fact]
    public async Task WhileBothAreDeclared_TheSourceSearchIsAmbiguous_MessageNamesBothProperties_NoValue_NoRequest()
    {
        var client = RequestCountingDynamoDb.Wrap(DynamoDb);
        var counting = new CountingBlindIndexHasher(Hasher(1, 2));
        var both = Both(client, counting);
        await both.BiE2eRotBothItems.Put(new BiE2eRotBothItem { Pk = "p1", Ssn = Ssn }).PutAsync();
        client.Reset();
        counting.Reset();

        var byQuery = Record.Exception(() => both.SsnIndexV2.Query<BiE2eRotBothItem>(x => x.Ssn == Ssn));
        var byFilter = Record.Exception(() => both.BiE2eRotBothItems.Scan().WithFilter(x => x.Ssn == Ssn));

        foreach (var caught in new[] { byQuery, byFilter })
        {
            caught.Should().BeOfType<UnsupportedExpressionException>();
            caught!.Message.Should().Contain("'SsnIndex'").And.Contain("'SsnIndexV2'").And.NotContain(Ssn).And.NotContain("123456789");
        }
        client.Total.Should().Be(0, "the ambiguity is found while the expression is built");
        counting.Calls.Should().BeEmpty("no value is hashed");
    }

    [Fact]
    public async Task ADeployWithoutKeyVersion2_FailsTheFirstPut_WithInvalidOperation_AndWritesNothing()
    {
        var both = Both(hasher: Hasher(1));

        var caught = await Record.ExceptionAsync(() => both.BiE2eRotBothItems.Put(new BiE2eRotBothItem { Pk = "p1", Ssn = Ssn }).PutAsync());

        var invalid = FindInChain<InvalidOperationException>(caught);
        invalid.Should().NotBeNull($"the failure is an InvalidOperationException, got {caught}");
        invalid!.Message.Should().Contain("ssn_idx_v2").And.Contain("key version 2").And.NotContain(Ssn).And.NotContain("123456789");
        (await DynamoDb.GetItemAsync(RotName, new() { ["pk"] = new() { S = "p1" } })).IsItemSet.Should().BeFalse("nothing was written");
    }

    private static T? FindInChain<T>(Exception? exception) where T : Exception
    {
        for (var current = exception; current != null; current = current.InnerException)
        {
            if (current is T match)
            {
                return match;
            }
        }
        return null;
    }

    // ----- the backfill -----

    [Fact]
    public async Task TheBackfillLoop_FindsItemsWithoutTheNewIndex_PutsThemBack_AndTheScanThenFindsNone()
    {
        var before = Before();
        await before.BiE2eRotV1Items.Put(new BiE2eRotV1Item { Pk = "a", Ssn = "111-11-1111" }).PutAsync();
        await before.BiE2eRotV1Items.Put(new BiE2eRotV1Item { Pk = "b", Ssn = "222-22-2222" }).PutAsync();
        await before.BiE2eRotV1Items.Put(new BiE2eRotV1Item { Pk = "nosource" }).PutAsync();
        var both = Both();
        var oldBefore = (await RawAsync("a"))["ssn_idx"].S;

        var missing = await ItemsWithoutTheNewIndexAsync();
        await BackfillAsync(both, missing);

        missing.Should().Equal("a", "b");
        (await ItemsWithoutTheNewIndexAsync()).Should().BeEmpty();
        await AssertBothAsync("a", "111-11-1111");
        await AssertBothAsync("b", "222-22-2222");
        (await RawAsync("a"))["ssn_idx"].S.Should().Be(oldBefore, "the old index is rewritten with the same text");
        (await RawAsync("nosource")).Should().NotContainKey("ssn_idx_v2", "an item without a source has no index");
    }

    [Fact]
    public async Task BeforeTheBackfill_TheNewIndexMissesOldItems_TheAppMergesTwoSearches_AfterwardsOneSearchFindsAll()
    {
        await Before().BiE2eRotV1Items.Put(new BiE2eRotV1Item { Pk = "old", Ssn = Ssn }).PutAsync();
        var both = Both();
        await both.BiE2eRotBothItems.Put(new BiE2eRotBothItem { Pk = "new", Ssn = Ssn }).PutAsync();

        var onlyNew = await both.SsnIndexV2.Query<BiE2eRotBothItem>(x => x.SsnIndexV2 == Ssn).ToListAsync();
        var merged = (await both.SsnIndex.Query<BiE2eRotBothItem>(x => x.SsnIndex == Ssn).ToListAsync())
            .Concat(onlyNew).Select(i => i.Pk).Distinct().OrderBy(p => p, StringComparer.Ordinal).ToList();
        await BackfillAsync(both, await ItemsWithoutTheNewIndexAsync());
        var afterwards = await both.SsnIndexV2.Query<BiE2eRotBothItem>(x => x.SsnIndexV2 == Ssn).ToListAsync();

        onlyNew.Select(i => i.Pk).Should().Equal("new");
        merged.Should().Equal("new", "old");
        afterwards.Select(i => i.Pk).OrderBy(p => p, StringComparer.Ordinal).Should().Equal("new", "old");
    }

    [Fact]
    public async Task TheSwitchedSearch_IsOneHashAndOneRequest()
    {
        var client = RequestCountingDynamoDb.Wrap(DynamoDb);
        var counting = new CountingBlindIndexHasher(Hasher(1, 2));
        var both = Both(client, counting);
        await both.BiE2eRotBothItems.Put(new BiE2eRotBothItem { Pk = "p1", Ssn = Ssn }).PutAsync();
        client.Reset();
        counting.Reset();

        var found = await both.SsnIndexV2.Query<BiE2eRotBothItem>(x => x.SsnIndexV2 == "123456789").ToListAsync();

        found.Should().ContainSingle().Which.Pk.Should().Be("p1");
        counting.Calls.Should().Equal(new[] { 2 }, "one hash, with key version 2");
        client.CountOf("QueryAsync").Should().Be(1);
        client.Total.Should().Be(1, "the re-check reads no further item");
    }

    // ----- after -----

    [Fact]
    public async Task AfterTheOldIndexIsRemoved_NewPutsWriteOnlyTheNewIndex_OldItemsKeepAnIgnoredOrphan_AndAPutBackRemovesIt()
    {
        var both = Both();
        await both.BiE2eRotBothItems.Put(new BiE2eRotBothItem { Pk = "old", Ssn = Ssn }).PutAsync();
        var after = After();

        await after.BiE2eRotV2Items.Put(new BiE2eRotV2Item { Pk = "fresh", Ssn = "987-65-4321" }).PutAsync();

        var fresh = await RawAsync("fresh");
        fresh.Should().NotContainKey("ssn_idx");
        AssertAttribute(fresh, "ssn_idx_v2", New("987-65-4321"));
        var orphan = await RawAsync("old");
        orphan["ssn_idx"].S.Should().Be(Old(Ssn), "the orphan stays on an item that was not rewritten");
        var stillInOldGsi = await DynamoDb.QueryAsync(new QueryRequest
        {
            TableName = RotName,
            IndexName = "ssn-index",
            KeyConditionExpression = "ssn_idx = :v",
            ExpressionAttributeValues = new() { [":v"] = new() { S = Old(Ssn)! } },
        });
        stillInOldGsi.Items.Select(i => i["pk"].S).Should().Equal("old");
        var read = await after.BiE2eRotV2Items.Get("old").GetItemAsync();
        read!.Ssn.Should().Be(Ssn, "the entity without the old index reads the item fine");
        (await after.BiE2eRotV2Items.Scan().WithFilter(x => x.SsnIndexV2 == Ssn).ToListAsync()).Should().ContainSingle().Which.Pk.Should().Be("old");

        await after.BiE2eRotV2Items.Put(read).PutAsync();

        var rewritten = await RawAsync("old");
        rewritten.Should().NotContainKey("ssn_idx", "a Put replaces the item: the orphan is gone");
        AssertAttribute(rewritten, "ssn_idx_v2", New(Ssn));
    }

    // ----- tenants -----

    [Fact]
    public async Task TheBackfillPerTenant_WritesEachTenantsOwnDigest_AndAMixedPageUnderOneContextWritesTheWrongOne()
    {
        var before = Before();
        foreach (var (pk, tenant) in new[] { ("a-1", "tenant-a"), ("b-1", "tenant-b") })
        {
            DynamoDbOperationContext.EncryptionContextId = tenant;
            await before.BiE2eRotV1Items.Put(new BiE2eRotV1Item { Pk = pk, Ssn = Ssn }).PutAsync();
        }
        var both = Both();

        // the right procedure: one context per tenant
        foreach (var (pk, tenant) in new[] { ("a-1", "tenant-a"), ("b-1", "tenant-b") })
        {
            DynamoDbOperationContext.EncryptionContextId = tenant;
            await BackfillAsync(both, new[] { pk });
        }

        await AssertBothAsync("a-1", Ssn, "tenant-a");
        await AssertBothAsync("b-1", Ssn, "tenant-b");
        (await RawAsync("a-1"))["ssn_idx_v2"].S.Should().NotBe((await RawAsync("b-1"))["ssn_idx_v2"].S, "the same value has another digest per tenant");

        // the wrong procedure: a page of mixed tenants backfilled under one tenant's context. It writes that tenant's digest for the other item.
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        await BackfillAsync(both, new[] { "a-1", "b-1" });

        await AssertBothAsync("b-1", Ssn, "tenant-a");
        DynamoDbOperationContext.EncryptionContextId = "tenant-b";
        (await both.SsnIndexV2.Query<BiE2eRotBothItem>(x => x.SsnIndexV2 == Ssn).ToListAsync()).Should().BeEmpty("tenant-b's own item now holds tenant-a's digest, so tenant-b no longer finds it: backfill per tenant");
    }
}
