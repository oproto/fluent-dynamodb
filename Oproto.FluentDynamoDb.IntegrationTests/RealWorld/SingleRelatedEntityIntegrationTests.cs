using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// End-to-end proof of GitHub issue #282: a single-valued <c>[RelatedEntity]</c> property is filled by
/// <c>ToCompositeEntityAsync</c> and <c>ToCompositeEntityListAsync</c> from the item that matches its pattern, and is
/// <c>null</c> (or keeps its initializer) when no item matches. Runs against DynamoDB Local.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "RelatedEntity")]
public class SingleRelatedEntityIntegrationTests : IntegrationTestBase
{
    private SingleRelatedTable _table = null!;

    public SingleRelatedEntityIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await CreateTableWithSortKeyAsync();
        _table = new SingleRelatedTable(DynamoDb, TableName);
    }

    private async Task CreateTableWithSortKeyAsync()
    {
        var request = new CreateTableRequest
        {
            TableName = TableName,
            KeySchema = new List<KeySchemaElement>
            {
                new KeySchemaElement { AttributeName = "pk", KeyType = KeyType.HASH },
                new KeySchemaElement { AttributeName = "sk", KeyType = KeyType.RANGE }
            },
            AttributeDefinitions = new List<AttributeDefinition>
            {
                new AttributeDefinition { AttributeName = "pk", AttributeType = ScalarAttributeType.S },
                new AttributeDefinition { AttributeName = "sk", AttributeType = ScalarAttributeType.S }
            },
            BillingMode = BillingMode.PAY_PER_REQUEST
        };
        await DynamoDb.CreateTableAsync(request);
        await WaitForTableActiveAsync(TableName);
    }

    private static string NewPk(string orderId) => SingleRelatedHeader.Keys.Pk(orderId);

    private async Task PutHeaderAsync(string pk, int total) =>
        await _table.Headers.Put(new SingleRelatedHeader { OrderId = pk, Total = total }).PutAsync();

    private async Task<SingleRelatedHeader?> LoadAsync(string pk) =>
        await _table.Headers.Query(x => x.OrderId == pk).ToCompositeEntityAsync<SingleRelatedHeader>();

    [Fact]
    public async Task ToCompositeEntity_FillsEverySingleValuedPropertyAndTheCollection()
    {
        var pk = NewPk($"o-{Guid.NewGuid():N}");
        await PutHeaderAsync(pk, 5);
        await _table.Shippings.Put(new SingleRelatedShipping { OrderId = pk, Carrier = "UPS" }).PutAsync();
        await _table.Billings.Put(new SingleRelatedBilling { OrderId = pk, Sk = "BILLING#1", CardLast4 = "4242" }).PutAsync();
        await _table.Contacts.Put(new SingleRelatedContact { OrderId = pk, Sk = "PRIMARY", ContactName = "Ann" }).PutAsync();
        await _table.Contacts.Put(new SingleRelatedContact { OrderId = pk, Sk = "SECONDARY", ContactName = "Bob" }).PutAsync();
        await _table.Lines.Put(new SingleRelatedLine { OrderId = pk, Sk = "LINE#1", Qty = 2 }).PutAsync();
        await _table.Lines.Put(new SingleRelatedLine { OrderId = pk, Sk = "LINE#2", Qty = 3 }).PutAsync();

        var loaded = await LoadAsync(pk);

        loaded.Should().NotBeNull();
        loaded!.Total.Should().Be(5);
        loaded.Ship.Should().NotBeNull();
        loaded.Ship!.Carrier.Should().Be("UPS");
        loaded.Bill.Should().NotBeNull();
        loaded.Bill!.CardLast4.Should().Be("4242");
        loaded.Primary.ContactName.Should().Be("Ann");
        loaded.Secondary.Should().NotBeNull();
        loaded.Secondary!.ContactName.Should().Be("Bob");
        loaded.Lines.Select(l => l.Qty).Should().BeEquivalentTo(new[] { 2, 3 });
    }

    [Fact]
    public async Task ToCompositeEntity_ChildMissing_LeavesTheSinglePropertyNull()
    {
        var pk = NewPk($"o-{Guid.NewGuid():N}");
        await PutHeaderAsync(pk, 7);
        await _table.Lines.Put(new SingleRelatedLine { OrderId = pk, Sk = "LINE#1", Qty = 1 }).PutAsync();

        var loaded = await LoadAsync(pk);

        loaded.Should().NotBeNull();
        loaded!.Ship.Should().BeNull();
        loaded.Bill.Should().BeNull();
        loaded.Secondary.Should().BeNull();
        loaded.Lines.Should().HaveCount(1);
    }

    [Fact]
    public async Task ToCompositeEntity_ChildMissing_KeepsTheInitializerOfAnInitializedProperty()
    {
        var pk = NewPk($"o-{Guid.NewGuid():N}");
        await PutHeaderAsync(pk, 1);

        var loaded = await LoadAsync(pk);

        loaded.Should().NotBeNull();
        loaded!.Primary.Should().NotBeNull();
        loaded.Primary.ContactName.Should().BeEmpty();
    }

    [Fact]
    public async Task ToCompositeEntity_TwoPropertiesOfOneType_EachGetsItsOwnItem()
    {
        var pk = NewPk($"o-{Guid.NewGuid():N}");
        await PutHeaderAsync(pk, 1);
        await _table.Contacts.Put(new SingleRelatedContact { OrderId = pk, Sk = "SECONDARY", ContactName = "Bob" }).PutAsync();

        var loaded = await LoadAsync(pk);

        loaded!.Secondary!.ContactName.Should().Be("Bob");
        loaded.Primary.ContactName.Should().BeEmpty();
    }

    [Fact]
    public async Task ToCompositeEntityList_EachHeaderGetsItsOwnChild()
    {
        var first = NewPk($"o-{Guid.NewGuid():N}");
        var second = NewPk($"o-{Guid.NewGuid():N}");
        await PutHeaderAsync(first, 1);
        await PutHeaderAsync(second, 2);
        await _table.Shippings.Put(new SingleRelatedShipping { OrderId = first, Carrier = "UPS" }).PutAsync();
        await _table.Shippings.Put(new SingleRelatedShipping { OrderId = second, Carrier = "DHL" }).PutAsync();
        await _table.Billings.Put(new SingleRelatedBilling { OrderId = second, Sk = "BILLING#1", CardLast4 = "1111" }).PutAsync();

        var firstList = await _table.Headers.Query(x => x.OrderId == first).ToCompositeEntityListAsync<SingleRelatedHeader>();
        var secondList = await _table.Headers.Query(x => x.OrderId == second).ToCompositeEntityListAsync<SingleRelatedHeader>();

        firstList.Should().ContainSingle().Which.Ship!.Carrier.Should().Be("UPS");
        firstList[0].Bill.Should().BeNull();
        secondList.Should().ContainSingle().Which.Ship!.Carrier.Should().Be("DHL");
        secondList[0].Bill!.CardLast4.Should().Be("1111");
    }

    [Fact]
    public async Task ToCompositeEntity_AsyncMappedEntity_FillsSingleValuedProperties()
    {
        // An entity with an [Encrypted] property is mapped by the async mapper, which has its own single-valued code
        var table = new SingleRelatedAsyncTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(new MockFieldEncryptor()));
        var pk = SingleRelatedAsyncHeader.Keys.Pk($"o-{Guid.NewGuid():N}");
        await table.Headers.Put(new SingleRelatedAsyncHeader { OrderId = pk, SecretNote = "s3cret" }).PutAsync();
        await table.Shippings.Put(new SingleRelatedAsyncShipping { OrderId = pk, Carrier = "UPS" }).PutAsync();
        await table.Shippings.Put(new SingleRelatedAsyncShipping { OrderId = pk, Sk = "PACKING", Carrier = "Box Co" }).PutAsync();
        await table.Lines.Put(new SingleRelatedAsyncLine { OrderId = pk, Sk = "LINE#1", Qty = 4 }).PutAsync();

        var loaded = await table.Headers.Query(x => x.OrderId == pk).ToCompositeEntityAsync<SingleRelatedAsyncHeader>();

        loaded.Should().NotBeNull();
        loaded!.SecretNote.Should().Be("s3cret");
        loaded.Ship.Should().NotBeNull();
        loaded.Ship!.Carrier.Should().Be("UPS");
        loaded.Packing.Should().NotBeNull();
        loaded.Packing!.Carrier.Should().Be("Box Co");
        loaded.Lines.Should().ContainSingle().Which.Qty.Should().Be(4);
    }

    [Fact]
    public async Task ToCompositeEntity_SingleChildWithItsOwnRelatedCollection_FillsBothLevels()
    {
        var table = new SingleRelatedNestedTable(DynamoDb, TableName);
        var pk = SingleRelatedNestedHeader.Keys.Pk($"o-{Guid.NewGuid():N}");
        await table.Headers.Put(new SingleRelatedNestedHeader { OrderId = pk }).PutAsync();
        await table.Details.Put(new SingleRelatedNestedDetail { OrderId = pk, Note = "fragile" }).PutAsync();
        await table.Parts.Put(new SingleRelatedNestedPart { OrderId = pk, Sk = "DETAIL#PART#1", PartNo = "A-1" }).PutAsync();
        await table.Parts.Put(new SingleRelatedNestedPart { OrderId = pk, Sk = "DETAIL#PART#2", PartNo = "A-2" }).PutAsync();

        var loaded = await table.Headers.Query(x => x.OrderId == pk).ToCompositeEntityAsync<SingleRelatedNestedHeader>();

        loaded.Should().NotBeNull();
        loaded!.Detail.Should().NotBeNull();
        loaded.Detail!.Note.Should().Be("fragile");
        loaded.Detail.Parts.Select(p => p.PartNo).Should().BeEquivalentTo(new[] { "A-1", "A-2" });
    }
}
