using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// End-to-end proof that the static <c>GetPartitionKey(item)</c> of a generated keys-only record reads a base table
/// partition key that has a <c>Format</c> on its property from its stored text, as the entity mapper does (review of
/// the fix for issue #293). The tests run under en-US, de-DE and sv-SE.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ProjectionE2e")]
public class KeysOnlyFormattedBaseKeyE2eTests : IntegrationTestBase
{
    public KeysOnlyFormattedBaseKeyE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    // Proves: the static GetPartitionKey(item) of a record reads a formatted base table partition key from its stored text
    // and returns the canonical key text, and the record holds the typed value.
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public async Task KeysOnlyRecord_OfAFormattedBasePartitionKey_ReadsTheStoredText(string culture)
    {
        await KeysOnlyFormattedBaseKeyTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        var table = new KeysOnlyFormattedBaseKeyTable(DynamoDb, TableName, options: null);
        var sut = new KeysOnlyFormattedKeyE2eTests.FormattedKeyChecks(culture);
        var item = new KeysOnlyFormattedBaseKeyItem { Pk = new DateOnly(2024, 12, 25), Sk = "s1", Group = "g" };
        using (new CurrentCultureScope(culture))
        {
            await table.KeysOnlyFormattedBaseKeyItems.Put(item).PutAsync();

            var stored = (await DynamoDb.ScanAsync(new ScanRequest { TableName = TableName })).Items.Single();
            sut.Equal("stored pk", stored["pk"].S, "12/25/2024");

            var r = (await table.GroupIndex.Query<KeysOnlyFormattedBaseKeyTable.GroupIndexKeysProjection>(x => x.Group == "g").ToListAsync()).Single();
            sut.Equal("Pk", r.Pk, item.Pk);
            sut.Equal("GetPartitionKey()", r.GetPartitionKey(), "2024-12-25");
            sut.Equal("static GetPartitionKey(item)", KeysOnlyFormattedBaseKeyTable.GroupIndexKeysProjection.GetPartitionKey(stored), "2024-12-25");
        }
        sut.Failures.Should().BeEmpty();
    }
}
