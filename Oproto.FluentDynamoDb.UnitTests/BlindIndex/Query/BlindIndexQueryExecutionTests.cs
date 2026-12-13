using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Pagination;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;
namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Query;

/// <summary>
/// The search terminals of the specification (5.6, 5.7): the entity <c>ToListAsync</c> of a Query and a Scan hashes the search
/// text once per call with the ambient tenant of that moment, sends one request, hydrates and decrypts the items, and drops
/// every item whose normalized source is not the normalized search text (a collision of a truncated hash, a stale index, a
/// <c>null</c> source). The caller gets the shorter page with DynamoDB's own continuation key.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexQueryExecutionTests : BlindIndexQueryTestBase
{
    private const string Other = "987-65-4321";

    private BiqTable Table(IBlindIndexHasher? hasher = null) => new(Client, "t", Options(hasher));

    private async Task AddAsync(BiqTable table, string pk, string? ssn, string? email = null) =>
        Stored.Add(await StoredItemAsync(() => table.Biqs.Put(new Biq { Pk = pk, Ssn = ssn, Email = email, Label = "l-" + pk }).PutAsync()));

    // ----- the result -----

    [Fact]
    public async Task Search_ByGsi_ReturnsTheMatchingEntity_Decrypted_WithAnUnsetIndexProperty()
    {
        var table = Table();
        await AddAsync(table, "p1", Ssn);

        var result = await table.SsnIndex.Query<Biq>(x => x.Ssn == Ssn).ToListAsync();

        var entity = result.Should().ContainSingle().Subject;
        entity.Ssn.Should().Be(Ssn, "the encrypted source still decrypts");
        entity.Pk.Should().Be("p1");
        entity.Label.Should().Be("l-p1");
        entity.SsnIndex.Should().BeNull("the hash is not the value: an index property reads back null");
        SearchCount.Should().Be(1);
    }

    [Fact]
    public async Task Search_ByIndexProperty_AndByFilter_AndByScan_ReturnTheSameItem()
    {
        var table = Table();
        await AddAsync(table, "p1", Ssn);

        (await table.SsnIndex.Query<Biq>(x => x.SsnIndex == Ssn).ToListAsync()).Should().ContainSingle().Which.Ssn.Should().Be(Ssn);
        (await table.Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == Ssn).ToListAsync()).Should().ContainSingle();
        (await table.Biqs.Scan().WithFilter(x => x.SsnIndex == Ssn).ToListAsync()).Should().ContainSingle();
        SearchCount.Should().Be(3);
    }

    [Fact]
    public async Task Search_HashesOncePerCall_WithTheIndexOwnLabelAndKeyVersion()
    {
        var hasher = new RecordingBlindIndexHasher(LocalWith(1));
        var table = Table(hasher);
        await AddAsync(table, "p1", Ssn);
        hasher.Calls.Clear();

        await table.SsnIndex.Query<Biq>(x => x.Ssn == Ssn).ToListAsync();

        hasher.Calls.Should().ContainSingle("one search is one hash");
        hasher.Calls[0].KeyVersion.Should().Be(1);
        hasher.Calls[0].EffectiveContextId.Should().BeNull();
    }

    [Fact]
    public async Task Search_FindsTheItemOfTheTenantOnly()
    {
        var table = Table();
        UseTenantOf("V02");
        await AddAsync(table, "a", Input("V02"));
        UseTenantOf("V03");
        await AddAsync(table, "b", Input("V03"));

        // the server returns both rows (it cannot tell the tenants apart), the tag of the searching tenant matches one
        UseTenantOf("V02");
        var result = await table.SsnIndex.Query<Biq>(x => x.Ssn == Input("V02")).ToListAsync();

        // tenant A's item decrypts under tenant A and its source equals the search text; tenant B's item is not tenant A's
        result.Select(r => r.Pk).Should().Contain("a");
        ValueSentFor(Searches[0], "ssn_idx").Should().Be(Stored("V02"));
        ValueSentFor(Searches[0], "ssn_idx").Should().NotBe(Stored("V03"));
    }

    // ----- the re-check -----

    [Fact]
    public async Task ACollisionOfATruncatedHash_IsReturnedByDynamoDb_AndDroppedByTheReCheck()
    {
        // a hasher that returns one fixed MAC: every value collides at 8 bits
        var hasher = new DelegateBlindIndexHasher((_, _, _, _) => Task.FromResult(Enumerable.Repeat((byte)0x7E, 32).ToArray()));
        var table = new BiqBits8Table(Client, "t", Options(hasher));
        Stored.Add(await StoredItemAsync(() => table.BiqBits8s.Put(new BiqBits8 { Pk = "true", Ssn = Ssn }).PutAsync()));
        Stored.Add(await StoredItemAsync(() => table.BiqBits8s.Put(new BiqBits8 { Pk = "false", Ssn = Other }).PutAsync()));
        Stored[0]["ssn_idx"].S.Should().Be(Stored[1]["ssn_idx"].S, "the two values collide");

        var result = await table.BiqBits8s.Scan().WithFilter(x => x.Ssn == Ssn).ToListAsync();

        result.Should().ContainSingle().Which.Pk.Should().Be("true");
        SearchCount.Should().Be(1, "the library never queries again to fill a page");
    }

    [Fact]
    public async Task AStaleIndex_AtFullLength_IsNotReturned()
    {
        var table = Table();
        await AddAsync(table, "fresh", Ssn);
        // a writer that does not know the index changed the source of this item and left the old index, which is the searched one
        await AddAsync(table, "stale", Other);
        Stored[1]["ssn_idx"] = new AttributeValue { S = Stored[0]["ssn_idx"].S };

        var result = await table.Biqs.Scan().WithFilter(x => x.Ssn == Ssn).ToListAsync();

        result.Should().ContainSingle().Which.Pk.Should().Be("fresh", "DynamoDB returned both, the re-check keeps the one whose decrypted source is the search");
    }

    [Fact]
    public async Task AnItemWithoutASource_ThatCarriesTheSearchedIndex_IsDropped()
    {
        var table = Table();
        await AddAsync(table, "fresh", Ssn);
        await AddAsync(table, "null-source", null);
        Stored[1]["ssn_idx"] = new AttributeValue { S = Stored[0]["ssn_idx"].S };

        var result = await table.Biqs.Scan().WithFilter(x => x.Ssn == Ssn).ToListAsync();

        result.Should().ContainSingle().Which.Pk.Should().Be("fresh", "a null source is not a match");
    }

    [Fact]
    public async Task EmptyAndNullSources_HaveNoIndex_AndANormalizedEmptySourceIsDropped()
    {
        var table = new BiqDualTable(Client, "t", Options());
        // a source that normalizes to empty (DigitsOnly) has no index; the row below is one that a bypass writer made
        Stored.Add(await StoredItemAsync(() => table.BiqDuals.Put(new BiqDual { Pk = "digits", Ssn = "123-45-6789" }).PutAsync()));
        Stored.Add(await StoredItemAsync(() => table.BiqDuals.Put(new BiqDual { Pk = "empty", Ssn = "n/a" }).PutAsync()));
        Stored[1]["ssn_idx"] = new AttributeValue { S = Stored[0]["ssn_idx"].S };
        Stored[1].ContainsKey("ssn_idx").Should().BeTrue();

        var result = await table.BiqDuals.Scan().WithFilter(x => x.Ssn == "123456789").ToListAsync();

        result.Should().ContainSingle().Which.Pk.Should().Be("digits", "'n/a' is empty after DigitsOnly, so it is not a match");
    }

    [Fact]
    public async Task EachRecord_IsReCheckedWithTheNormalizerOfItsOwnIndex()
    {
        // one source, two indexes with different normalizers; a hasher that gives both searches the same tag, so DynamoDB
        // returns the item for both and only the re-check decides
        var hasher = new DelegateBlindIndexHasher((_, _, _, _) => Task.FromResult(Enumerable.Repeat((byte)0x11, 32).ToArray()), new[] { 1, 2 });
        var table = new BiqNormTable(Client, "t", Options(hasher));
        Stored.Add(await StoredItemAsync(() => table.BiqNorms.Put(new BiqNorm { Pk = "p", Ssn = "123-45-6789" }).PutAsync()));

        // SsnIndex is DigitsOnly: "123 45 6789" and "123-45-6789" are the same digits. SsnIndexV2 is None: they are different texts.
        var byDigits = await table.BiqNorms.Scan().WithFilter(x => x.SsnIndex == "123 45 6789").ToListAsync();
        var byExact = await table.BiqNorms.Scan().WithFilter(x => x.SsnIndexV2 == "123 45 6789").ToListAsync();

        byDigits.Should().ContainSingle("the digits are the same");
        byExact.Should().BeEmpty("the exact texts differ");
    }

    [Fact]
    public async Task TwoSearches_OnTwoIndexes_AreBothReChecked_InOneRequest()
    {
        var table = new BiqDualTable(Client, "t", Options());
        Stored.Add(await StoredItemAsync(() => table.BiqDuals.Put(new BiqDual { Pk = "both", Ssn = Ssn, Email = "A@Example.com" }).PutAsync()));
        Stored.Add(await StoredItemAsync(() => table.BiqDuals.Put(new BiqDual { Pk = "ssn-only", Ssn = Ssn, Email = "other@example.com" }).PutAsync()));

        var result = await table.BiqDuals.Scan().WithFilter(x => x.Ssn == Ssn && x.Email == "a@example.com").ToListAsync();

        result.Should().ContainSingle().Which.Pk.Should().Be("both", "both conditions must hold after the decryption");
        SearchCount.Should().Be(1);
    }

    // ----- paging -----

    [Fact]
    public async Task APageThatLosesItsItems_IsShorter_AndKeepsTheServersContinuationKey_WithoutAnotherRequest()
    {
        var hasher = new DelegateBlindIndexHasher((_, _, _, _) => Task.FromResult(Enumerable.Repeat((byte)0x7E, 32).ToArray()));
        var table = new BiqBits8Table(Client, "t", Options(hasher));
        Stored.Add(await StoredItemAsync(() => table.BiqBits8s.Put(new BiqBits8 { Pk = "false", Ssn = Other }).PutAsync()));
        var next = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "false" } };
        NextLastEvaluatedKey = next;
        ServerCount = 1;

        var builder = table.BiqBits8s.Scan().WithFilter(x => x.Ssn == Ssn).Take(1);
        var result = await builder.ToListAsync();

        result.Should().BeEmpty("the only item was a false positive");
        SearchCount.Should().Be(1);
        Searches[0].Limit.Should().Be(1);
        builder.Response!.LastEvaluatedKey.Should().BeEquivalentTo(next, "the continuation key is DynamoDB's own");
        builder.Response.ResultCount.Should().Be(1, "ResultCount stays DynamoDB's count");
        builder.Response.ScannedCount.Should().Be(1);
    }

    [Fact]
    public async Task StartAt_ContinuesFromTheKeyOfTheServer()
    {
        var table = Table();
        await AddAsync(table, "p1", Ssn);
        var start = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p0" } };

        await table.Biqs.Scan().WithFilter(x => x.Ssn == Ssn).StartAt(start).ToListAsync();

        SearchCount.Should().Be(1);
    }

    [Fact]
    public async Task Paginate_OfAQueryAndOfAScan_TakesThePageSizeAndTheTokenOfTheServer()
    {
        var table = Table();
        await AddAsync(table, "p1", Ssn);
        var next = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p1" } };
        NextLastEvaluatedKey = next;

        var query = table.SsnIndex.Query<Biq>(x => x.Ssn == Ssn).Paginate(new PaginationRequest(5, string.Empty));
        var scan = table.Biqs.Scan().WithFilter(x => x.Ssn == Ssn).Paginate(new PaginationRequest(5, string.Empty));
        (await query.ToListAsync()).Should().ContainSingle();
        (await scan.ToListAsync()).Should().ContainSingle();

        Searches.Select(s => s.Limit).Should().Equal(5, 5);
        var token = query.Response!.GetEncodedPaginationToken();
        token.Should().NotBeNullOrEmpty();
        query.Response.LastEvaluatedKey.Should().BeEquivalentTo(next);

        // the continuation request carries the token of the first page and a new hash of the same value
        await table.SsnIndex.Query<Biq>(x => x.Ssn == Ssn).Paginate(new PaginationRequest(5, token)).ToListAsync();
        await table.Biqs.Scan().WithFilter(x => x.Ssn == Ssn).Paginate(new PaginationRequest(5, token)).ToListAsync();
        SearchCount.Should().Be(4);
        Searches.Select(s => s.StartKeyPk).Should().Equal(null, null, "p1", "p1");
        ValueSentFor(Searches[2], "ssn_idx").Should().Be(ValueSentFor(Searches[0], "ssn_idx"));
        ValueSentFor(Searches[3], "ssn_idx").Should().Be(ValueSentFor(Searches[1], "ssn_idx"));
    }

    [Fact]
    public async Task RawItems_HoldTheSurvivorsOnly_AndTheCountsStayDynamoDbs()
    {
        var hasher = new DelegateBlindIndexHasher((_, _, _, _) => Task.FromResult(Enumerable.Repeat((byte)0x7E, 32).ToArray()));
        var table = new BiqBits8Table(Client, "t", Options(hasher));
        Stored.Add(await StoredItemAsync(() => table.BiqBits8s.Put(new BiqBits8 { Pk = "true", Ssn = Ssn }).PutAsync()));
        Stored.Add(await StoredItemAsync(() => table.BiqBits8s.Put(new BiqBits8 { Pk = "false", Ssn = Other }).PutAsync()));

        List<BiqBits8> result = null!;
        var context = (await OperationContextCapture.CaptureAsync(async () =>
            result = await table.BiqBits8s.Scan().WithFilter(x => x.Ssn == Ssn).ToListAsync()))!;

        context.RawItems.Should().ContainSingle().Which["pk"].S.Should().Be("true");
        context.ItemCount.Should().Be(2);
        context.ScannedCount.Should().Be(2);
        (await context.DeserializeRawItemsAsync<BiqBits8>(table.GetOptions()!)).Should().ContainSingle().Which.Pk.Should().Be("true");
        result.Should().ContainSingle();
    }

    // ----- a reusable builder (BI-R4-002) -----

    [Fact]
    public async Task OneBuilder_RunTwice_UnderTwoTenants_HashesTwice_AndSendsTwoRequests()
    {
        var hasher = new RecordingBlindIndexHasher(LocalWith(1));
        var table = Table(hasher);
        UseTenantOf("V02");
        await AddAsync(table, "a", Input("V02"));
        UseTenantOf("V03");
        await AddAsync(table, "b", Input("V03"));
        hasher.Calls.Clear();

        var builder = table.SsnIndex.Query<Biq>(x => x.Ssn == Ssn);
        UseTenantOf("V02");
        var first = await builder.ToListAsync();
        UseTenantOf("V03");
        var second = await builder.ToListAsync();

        hasher.Calls.Should().HaveCount(2, "one hash per predicate per terminal call");
        hasher.Calls[0].EffectiveContextId.Should().Be("tenant-a");
        hasher.Calls[1].EffectiveContextId.Should().Be("tenant-b");
        SearchCount.Should().Be(2);
        ValueSentFor(Searches[0], "ssn_idx").Should().Be(Stored("V02"));
        ValueSentFor(Searches[1], "ssn_idx").Should().Be(Stored("V03"));
        ValueSentFor(Searches[0], "ssn_idx").Should().NotBe(ValueSentFor(Searches[1], "ssn_idx"));
        first.Should().NotBeNull();
        second.Should().NotBeNull();
    }

    [Fact]
    public async Task AReusedBuilder_ReChecksEveryRun_AndKeepsItsOwnState()
    {
        var hasher = new DelegateBlindIndexHasher((_, _, _, _) => Task.FromResult(Enumerable.Repeat((byte)0x7E, 32).ToArray()));
        var table = new BiqBits8Table(Client, "t", Options(hasher));
        Stored.Add(await StoredItemAsync(() => table.BiqBits8s.Put(new BiqBits8 { Pk = "false", Ssn = Other }).PutAsync()));

        var builder = table.BiqBits8s.Scan().WithFilter(x => x.Ssn == Ssn);
        (await builder.ToListAsync()).Should().BeEmpty();
        (await builder.ToListAsync()).Should().BeEmpty("a forced false positive is dropped in every run");

        SearchCount.Should().Be(2);
        Record.Exception(() => builder.ToScanRequest()).Should().BeOfType<InvalidOperationException>("the builder's own placeholder is still pending");
    }

    [Fact]
    public async Task APlainSearch_OnAnEntityWithABlindIndex_NeedsNoHasher()
    {
        var hasher = new RecordingBlindIndexHasher(LocalWith(1));
        var table = Table(hasher);
        await AddAsync(table, "p1", Ssn);
        hasher.Calls.Clear();

        var result = await table.Biqs.Query(x => x.Pk == "p1").WithFilter(x => x.Label == "l-p1").ToListAsync();

        result.Should().ContainSingle();
        hasher.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task ASearch_WithoutARegisteredHasher_Throws_NamingTheIndex_AndSendsNothing()
    {
        var table = new BiqTable(Client, "t", new FluentDynamoDbOptions().WithEncryption(Encryptor));

        var failure = await Capture(() => table.Biqs.Scan().WithFilter(x => x.Ssn == Ssn).ToListAsync());

        failure.ToString().Should().Contain("ssn_idx").And.NotContain(Ssn);
        Searches.Should().BeEmpty();
    }
}
