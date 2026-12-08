using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// End-to-end proof of GitHub issues #247 and #279: a <c>byte[]</c> property is stored as Binary (B), plain and
/// <c>[Encrypted]</c>. Every byte value round-trips, null and empty arrays are kept apart, an update expression and a
/// filter use B, and an encrypted array reaches the encryptor as its raw bytes (bytes that are not valid UTF-8 would
/// not survive a text step). Runs against DynamoDB Local with an in-memory encryptor.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ByteArray")]
public class ByteArrayIntegrationTests : IntegrationTestBase
{
    private static readonly byte[] AllBytes = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();
    // Not valid UTF-8 (0xFF, 0xFE, a lone continuation byte 0x80)
    private static readonly byte[] InvalidUtf8 = { 0xFF, 0xFE, 0x00, 0x80, 0xC0, 0xC1 };
    private ByteArrayE2eTable _table = null!;
    private ByteArrayCompositeTable _composite = null!;
    private readonly string _compositeTableName;
    public ByteArrayIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
        _compositeTableName = TableName + "_c";
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await ByteArrayE2eTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        await ByteArrayCompositeTable.CreateTableAsync(DynamoDb, _compositeTableName, new TableCreationOptions { WaitForActive = true });
        _table = new ByteArrayE2eTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(new MockFieldEncryptor()));
        _composite = new ByteArrayCompositeTable(DynamoDb, _compositeTableName, options: null);
    }
    public override async Task DisposeAsync()
    {
        foreach (var name in new[] { TableName, _compositeTableName })
        {
            try { await DynamoDb.DeleteTableAsync(name); }
            catch (ResourceNotFoundException) { }
        }
        await base.DisposeAsync();
    }
    private async Task<Dictionary<string, AttributeValue>> RawItemAsync(string pk) =>
        (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } })).Item;
    [Fact]
    public async Task Plain_EveryByteValue_RoundTripsAsBinary()
    {
        await _table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "all", Payload = AllBytes, Thumbnail = new byte[] { 7 } }).PutAsync();
        var raw = await RawItemAsync("all");
        raw["payload"].B.Should().NotBeNull();
        raw["payload"].S.Should().BeNull();
        raw["payload"].L.Should().BeNullOrEmpty();
        raw["payload"].B.ToArray().Should().Equal(AllBytes);
        var read = await _table.ByteArrayE2eItems.Get("all").GetItemAsync();
        read!.Payload.Should().Equal(AllBytes);
        read.Thumbnail.Should().Equal(new byte[] { 7 });
    }
    [Fact]
    public async Task Plain_NullIsNotStored_AndReadsAsNull()
    {
        await _table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "nul", Payload = new byte[] { 1 }, Thumbnail = null }).PutAsync();
        (await RawItemAsync("nul")).Should().NotContainKey("thumb");
        (await _table.ByteArrayE2eItems.Get("nul").GetItemAsync())!.Thumbnail.Should().BeNull();
    }
    [Fact]
    public async Task Plain_EmptyArray_IsKeptApartFromNull()
    {
        // DynamoDB accepts an empty Binary value in a non-key attribute
        await _table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "empty", Payload = Array.Empty<byte>(), Thumbnail = Array.Empty<byte>() }).PutAsync();
        var read = await _table.ByteArrayE2eItems.Get("empty").GetItemAsync();
        read!.Payload.Should().BeEmpty();
        read.Thumbnail.Should().NotBeNull().And.BeEmpty();
    }
    [Fact]
    public async Task UpdateExpression_Set_StoresBinary()
    {
        await _table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "upd", Payload = new byte[] { 9 } }).PutAsync();
        var replacement = new byte[] { 0xFF, 0x00, 0x7F, 0x80 };
        await _table.ByteArrayE2eItems.Update("upd")
            .Set(x => new ByteArrayE2eItemUpdateModel { Payload = replacement, Thumbnail = replacement })
            .UpdateAsync();
        var raw = await RawItemAsync("upd");
        raw["payload"].B.Should().NotBeNull();
        raw["payload"].NS.Should().BeNullOrEmpty();
        raw["payload"].B.ToArray().Should().Equal(replacement);
        raw["thumb"].B.ToArray().Should().Equal(replacement);
        (await _table.ByteArrayE2eItems.Get("upd").GetItemAsync())!.Payload.Should().Equal(replacement);
    }
    [Fact]
    public async Task ConditionExpression_EqualityOnBytes_MatchesTheStoredBinary()
    {
        await _table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "cond", Payload = InvalidUtf8 }).PutAsync();
        var matching = InvalidUtf8.ToArray();
        var other = new byte[] { 1, 2, 3 };
        // The condition holds
        await _table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "cond", Payload = new byte[] { 5 } })
            .Where(x => x.Payload == matching).PutAsync();
        (await _table.ByteArrayE2eItems.Get("cond").GetItemAsync())!.Payload.Should().Equal(new byte[] { 5 });
        // The condition does not hold
        var act = async () => await _table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "cond", Payload = new byte[] { 6 } })
            .Where(x => x.Payload == other).PutAsync();
        (await act.Should().ThrowAsync<Exception>()).Which.ToString().Should().Contain("ConditionalCheckFailedException");
    }
    [Fact]
    public async Task QueryFilter_EqualityOnBytes_SelectsTheItem()
    {
        await _table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "flt", Payload = AllBytes }).PutAsync();
        var same = AllBytes.ToArray();
        var rows = await _table.ByteArrayE2eItems.Query(x => x.Pk == "flt").WithFilter(x => x.Payload == same).ToListAsync();
        rows.Should().ContainSingle().Which.Payload.Should().Equal(AllBytes);
        var different = new byte[] { 1 };
        (await _table.ByteArrayE2eItems.Query(x => x.Pk == "flt").WithFilter(x => x.Payload == different).ToListAsync()).Should().BeEmpty();
    }
    [Fact]
    public async Task Encrypted_InvalidUtf8Bytes_ReachTheEncryptorRaw_AndReadBackEqual()
    {
        var encryptor = new MockFieldEncryptor();
        var table = new ByteArrayE2eTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(encryptor));
        await table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "enc", Payload = new byte[] { 1 }, SecretBytes = InvalidUtf8 }).PutAsync();
        var call = encryptor.EncryptCalls.Single(e => e.FieldName == "SecretBytes");
        call.Plaintext.Should().Equal(InvalidUtf8, "the encryptor receives the bytes, not UTF-8 text");
        var raw = await RawItemAsync("enc");
        raw["secret_bytes"].B.Should().NotBeNull();
        raw["secret_bytes"].B.ToArray().Should().NotEqual(InvalidUtf8, "the stored attribute is ciphertext");
        var read = await table.ByteArrayE2eItems.Get("enc").GetItemAsync();
        read!.SecretBytes.Should().Equal(InvalidUtf8);
    }
    [Fact]
    public async Task Encrypted_EveryByteValue_AndEmptyArray_RoundTrip()
    {
        var encryptor = new MockFieldEncryptor();
        var table = new ByteArrayE2eTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(encryptor));
        await table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "encall", SecretBytes = AllBytes }).PutAsync();
        (await table.ByteArrayE2eItems.Get("encall").GetItemAsync())!.SecretBytes.Should().Equal(AllBytes);
        await table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "encempty", SecretBytes = Array.Empty<byte>() }).PutAsync();
        (await table.ByteArrayE2eItems.Get("encempty").GetItemAsync())!.SecretBytes.Should().NotBeNull().And.BeEmpty();
    }
    [Fact]
    public async Task Encrypted_Null_IsNotStored_AndReadsAsNull()
    {
        var encryptor = new MockFieldEncryptor();
        var table = new ByteArrayE2eTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(encryptor));
        await table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "encnull", SecretBytes = null }).PutAsync();
        (await RawItemAsync("encnull")).Should().NotContainKey("secret_bytes");
        encryptor.EncryptCalls.Should().NotContain(e => e.FieldName == "SecretBytes");
        (await table.ByteArrayE2eItems.Get("encnull").GetItemAsync())!.SecretBytes.Should().BeNull();
    }
    // #365: an update expression encrypts the raw bytes and stores B, like Put
    [Fact]
    public async Task Encrypted_InAnUpdateExpression_EncryptsTheRawBytes_AndReadsBack()
    {
        var encryptor = new MockFieldEncryptor();
        var table = new ByteArrayE2eTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(encryptor));
        await table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "encupd" }).PutAsync();
        var bytes = InvalidUtf8;
        await table.ByteArrayE2eItems.Update("encupd")
            .Set(x => new ByteArrayE2eItemUpdateModel { SecretBytes = bytes })
            .UpdateAsync();
        encryptor.EncryptCalls.Single(e => e.FieldName == "SecretBytes").Plaintext.Should().Equal(InvalidUtf8, "the encryptor receives the bytes, not UTF-8 text");
        var raw = await RawItemAsync("encupd");
        raw["secret_bytes"].B.Should().NotBeNull();
        raw["secret_bytes"].B.ToArray().Should().NotEqual(InvalidUtf8, "the stored attribute is ciphertext");
        (await table.ByteArrayE2eItems.Get("encupd").GetItemAsync())!.SecretBytes.Should().Equal(InvalidUtf8);
    }
    [Fact]
    public async Task Encrypted_InAnUpdateExpression_ReplacesWhatPutStored()
    {
        var encryptor = new MockFieldEncryptor();
        var table = new ByteArrayE2eTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(encryptor));
        await table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "encrep", SecretBytes = AllBytes }).PutAsync();
        var replacement = InvalidUtf8;
        await table.ByteArrayE2eItems.Update("encrep")
            .Set(x => new ByteArrayE2eItemUpdateModel { SecretBytes = replacement })
            .UpdateAsync();
        (await table.ByteArrayE2eItems.Get("encrep").GetItemAsync())!.SecretBytes.Should().Equal(InvalidUtf8);
    }
    [Fact]
    public async Task Encrypted_InAnUpdateExpression_EmptyArray_RoundTrips()
    {
        var encryptor = new MockFieldEncryptor();
        var table = new ByteArrayE2eTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(encryptor));
        await table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "encupdempty" }).PutAsync();
        var empty = Array.Empty<byte>();
        await table.ByteArrayE2eItems.Update("encupdempty")
            .Set(x => new ByteArrayE2eItemUpdateModel { SecretBytes = empty })
            .UpdateAsync();
        encryptor.EncryptCalls.Single(e => e.FieldName == "SecretBytes").Plaintext.Should().BeEmpty();
        (await RawItemAsync("encupdempty"))["secret_bytes"].B.Should().NotBeNull();
        (await table.ByteArrayE2eItems.Get("encupdempty").GetItemAsync())!.SecretBytes.Should().NotBeNull().And.BeEmpty();
    }
    [Fact]
    public async Task Encrypted_InAnUpdateExpression_Null_SetsAttributeNull_WithoutEncrypting()
    {
        var encryptor = new MockFieldEncryptor();
        var table = new ByteArrayE2eTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(encryptor));
        await table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "encupdnull", SecretBytes = InvalidUtf8 }).PutAsync();
        encryptor.EncryptCalls.Clear();
        await table.ByteArrayE2eItems.Update("encupdnull")
            .Set(x => new ByteArrayE2eItemUpdateModel { SecretBytes = null })
            .UpdateAsync();
        encryptor.EncryptCalls.Should().BeEmpty();
        (await RawItemAsync("encupdnull"))["secret_bytes"].NULL.Should().BeTrue();
    }
    [Fact]
    public async Task Encrypted_InAnUpdateExpression_InATransactionWrite_EncryptsTheRawBytes()
    {
        var encryptor = new MockFieldEncryptor();
        var table = new ByteArrayE2eTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(encryptor));
        await table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "enctx" }).PutAsync();
        var bytes = InvalidUtf8;
        await DynamoDbTransactions.Write
            .Add(table.ByteArrayE2eItems.Update("enctx").Set(x => new ByteArrayE2eItemUpdateModel { SecretBytes = bytes }))
            .ExecuteAsync();
        (await RawItemAsync("enctx"))["secret_bytes"].B.ToArray().Should().NotEqual(InvalidUtf8);
        (await table.ByteArrayE2eItems.Get("enctx").GetItemAsync())!.SecretBytes.Should().Equal(InvalidUtf8);
    }
    [Fact]
    public async Task Encrypted_InAnUpdateExpression_AmbientContextIdReachesEncrypt()
    {
        var encryptor = MockFieldEncryptor.CreateWithContextKeys("tenant-a");
        var table = new ByteArrayE2eTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(encryptor));
        try
        {
            DynamoDbOperationContext.EncryptionContextId = "tenant-a";
            await table.ByteArrayE2eItems.Put(new ByteArrayE2eItem { Pk = "encctx" }).PutAsync();
            var bytes = InvalidUtf8;
            await table.ByteArrayE2eItems.Update("encctx")
                .Set(x => new ByteArrayE2eItemUpdateModel { SecretBytes = bytes })
                .UpdateAsync();
            encryptor.EncryptCalls.Single(e => e.FieldName == "SecretBytes").Context.ContextId.Should().Be("tenant-a");
            (await table.ByteArrayE2eItems.Get("encctx").GetItemAsync())!.SecretBytes.Should().Equal(InvalidUtf8);
        }
        finally
        {
            DynamoDbOperationContext.Clear();
        }
    }
    [Fact]
    public async Task Projection_ReadsPlainAndEncryptedBytes()
    {
        var encryptor = new MockFieldEncryptor();
        var table = new ByteArrayE2eTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(encryptor));
        await table.ByteArrayE2eItems.Put(new ByteArrayE2eItem
        {
            Pk = "proj", Payload = AllBytes, Thumbnail = new byte[] { 3, 4 }, SecretBytes = InvalidUtf8
        }).PutAsync();
        var views = await table.ByteArrayE2eItems.Query(x => x.Pk == "proj").ToListAsync<ByteArrayE2eItem, ByteArrayE2eView>();
        var view = views.Should().ContainSingle().Subject;
        view.Payload.Should().Equal(AllBytes);
        view.Thumbnail.Should().Equal(new byte[] { 3, 4 });
        view.SecretBytes.Should().Equal(InvalidUtf8);
    }
    [Fact]
    public async Task CompositeEntity_ParentAndChildren_CarryBytes()
    {
        var pk = ByteArrayHeader.Keys.Pk("d1");
        var sk = ByteArrayHeader.Keys.Sk("d1");
        await _composite.ByteArrayHeaders.Put(new ByteArrayHeader { Pk = pk, Sk = sk, Stamp = InvalidUtf8 }).PutAsync();
        await _composite.ByteArrayLines.Put(new ByteArrayLine { Pk = pk, Sk = $"{sk}#LINE#1", Blob = AllBytes }).PutAsync();
        await _composite.ByteArrayLines.Put(new ByteArrayLine { Pk = pk, Sk = $"{sk}#LINE#2", Blob = null }).PutAsync();
        var header = await _composite.ByteArrayHeaders.Query(x => x.Pk == pk && x.Sk.StartsWith(sk)).ToCompositeEntityAsync<ByteArrayHeader>();
        header.Should().NotBeNull();
        header!.Stamp.Should().Equal(InvalidUtf8);
        header.Lines.Should().HaveCount(2);
        header.Lines.Single(l => l.Sk.EndsWith("#1")).Blob.Should().Equal(AllBytes);
        header.Lines.Single(l => l.Sk.EndsWith("#2")).Blob.Should().BeNull();
    }
}
