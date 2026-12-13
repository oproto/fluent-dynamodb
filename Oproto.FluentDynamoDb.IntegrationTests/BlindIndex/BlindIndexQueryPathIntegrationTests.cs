using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Pagination;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.IntegrationTests.BlindIndex;

/// <summary>
/// The search by a blind index against DynamoDB Local (specification 5.6, 5.7): items are written by the real write path, and a
/// search by the source property or by the index property finds them through the GSI of the index, a query filter or a scan
/// filter. The caller never gets a false positive of a truncated hash or an item whose index is stale, and a page is shorter,
/// with DynamoDB's own continuation key, when the re-check drops items.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "BlindIndex")]
public class BlindIndexQueryPathIntegrationTests : IntegrationTestBase
{
    // Vectors V01 to V03 of docs/reference/BlindIndexSpecification.md: label ssn_idx, no normalization, 256 bits, key version 1
    private const string Ssn = "123-45-6789";
    private const string V01 = "a3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860";
    private const string V02 = "e4089afcd5da012e4ba971db689d4310f6174141b566bfe6302d37b69941824d";
    private const string V03 = "c793ac002cad6bece2b67dfab1f1690d6e6466edbaa76654e88710eb5133a7bb";
    private static readonly byte[] MasterKey1 = Convert.FromHexString("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f");
    private static readonly byte[] MasterKey2 = Convert.FromHexString("202122232425262728292a2b2c2d2e2f303132333435363738393a3b3c3d3e3f");

    private readonly BiE2eXorEncryptor _encryptor = new();
    private BiE2eSearchTable _search = null!;
    private BiE2eSmallTable _small = null!;
    private BiE2eRotTable _rot = null!;

    public BlindIndexQueryPathIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    private string SearchName => TableName + "_s";
    private string SmallName => TableName + "_m";
    private string RotName => TableName + "_r";

    private static LocalBlindIndexHasher Default() => new(new Dictionary<int, byte[]> { [1] = MasterKey1 });
    private static LocalBlindIndexHasher Local() => new(new Dictionary<int, byte[]> { [2] = MasterKey2 });

    private FluentDynamoDbOptions Options() =>
        new FluentDynamoDbOptions().WithEncryption(_encryptor).WithBlindIndex(Default()).WithBlindIndex("local", Local());

