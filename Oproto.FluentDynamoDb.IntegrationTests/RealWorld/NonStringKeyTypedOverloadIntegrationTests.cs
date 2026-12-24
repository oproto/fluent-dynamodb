using System.Globalization;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// End-to-end proof of GitHub issue #433: the typed <c>Get</c> and <c>Delete</c> overloads of an entity with a
/// computed partition key and a bare <see cref="DateTimeOffset"/> sort key (and the reverse, a bare <see cref="int"/>
/// partition key and a computed sort key) find and delete the item that <c>Put</c> wrote. Runs against DynamoDB Local
/// under en-US and de-DE.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "NonStringKeyTypedOverloads")]
public class NonStringKeyTypedOverloadIntegrationTests : IntegrationTestBase
{
    private DayKeyE2eTable _table = null!;
    private BareKeyComputedSortE2eTable _reverse = null!;
    private string ReverseTableName => TableName + "_rev";
    public NonStringKeyTypedOverloadIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await DayKeyE2eTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        await BareKeyComputedSortE2eTable.CreateTableAsync(DynamoDb, ReverseTableName, new TableCreationOptions { WaitForActive = true });
        _table = new DayKeyE2eTable(DynamoDb, TableName, options: null);
        _reverse = new BareKeyComputedSortE2eTable(DynamoDb, ReverseTableName, options: null);
    }
    public override async Task DisposeAsync()
    {
        foreach (var name in new[] { TableName, ReverseTableName })
        {
            try { await DynamoDb.DeleteTableAsync(name); }
            catch (ResourceNotFoundException) { }
        }
        await base.DisposeAsync();
    }
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public async Task ComputedPartitionKeyAndDateTimeOffsetSortKey_PutGetDelete(string cultureName)
    {
        using var _ = new CurrentCultureScope(cultureName);
        var at = new DateTimeOffset(2025, 3, 4, 12, 30, 45, 123, TimeSpan.FromHours(2));
        var item = new DayKeyE2eItem { TenantId = 7, Day = new DateOnly(2025, 3, 4), At = at, Title = "first" };
        await _table.DayKeyE2eItems.Put(item).PutAsync();
        var stored = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "TENANT#7#2025-03-04" },
            ["sk"] = new AttributeValue { S = at.ToString("O", CultureInfo.InvariantCulture) },
        })).Item;
        stored.Should().NotBeEmpty("Put writes pk TENANT#7#2025-03-04 and the sort key as the ISO text of the value");
        var read = await _table.DayKeyE2eItems.Get(7, new DateOnly(2025, 3, 4), at).GetItemAsync();
        read.Should().NotBeNull();
        read!.Title.Should().Be("first");
        read.At.Should().Be(at);
        var viaTable = await _table.GetAsync(7, new DateOnly(2025, 3, 4), at);
        viaTable.Should().NotBeNull();
        (await _table.DayKeyE2eItems.GetAsync(7, new DateOnly(2025, 3, 5), at)).Should().BeNull("another day is another partition");
        (await _table.DayKeyE2eItems.GetAsync(7, new DateOnly(2025, 3, 4), at.AddSeconds(1))).Should().BeNull("another sort key");
        await _table.DayKeyE2eItems.Delete(7, new DateOnly(2025, 3, 4), at).DeleteAsync();
        (await _table.DayKeyE2eItems.GetAsync(7, new DateOnly(2025, 3, 4), at)).Should().BeNull();
    }
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public async Task BareIntPartitionKeyAndComputedSortKey_PutGetDelete(string cultureName)
    {
        using var _ = new CurrentCultureScope(cultureName);
        var item = new BareKeyComputedSortE2eItem { Number = 1234, Region = "r1", Seq = 3, Title = "second" };
        await _reverse.BareKeyComputedSortE2eItems.Put(item).PutAsync();
        var read = await _reverse.BareKeyComputedSortE2eItems.Get(1234, "r1", 3).GetItemAsync();
        read.Should().NotBeNull();
        read!.Title.Should().Be("second");
        await _reverse.BareKeyComputedSortE2eItems.DeleteAsync(1234, "r1", 3);
        (await _reverse.BareKeyComputedSortE2eItems.GetAsync(1234, "r1", 3)).Should().BeNull();
    }
}
