using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.IntegrationTests.BlindIndex;

/// <summary>
/// The update path of a blind index against DynamoDB Local (specification 5.5: W5, W6 (the rejected forms), W7 and W26). After
/// each update the raw item is read and the stored index text is compared with the specification's vector for the same input
/// (or with the algorithm for a second index), the source is still stored encrypted and decrypts, and a GSI on the index finds
/// the item. The local hasher is used for both providers.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "BlindIndex")]
public class BlindIndexUpdatePathIntegrationTests : IntegrationTestBase
{
    // Vectors V01, V02 and V03 of docs/reference/BlindIndexSpecification.md: label ssn_idx, no normalization, 256 bits,
    // key version 1, the input "123-45-6789", no tenant, tenant-a and tenant-b.
    private const string Ssn = "123-45-6789";
    private const string V01 = "a3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860";
    private const string V02 = "e4089afcd5da012e4ba971db689d4310f6174141b566bfe6302d37b69941824d";
    private const string V03 = "c793ac002cad6bece2b67dfab1f1690d6e6466edbaa76654e88710eb5133a7bb";
    private static readonly byte[] MasterKey1 = Convert.FromHexString("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f");
    private static readonly byte[] MasterKey2 = Convert.FromHexString("202122232425262728292a2b2c2d2e2f303132333435363738393a3b3c3d3e3f");

    private string ItemTable => TableName + "_i";
    private string DynamicTable => TableName + "_d";

    private readonly BiE2eXorEncryptor _encryptor = new();
    private BiE2eTable _table = null!;
    private BiE2eDynamicTable _dynamic = null!;

    public BlindIndexUpdatePathIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    private static LocalBlindIndexHasher Default() => new(new Dictionary<int, byte[]> { [1] = MasterKey1 });

    private static LocalBlindIndexHasher Local() => new(new Dictionary<int, byte[]> { [2] = MasterKey2 });

    private FluentDynamoDbOptions Options() =>
        new FluentDynamoDbOptions().WithEncryption(_encryptor).WithBlindIndex(Default()).WithBlindIndex("local", Local());