    public override async Task InitializeAsync()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = null;
        var create = new TableCreationOptions { WaitForActive = true };
        await BiE2eSearchTable.CreateTableAsync(DynamoDb, SearchName, create);
        await BiE2eSmallTable.CreateTableAsync(DynamoDb, SmallName, create);
        await BiE2eRotTable.CreateTableAsync(DynamoDb, RotName, create);
        var options = Options();
        _search = new BiE2eSearchTable(DynamoDb, SearchName, options);
        _small = new BiE2eSmallTable(DynamoDb, SmallName, options);
        _rot = new BiE2eRotTable(DynamoDb, RotName, options);
    }

    public override async Task DisposeAsync()
    {
        DynamoDbOperationContext.Clear();
        foreach (var name in new[] { SearchName, SmallName, RotName })
        {
            try { await DynamoDb.DeleteTableAsync(name); }
            catch (ResourceNotFoundException) { }
        }
        await base.DisposeAsync();
    }

    private async Task<Dictionary<string, AttributeValue>> RawAsync(string table, string pk) =>
        (await DynamoDb.GetItemAsync(new GetItemRequest
        {
            TableName = table,
            Key = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } },
            ConsistentRead = true,
        })).Item;

    private async Task<List<string>> ServerGsiAsync(string table, string index, string attribute, string value) =>
        (await DynamoDb.QueryAsync(new QueryRequest
        {
            TableName = table,
            IndexName = index,
            KeyConditionExpression = "#a = :v",
            ExpressionAttributeNames = new() { ["#a"] = attribute },
            ExpressionAttributeValues = new() { [":v"] = new() { S = value } },
        })).Items.Select(i => i["pk"].S).OrderBy(p => p).ToList();

    // ----- the stored index and the three ways to search -----

    [Fact]
    public async Task APut_StoresTheVectorValue_AndASearchBySourceOrIndexPropertyFindsTheItemThroughTheGsi()
    {
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "p1", Ssn = Ssn, Label = "x" }).PutAsync();
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "p2", Ssn = "987-65-4321" }).PutAsync();

        (await RawAsync(SearchName, "p1"))["ssn_idx"].S.Should().Be(V01, "the stored index equals the vector of the specification");

        var bySource = await _search.SsnIndex.Query<BiE2eSearchItem>(x => x.Ssn == Ssn).ToListAsync();
        var byIndex = await _search.SsnIndex.Query<BiE2eSearchItem>(x => x.SsnIndex == Ssn).ToListAsync();

        foreach (var found in new[] { bySource, byIndex })
        {
            var item = found.Should().ContainSingle().Subject;
            item.Pk.Should().Be("p1");
            item.Ssn.Should().Be(Ssn, "the encrypted source still decrypts in the result");
            item.Label.Should().Be("x");
            item.SsnIndex.Should().BeNull("the hash is not the value");
        }
    }

    [Fact]
    public async Task AQueryFilterAndAScanFilter_FindTheItem_ByANormalizedIndex()
    {
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "p1", Email = "Jane.Doe@Example.COM", Label = "a" }).PutAsync();
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "p2", Email = "other@example.com", Label = "a" }).PutAsync();

        var byQuery = await _search.BiE2eSearchItems.Query(x => x.Pk == "p1").WithFilter(x => x.Email == "jane.doe@example.com").ToListAsync();
        var byScan = await _search.BiE2eSearchItems.Scan().WithFilter(x => x.EmailIndex == " Jane.Doe@example.com ".Trim()).ToListAsync();

        byQuery.Should().ContainSingle().Which.Email.Should().Be("Jane.Doe@Example.COM", "the stored text is not normalized, only the index is");
        byScan.Should().ContainSingle().Which.Pk.Should().Be("p1");
    }

    [Fact]
    public async Task AFilterOnTheBaseTable_CombinesWithAnOrdinaryFilter()
    {
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "p1", Ssn = Ssn, Label = "keep" }).PutAsync();
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "p2", Ssn = Ssn, Label = "drop" }).PutAsync();

        var found = await _search.BiE2eSearchItems.Scan().WithFilter(x => x.Ssn == Ssn && x.Label == "keep").ToListAsync();

        found.Should().ContainSingle().Which.Pk.Should().Be("p1");
    }

    // ----- the re-check -----

    [Fact]
    public async Task ACollisionOfATruncatedHash_ComesBackFromDynamoDb_AndTheCallerNeverSeesIt()
    {
        var hasher = Default();
        var target = "target-value";
        var targetTag = await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx", BlindIndexNormalization.None, 8, 1, target);
        string? collision = null;
        for (var i = 0; i < 100_000 && collision is null; i++)
        {
            var candidate = "candidate-" + i;
            if (await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx", BlindIndexNormalization.None, 8, 1, candidate) == targetTag)
            {
                collision = candidate;
            }
        }
        collision.Should().NotBeNull("with 8 bits a colliding value is found within a few hundred tries");

        await _small.BiE2eSmallItems.Put(new BiE2eSmallItem { Pk = "true", Ssn = target }).PutAsync();
        await _small.BiE2eSmallItems.Put(new BiE2eSmallItem { Pk = "false", Ssn = collision }).PutAsync();
        (await ServerGsiAsync(SmallName, "ssn-index", "ssn_idx", targetTag!)).Should().Equal("false", "true");

        var found = await _small.SsnIndex.Query<BiE2eSmallItem>(x => x.Ssn == target).ToListAsync();

        found.Should().ContainSingle().Which.Pk.Should().Be("true", "DynamoDB returned both, the re-check dropped the false positive");
    }

    [Fact]
    public async Task AnItemWhoseIndexWasRemoved_IsNotFound_ByTheGsiOrByTheScan()
    {
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "fresh", Ssn = Ssn }).PutAsync();
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "removed", Ssn = Ssn }).PutAsync();
        // a writer that does not know the index removes it
        await DynamoDb.UpdateItemAsync(new UpdateItemRequest
        {
            TableName = SearchName,
            Key = new() { ["pk"] = new() { S = "removed" } },
            UpdateExpression = "REMOVE ssn_idx",
        });

        var viaGsi = await _search.SsnIndex.Query<BiE2eSearchItem>(x => x.Ssn == Ssn).ToListAsync();
        var viaScan = await _search.BiE2eSearchItems.Scan().WithFilter(x => x.Ssn == Ssn).ToListAsync();

        viaGsi.Select(i => i.Pk).Should().Equal("fresh");
        viaScan.Select(i => i.Pk).Should().Equal("fresh");
    }

    [Fact]
    public async Task AnItemWhoseSourceWasChangedBehindTheIndex_IsDroppedByTheReCheck()
    {
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "fresh", Ssn = Ssn }).PutAsync();
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "drifted", Ssn = Ssn }).PutAsync();
        // another writer changes the source of "drifted" and leaves the index of the old value
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "donor", Ssn = "987-65-4321" }).PutAsync();
        var donorCiphertext = (await RawAsync(SearchName, "donor"))["ssn"].B;
        await DynamoDb.UpdateItemAsync(new UpdateItemRequest
        {
            TableName = SearchName,
            Key = new() { ["pk"] = new() { S = "drifted" } },
            UpdateExpression = "SET ssn = :s",
            ExpressionAttributeValues = new() { [":s"] = new() { B = new MemoryStream(donorCiphertext.ToArray()) } },
        });
        (await ServerGsiAsync(SearchName, "ssn-index", "ssn_idx", V01)).Should().Equal("drifted", "fresh");

        var found = await _search.SsnIndex.Query<BiE2eSearchItem>(x => x.Ssn == Ssn).ToListAsync();

        found.Should().ContainSingle().Which.Pk.Should().Be("fresh", "the stale index of 'drifted' still matches in DynamoDB; its decrypted source does not");
    }

    [Fact]
    public async Task NullAndEmptySources_HaveNoIndex_AreNotFound_AndAnEmptySearchValueThrows()
    {
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "with", Ssn = Ssn }).PutAsync();
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "null", Ssn = null }).PutAsync();
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "empty", Ssn = "" }).PutAsync();

        var found = await _search.BiE2eSearchItems.Scan().WithFilter(x => x.Ssn == Ssn).ToListAsync();
        var empty = Record.Exception(() => _search.BiE2eSearchItems.Scan().WithFilter(x => x.Ssn == ""));

        found.Should().ContainSingle().Which.Pk.Should().Be("with");
        empty.Should().BeOfType<Oproto.FluentDynamoDb.Mapping.BlindIndexException>();
        empty!.Message.Should().Contain("ssn_idx").And.Contain("empty after normalization");
    }

    // ----- tenants and a reused builder -----

    [Fact]
    public async Task ASearch_OfTheSameBuilder_UnderTwoTenants_FindsTheItemOfEachTenant()
    {
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "a", Ssn = Ssn }).PutAsync();
        DynamoDbOperationContext.EncryptionContextId = "tenant-b";
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "b", Ssn = Ssn }).PutAsync();
        (await RawAsync(SearchName, "a"))["ssn_idx"].S.Should().Be(V02);
        (await RawAsync(SearchName, "b"))["ssn_idx"].S.Should().Be(V03);

        var builder = _search.SsnIndex.Query<BiE2eSearchItem>(x => x.Ssn == Ssn);
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        var asA = await builder.ToListAsync();
        DynamoDbOperationContext.EncryptionContextId = "tenant-b";
        var asB = await builder.ToListAsync();
        DynamoDbOperationContext.EncryptionContextId = null;
        var asNone = await builder.ToListAsync();

        asA.Select(i => i.Pk).Should().Equal("a");
        asB.Select(i => i.Pk).Should().Equal("b");
        asNone.Should().BeEmpty("the tenant-less tag is the one of V01, which no item holds");
    }

    // ----- two bound indexes of one source -----

    [Fact]
    public async Task TwoBoundIndexes_EachIsSearchedByItsOwnProperty_AndTheSourceIsAmbiguous()
    {
        await _rot.BiE2eRotItems.Put(new BiE2eRotItem { Pk = "p1", Ssn = Ssn }).PutAsync();
        await _rot.BiE2eRotItems.Put(new BiE2eRotItem { Pk = "p2", Ssn = "987-65-4321" }).PutAsync();

        var byV1 = await _rot.SsnIndex.Query<BiE2eRotItem>(x => x.SsnIndex == Ssn).ToListAsync();
        // DigitsOnly of the second index: the digits of the SSN find the item that was written with dashes
        var byV2 = await _rot.SsnIndexV2.Query<BiE2eRotItem>(x => x.SsnIndexV2 == "123456789").ToListAsync();
        var ambiguous = Record.Exception(() => _rot.SsnIndexV2.Query<BiE2eRotItem>(x => x.Ssn == Ssn));

        byV1.Should().ContainSingle().Which.Pk.Should().Be("p1");
        byV2.Should().ContainSingle().Which.Pk.Should().Be("p1");
        ambiguous.Should().BeOfType<UnsupportedExpressionException>();
        ambiguous!.Message.Should().Contain("'SsnIndex'").And.Contain("'SsnIndexV2'").And.NotContain(Ssn);
    }

    // ----- paging -----

    [Fact]
    public async Task APage_ThatLosesItsItems_IsShorter_AndTheContinuationKeyOfDynamoDbWalksTheWholeScan()
    {
        // one true match among many items that share its 8-bit tag
        var hasher = Default();
        var target = "target-value";
        var targetTag = await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx", BlindIndexNormalization.None, 8, 1, target);
        var colliding = new List<string>();
        for (var i = 0; colliding.Count < 7 && i < 100_000; i++)
        {
            var candidate = "candidate-" + i;
            if (await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx", BlindIndexNormalization.None, 8, 1, candidate) == targetTag)
            {
                colliding.Add(candidate);
            }
        }
        colliding.Should().HaveCount(7);
        await _small.BiE2eSmallItems.Put(new BiE2eSmallItem { Pk = "true", Ssn = target }).PutAsync();
        for (var i = 0; i < colliding.Count; i++)
        {
            await _small.BiE2eSmallItems.Put(new BiE2eSmallItem { Pk = "false" + i, Ssn = colliding[i] }).PutAsync();
        }

        var found = new List<string>();
        var pages = 0;
        var shorter = 0;
        Dictionary<string, AttributeValue>? continuation = null;
        do
        {
            var builder = _small.BiE2eSmallItems.Scan().WithFilter(x => x.Ssn == target).Take(2);
            if (continuation != null)
            {
                builder = builder.StartAt(continuation);
            }
            var page = await builder.ToListAsync();
            pages++;
            page.Count.Should().BeLessThanOrEqualTo(2);
            if (page.Count < builder.Response!.ResultCount)
            {
                shorter++;
            }
            found.AddRange(page.Select(i => i.Pk));
            continuation = builder.Response.LastEvaluatedKey;
        }
        while (continuation != null && pages < 20);

        found.Should().Equal("true");
        pages.Should().BeGreaterThan(1, "Take(2) over 8 items needs several pages");
        shorter.Should().BeGreaterThan(0, "a page that lost false positives is shorter than DynamoDB's count");
    }

    // ----- PR 7: truncation and paging through the GSI of an 8-bit index (end to end) -----

    private static (string Target, List<string> Colliding) TargetWithCollisions(int count)
    {
        // the 8-bit tag is recomputed independently (SpecVector), so the collision does not depend on the library under test
        const string target = "target-value";
        var targetTag = SpecVector.Stored(SpecVector.Mk1, null, "ssn_idx", "None", 8, target);
        var colliding = new List<string>();
        for (var i = 0; colliding.Count < count && i < 100_000; i++)
        {
            var candidate = "candidate-" + i;
            if (SpecVector.Stored(SpecVector.Mk1, null, "ssn_idx", "None", 8, candidate) == targetTag)
            {
                colliding.Add(candidate);
            }
        }
        colliding.Should().HaveCount(count);
        return (target, colliding);
    }

    private async Task SeedCollisionsAsync(string target, List<string> colliding)
    {
        await _small.BiE2eSmallItems.Put(new BiE2eSmallItem { Pk = "true", Ssn = target }).PutAsync();
        for (var i = 0; i < colliding.Count; i++)
        {
            await _small.BiE2eSmallItems.Put(new BiE2eSmallItem { Pk = "false" + i, Ssn = colliding[i] }).PutAsync();
        }
    }

    [Fact]
    public async Task TruncatedIndex_StoresTheTopBitsOfTheFullTag_AsTheSpecVectorPrefix()
    {
        await _small.BiE2eSmallItems.Put(new BiE2eSmallItem { Pk = "p1", Ssn = Ssn }).PutAsync();

        var stored = (await RawAsync(SmallName, "p1"))["ssn_idx"].S;

        stored.Should().Be(SpecVector.Stored(SpecVector.Mk1, null, "ssn_idx", "None", 8, Ssn));
        stored.Should().HaveLength(2).And.Be(V01[..2], "8 bits are the first octet of the 256-bit tag of V01");
        stored.Should().MatchRegex("^[0-9a-f]{2}$");
    }

    [Fact]
    public async Task GsiPaging_AShortPageAfterTheReCheck_CarriesDynamoDbsKey_AndStartAtContinuesWithoutSkippingOrRepeating()
    {
        var (target, colliding) = TargetWithCollisions(7);
        await SeedCollisionsAsync(target, colliding);
        (await ServerGsiAsync(SmallName, "ssn-index", "ssn_idx", SpecVector.Stored(SpecVector.Mk1, null, "ssn_idx", "None", 8, target)!))
            .Should().HaveCount(8, "the true item and the seven collisions share one GSI partition");

        var found = new List<string>();
        var pages = 0;
        var partial = 0;
        var served = 0;
        Dictionary<string, AttributeValue>? continuation = null;
        do
        {
            var builder = _small.SsnIndex.Query<BiE2eSmallItem>(x => x.Ssn == target).Take(2);
            if (continuation != null)
            {
                builder = builder.StartAt(continuation);
            }
            var page = await builder.ToListAsync();
            pages++;
            served += builder.Response!.ResultCount.GetValueOrDefault();
            page.Count.Should().BeLessThanOrEqualTo(2);
            page.Count.Should().BeLessThanOrEqualTo(builder.Response.ResultCount.GetValueOrDefault(), "the re-check only removes items");
            if (page.Count > 0 && page.Count < builder.Response.ResultCount.GetValueOrDefault())
            {
                partial++;
            }
            found.AddRange(page.Select(i => i.Pk));
            continuation = builder.Response.LastEvaluatedKey is { Count: > 0 } key ? key : null;
        }
        while (continuation != null && pages < 20);

        found.Should().Equal("true");
        served.Should().Be(8, "DynamoDB served every item of the partition exactly once across the pages: no skip, no repeat");
        pages.Should().BeInRange(4, 5, "eight items at two per page, plus at most one empty last page");
        partial.Should().Be(1, "the page that held the true item and a false positive is shorter than DynamoDB's count but not empty; every other page is empty");
    }

    [Fact]
    public async Task GsiPaging_Paginate_WalksTheSamePages_AsStartAt()
    {
        var (target, colliding) = TargetWithCollisions(7);
        await SeedCollisionsAsync(target, colliding);

        var found = new List<string>();
        var served = 0;
        var pages = 0;
        var token = string.Empty;
        do
        {
            var query = _small.SsnIndex.Query<BiE2eSmallItem>(x => x.Ssn == target).Paginate(new PaginationRequest(2, token));
            var page = await query.ToListAsync();
            pages++;
            served += query.Response!.ResultCount.GetValueOrDefault();
            found.AddRange(page.Select(i => i.Pk));
            token = query.Response.GetEncodedPaginationToken() ?? string.Empty;
        }
        while (!string.IsNullOrEmpty(token) && pages < 20);

        found.Should().Equal("true");
        served.Should().Be(8);
    }

    [Fact]
    public async Task AFalsePositiveOfASearchThroughTheGsi_NeverReachesRawItems()
    {
        var (target, colliding) = TargetWithCollisions(3);
        await SeedCollisionsAsync(target, colliding);
        var tcs = new TaskCompletionSource<OperationContextData?>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Handler(OperationContextData? ctx) => tcs.TrySetResult(ctx);
        DynamoDbOperationContextDiagnostics.ContextAssigned += Handler;
        List<BiE2eSmallItem> found;
        try
        {
            found = await _small.SsnIndex.Query<BiE2eSmallItem>(x => x.Ssn == target).ToListAsync();
        }
        finally
        {
            DynamoDbOperationContextDiagnostics.ContextAssigned -= Handler;
        }

        found.Should().ContainSingle().Which.Pk.Should().Be("true");
        var context = await tcs.Task;
        context!.RawItems.Should().ContainSingle().Which["pk"].S.Should().Be("true", "the raw items of the operation context hold the survivors only");
        context.ItemCount.Should().Be(4, "the counts stay DynamoDB's");
    }
}
