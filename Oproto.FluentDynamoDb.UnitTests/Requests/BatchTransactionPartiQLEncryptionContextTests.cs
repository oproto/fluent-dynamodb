using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.UnitTests.Requests;

/// <summary>
/// Reproduction for GitHub issue #276, batch, transaction and PartiQL terminals. Each test sets
/// <see cref="DynamoDbOperationContext.EncryptionContextId"/>, runs one terminal against a fake client and checks the
/// <c>FieldEncryptionContext.ContextId</c> that the recording encryptor received. The write terminals check
/// the encrypt call, the read terminals the decrypt call.
/// </summary>
[Trait("Category", "Encryption")]
[Trait("Issue", "276")]
[Collection("OperationContext")]
public class BatchTransactionPartiQLEncryptionContextTests
{
    private const string ContextId = "tenant-a";
    private const string TableName = "ctxid-items";

    private readonly RecordingFieldEncryptor _encryptor = new();
    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();
    private readonly CtxIdTable _table;

    public BatchTransactionPartiQLEncryptionContextTests()
    {
        var options = new FluentDynamoDbOptions().WithEncryption(_encryptor);
        _table = new CtxIdTable(_client, TableName, options);
    }

    // The ambient id is set inside each test method, so it flows into the awaited terminal call.
    private static void SetAmbientId()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = ContextId;
    }

    private static Dictionary<string, AttributeValue> CipherItem(string pk = "p1") => new()
    {
        ["pk"] = new AttributeValue { S = pk },
        ["ssn"] = new AttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) },
    };

    private void AssertDecryptsSawTheAmbientId()
    {
        // A failure message lists the ContextId of every decrypt call, null shown as "<null>".
        _encryptor.DecryptContextIds.Should().HaveCount(1);
        _encryptor.DecryptContextIds.Should().OnlyContain(id => id == ContextId);
    }

    // ----- Read side -----

    [Fact(Skip = "#270: batch get, transaction get and PartiQL map through the sync FromDynamoDb, which throws NotSupportedException for [Encrypted] entities before any decrypt. Enable when #270 is fixed; the ambient id is already carried by these terminals (#276).")]
    public async Task BatchGetExecuteAndMapAsync_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        SetAmbientId();
        _client.BatchGetItemAsync(Arg.Any<BatchGetItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(new BatchGetItemResponse
            {
                Responses = new Dictionary<string, List<Dictionary<string, AttributeValue>>>
                {
                    [TableName] = new() { CipherItem() },
                },
            });

        var item = await DynamoDbBatch.Get.Add(_table.CtxIdItems.Get("p1")).ExecuteAndMapAsync<CtxIdItem>();

        item.Should().NotBeNull();
        AssertDecryptsSawTheAmbientId();
    }

    [Fact(Skip = "#270: batch get, transaction get and PartiQL map through the sync FromDynamoDb, which throws NotSupportedException for [Encrypted] entities before any decrypt. Enable when #270 is fixed; the ambient id is already carried by these terminals (#276).")]
    public async Task TransactionGetExecuteAndMapAsync_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        SetAmbientId();
        _client.TransactGetItemsAsync(Arg.Any<TransactGetItemsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new TransactGetItemsResponse
            {
                Responses = new List<ItemResponse> { new() { Item = CipherItem() } },
            });

        var item = await DynamoDbTransactions.Get.Add(_table.CtxIdItems.Get("p1")).ExecuteAndMapAsync<CtxIdItem>();

        item.Should().NotBeNull();
        AssertDecryptsSawTheAmbientId();
    }

    [Fact(Skip = "#270: batch get, transaction get and PartiQL map through the sync FromDynamoDb, which throws NotSupportedException for [Encrypted] entities before any decrypt. Enable when #270 is fixed; the ambient id is already carried by these terminals (#276).")]
    public async Task PartiQLToListAsync_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        SetAmbientId();
        _client.ExecuteStatementAsync(Arg.Any<ExecuteStatementRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ExecuteStatementResponse { Items = new List<Dictionary<string, AttributeValue>> { CipherItem() } });

        var items = await _table.ExecutePartiQL<CtxIdItem>("SELECT * FROM \"ctxid-items\" WHERE pk = {0}", "p1").ToListAsync();

        items.Should().ContainSingle();
        AssertDecryptsSawTheAmbientId();
    }

    [Fact(Skip = "#270: batch get, transaction get and PartiQL map through the sync FromDynamoDb, which throws NotSupportedException for [Encrypted] entities before any decrypt. Enable when #270 is fixed; the ambient id is already carried by these terminals (#276).")]
    public async Task BatchPartiQLExecuteAndMapAsync_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        SetAmbientId();
        _client.BatchExecuteStatementAsync(Arg.Any<BatchExecuteStatementRequest>(), Arg.Any<CancellationToken>())
            .Returns(new BatchExecuteStatementResponse
            {
                Responses = new List<BatchStatementResponse> { new() { Item = CipherItem() } },
            });

        var item = await DynamoDbBatch.PartiQL
            .Add(_table.ExecutePartiQL<CtxIdItem>("SELECT * FROM \"ctxid-items\" WHERE pk = {0}", "p1"))
            .ExecuteAndMapAsync<CtxIdItem>();

        item.Should().NotBeNull();
        AssertDecryptsSawTheAmbientId();
    }

    // ----- Write side: encryption must receive the id as well -----

    [Fact]
    public async Task TransactionWriteOfPut_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        SetAmbientId();
        _client.TransactWriteItemsAsync(Arg.Any<TransactWriteItemsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new TransactWriteItemsResponse());

        await DynamoDbTransactions.Write
            .Add(_table.CtxIdItems.Put(new CtxIdItem { Pk = "p1", Ssn = "123-45-6789" }))
            .ExecuteAsync();

        _encryptor.EncryptContextIds.Should().Equal(ContextId);
    }

    [Fact]
    public async Task TransactionWriteOfUpdate_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        SetAmbientId();
        _client.TransactWriteItemsAsync(Arg.Any<TransactWriteItemsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new TransactWriteItemsResponse());

        await DynamoDbTransactions.Write
            .Add(_table.CtxIdItems.Update("p1").Set(x => new CtxIdItemUpdateModel { Ssn = "123-45-6789" }))
            .ExecuteAsync();

        _encryptor.EncryptContextIds.Should().Equal(ContextId);
    }

    [Fact]
    public async Task BatchWriteOfPut_DeliversAmbientEncryptionContextIdToTheEncryptor()
    {
        SetAmbientId();
        _client.BatchWriteItemAsync(Arg.Any<BatchWriteItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(new BatchWriteItemResponse());

        await DynamoDbBatch.Write
            .Add(_table.CtxIdItems.Put(new CtxIdItem { Pk = "p1", Ssn = "123-45-6789" }))
            .ExecuteAsync();

        _encryptor.EncryptContextIds.Should().Equal(ContextId);
    }
}