    public override async Task InitializeAsync()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = null;
        await DynamoDb.CreateTableAsync(new CreateTableRequest
        {
            TableName = ItemTable,
            BillingMode = BillingMode.PAY_PER_REQUEST,
            KeySchema = new List<KeySchemaElement> { new("pk", KeyType.HASH) },
            AttributeDefinitions = new List<AttributeDefinition>
            {
                new("pk", ScalarAttributeType.S), new("ssn_idx", ScalarAttributeType.S), new("ssn_idx2", ScalarAttributeType.S),
            },
            GlobalSecondaryIndexes = new List<GlobalSecondaryIndex>
            {
                new() { IndexName = "ssn-index", KeySchema = new() { new("ssn_idx", KeyType.HASH) }, Projection = new Projection { ProjectionType = Amazon.DynamoDBv2.ProjectionType.ALL } },
                new() { IndexName = "ssn-index-2", KeySchema = new() { new("ssn_idx2", KeyType.HASH) }, Projection = new Projection { ProjectionType = Amazon.DynamoDBv2.ProjectionType.ALL } },
            },
        });
        await BiE2eDynamicTable.CreateTableAsync(DynamoDb, DynamicTable, new TableCreationOptions { WaitForActive = true });
        var options = Options();
        _table = new BiE2eTable(DynamoDb, ItemTable, options);
        _dynamic = new BiE2eDynamicTable(DynamoDb, DynamicTable, options);
    }

    public override async Task DisposeAsync()
    {
        DynamoDbOperationContext.Clear();
        foreach (var name in new[] { ItemTable, DynamicTable })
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

    private async Task<List<string>> GsiAsync(string index, string attribute, string value)
    {
        var response = await DynamoDb.QueryAsync(new QueryRequest
        {
            TableName = ItemTable,
            IndexName = index,
            KeyConditionExpression = "#a = :v",
            ExpressionAttributeNames = new() { ["#a"] = attribute },
            ExpressionAttributeValues = new() { [":v"] = new() { S = value } },
        });
        return response.Items.Select(i => i["pk"].S).ToList();
    }

    private static async Task<string> SecondAsync(string text, string? tenant = null) =>
        (await BlindIndexAlgorithm.ComputeStoredValueAsync(Local(), tenant, "ssn_idx2", BlindIndexNormalization.DigitsOnly, 64, 2, text))!;

    private static async Task<string> FirstAsync(string text, string? tenant = null) =>
        (await BlindIndexAlgorithm.ComputeStoredValueAsync(Default(), tenant, "ssn_idx", BlindIndexNormalization.None, 256, 1, text))!;

    // ----- W5: assigning a value -----

    [Fact]
    public async Task W5_AssigningTheSource_SetsTheCiphertextAndBothIndexes_OfAnExistingItem()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "p1", Ssn = "987-65-4321", Label = "kept" }).PutAsync();

        await _table.BiE2eItems.Update("p1").Set(x => new BiE2eItemUpdateModel { Ssn = Ssn }).UpdateAsync();

        var raw = await RawAsync(ItemTable, "p1");
        raw["ssn"].B.Should().NotBeNull("the source is stored encrypted");
        raw["ssn"].S.Should().BeNull();
        raw["ssn_idx"].S.Should().Be(V01, "the vector of the same input");
        raw["ssn_idx2"].S.Should().Be(await SecondAsync(Ssn));
        raw["label"].S.Should().Be("kept");
        var read = await _table.BiE2eItems.Get("p1").GetItemAsync();
        read!.Ssn.Should().Be(Ssn, "the encrypted source still round trips");
        read.SsnIndex.Should().BeNull();
        (await GsiAsync("ssn-index", "ssn_idx", V01)).Should().Equal("p1");
        (await GsiAsync("ssn-index", "ssn_idx", await FirstAsync("987-65-4321"))).Should().BeEmpty("the old value is gone from the index");
        (await GsiAsync("ssn-index-2", "ssn_idx2", await SecondAsync(Ssn))).Should().Equal("p1");
    }

    [Fact]
    public async Task W5_AnUpdateOfAMissingItem_CreatesItWithTheIndexAttributes()
    {
        await _table.BiE2eItems.Update("new").Set(x => new BiE2eItemUpdateModel { Ssn = Ssn, Label = "l" }).UpdateAsync();

        var raw = await RawAsync(ItemTable, "new");
        raw["ssn_idx"].S.Should().Be(V01);
        raw["ssn_idx2"].S.Should().Be(await SecondAsync(Ssn));
        (await _table.BiE2eItems.Get("new").GetItemAsync())!.Ssn.Should().Be(Ssn);
    }

    [Fact]
    public async Task W5_AnUpdateThatDoesNotMentionTheSource_LeavesTheIndexAttributesAsTheyAre()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "p1", Ssn = Ssn }).PutAsync();

        await _table.BiE2eItems.Update("p1").Set(x => new BiE2eItemUpdateModel { Label = "changed" }).UpdateAsync();

        var raw = await RawAsync(ItemTable, "p1");
        raw["ssn_idx"].S.Should().Be(V01);
        raw["ssn_idx2"].S.Should().Be(await SecondAsync(Ssn));
        raw["label"].S.Should().Be("changed");
    }

    [Fact]
    public async Task W5_NoUpdate_TouchesNeitherTheSourceNorTheIndexAttributes()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "p1", Ssn = Ssn }).PutAsync();
        var before = (await RawAsync(ItemTable, "p1"))["ssn"].B.ToArray();

        await _table.BiE2eItems.Update("p1").Set(x => new BiE2eItemUpdateModel { Ssn = x.Ssn.NoUpdate(), Label = "n" }).UpdateAsync();

        var raw = await RawAsync(ItemTable, "p1");
        raw["ssn"].B.ToArray().Should().Equal(before);
        raw["ssn_idx"].S.Should().Be(V01);
        raw["label"].S.Should().Be("n");
    }

    // ----- null, empty after normalization, Remove -----

    [Fact]
    public async Task W5_AssigningNull_StoresNullInTheSource_AndRemovesBothIndexAttributes_SoTheItemLeavesTheSparseGsis()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "p1", Ssn = Ssn }).PutAsync();

        await _table.BiE2eItems.Update("p1").Set(x => new BiE2eItemUpdateModel { Ssn = null }).UpdateAsync();

        var raw = await RawAsync(ItemTable, "p1");
        raw["ssn"].NULL.Should().BeTrue("the documented contract of null on an update is unchanged");
        raw.Should().NotContainKey("ssn_idx").And.NotContainKey("ssn_idx2");
        (await GsiAsync("ssn-index", "ssn_idx", V01)).Should().BeEmpty();
        (await _table.BiE2eItems.Get("p1").GetItemAsync())!.Ssn.Should().BeNull();
    }

    [Fact]
    public async Task W5_AValueThatIsEmptyAfterNormalization_RemovesOnlyTheIndexThatNormalizesItToNothing()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "p1", Ssn = Ssn }).PutAsync();

        await _table.BiE2eItems.Update("p1").Set(x => new BiE2eItemUpdateModel { Ssn = "n/a" }).UpdateAsync();

        var raw = await RawAsync(ItemTable, "p1");
        raw["ssn_idx"].S.Should().Be(await FirstAsync("n/a"));
        raw.Should().NotContainKey("ssn_idx2", "DigitsOnly of 'n/a' is empty");
        (await _table.BiE2eItems.Get("p1").GetItemAsync())!.Ssn.Should().Be("n/a");
    }

    [Fact]
    public async Task W5_Remove_RemovesTheSourceAndBothIndexAttributes()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "p1", Ssn = Ssn, Label = "kept" }).PutAsync();

        await _table.BiE2eItems.Update("p1").Set(x => new BiE2eItemUpdateModel { Ssn = x.Ssn.Remove() }).UpdateAsync();

        var raw = await RawAsync(ItemTable, "p1");
        raw.Should().NotContainKey("ssn").And.NotContainKey("ssn_idx").And.NotContainKey("ssn_idx2");
        raw["label"].S.Should().Be("kept");
    }

    // ----- the tenant -----

    [Fact]
    public async Task W5_ATenantContextChange_ChangesTheStoredText_AndATenantFindsOnlyItsItem()
    {
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        await _table.BiE2eItems.Update("a").Set(x => new BiE2eItemUpdateModel { Ssn = Ssn }).UpdateAsync();
        DynamoDbOperationContext.EncryptionContextId = "tenant-b";
        await _table.BiE2eItems.Update("b").Set(x => new BiE2eItemUpdateModel { Ssn = Ssn }).UpdateAsync();
        // the same item, updated under another tenant: the index follows the tenant of the update
        await _table.BiE2eItems.Update("a").Set(x => new BiE2eItemUpdateModel { Ssn = Ssn }).UpdateAsync();

        (await RawAsync(ItemTable, "b"))["ssn_idx"].S.Should().Be(V03);
        (await RawAsync(ItemTable, "a"))["ssn_idx"].S.Should().Be(V03);
        (await GsiAsync("ssn-index", "ssn_idx", V02)).Should().BeEmpty();
        (await GsiAsync("ssn-index", "ssn_idx", V03)).Should().BeEquivalentTo(new[] { "a", "b" });
        (await RawAsync(ItemTable, "a"))["ssn_idx2"].S.Should().Be(await SecondAsync(Ssn, "tenant-b"));
    }

    [Fact]
    public async Task W5_TenantA_WritesTheVectorOfTenantA()
    {
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";

        await _table.BiE2eItems.Update("a").Set(x => new BiE2eItemUpdateModel { Ssn = Ssn }).UpdateAsync();

        (await RawAsync(ItemTable, "a"))["ssn_idx"].S.Should().Be(V02);
        (await GsiAsync("ssn-index", "ssn_idx", V02)).Should().Equal("a");
    }

    // ----- W7: a transaction -----

    [Fact]
    public async Task W7_TransactionUpdate_SetsRemovesAndSkips_LikeAStandaloneUpdate()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "set", Ssn = "000-00-0000" }).PutAsync();
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "null", Ssn = Ssn }).PutAsync();
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "remove", Ssn = Ssn }).PutAsync();
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "skip", Ssn = Ssn }).PutAsync();

        await DynamoDbTransactions.Write
            .Add(_table.BiE2eItems.Update("set").Set(x => new BiE2eItemUpdateModel { Ssn = Ssn }))
            .Add(_table.BiE2eItems.Update("null").Set(x => new BiE2eItemUpdateModel { Ssn = null }))
            .Add(_table.BiE2eItems.Update("remove").Set(x => new BiE2eItemUpdateModel { Ssn = x.Ssn.Remove() }))
            .Add(_table.BiE2eItems.Update("skip").Set(x => new BiE2eItemUpdateModel { Ssn = x.Ssn.NoUpdate(), Label = "s" }))
            .ExecuteAsync();

        var set = await RawAsync(ItemTable, "set");
        set["ssn_idx"].S.Should().Be(V01);
        set["ssn_idx2"].S.Should().Be(await SecondAsync(Ssn));
        (await _table.BiE2eItems.Get("set").GetItemAsync())!.Ssn.Should().Be(Ssn);
        var nulled = await RawAsync(ItemTable, "null");
        nulled["ssn"].NULL.Should().BeTrue();
        nulled.Should().NotContainKey("ssn_idx").And.NotContainKey("ssn_idx2");
        (await RawAsync(ItemTable, "remove")).Should().NotContainKey("ssn").And.NotContainKey("ssn_idx");
        (await RawAsync(ItemTable, "skip"))["ssn_idx"].S.Should().Be(V01);
    }

    [Fact]
    public async Task W7_TransactionUpdate_UsesTheTenantOfTheExecution()
    {
        var transaction = DynamoDbTransactions.Write.Add(_table.BiE2eItems.Update("t").Set(x => new BiE2eItemUpdateModel { Ssn = Ssn }));
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";

        await transaction.ExecuteAsync();

        (await RawAsync(ItemTable, "t"))["ssn_idx"].S.Should().Be(V02);
    }

    // ----- W6: the forms that are rejected, and the item stays as it was -----

    [Fact]
    public async Task W6_IfNotExistsAndArithmeticOnTheSource_AreRejected_AndNothingIsSent()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "p1", Ssn = Ssn, Label = "kept" }).PutAsync();
        var before = await RawAsync(ItemTable, "p1");

        var ifNotExists = Assert.Throws<UnsupportedExpressionException>(() =>
            _table.BiE2eItems.Update("p1").Set(x => new BiE2eItemUpdateModel { Label = "x", Ssn = x.Ssn.IfNotExists("other") }));
        var arithmetic = Assert.Throws<UnsupportedExpressionException>(() =>
            _table.BiE2eItems.Update("p1").Set(x => new BiE2eItemUpdateModel { Ssn = x.Ssn + "other" }));

        ifNotExists.Message.Should().Contain("Ssn").And.Contain("blind index").And.NotContain("other");
        arithmetic.Message.Should().Contain("Ssn").And.Contain("blind index").And.NotContain("other");
        var after = await RawAsync(ItemTable, "p1");
        after.Keys.Should().BeEquivalentTo(before.Keys);
        after["ssn_idx"].S.Should().Be(V01);
        after["label"].S.Should().Be("kept");
    }

    [Fact]
    public async Task W6_AConditionOnABlindIndexedProperty_IsRejected_AndAnExistenceCheckWorks()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "p1", Ssn = Ssn }).PutAsync();

        var onSource = Assert.Throws<UnsupportedExpressionException>(() =>
            _table.BiE2eItems.Update("p1").Where(x => x.Ssn == "anything"));
        var onIndex = Assert.Throws<UnsupportedExpressionException>(() =>
            _table.BiE2eItems.Update("p1").Where(x => x.SsnIndex == V01));
        onSource.Message.Should().Contain("blind index").And.NotContain("anything");
        onIndex.Message.Should().Contain("blind index").And.NotContain(V01);

        await _table.BiE2eItems.Update("p1").Set(x => new BiE2eItemUpdateModel { Label = "guarded" })
            .Where(x => x.SsnIndex.AttributeExists()).UpdateAsync();
        (await RawAsync(ItemTable, "p1"))["label"].S.Should().Be("guarded");
    }

    // ----- W26: typed dynamic-field updates -----

    [Fact]
    public async Task W26_ADynamicFieldNamedLikeTheIndexOrTheSource_IsRejected_AndTheItemIsUnchanged()
    {
        await _dynamic.BiE2eDynamicItems.Put(new BiE2eDynamicItem { Pk = "d1", Ssn = Ssn, Label = "kept" }).PutAsync();
        var before = await RawAsync(DynamicTable, "d1");
        var overwriteIndex = new DynamicFieldCollection();
        overwriteIndex.SetString("color", "red");
        overwriteIndex.SetString("ssn_idx", "forged");
        var overwriteSource = new DynamicFieldCollection();
        overwriteSource.SetString("ssn", "plaintext");

        var one = Assert.Throws<UnsupportedExpressionException>(() =>
            _dynamic.BiE2eDynamicItems.Update("d1").Set(x => new BiE2eDynamicItemUpdateModel { Label = "changed", DynamicFields = overwriteIndex }));
        var two = Assert.Throws<UnsupportedExpressionException>(() =>
            _dynamic.BiE2eDynamicItems.Update("d1").Set(x => new BiE2eDynamicItemUpdateModel { DynamicFields = overwriteSource }));

        one.Message.Should().Contain("'ssn_idx'").And.NotContain("forged");
        two.Message.Should().Contain("'ssn'").And.NotContain("plaintext");
        var after = await RawAsync(DynamicTable, "d1");
        after["ssn_idx"].S.Should().Be(before["ssn_idx"].S);
        after["ssn"].B.ToArray().Should().Equal(before["ssn"].B.ToArray());
        after["label"].S.Should().Be("kept");
    }

    [Fact]
    public async Task W26_ADynamicFieldWithAnotherName_IsStillWritten_AndTheIndexFollowsTheSourceInTheSameUpdate()
    {
        await _dynamic.BiE2eDynamicItems.Put(new BiE2eDynamicItem { Pk = "d1", Ssn = "000-00-0000" }).PutAsync();
        var fields = new DynamicFieldCollection();
        fields.SetString("color", "red");

        await _dynamic.BiE2eDynamicItems.Update("d1")
            .Set(x => new BiE2eDynamicItemUpdateModel { Ssn = Ssn, DynamicFields = fields }).UpdateAsync();

        var raw = await RawAsync(DynamicTable, "d1");
        raw["color"].S.Should().Be("red");
        raw["ssn_idx"].S.Should().Be(V01);
        (await _dynamic.BiE2eDynamicItems.Get("d1").GetItemAsync())!.Ssn.Should().Be(Ssn);
    }

    // ----- the error boundary against DynamoDB Local -----

    [Fact]
    public async Task AFailedConditionalUpdate_ReturnsTheOldItemWithoutTheIndexAttributes_AsTheSdkException()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "p1", Ssn = Ssn, Label = "kept" }).PutAsync();

        var caught = await Assert.ThrowsAsync<ConditionalCheckFailedException>(() =>
            _table.BiE2eItems.Update("p1").Set(x => new BiE2eItemUpdateModel { Ssn = "111-11-1111" }).Where(x => x.Label == "other")
                .ReturnOldValuesOnConditionCheckFailure().ToDynamoDbResponseAsync());

        caught.Item.Should().ContainKey("ssn").And.ContainKey("label");
        caught.Item.Should().NotContainKey("ssn_idx").And.NotContainKey("ssn_idx2");
        caught.ToString().Should().NotContain(V01).And.NotContain(await FirstAsync("111-11-1111"));
        (await RawAsync(ItemTable, "p1"))["ssn_idx"].S.Should().Be(V01, "the failed update changed nothing");
    }

    [Fact]
    public async Task AFailedTypedUpdateAsync_KeepsTheSdkExceptionAsTheInnerOfItsWrapper_WithTheItemRedacted()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "p1", Ssn = Ssn, Label = "kept" }).PutAsync();

        var caught = await Assert.ThrowsAsync<DynamoDbMappingException>(() =>
            _table.BiE2eItems.Update("p1").Set(x => new BiE2eItemUpdateModel { Ssn = "111-11-1111" }).Where(x => x.Label == "other")
                .ReturnOldValuesOnConditionCheckFailure().UpdateAsync());

        var inner = caught.InnerException.Should().BeOfType<ConditionalCheckFailedException>().Subject;
        inner.Item.Should().ContainKey("label").And.NotContainKey("ssn_idx");
    }
}
