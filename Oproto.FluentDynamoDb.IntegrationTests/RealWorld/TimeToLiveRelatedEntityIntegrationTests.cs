using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// End-to-end proof of GitHub issue #348: an entity with a <c>[TimeToLive]</c> property and a <c>[RelatedEntity]</c>
/// collection compiles, stores the TTL as epoch seconds and reads it back through the composite query.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "TimeToLiveRelatedEntity")]
public class TimeToLiveRelatedEntityIntegrationTests : IntegrationTestBase
{
    private TtlRelatedE2eTable _table = null!;
    public TimeToLiveRelatedEntityIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await TtlRelatedE2eTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        _table = new TtlRelatedE2eTable(DynamoDb, TableName, options: null);
    }
    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    [Fact]
    public async Task Ttl_OfAParentWithRelatedEntities_RoundTripsThroughTheCompositeQuery()
    {
        var pk = TtlRelatedParent.Keys.Pk("1");
        var sk = TtlRelatedParent.Keys.Sk("1");
        var expires = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await _table.TtlRelatedParents.Put(new TtlRelatedParent { Pk = pk, Sk = sk, Expires = expires }).PutAsync();
        await _table.TtlRelatedChilds.Put(new TtlRelatedChild { Pk = pk, Sk = TtlRelatedChild.Keys.Sk("1") }).PutAsync();
        var raw = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = pk }, ["sk"] = new() { S = sk }
        })).Item;
        raw["ttl"].N.Should().Be(new DateTimeOffset(expires).ToUnixTimeSeconds().ToString());
        var parent = await _table.TtlRelatedParents.Query(x => x.Pk == pk).ToCompositeEntityAsync<TtlRelatedParent>();
        parent.Should().NotBeNull();
        parent!.Expires.Should().Be(expires);
        parent.Lines.Should().ContainSingle();
    }
}
