using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// End-to-end proof of GitHub issue #270: an entity with an <c>[Encrypted]</c> property or a <c>[BlobStorage]</c>
/// property is read through batch get, transaction get, PartiQL (single, compound and batch) and the operation
/// context. The sync methods name the async twin. Runs against DynamoDB Local with an in-memory encryptor and an
/// in-memory blob provider, no AWS call is made. The blob tests reuse <c>ProjectionE2eIoItem</c>: a new entity with a
/// <c>[BlobStorage]</c> property adds one CS8767 warning of the generated hydrator to the build.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Issue", "270")]
public class AsyncReadPathsIntegrationTests : IntegrationTestBase
{
    private const string SecretText = "123-45-6789";
    private static readonly byte[] DocumentBytes = { 1, 2, 3, 4, 0xFF };
    private readonly string _encTableName;
    private readonly string _blobTableName;
    private readonly string _plainTableName;
    private MockFieldEncryptor _encryptor = null!;
    private InMemoryBlobProvider _blobs = null!;
    private FluentDynamoDbOptions _options = null!;
    private AsyncReadEncTable _enc = null!;
    private ProjectionE2eIoTable _blob = null!;
    private AsyncReadPlainTable _plain = null!;
    public AsyncReadPathsIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
        _encTableName = TableName + "_e";
        _blobTableName = TableName + "_b";
        _plainTableName = TableName + "_p";
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        DynamoDbOperationContext.Clear();
        await AsyncReadEncTable.CreateTableAsync(DynamoDb, _encTableName, new TableCreationOptions { WaitForActive = true });
        await ProjectionE2eIoTable.CreateTableAsync(DynamoDb, _blobTableName, new TableCreationOptions { WaitForActive = true });
        await AsyncReadPlainTable.CreateTableAsync(DynamoDb, _plainTableName, new TableCreationOptions { WaitForActive = true });
        _encryptor = new MockFieldEncryptor();
        _blobs = new InMemoryBlobProvider();
        _options = new FluentDynamoDbOptions().WithEncryption(_encryptor).WithBlobStorage(_blobs);
        _enc = new AsyncReadEncTable(DynamoDb, _encTableName, _options);
        _blob = new ProjectionE2eIoTable(DynamoDb, _blobTableName, _options);
        // Options without an encryptor or a blob provider: the table of the first entity in the mixed-options tests
        _plain = new AsyncReadPlainTable(DynamoDb, _plainTableName, new FluentDynamoDbOptions());
        await _plain.AsyncReadPlainItems.Put(new AsyncReadPlainItem { Pk = "plain", Label = "plain" }).PutAsync();
        await _enc.AsyncReadEncItems.Put(new AsyncReadEncItem { Pk = "p1", Ssn = SecretText, Label = "one" }).PutAsync();
        await _enc.AsyncReadEncItems.Put(new AsyncReadEncItem { Pk = "p2", Ssn = SecretText + "-2", Label = "two" }).PutAsync();
        await _blob.ProjectionE2eIoItems.Put(new ProjectionE2eIoItem { Pk = "p1", Document = BlobData<byte[]>.Create(DocumentBytes), Label = "one" }).PutAsync();
        _encryptor.DecryptCalls.Clear();
        _blobs.RetrievedKeys.Clear();
    }
    public override async Task DisposeAsync()
    {
        DynamoDbOperationContext.Clear();
        foreach (var name in new[] { _encTableName, _blobTableName, _plainTableName })
        {
            try { await DynamoDb.DeleteTableAsync(name); }
            catch (ResourceNotFoundException) { }
        }
        await base.DisposeAsync();
    }
    private string PartiQLFor(string table) => $"SELECT * FROM \"{table}\" WHERE pk = {{0}}";
    private void AssertBlobWasRead(ProjectionE2eIoItem? item)
    {
        item.Should().NotBeNull();
        item!.Document.Should().NotBeNull();
        item.Document!.Value.Should().Equal(DocumentBytes);
        _blobs.RetrievedKeys.Should().NotBeEmpty();
    }
    private void AssertSecretWasRead(AsyncReadEncItem? item, string pk = "p1", string secret = SecretText)
    {
        item.Should().NotBeNull();
        item!.Pk.Should().Be(pk);
        item.Ssn.Should().Be(secret);
        _encryptor.DecryptCalls.Should().NotBeEmpty();
    }
    // ----- Stored form -----
    [Fact]
    public async Task EncryptedValue_IsCiphertextInTheStoredItem()
    {
        var raw = (await DynamoDb.GetItemAsync(_encTableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p1" } })).Item;
        raw["ssn"].B.Should().NotBeNull();
        raw["ssn"].S.Should().BeNull();
    }
    // ----- Batch get -----
    [Fact]
    public async Task BatchGet_ExecuteAndMapAsync_ReadsTheEncryptedEntity()
    {
        var item = await DynamoDbBatch.Get.Add(_enc.AsyncReadEncItems.Get("p1")).ExecuteAndMapAsync<AsyncReadEncItem>();
        AssertSecretWasRead(item);
    }
    [Fact]
    public async Task BatchGet_ExecuteAndMapAsync_ReadsTheBlobEntity()
    {
        var item = await DynamoDbBatch.Get.Add(_blob.ProjectionE2eIoItems.Get("p1")).ExecuteAndMapAsync<ProjectionE2eIoItem>();
        AssertBlobWasRead(item);
    }
    [Fact]
    public async Task BatchGet_ResponseGetItemAsync_ReadsTheEncryptedEntity()
    {
        var response = await DynamoDbBatch.Get.Add(_enc.AsyncReadEncItems.Get("p1")).Add(_enc.AsyncReadEncItems.Get("p2")).ExecuteAsync();
        AssertSecretWasRead(await response.GetItemAsync<AsyncReadEncItem>(0));
        AssertSecretWasRead(await response.GetItemAsync<AsyncReadEncItem>(1), "p2", SecretText + "-2");
        (await response.GetItemsRangeAsync<AsyncReadEncItem>(0, 1)).Select(i => i!.Ssn).Should().Equal(SecretText, SecretText + "-2");
    }
    [Fact]
    public async Task BatchGet_ResponseGetItemAsync_ReadsTheBlobEntity()
    {
        var response = await DynamoDbBatch.Get.Add(_blob.ProjectionE2eIoItems.Get("p1")).ExecuteAsync();
        AssertBlobWasRead(await response.GetItemAsync<ProjectionE2eIoItem>(0));
    }
    // ----- Transaction get -----
    [Fact]
    public async Task TransactionGet_ExecuteAndMapAsync_ReadsTheEncryptedEntity()
    {
        var item = await DynamoDbTransactions.Get.Add(_enc.AsyncReadEncItems.Get("p1")).ExecuteAndMapAsync<AsyncReadEncItem>();
        AssertSecretWasRead(item);
    }
    [Fact]
    public async Task TransactionGet_ExecuteAndMapAsync_ReadsTheBlobEntity()
    {
        var item = await DynamoDbTransactions.Get.Add(_blob.ProjectionE2eIoItems.Get("p1")).ExecuteAndMapAsync<ProjectionE2eIoItem>();
        AssertBlobWasRead(item);
    }
    [Fact]
    public async Task TransactionGet_ResponseGetItemAsync_ReadsTheEncryptedEntity()
    {
        var response = await DynamoDbTransactions.Get.Add(_enc.AsyncReadEncItems.Get("p1")).ExecuteAsync();
        AssertSecretWasRead(await response.GetItemAsync<AsyncReadEncItem>(0));
    }
    [Fact]
    public async Task TransactionGet_ResponseGetItemAsync_ReadsTheBlobEntity()
    {
        var response = await DynamoDbTransactions.Get.Add(_blob.ProjectionE2eIoItems.Get("p1")).ExecuteAsync();
        AssertBlobWasRead(await response.GetItemAsync<ProjectionE2eIoItem>(0));
    }
    // ----- Sync methods name the twin -----
#pragma warning disable DYNDB147 // the test asserts the run-time exception of the sync accessor
    [Fact]
    public async Task SyncGetItem_OnTheEncryptedEntity_ThrowsAMappingExceptionThatNamesGetItemAsync()
    {
        var batch = await DynamoDbBatch.Get.Add(_enc.AsyncReadEncItems.Get("p1")).ExecuteAsync();
        var transaction = await DynamoDbTransactions.Get.Add(_enc.AsyncReadEncItems.Get("p1")).ExecuteAsync();
        batch.Invoking(r => r.GetItem<AsyncReadEncItem>(0)).Should().Throw<DynamoDbMappingException>()
            .Which.Message.Should().Contain("BatchGetResponse.GetItemAsync<AsyncReadEncItem>");
        transaction.Invoking(r => r.GetItem<AsyncReadEncItem>(0)).Should().Throw<DynamoDbMappingException>()
            .Which.Message.Should().Contain("TransactionGetResponse.GetItemAsync<AsyncReadEncItem>");
    }
#pragma warning restore DYNDB147
#pragma warning disable DYNDB147 // the test asserts the run-time exception of the sync accessor
    [Fact]
    public async Task SyncGetItem_OnTheBlobEntity_ThrowsAMappingExceptionThatNamesGetItemAsync()
    {
        var batch = await DynamoDbBatch.Get.Add(_blob.ProjectionE2eIoItems.Get("p1")).ExecuteAsync();
        var transaction = await DynamoDbTransactions.Get.Add(_blob.ProjectionE2eIoItems.Get("p1")).ExecuteAsync();
        batch.Invoking(r => r.GetItem<ProjectionE2eIoItem>(0)).Should().Throw<DynamoDbMappingException>()
            .Which.Message.Should().Contain("BatchGetResponse.GetItemAsync<ProjectionE2eIoItem>");
        transaction.Invoking(r => r.GetItem<ProjectionE2eIoItem>(0)).Should().Throw<DynamoDbMappingException>()
            .Which.Message.Should().Contain("TransactionGetResponse.GetItemAsync<ProjectionE2eIoItem>");
    }
#pragma warning restore DYNDB147
    // ----- PartiQL -----
    [Fact]
    public async Task PartiQL_ToListAsync_ReadsTheEncryptedEntity()
    {
        var items = await _enc.ExecutePartiQL<AsyncReadEncItem>(PartiQLFor(_encTableName), "p1").ToListAsync();
        AssertSecretWasRead(items.Should().ContainSingle().Which);
    }
    [Fact]
    public async Task PartiQL_ToListAsync_ReadsTheBlobEntity()
    {
        var items = await _blob.ExecutePartiQL<ProjectionE2eIoItem>(PartiQLFor(_blobTableName), "p1").ToListAsync();
        AssertBlobWasRead(items.Should().ContainSingle().Which);
    }
#pragma warning disable DYNDB147 // the test asserts the run-time exception of the sync accessor
    [Fact]
    public async Task PartiQL_ToCompoundEntityAsync_GetEntitiesAsync_ReadsTheEncryptedEntity()
    {
        var result = await _enc.ExecutePartiQL<AsyncReadEncItem>(PartiQLFor(_encTableName), "p1").ToCompoundEntityAsync();
        AssertSecretWasRead((await result.GetEntitiesAsync<AsyncReadEncItem>()).Should().ContainSingle().Which);
        AssertSecretWasRead(await result.GetFirstEntityAsync<AsyncReadEncItem>());
        result.Invoking(r => r.GetEntities<AsyncReadEncItem>()).Should().Throw<NotSupportedException>()
            .Which.Message.Should().Contain("CompoundEntityResult.GetEntitiesAsync<AsyncReadEncItem>");
    }
#pragma warning restore DYNDB147
    [Fact]
    public async Task PartiQL_ToCompoundEntityAsync_GetEntitiesAsync_ReadsTheBlobEntity()
    {
        var result = await _blob.ExecutePartiQL<ProjectionE2eIoItem>(PartiQLFor(_blobTableName), "p1").ToCompoundEntityAsync();
        AssertBlobWasRead((await result.GetEntitiesAsync<ProjectionE2eIoItem>()).Should().ContainSingle().Which);
    }
    [Fact]
    public async Task BatchPartiQL_ExecuteAndMapAsync_ReadsTheEncryptedEntity()
    {
        var item = await DynamoDbBatch.PartiQL
            .Add(_enc.ExecutePartiQL<AsyncReadEncItem>(PartiQLFor(_encTableName), "p1"))
            .ExecuteAndMapAsync<AsyncReadEncItem>();
        AssertSecretWasRead(item);
    }
    [Fact]
    public async Task BatchPartiQL_ExecuteAndMapAsync_ReadsTheBlobEntity()
    {
        var item = await DynamoDbBatch.PartiQL
            .Add(_blob.ExecutePartiQL<ProjectionE2eIoItem>(PartiQLFor(_blobTableName), "p1"))
            .ExecuteAndMapAsync<ProjectionE2eIoItem>();
        AssertBlobWasRead(item);
    }
#pragma warning disable DYNDB147 // the test asserts the run-time exception of the sync accessor
    [Fact]
    public async Task BatchPartiQL_ResponseGetItemAsync_ReadsTheEncryptedEntity()
    {
        var response = await DynamoDbBatch.PartiQL
            .Add(_enc.ExecutePartiQL<AsyncReadEncItem>(PartiQLFor(_encTableName), "p1"))
            .ExecuteAsync();
        AssertSecretWasRead(await response.GetItemAsync<AsyncReadEncItem>(0));
        response.Invoking(r => r.GetItem<AsyncReadEncItem>(0)).Should().Throw<DynamoDbMappingException>()
            .Which.Message.Should().Contain("BatchPartiQLResponse.GetItemAsync<AsyncReadEncItem>");
    }
#pragma warning restore DYNDB147
    // ----- Mixed options: each item is read with the options of its own table -----

    [Fact]
    public async Task BatchGet_PlainTableFirst_ReadsTheEncryptedEntityWithItsOwnEncryptor()
    {
        var (plain, enc) = await DynamoDbBatch.Get
            .Add(_plain.AsyncReadPlainItems.Get("plain"))
            .Add(_enc.AsyncReadEncItems.Get("p1"))
            .ExecuteAndMapAsync<AsyncReadPlainItem, AsyncReadEncItem>();
        plain!.Label.Should().Be("plain");
        AssertSecretWasRead(enc);
    }

    [Fact]
    public async Task BatchGet_PlainTableFirst_ReadsTheBlobEntityWithItsOwnBlobProvider()
    {
        var (plain, blob) = await DynamoDbBatch.Get
            .Add(_plain.AsyncReadPlainItems.Get("plain"))
            .Add(_blob.ProjectionE2eIoItems.Get("p1"))
            .ExecuteAndMapAsync<AsyncReadPlainItem, ProjectionE2eIoItem>();
        plain!.Label.Should().Be("plain");
        AssertBlobWasRead(blob);
    }

    [Fact]
    public async Task BatchGet_TwoTablesWithTwoEncryptors_EachItemUsesItsOwnEncryptor()
    {
        var otherEncryptor = new MockFieldEncryptor();
        var other = new AsyncReadEncTable(DynamoDb, _encTableName, new FluentDynamoDbOptions().WithEncryption(otherEncryptor));
        await other.AsyncReadEncItems.Put(new AsyncReadEncItem { Pk = "other", Ssn = SecretText + "-other" }).PutAsync();
        otherEncryptor.DecryptCalls.Clear();
        var (first, second) = await DynamoDbBatch.Get
            .Add(other.AsyncReadEncItems.Get("other"))
            .Add(_enc.AsyncReadEncItems.Get("p2"))
            .ExecuteAndMapAsync<AsyncReadEncItem, AsyncReadEncItem>();
        first!.Ssn.Should().Be(SecretText + "-other");
        second!.Ssn.Should().Be(SecretText + "-2");
        otherEncryptor.DecryptCalls.Should().ContainSingle();
        _encryptor.DecryptCalls.Should().ContainSingle();
    }

#pragma warning disable DYNDB147 // the test asserts the run-time exception of the sync accessor
    [Fact]
    public async Task BatchGet_PlainTableFirst_SyncGetItemOnTheEncryptedEntity_NamesTheTwin()
    {
        var response = await DynamoDbBatch.Get
            .Add(_plain.AsyncReadPlainItems.Get("plain"))
            .Add(_enc.AsyncReadEncItems.Get("p1"))
            .ExecuteAsync();
        response.Invoking(r => r.GetItem<AsyncReadEncItem>(1)).Should().Throw<DynamoDbMappingException>()
            .Which.Message.Should().Contain("BatchGetResponse.GetItemAsync<AsyncReadEncItem>");
        response.GetItem<AsyncReadPlainItem>(0)!.Label.Should().Be("plain");
    }
#pragma warning restore DYNDB147

    [Fact]
    public async Task TransactionGet_PlainTableFirst_ReadsTheEncryptedEntityWithItsOwnEncryptor()
    {
        var (plain, enc) = await DynamoDbTransactions.Get
            .Add(_plain.AsyncReadPlainItems.Get("plain"))
            .Add(_enc.AsyncReadEncItems.Get("p1"))
            .ExecuteAndMapAsync<AsyncReadPlainItem, AsyncReadEncItem>();
        plain!.Label.Should().Be("plain");
        AssertSecretWasRead(enc);
    }

    [Fact]
    public async Task TransactionGet_PlainTableFirst_ReadsTheBlobEntityWithItsOwnBlobProvider()
    {
        var (plain, blob) = await DynamoDbTransactions.Get
            .Add(_plain.AsyncReadPlainItems.Get("plain"))
            .Add(_blob.ProjectionE2eIoItems.Get("p1"))
            .ExecuteAndMapAsync<AsyncReadPlainItem, ProjectionE2eIoItem>();
        plain!.Label.Should().Be("plain");
        AssertBlobWasRead(blob);
    }

#pragma warning disable DYNDB147 // the test asserts the run-time exception of the sync accessor
    [Fact]
    public async Task TransactionGet_PlainTableFirst_SyncGetItemOnTheEncryptedEntity_NamesTheTwin()
    {
        var response = await DynamoDbTransactions.Get
            .Add(_plain.AsyncReadPlainItems.Get("plain"))
            .Add(_enc.AsyncReadEncItems.Get("p1"))
            .ExecuteAsync();
        response.Invoking(r => r.GetItem<AsyncReadEncItem>(1)).Should().Throw<DynamoDbMappingException>()
            .Which.Message.Should().Contain("TransactionGetResponse.GetItemAsync<AsyncReadEncItem>");
    }
#pragma warning restore DYNDB147

    [Fact]
    public async Task BatchPartiQL_PlainTableFirst_ReadsTheEncryptedEntityWithItsOwnEncryptor()
    {
        var (plain, enc) = await DynamoDbBatch.PartiQL
            .Add(_plain.ExecutePartiQL<AsyncReadPlainItem>(PartiQLFor(_plainTableName), "plain"))
            .Add(_enc.ExecutePartiQL<AsyncReadEncItem>(PartiQLFor(_encTableName), "p1"))
            .ExecuteAndMapAsync<AsyncReadPlainItem, AsyncReadEncItem>();
        plain!.Label.Should().Be("plain");
        AssertSecretWasRead(enc);
    }

    [Fact]
    public async Task BatchPartiQL_PlainTableFirst_ReadsTheBlobEntityWithItsOwnBlobProvider()
    {
        var (plain, blob) = await DynamoDbBatch.PartiQL
            .Add(_plain.ExecutePartiQL<AsyncReadPlainItem>(PartiQLFor(_plainTableName), "plain"))
            .Add(_blob.ExecutePartiQL<ProjectionE2eIoItem>(PartiQLFor(_blobTableName), "p1"))
            .ExecuteAndMapAsync<AsyncReadPlainItem, ProjectionE2eIoItem>();
        plain!.Label.Should().Be("plain");
        AssertBlobWasRead(blob);
    }

#pragma warning disable DYNDB147 // the test asserts the run-time exception of the sync accessor
    [Fact]
    public async Task BatchPartiQL_PlainTableFirst_SyncGetItemOnTheEncryptedEntity_NamesTheTwin()
    {
        var response = await DynamoDbBatch.PartiQL
            .Add(_plain.ExecutePartiQL<AsyncReadPlainItem>(PartiQLFor(_plainTableName), "plain"))
            .Add(_enc.ExecutePartiQL<AsyncReadEncItem>(PartiQLFor(_encTableName), "p1"))
            .ExecuteAsync();
        response.Invoking(r => r.GetItem<AsyncReadEncItem>(1)).Should().Throw<DynamoDbMappingException>()
            .Which.Message.Should().Contain("BatchPartiQLResponse.GetItemAsync<AsyncReadEncItem>");
    }
#pragma warning restore DYNDB147

    // ----- Operation context -----
    // The context is an AsyncLocal: a value assigned inside an awaited call does not flow back to the test method,
    // so the diagnostics event hands the context out.
    private static async Task<OperationContextData> CaptureContextAsync(Func<Task> operation)
    {
        var captured = new TaskCompletionSource<OperationContextData>();
        void Handler(OperationContextData? context)
        {
            if (context != null) captured.TrySetResult(context);
        }
        DynamoDbOperationContextDiagnostics.ContextAssigned += Handler;
        try
        {
            await operation();
            return await captured.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            DynamoDbOperationContextDiagnostics.ContextAssigned -= Handler;
        }
    }
#pragma warning disable DYNDB147 // the test asserts the run-time exception of the sync accessor
    [Fact]
    public async Task OperationContext_DeserializeRawItemAsync_ReadsTheEncryptedEntity()
    {
        var context = await CaptureContextAsync(async () => await _enc.AsyncReadEncItems.Get("p1").GetItemAsync());
        _encryptor.DecryptCalls.Clear();
        var item = await context.DeserializeRawItemAsync<AsyncReadEncItem>(_options);
        AssertSecretWasRead(item);
        var act = () => context.DeserializeRawItem<AsyncReadEncItem>();
        act.Should().Throw<DynamoDbMappingException>().Which.Message.Should().Contain("DeserializeRawItemAsync<AsyncReadEncItem>");
    }
#pragma warning restore DYNDB147
    [Fact]
    public async Task OperationContext_DeserializeRawItemAsync_ReadsTheBlobEntity()
    {
        var context = await CaptureContextAsync(async () => await _blob.ProjectionE2eIoItems.Get("p1").GetItemAsync());
        _blobs.RetrievedKeys.Clear();
        var item = await context.DeserializeRawItemAsync<ProjectionE2eIoItem>(_options);
        AssertBlobWasRead(item);
    }
    [Fact]
    public async Task OperationContext_DeserializeRawItemsAsync_ReadsTheEncryptedEntities()
    {
        var context = await CaptureContextAsync(async () => await _enc.AsyncReadEncItems.Query(x => x.Pk == "p1").ToListAsync());
        var items = await context.DeserializeRawItemsAsync<AsyncReadEncItem>(_options);
        items.Should().ContainSingle().Which.Ssn.Should().Be(SecretText);
    }
    // ----- Encryption behavior -----
    [Fact]
    public async Task AmbientContextId_ReachesDecrypt()
    {
        var encryptor = MockFieldEncryptor.CreateWithContextKeys("tenant-a");
        var table = new AsyncReadEncTable(DynamoDb, _encTableName, new FluentDynamoDbOptions().WithEncryption(encryptor));
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        await table.AsyncReadEncItems.Put(new AsyncReadEncItem { Pk = "tenant", Ssn = SecretText }).PutAsync();
        var batch = await DynamoDbBatch.Get.Add(table.AsyncReadEncItems.Get("tenant")).ExecuteAndMapAsync<AsyncReadEncItem>();
        var transaction = await DynamoDbTransactions.Get.Add(table.AsyncReadEncItems.Get("tenant")).ExecuteAndMapAsync<AsyncReadEncItem>();
        var partiQl = await table.ExecutePartiQL<AsyncReadEncItem>(PartiQLFor(_encTableName), "tenant").ToListAsync();
        batch!.Ssn.Should().Be(SecretText);
        transaction!.Ssn.Should().Be(SecretText);
        partiQl.Should().ContainSingle().Which.Ssn.Should().Be(SecretText);
        encryptor.DecryptCalls.Should().HaveCount(3).And.OnlyContain(c => c.Context.ContextId == "tenant-a");
    }
    [Fact]
    public async Task NoEncryptor_FailsClosed()
    {
        var reader = new AsyncReadEncTable(DynamoDb, _encTableName, new FluentDynamoDbOptions());
        var response = await DynamoDbBatch.Get.Add(reader.AsyncReadEncItems.Get("p1")).ExecuteAsync();
        var act = async () => await response.GetItemAsync<AsyncReadEncItem>(0);
        var error = (await act.Should().ThrowAsync<DynamoDbMappingException>()).Which;
        error.ToString().Should().Contain("IFieldEncryptor");
    }
}
