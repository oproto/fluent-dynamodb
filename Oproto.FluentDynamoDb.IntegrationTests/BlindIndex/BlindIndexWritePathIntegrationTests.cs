using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Amazon.Lambda.DynamoDBEvents;
using LambdaAttributeValue = Amazon.Lambda.DynamoDBEvents.DynamoDBEvent.AttributeValue;

namespace Oproto.FluentDynamoDb.IntegrationTests.BlindIndex;

/// <summary>
/// The write path of a blind index against DynamoDB Local: the stored item holds the encrypted source (B) and the index text of
/// the specification vectors (S, lowercase hex, no prefix), a GSI on the index attribute finds the item, a null or empty source
/// has no index attribute and is absent from the sparse GSI, a rotation window writes both indexes, batch, transaction, related
/// children and stream conversion write the same text, and a failed conditional write returns its old item without the index.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "BlindIndex")]
public class BlindIndexWritePathIntegrationTests : IntegrationTestBase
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
    private string CompositeTable => TableName + "_c";
    private string StreamTable => TableName + "_s";
    private readonly BiE2eXorEncryptor _encryptor = new();
    private BiE2eTable _table = null!;
    private BiE2eCompositeTable _composite = null!;
    private BiE2eStreamTable _stream = null!;

    public BlindIndexWritePathIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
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

        // the GSIs on the index attributes are created here: the entities declare none (see BlindIndexWriteE2eEntities)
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
        await BiE2eCompositeTable.CreateTableAsync(DynamoDb, CompositeTable, new TableCreationOptions { WaitForActive = true });
        await BiE2eStreamTable.CreateTableAsync(DynamoDb, StreamTable, new TableCreationOptions { WaitForActive = true });

        var options = Options();
        _table = new BiE2eTable(DynamoDb, ItemTable, options);
        _composite = new BiE2eCompositeTable(DynamoDb, CompositeTable, options);
        _stream = new BiE2eStreamTable(DynamoDb, StreamTable, options);
    }

    public override async Task DisposeAsync()
    {
        DynamoDbOperationContext.Clear();
        foreach (var name in new[] { ItemTable, CompositeTable, StreamTable })
        {
            try { await DynamoDb.DeleteTableAsync(name); }
            catch (ResourceNotFoundException) { }
        }
        await base.DisposeAsync();
    }

    private async Task<Dictionary<string, AttributeValue>> RawAsync(string table, string pk, string? sk = null)
    {
        var key = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } };
        if (sk != null) key["sk"] = new() { S = sk };
        return (await DynamoDb.GetItemAsync(new GetItemRequest { TableName = table, Key = key, ConsistentRead = true })).Item;
    }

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

    // ----- W1: Put and the round trip -----

    [Fact]
    public async Task W1_Put_StoresTheCiphertextAndTheVectorValue_AndTheRoundTripDecrypts()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "p1", Ssn = Ssn, Label = "x", SsnIndex = "caller-value" }).PutAsync();

        var raw = await RawAsync(ItemTable, "p1");
        raw["ssn"].B.Should().NotBeNull();
        raw["ssn"].S.Should().BeNull();
        raw["ssn_idx"].S.Should().Be(V01);
        raw["ssn_idx2"].S.Should().HaveLength(16).And.MatchRegex("^[0-9a-f]{16}$");

        var read = await _table.BiE2eItems.Get("p1").GetItemAsync();
        read!.Ssn.Should().Be(Ssn, "the encrypted source still decrypts");
        read.Label.Should().Be("x");
        read.SsnIndex.Should().BeNull("the hash is not the value");
        read.SsnIndex2.Should().BeNull();
    }

    [Fact]
    public async Task W1_AGsiOnTheIndexAttribute_FindsTheItem_AndTheSparseGsiLacksAnItemWithoutASource()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "with", Ssn = Ssn }).PutAsync();
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "null", Ssn = null }).PutAsync();
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "empty", Ssn = "" }).PutAsync();

        (await GsiAsync("ssn-index", "ssn_idx", V01)).Should().Equal("with");
        var scan = await DynamoDb.ScanAsync(new ScanRequest { TableName = ItemTable, IndexName = "ssn-index" });
        scan.Items.Select(i => i["pk"].S).Should().Equal(new[] { "with" }, "an item without the index attribute is not in the GSI");
        (await RawAsync(ItemTable, "null")).Should().NotContainKey("ssn_idx");
        (await RawAsync(ItemTable, "empty")).Should().NotContainKey("ssn_idx");
    }

    [Fact]
    public async Task W1_ASourceThatIsEmptyAfterNormalization_HasNoIndexForThatIndexOnly()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "na", Ssn = "n/a" }).PutAsync();

        var raw = await RawAsync(ItemTable, "na");
        raw["ssn_idx"].S.Should().NotBeNullOrEmpty("the first index has no normalization");
        raw.Should().NotContainKey("ssn_idx2", "DigitsOnly of 'n/a' is empty");
    }

    [Fact]
    public async Task W1_TwoBoundIndexesOfOneSource_BothWritten_EachFoundByItsOwnGsi()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "p1", Ssn = Ssn }).PutAsync();

        var raw = await RawAsync(ItemTable, "p1");
        var second = raw["ssn_idx2"].S;
        second.Should().NotBe(raw["ssn_idx"].S[..16], "another key version, label and normalization");
        (await GsiAsync("ssn-index", "ssn_idx", V01)).Should().Equal("p1");
        (await GsiAsync("ssn-index-2", "ssn_idx2", second)).Should().Equal("p1");
        var expected = await BlindIndexAlgorithm.ComputeStoredValueAsync(Local(), null, "ssn_idx2", BlindIndexNormalization.DigitsOnly, 64, 2, Ssn);
        second.Should().Be(expected);
    }

    [Fact]
    public async Task W1_ATenantChange_GivesADifferentStoredText_AndATenantOnlyFindsItsOwnItem()
    {
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "a", Ssn = Ssn }).PutAsync();
        DynamoDbOperationContext.EncryptionContextId = "tenant-b";
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "b", Ssn = Ssn }).PutAsync();

        (await RawAsync(ItemTable, "a"))["ssn_idx"].S.Should().Be(V02);
        (await RawAsync(ItemTable, "b"))["ssn_idx"].S.Should().Be(V03);
        (await GsiAsync("ssn-index", "ssn_idx", V02)).Should().Equal("a");
        (await GsiAsync("ssn-index", "ssn_idx", V03)).Should().Equal("b");
        (await GsiAsync("ssn-index", "ssn_idx", V01)).Should().BeEmpty();
    }

    [Fact]
    public async Task W1_APutThatReplacesAnItem_ReplacesTheIndexToo()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "p1", Ssn = Ssn }).PutAsync();
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "p1", Ssn = null }).PutAsync();

        (await RawAsync(ItemTable, "p1")).Should().NotContainKey("ssn_idx");
        (await GsiAsync("ssn-index", "ssn_idx", V01)).Should().BeEmpty();
    }

    // ----- W3, W4 -----

    [Fact]
    public async Task W3_TransactionPut_AndW4_BatchPut_WriteTheSameText()
    {
        await DynamoDbTransactions.Write.Add(_table.BiE2eItems.Put(new BiE2eItem { Pk = "t1", Ssn = Ssn })).ExecuteAsync();
        await DynamoDbBatch.Write.Add(_table.BiE2eItems.Put(new BiE2eItem { Pk = "b1", Ssn = Ssn })).ExecuteAsync();

        (await RawAsync(ItemTable, "t1"))["ssn_idx"].S.Should().Be(V01);
        (await RawAsync(ItemTable, "b1"))["ssn_idx"].S.Should().Be(V01);
        (await GsiAsync("ssn-index", "ssn_idx", V01)).Should().BeEquivalentTo("t1", "b1");
    }

    // ----- W13: related children -----

    [Fact]
    public async Task W13_AParentAndItsChildren_EachWriteTheirOwnIndex_AndTheCompositeReadDecryptsAndReadsNull()
    {
        var parent = new BiE2eParent { Pk = BiE2eParent.Keys.Pk("c1"), Sk = BiE2eParent.Keys.Sk("c1"), Ssn = Ssn };
        var child = new BiE2eChild { Pk = BiE2eChild.Keys.Pk("c1"), Sk = "CUSTOMER#c1#NOTE#n1", Ssn = Ssn };
        await _composite.BiE2eParents.Put(parent).PutAsync();
        await _composite.BiE2eChilds.Put(child).PutAsync();

        (await RawAsync(CompositeTable, parent.Pk, parent.Sk))["ssn_idx"].S.Should().Be(V01);
        (await RawAsync(CompositeTable, child.Pk, child.Sk))["ssn_idx"].S.Should().Be(V01);

        var read = await _composite.BiE2eParents.Query(x => x.Pk == parent.Pk && x.Sk.StartsWith("CUSTOMER#c1")).ToCompositeEntityAsync<BiE2eParent>();
        read!.Ssn.Should().Be(Ssn);
        read.SsnIndex.Should().BeNull();
        read.Notes.Should().ContainSingle().Which.Ssn.Should().Be(Ssn);
        read.Notes[0].SsnIndex.Should().BeNull();
    }

    // ----- W15: stream conversion, then Put -----

    [Fact]
    public async Task W15_AStreamImageConvertedToAnEntity_WritesTheIndexWhenItIsPut()
    {
        await _stream.BiE2eStreamItems.Put(new BiE2eStreamItem { Pk = "s1", Ssn = Ssn }).PutAsync();
        var stored = await RawAsync(StreamTable, "s1");
        var image = stored.ToDictionary(kv => kv.Key, kv => ToLambda(kv.Value));

        var converted = await BiE2eStreamItem.FromDynamoDbStreamAsync(image, _encryptor);

        converted!.Ssn.Should().Be(Ssn);
        converted.SsnIndex.Should().Be("initializer", "the stream mapper does not read the index property");
        await _stream.BiE2eStreamItems.Put(converted).PutAsync();
        var again = await RawAsync(StreamTable, "s1");
        again["ssn_idx"].S.Should().Be(V01, "the index is recomputed from the source and the property value is ignored");
    }

    private static LambdaAttributeValue ToLambda(AttributeValue value) =>
        value.B != null ? new LambdaAttributeValue { B = new MemoryStream(value.B.ToArray()) } : new LambdaAttributeValue { S = value.S };

    // ----- the error boundary against the real service behavior of DynamoDB Local -----

    [Fact]
    public async Task AFailedConditionalPut_ReturnsTheOldItemWithoutTheIndexAttributes_AsTheSdkException()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "p1", Ssn = Ssn }).PutAsync();

        var caught = await Assert.ThrowsAsync<ConditionalCheckFailedException>(() =>
            _table.BiE2eItems.Put(new BiE2eItem { Pk = "p1", Ssn = "other" }).IfNotExists().ReturnOldValuesOnConditionCheckFailure().ToDynamoDbResponseAsync());

        caught.Item.Should().ContainKey("ssn").And.ContainKey("pk");
        caught.Item.Should().NotContainKey("ssn_idx").And.NotContainKey("ssn_idx2");
        caught.ToString().Should().NotContain(V01);
    }

    [Fact]
    public async Task AFailedConditionalDelete_ReturnsTheOldItemWithoutTheIndexAttributes()
    {
        await _table.BiE2eItems.Put(new BiE2eItem { Pk = "p1", Ssn = Ssn }).PutAsync();

        var caught = await Assert.ThrowsAsync<DynamoDbMappingException>(() =>
            _table.BiE2eItems.Delete("p1").Where("attribute_not_exists(pk)").ReturnOldValuesOnConditionCheckFailure().DeleteAsync());

        var inner = caught.InnerException.Should().BeOfType<ConditionalCheckFailedException>().Subject;
        inner.Item.Should().ContainKey("pk");
        inner.Item.Should().NotContainKey("ssn_idx");
    }
}
