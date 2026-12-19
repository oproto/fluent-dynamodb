using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Query;
/// <summary>
/// The reads that are not a Query or a Scan, of an entity that has a blind index (specification 5.7: what they do). A batch get
/// and a transaction get read items by key, so a blind index search cannot be in them; they read the entity like any other. A
/// PartiQL statement is raw text: the library does not know which attribute it names, hashes nothing and re-checks nothing, so a
/// caller who writes <c>ssn_idx = {0}</c> with a hash of their own gets what the server returns. Every one of these reads gives
/// back the entity with its source decrypted and its index property <c>null</c>.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexOtherReadsTests : BlindIndexQueryTestBase
{
    private const string Value = "ZQ-reads-ssn/111";
    private BiqTable Table() => new(Client, "t", Options());
    private async Task<Dictionary<string, AttributeValue>> StoredAsync(BiqTable table, string pk, string ssn) =>
        await StoredItemAsync(() => table.Biqs.Put(new Biq { Pk = pk, Ssn = ssn }).PutAsync());
    [Fact]
    public async Task ABatchGet_ReadsTheEntity_WithTheSourceDecrypted_AndTheIndexPropertyNull()
    {
        var table = Table();
        var item = await StoredAsync(table, "p1", Value);
        Client.BatchGetItemAsync(Arg.Any<BatchGetItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(new BatchGetItemResponse { Responses = new() { ["t"] = new() { item } } });
        var entity = await DynamoDbBatch.Get.Add(table.Biqs.Get("p1")).ExecuteAndMapAsync<Biq>();
        entity.Should().NotBeNull();
        entity!.Ssn.Should().Be(Value);
        entity.SsnIndex.Should().BeNull();
    }
    [Fact]
    public async Task ATransactionGet_ReadsTheEntity_WithTheSourceDecrypted_AndTheIndexPropertyNull()
    {
        var table = Table();
        var item = await StoredAsync(table, "p1", Value);
        Client.TransactGetItemsAsync(Arg.Any<TransactGetItemsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new TransactGetItemsResponse { Responses = new() { new ItemResponse { Item = item } } });
        var entity = await DynamoDbTransactions.Get.Add(table.Biqs.Get("p1")).ExecuteAndMapAsync<Biq>();
        entity.Should().NotBeNull();
        entity!.Ssn.Should().Be(Value);
        entity.SsnIndex.Should().BeNull();
    }
    [Fact]
    public async Task APartiQLRead_ReadsTheEntity_AndSendsTheStatementAsWritten_WithoutAnyHashOrReCheck()
    {
        var table = Table();
        var matching = await StoredAsync(table, "p1", Value);
        var other = await StoredAsync(table, "p2", "987-65-4321");
        ExecuteStatementRequest? sent = null;
        Client.ExecuteStatementAsync(Arg.Do<ExecuteStatementRequest>(r => sent = r), Arg.Any<CancellationToken>())
            .Returns(new ExecuteStatementResponse { Items = new() { matching, other } });
        var caller = "a-hash-the-caller-computed";
        var entities = await table.ExecutePartiQL<Biq>("SELECT * FROM t WHERE ssn_idx = {0}", caller).ToListAsync();
        entities.Select(e => e.Pk).Should().Equal("p1", "p2");
        entities.Should().OnlyContain(e => e.SsnIndex == null && e.Ssn != null);
        sent!.Statement.Should().Be("SELECT * FROM t WHERE ssn_idx = ?");
        sent.Parameters.Single().S.Should().Be(caller, "the parameter is the caller's text, not hashed by the library");
        Searches.Should().BeEmpty("no Query or Scan was sent");
    }
}
