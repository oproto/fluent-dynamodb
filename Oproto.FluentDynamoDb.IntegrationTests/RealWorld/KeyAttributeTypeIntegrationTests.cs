using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// End-to-end proof of GitHub issue #354 on DynamoDB Local: <c>CreateTableAsync</c> declares each key with the
/// attribute type that the mapper writes (an <c>sbyte</c> is N), so a <c>PutAsync</c> after it succeeds and the item
/// reads back. Before, DynamoDB rejected the item with "Type mismatch for Index Key".
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "KeyAttributeType")]
public class KeyAttributeTypeIntegrationTests : IntegrationTestBase
{
    private static readonly TableCreationOptions Creation = new() { WaitForActive = true };
    public KeyAttributeTypeIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    private async Task<Dictionary<string, AttributeValue>> StoredItemAsync() =>
        (await DynamoDb.ScanAsync(new ScanRequest { TableName = TableName })).Items.Single();
    [Fact]
    public async Task SbyteKeys_AreDeclaredAsNumbers_AndPutSucceeds()
    {
        await SbyteKeyE2eTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var description = (await DynamoDb.DescribeTableAsync(TableName)).Table;
        description.AttributeDefinitions.Should().OnlyContain(a => a.AttributeType == ScalarAttributeType.N);
        var table = new SbyteKeyE2eTable(DynamoDb, TableName, options: null);
        await table.SbyteKeyE2eItems.Put(new SbyteKeyE2eItem { Pk = -5, Sk = 7, K = -1, K2 = 2, Note = "found" }).PutAsync();
        var stored = await StoredItemAsync();
        stored["pk"].N.Should().Be("-5");
        stored["k"].N.Should().Be("-1");
        var read = await table.SbyteKeyE2eItems.Get((sbyte)-5, (sbyte)7).GetItemAsync();
        read!.Note.Should().Be("found");
        var viaIndex = await table.SbyteIndex.Query<SbyteKeyE2eItem>(x => x.K == -1).ToListAsync();
        viaIndex.Should().ContainSingle().Which.Pk.Should().Be(-5);
    }
}
