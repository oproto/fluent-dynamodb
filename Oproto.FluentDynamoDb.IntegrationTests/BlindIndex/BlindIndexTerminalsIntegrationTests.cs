using Oproto.FluentDynamoDb.Attributes;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.IntegrationTests.BlindIndex;
/// <summary>
/// The terminals of a blind index search against DynamoDB Local (specification 5.7): a projection that lists the source answers
/// the search through the GSI, a filter and the discriminated and entity-plus-projection terminals, with the projection's
/// attributes requested and the re-check applied; a projection without the source, <c>Count()</c>, the raw response and the
/// composite terminals are rejected before DynamoDB sees a request; a short page continues with the server's own key.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "BlindIndex")]
public class BlindIndexTerminalsIntegrationTests : IntegrationTestBase
{
    private const string Ssn = "123-45-6789";
    private static readonly byte[] MasterKey1 = Convert.FromHexString("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f");
    private BiE2eSearchTable _search = null!;
    private BiE2eSmallTable _small = null!;
    public BlindIndexTerminalsIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    private string SearchName => TableName + "_s";
    private string SmallName => TableName + "_m";
    private static FluentDynamoDbOptions Options() =>
        new FluentDynamoDbOptions().WithEncryption(new BiE2eXorEncryptor())
            .WithBlindIndex(new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = MasterKey1 }));
    public override async Task InitializeAsync()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = null;
        var create = new TableCreationOptions { WaitForActive = true };
        await BiE2eSearchTable.CreateTableAsync(DynamoDb, SearchName, create);
        await BiE2eSmallTable.CreateTableAsync(DynamoDb, SmallName, create);
        _search = new BiE2eSearchTable(DynamoDb, SearchName, Options());
        _small = new BiE2eSmallTable(DynamoDb, SmallName, Options());
    }
    public override async Task DisposeAsync()
    {
        DynamoDbOperationContext.Clear();
        foreach (var name in new[] { SearchName, SmallName })
        {
            try { await DynamoDb.DeleteTableAsync(name); }
            catch (ResourceNotFoundException) { }
        }
        await base.DisposeAsync();
    }
    [Fact]
    public async Task AProjectionOfTheSource_IsSearched_ThroughTheGsi_TheFilterAndTheEntityPlusProjectionTerminal()
    {
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "p1", Ssn = Ssn, Label = "x" }).PutAsync();
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "p2", Ssn = "987-65-4321", Label = "y" }).PutAsync();
        var viaGsi = await _search.SsnIndex.Query<BiE2eSearchSummary>(x => x.Ssn == Ssn).ToListAsync();
        var viaFilter = await _search.BiE2eSearchItems.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == Ssn).ToListAsync<BiE2eSearchItem, BiE2eSearchSummary>();
        var viaScanFilterOfTheEntity = await _search.BiE2eSearchItems.Scan().WithFilter(x => x.Ssn == Ssn).ToListAsync();
        foreach (var found in new[] { viaGsi, viaFilter })
        {
            var summary = found.Should().ContainSingle().Subject;
            summary.Pk.Should().Be("p1");
            summary.Ssn.Should().Be(Ssn, "the projected encrypted source is decrypted");
        }
        viaScanFilterOfTheEntity.Should().ContainSingle();
    }
    [Fact]
    public async Task AProjectionWithoutTheSource_CountTheRawResponseAndTheCompositeTerminals_AreRejected()
    {
        await _search.BiE2eSearchItems.Put(new BiE2eSearchItem { Pk = "p1", Ssn = Ssn }).PutAsync();
        var rejections = new List<Exception?>
        {
            await Record.ExceptionAsync(() => _search.BiE2eSearchItems.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == Ssn).ToListAsync<BiE2eSearchItem, BiE2eSearchLabelOnly>()),
            await Record.ExceptionAsync(() => _search.BiE2eSearchItems.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == Ssn).Count().ToListAsync()),
            await Record.ExceptionAsync(() => _search.BiE2eSearchItems.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == Ssn).ToDynamoDbResponseAsync()),
            await Record.ExceptionAsync(() => _search.BiE2eSearchItems.Scan().WithFilter(x => x.Ssn == Ssn).ToDynamoDbResponseAsync()),
            await Record.ExceptionAsync(() => _search.BiE2eSearchItems.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == Ssn).ToCompositeEntityListAsync()),
            await Record.ExceptionAsync(() => _search.BiE2eSearchItems.Query(x => x.Pk == "p1").WithFilter(x => x.Ssn == Ssn).WithProjection("pk").ToListAsync()),
        };
        rejections.Should().AllSatisfy(e =>
        {
            e.Should().BeOfType<InvalidOperationException>();
            e!.Message.Should().Contain("blind index").And.NotContain(Ssn);
        });
    }
    [Fact]
    public async Task AShortPageOfAProjectionSearch_ContinuesWithTheServersKey_AndFindsTheItemOnce()
    {
        var hasher = new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = MasterKey1 });
        var target = "target-value";
        var targetTag = await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx", BlindIndexNormalization.None, 8, 1, target);
        var collisions = new List<string>();
        for (var i = 0; i < 100_000 && collisions.Count < 3; i++)
        {
            var candidate = "candidate-" + i;
            if (await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx", BlindIndexNormalization.None, 8, 1, candidate) == targetTag)
            {
                collisions.Add(candidate);
            }
        }
        collisions.Should().HaveCount(3);
        await _small.BiE2eSmallItems.Put(new BiE2eSmallItem { Pk = "genuine", Ssn = target }).PutAsync();
        for (var i = 0; i < collisions.Count; i++)
        {
            await _small.BiE2eSmallItems.Put(new BiE2eSmallItem { Pk = "false-" + i, Ssn = collisions[i] }).PutAsync();
        }
        var found = new List<string>();
        var pages = 0;
        Dictionary<string, AttributeValue>? next = null;
        do
        {
            var builder = _small.SsnIndex.Query<BiE2eSmallSummary>(x => x.Ssn == target).Take(1);
            if (next != null)
            {
                builder = builder.StartAt(next);
            }
            var page = await builder.ToListAsync();
            page.Count.Should().BeLessThanOrEqualTo(1);
            found.AddRange(page.Select(p => p.Pk));
            next = builder.Response!.LastEvaluatedKey;
            pages++;
        }
        while (next != null && pages < 20);
        found.Should().Equal("genuine");
        pages.Should().BeGreaterThan(1, "DynamoDB applied the limit before the check, so the caller loops with the server's key");
    }
}
