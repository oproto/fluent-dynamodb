using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Streams.Exceptions;
using Oproto.FluentDynamoDb.Streams.Extensions;
using LambdaAttributeValue = Amazon.Lambda.DynamoDBEvents.DynamoDBEvent.AttributeValue;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// End-to-end proof of GitHub issue #338: an entity with an <c>[Encrypted]</c> property is read by the stream pipeline
/// (<c>record.Process&lt;T&gt;()</c>, the discriminator builder and the generated <c>table.OnStream</c>) when an encryptor
/// is configured. The stored item is read from DynamoDB Local and converted to the Lambda event types, so the generated
/// stream mapper runs on the same image a Lambda handler would receive. No AWS call is made.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Issue", "338")]
public class EncryptedStreamPipelineE2eTests : IntegrationTestBase
{
    private const string SecretText = "123-45-6789";
    private readonly string _tableName;
    private MockFieldEncryptor _encryptor = null!;
    private EncryptedStreamTable _table = null!;

    public EncryptedStreamPipelineE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
        _tableName = TableName + "_s";
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        DynamoDbOperationContext.Clear();
        await EncryptedStreamTable.CreateTableAsync(DynamoDb, _tableName, new TableCreationOptions { WaitForActive = true });
        _encryptor = new MockFieldEncryptor();
        _table = new EncryptedStreamTable(DynamoDb, _tableName, new FluentDynamoDbOptions().WithEncryption(_encryptor));
        await _table.StreamEncItems.Put(new StreamEncItem { Pk = "p1", Secret = SecretText, Label = "one" }).PutAsync();
        _encryptor.DecryptCalls.Clear();
    }

    public override async Task DisposeAsync()
    {
        DynamoDbOperationContext.Clear();
        try { await DynamoDb.DeleteTableAsync(_tableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    private async Task<Dictionary<string, LambdaAttributeValue>> StoredImageAsync(string pk)
    {
        var raw = (await DynamoDb.GetItemAsync(_tableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } })).Item;
        return raw.ToDictionary(kv => kv.Key, kv => ToLambda(kv.Value));
    }

    private static LambdaAttributeValue ToLambda(AttributeValue value)
    {
        return new LambdaAttributeValue
        {
            S = value.S,
            N = value.N,
            B = value.B == null ? null : new MemoryStream(value.B.ToArray()),
            BOOL = value.BOOL == true,
            NULL = value.NULL == true,
            SS = value.SS is { Count: > 0 } ? value.SS.ToList() : null,
            NS = value.NS is { Count: > 0 } ? value.NS.ToList() : null,
            L = value.IsLSet ? value.L.Select(ToLambda).ToList() : null,
            M = value.IsMSet ? value.M.ToDictionary(kv => kv.Key, kv => ToLambda(kv.Value)) : null
        };
    }

    private async Task<DynamoDBEvent.DynamodbStreamRecord> RecordAsync(string eventName, string pk = "p1")
    {
        var image = await StoredImageAsync(pk);
        var keys = new Dictionary<string, LambdaAttributeValue> { ["pk"] = image["pk"] };
        return new DynamoDBEvent.DynamodbStreamRecord
        {
            EventName = eventName,
            Dynamodb = new DynamoDBEvent.StreamRecord
            {
                Keys = keys,
                NewImage = eventName == "REMOVE" ? null : image,
                OldImage = eventName == "INSERT" ? null : image
            }
        };
    }

    [Fact]
    public async Task StoredImage_HoldsCiphertext()
    {
        var image = await StoredImageAsync("p1");
        image["secret"].B.Should().NotBeNull();
        image["secret"].S.Should().BeNull();
    }

    [Fact]
    public async Task Process_WithFieldEncryptor_DecryptsInsertModifyAndRemove()
    {
        StreamEncItem? inserted = null, oldItem = null, newItem = null, removed = null;

        await (await RecordAsync("INSERT")).Process<StreamEncItem>().WithFieldEncryptor(_encryptor)
            .OnInsert((_, item) => { inserted = item; return Task.CompletedTask; }).ProcessAsync();
        await (await RecordAsync("MODIFY")).Process<StreamEncItem>().WithFieldEncryptor(_encryptor)
            .OnUpdate((o, n) => { oldItem = o; newItem = n; return Task.CompletedTask; }).ProcessAsync();
        await (await RecordAsync("REMOVE")).Process<StreamEncItem>().WithFieldEncryptor(_encryptor)
            .OnDelete((o, _) => { removed = o; return Task.CompletedTask; }).ProcessAsync();

        inserted!.Secret.Should().Be(SecretText);
        inserted.Label.Should().Be("one");
        oldItem!.Secret.Should().Be(SecretText);
        newItem!.Secret.Should().Be(SecretText);
        removed!.Secret.Should().Be(SecretText);
        _encryptor.DecryptCalls.Should().HaveCount(4).And.OnlyContain(c => c.FieldName == "Secret");
    }

    [Fact]
    public async Task Process_WithDiscriminator_AndFieldEncryptor_DecryptsTheMatchingEntity()
    {
        StreamEncItem? result = null;

        await (await RecordAsync("INSERT")).Process()
            .WithDiscriminator("entity_type")
            .WithFieldEncryptor(_encryptor)
            .For<StreamEncItem>("ENC_ITEM").OnInsert((_, item) => { result = item; return Task.CompletedTask; })
            .ProcessAsync();

        result!.Secret.Should().Be(SecretText);
    }

    [Fact]
    public async Task TableOnStream_WithFieldEncryptor_DecryptsTheEntity()
    {
        StreamEncItem? result = null;

        await _table.OnStream(await RecordAsync("INSERT"))
            .WithFieldEncryptor(_encryptor)
            .For<StreamEncItem>().OnInsert((_, item) => { result = item; return Task.CompletedTask; })
            .ProcessAsync();

        result!.Secret.Should().Be(SecretText);
    }

    [Fact]
    public async Task Process_WithoutEncryptor_FailsWithAMessageThatNamesWithFieldEncryptor()
    {
        var processor = (await RecordAsync("INSERT")).Process<StreamEncItem>().OnInsert((_, _) => Task.CompletedTask);

        var act = async () => await processor.ProcessAsync();

        var error = (await act.Should().ThrowAsync<StreamDeserializationException>()).Which;
        error.Message.Should().Contain("WithFieldEncryptor").And.Contain("StreamEncItem").And.Contain("IFieldEncryptor");
        error.EntityType.Should().Be(typeof(StreamEncItem));
    }

    [Fact]
    public async Task AmbientContextId_ReachesDecrypt()
    {
        var encryptor = MockFieldEncryptor.CreateWithContextKeys("tenant-a");
        var table = new EncryptedStreamTable(DynamoDb, _tableName, new FluentDynamoDbOptions().WithEncryption(encryptor));
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        await table.StreamEncItems.Put(new StreamEncItem { Pk = "tenant", Secret = SecretText }).PutAsync();
        StreamEncItem? result = null;

        await (await RecordAsync("INSERT", "tenant")).Process<StreamEncItem>().WithFieldEncryptor(encryptor)
            .OnInsert((_, item) => { result = item; return Task.CompletedTask; }).ProcessAsync();

        result!.Secret.Should().Be(SecretText);
        encryptor.DecryptCalls.Should().ContainSingle().Which.Context.ContextId.Should().Be("tenant-a");
    }
    // Issue #365: an [Encrypted] byte[] is decrypted by the stream mapper as the raw bytes
    [Fact]
    public async Task Process_WithFieldEncryptor_DecryptsAnEncryptedByteArray()
    {
        var signedTableName = _tableName + "g";
        var bytes = new byte[] { 0xFF, 0xFE, 0x00, 0x80, 0xC0, 0xC1 }; // not valid UTF-8
        await EncryptedStreamSignedTable.CreateTableAsync(DynamoDb, signedTableName, new TableCreationOptions { WaitForActive = true });
        try
        {
            var table = new EncryptedStreamSignedTable(DynamoDb, signedTableName, new FluentDynamoDbOptions().WithEncryption(_encryptor));
            await table.StreamSignedItems.Put(new StreamSignedItem { Pk = "s1", Signature = bytes }).PutAsync();
            _encryptor.DecryptCalls.Clear();
            var raw = (await DynamoDb.GetItemAsync(signedTableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "s1" } })).Item;
            raw["sig_bytes"].B.ToArray().Should().NotEqual(bytes, "the stored attribute is ciphertext");
            var image = raw.ToDictionary(kv => kv.Key, kv => ToLambda(kv.Value));
            var record = new DynamoDBEvent.DynamodbStreamRecord
            {
                EventName = "INSERT",
                Dynamodb = new DynamoDBEvent.StreamRecord { Keys = new() { ["pk"] = image["pk"] }, NewImage = image }
            };
            StreamSignedItem? result = null;
            await record.Process<StreamSignedItem>().WithFieldEncryptor(_encryptor)
                .OnInsert((_, item) => { result = item; return Task.CompletedTask; }).ProcessAsync();
            result!.Signature.Should().Equal(bytes);
            _encryptor.DecryptCalls.Should().ContainSingle().Which.FieldName.Should().Be("Signature");
        }
        finally
        {
            try { await DynamoDb.DeleteTableAsync(signedTableName); }
            catch (ResourceNotFoundException) { }
        }
    }
}
