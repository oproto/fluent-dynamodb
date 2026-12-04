using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;

namespace Oproto.FluentDynamoDb.IntegrationTests.Security;

/// <summary>
/// End-to-end reproduction of GitHub issue #276 against DynamoDB Local. Data is written with
/// <see cref="DynamoDbOperationContext.EncryptionContextId"/> set to "tenant-a" and a context-bound encryptor
/// (a different key per context id, the ciphertext is bound to the id). Each test then reads it back through one entity terminal with the
/// same ambient id and checks the <c>FieldEncryptionContext.ContextId</c> that reached <c>DecryptAsync</c>.
/// A terminal that drops the id decrypts with the default key and fails. The encryptor is in memory, no AWS or KMS call is made.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "AmbientEncryptionContext")]
[Trait("Issue", "276")]
public class EntityTerminalAmbientContextTests : IntegrationTestBase
{
    private const string ContextId = "tenant-a";
    private const string Plaintext = "123-45-6789";

    private readonly MockFieldEncryptor _encryptor = MockFieldEncryptor.CreateWithContextKeys(ContextId);
    private string CompositeTableName => TableName + "_c";
    private AmbientContextE2eTable _table = null!;
    private AmbientContextE2eCompositeTable _compositeTable = null!;

    public EntityTerminalAmbientContextTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await AmbientContextE2eTable.CreateTableAsync(DynamoDb, TableName,
            new TableCreationOptions { WaitForActive = true });
        await AmbientContextE2eCompositeTable.CreateTableAsync(DynamoDb, CompositeTableName,
            new TableCreationOptions { WaitForActive = true });
        var options = new FluentDynamoDbOptions().WithEncryption(_encryptor);
        _table = new AmbientContextE2eTable(DynamoDb, TableName, options);
        _compositeTable = new AmbientContextE2eCompositeTable(DynamoDb, CompositeTableName, options);
        DynamoDbOperationContext.Clear();
    }

    public override async Task DisposeAsync()
    {
        DynamoDbOperationContext.Clear();
        foreach (var name in new[] { TableName, CompositeTableName })
        {
            try { await DynamoDb.DeleteTableAsync(name); }
            catch (ResourceNotFoundException) { }
        }
        await base.DisposeAsync();
    }

    // The ambient id is set inside each test method, so it flows into the awaited terminal call.
    private static void SetAmbientId()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = ContextId;
    }

    private async Task SeedItemAsync(string pk = "p1")
    {
        SetAmbientId();
        await _table.AmbientContextE2eItems.Put(new AmbientContextE2eItem { Pk = pk, Secret = Plaintext }).PutAsync();
        _encryptor.EncryptCalls.Should().OnlyContain(c => c.Context.ContextId == ContextId);
        _encryptor.DecryptCalls.Clear();
    }

    private async Task SeedCompositeAsync()
    {
        SetAmbientId();
        await _compositeTable.AmbientContextE2eCustomers.Put(new AmbientContextE2eCustomer
        {
            Pk = AmbientContextE2eCustomer.Keys.Pk("c1"),
            Sk = AmbientContextE2eCustomer.Keys.Sk("c1"),
            Secret = Plaintext,
        }).PutAsync();
        await _compositeTable.AmbientContextE2eNotes.Put(new AmbientContextE2eNote
        {
            Pk = AmbientContextE2eNote.Keys.Pk("c1"),
            Sk = "CUSTOMER#c1#NOTE#n1",
            Text = Plaintext,
        }).PutAsync();
        _encryptor.EncryptCalls.Should().OnlyContain(c => c.Context.ContextId == ContextId);
        _encryptor.DecryptCalls.Clear();
    }

    /// <summary>
    /// Runs the read, then checks the ContextId of every decrypt call before it checks that the read succeeded.
    /// The ids come first so a failure shows what the encryptor saw ("&lt;null&gt;" for a dropped id).
    /// </summary>
    private async Task AssertReadDecryptsWithAmbientIdAsync(Func<Task> read, int expectedDecryptCalls)
    {
        Exception? error = null;
        try { await read(); }
        catch (Exception ex) { error = ex; }

        _encryptor.DecryptCalls.Select(c => c.Context.ContextId ?? "<null>")
            .Should().Equal(Enumerable.Repeat(ContextId, expectedDecryptCalls));
        error.Should().BeNull();
    }

    // ----- Read side: entity terminals -----

    [Fact]
    public async Task GetItemAsync_ReadsEncryptedPropertyWrittenForTheAmbientContextId()
    {
        await SeedItemAsync();
        SetAmbientId();

        await AssertReadDecryptsWithAmbientIdAsync(async () =>
        {
            var item = await _table.AmbientContextE2eItems.Get("p1").GetItemAsync();
            item!.Secret.Should().Be(Plaintext);
        }, expectedDecryptCalls: 1);
    }

    [Fact]
    public async Task QueryToListAsync_ReadsEncryptedPropertyWrittenForTheAmbientContextId()
    {
        await SeedItemAsync();
        SetAmbientId();

        await AssertReadDecryptsWithAmbientIdAsync(async () =>
        {
            var items = await _table.AmbientContextE2eItems.Query("pk = {0}", "p1").ToListAsync();
            items.Should().ContainSingle().Which.Secret.Should().Be(Plaintext);
        }, expectedDecryptCalls: 1);
    }

    [Fact]
    public async Task ScanToListAsync_ReadsEncryptedPropertyWrittenForTheAmbientContextId()
    {
        await SeedItemAsync();
        SetAmbientId();

        await AssertReadDecryptsWithAmbientIdAsync(async () =>
        {
            var items = await _table.AmbientContextE2eItems.Scan().ToListAsync();
            items.Should().ContainSingle().Which.Secret.Should().Be(Plaintext);
        }, expectedDecryptCalls: 1);
    }

    [Fact]
    public async Task QueryToCompositeEntityAsync_ReadsEncryptedPropertiesWrittenForTheAmbientContextId()
    {
        await SeedCompositeAsync();
        SetAmbientId();

        await AssertReadDecryptsWithAmbientIdAsync(async () =>
        {
            var customer = await _compositeTable.AmbientContextE2eCustomers
                .Query("pk = {0}", AmbientContextE2eCustomer.Keys.Pk("c1"))
                .ToCompositeEntityAsync();
            customer!.Secret.Should().Be(Plaintext);
            customer.Notes.Should().ContainSingle().Which.Text.Should().Be(Plaintext);
        }, expectedDecryptCalls: 2);
    }

    [Fact]
    public async Task QueryToCompositeEntityListAsync_ReadsEncryptedPropertiesWrittenForTheAmbientContextId()
    {
        await SeedCompositeAsync();
        SetAmbientId();

        await AssertReadDecryptsWithAmbientIdAsync(async () =>
        {
            var customers = await _compositeTable.AmbientContextE2eCustomers
                .Query("pk = {0}", AmbientContextE2eCustomer.Keys.Pk("c1"))
                .ToCompositeEntityListAsync();
            var customer = customers.Should().ContainSingle().Subject;
            customer.Secret.Should().Be(Plaintext);
            customer.Notes.Should().ContainSingle().Which.Text.Should().Be(Plaintext);
        }, expectedDecryptCalls: 2);
    }

    // ----- Read side: projection terminal (control, already correct since PR #287) -----

    [Fact]
    public async Task QueryToListAsyncOfProjection_ReadsEncryptedPropertyWrittenForTheAmbientContextId()
    {
        await SeedItemAsync();
        SetAmbientId();

        await AssertReadDecryptsWithAmbientIdAsync(async () =>
        {
            var items = await _table.AmbientContextE2eItems.Query("pk = {0}", "p1")
                .ToListAsync<AmbientContextE2eItem, AmbientContextE2eItemView>();
            items.Should().ContainSingle().Which.Secret.Should().Be(Plaintext);
        }, expectedDecryptCalls: 1);
    }

    // ----- Write side: encryption must receive the id, the stored value must decrypt for that id -----

    private async Task AssertStoredSecretDecryptsForAmbientIdAsync(string pk, string expected)
    {
        var raw = (await DynamoDb.GetItemAsync(TableName,
            new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } })).Item;
        var fieldName = _encryptor.EncryptCalls.Last().FieldName;
        var plain = await _encryptor.DecryptAsync(raw["secret"].B.ToArray(), fieldName,
            new FieldEncryptionContext { ContextId = ContextId });
        System.Text.Encoding.UTF8.GetString(plain).Should().Be(expected);
    }

    [Fact]
    public async Task PutAsync_EncryptsWithTheAmbientContextId()
    {
        SetAmbientId();

        await _table.AmbientContextE2eItems.Put(new AmbientContextE2eItem { Pk = "p1", Secret = Plaintext }).PutAsync();

        _encryptor.EncryptCalls.Select(c => c.Context.ContextId ?? "<null>").Should().Equal(ContextId);
        await AssertStoredSecretDecryptsForAmbientIdAsync("p1", Plaintext);
    }

    [Fact]
    public async Task UpdateAsync_EncryptsWithTheAmbientContextId()
    {
        await SeedItemAsync();
        _encryptor.EncryptCalls.Clear();
        SetAmbientId();

        await _table.AmbientContextE2eItems.Update("p1")
            .Set(x => new AmbientContextE2eItemUpdateModel { Secret = "987-65-4321" })
            .UpdateAsync();

        _encryptor.EncryptCalls.Select(c => c.Context.ContextId ?? "<null>").Should().Equal(ContextId);
        await AssertStoredSecretDecryptsForAmbientIdAsync("p1", "987-65-4321");
    }

    [Fact]
    public async Task TransactionWriteOfPut_EncryptsWithTheAmbientContextId()
    {
        SetAmbientId();

        await DynamoDbTransactions.Write
            .Add(_table.AmbientContextE2eItems.Put(new AmbientContextE2eItem { Pk = "p1", Secret = Plaintext }))
            .ExecuteAsync();

        _encryptor.EncryptCalls.Select(c => c.Context.ContextId ?? "<null>").Should().Equal(ContextId);
        await AssertStoredSecretDecryptsForAmbientIdAsync("p1", Plaintext);
    }

    [Fact]
    public async Task BatchWriteOfPut_EncryptsWithTheAmbientContextId()
    {
        SetAmbientId();

        await DynamoDbBatch.Write
            .Add(_table.AmbientContextE2eItems.Put(new AmbientContextE2eItem { Pk = "p1", Secret = Plaintext }))
            .ExecuteAsync();

        _encryptor.EncryptCalls.Select(c => c.Context.ContextId ?? "<null>").Should().Equal(ContextId);
        await AssertStoredSecretDecryptsForAmbientIdAsync("p1", Plaintext);
    }
}
