using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;
namespace Oproto.FluentDynamoDb.UnitTests.Requests;
/// <summary>Generated table class for the plain entity of <see cref="EncryptedAsyncReadTwinsTests"/>.</summary>
public partial class AsyncTwinPlainTable;
/// <summary>Entity without <c>[Encrypted]</c> or <c>[BlobStorage]</c> properties: its sync read methods must stay as they are.</summary>
[DynamoDbTable(typeof(AsyncTwinPlainTable))]
public partial class AsyncTwinPlainItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("label")]
    public string? Label { get; set; }
}
/// <summary>
/// GitHub issue #270: batch get, transaction get, PartiQL and the operation context read entities with
/// <c>[Encrypted]</c> properties through async twins of the sync read methods. The sync method of such an entity
/// fails with a message that names the twin; the sync methods of other entities do not change.
/// </summary>
[Trait("Category", "Encryption")]
[Trait("Issue", "270")]
[Collection("OperationContext")]
public class EncryptedAsyncReadTwinsTests
{
    private const string TableName = "ctxid-items";
    private readonly RecordingFieldEncryptor _encryptor = new();
    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();
    private readonly FluentDynamoDbOptions _options;
    private readonly CtxIdTable _table;
    public EncryptedAsyncReadTwinsTests()
    {
        DynamoDbOperationContext.Clear();
        _options = new FluentDynamoDbOptions().WithEncryption(_encryptor);
        _table = new CtxIdTable(_client, TableName, _options);
    }
    private static Dictionary<string, AttributeValue> CipherItem(string pk) => new()
    {
        ["pk"] = new AttributeValue { S = pk },
        ["ssn"] = new AttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) },
    };
    private async Task<BatchGetResponse> BatchGetAsync(params string[] pks)
    {
        _client.BatchGetItemAsync(Arg.Any<BatchGetItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(new BatchGetItemResponse
            {
                Responses = new Dictionary<string, List<Dictionary<string, AttributeValue>>>
                {
                    [TableName] = pks.Select(CipherItem).ToList(),
                },
            });
        var batch = DynamoDbBatch.Get;
        foreach (var pk in pks)
        {
            batch = batch.Add(_table.CtxIdItems.Get(pk));
        }
        return await batch.ExecuteAsync();
    }
    private async Task<TransactionGetResponse> TransactionGetAsync(params string[] pks)
    {
        _client.TransactGetItemsAsync(Arg.Any<TransactGetItemsRequest>(), Arg.Any<CancellationToken>())
            .Returns(new TransactGetItemsResponse
            {
                Responses = pks.Select(pk => new ItemResponse { Item = CipherItem(pk) }).ToList(),
            });
        var transaction = DynamoDbTransactions.Get;
        foreach (var pk in pks)
        {
            transaction = transaction.Add(_table.CtxIdItems.Get(pk));
        }
        return await transaction.ExecuteAsync();
    }
    private async Task<BatchPartiQLResponse> BatchPartiQLAsync()
    {
        _client.BatchExecuteStatementAsync(Arg.Any<BatchExecuteStatementRequest>(), Arg.Any<CancellationToken>())
            .Returns(new BatchExecuteStatementResponse
            {
                Responses = new List<BatchStatementResponse> { new() { Item = CipherItem("p1") } },
            });
        return await DynamoDbBatch.PartiQL
            .Add(_table.ExecutePartiQL<CtxIdItem>("SELECT * FROM \"ctxid-items\" WHERE pk = {0}", "p1"))
            .ExecuteAsync();
    }
    private async Task<CompoundEntityResult> CompoundAsync()
    {
        _client.ExecuteStatementAsync(Arg.Any<ExecuteStatementRequest>(), Arg.Any<CancellationToken>())
            .Returns(new ExecuteStatementResponse
            {
                Items = new List<Dictionary<string, AttributeValue>> { CipherItem("p1"), CipherItem("p2") },
            });
        return await _table.ExecutePartiQL<CtxIdItem>("SELECT * FROM \"ctxid-items\"").ToCompoundEntityAsync();
    }
    private static void AssertNamesTheTwin(Exception exception, string syncName, string asyncName)
    {
        exception.Should().BeOfType<DynamoDbMappingException>();
        exception.InnerException.Should().BeOfType<NotSupportedException>();
        foreach (var message in new[] { exception.Message, exception.InnerException!.Message })
        {
            message.Should().Contain(syncName).And.Contain(asyncName);
            message.Should().Contain("[Encrypted] or [BlobStorage]");
        }
        ((DynamoDbMappingException)exception).DynamoDbItem.Should().BeNull("the encrypted item is not attached to the exception");
    }
    // ----- BatchGetResponse -----
    [Fact]
    public async Task BatchGetResponse_GetItemAsync_DecryptsAnEncryptedEntity()
    {
        var response = await BatchGetAsync("p1");
        var item = await response.GetItemAsync<CtxIdItem>(0);
        item.Should().NotBeNull();
        item!.Pk.Should().Be("p1");
        item.Ssn.Should().Be("plain");
        _encryptor.DecryptCalls.Should().ContainSingle();
    }
    [Fact]
    public async Task BatchGetResponse_GetItemsAsync_AndGetItemsRangeAsync_DecryptEveryItem()
    {
        var response = await BatchGetAsync("p1", "p2", "p3");
        var some = await response.GetItemsAsync<CtxIdItem>(new[] { 0, 2 });
        some.Select(i => i!.Pk).Should().Equal("p1", "p3");
        var range = await response.GetItemsRangeAsync<CtxIdItem>(0, 2);
        range.Select(i => i!.Pk).Should().Equal("p1", "p2", "p3");
        range.Should().OnlyContain(i => i!.Ssn == "plain");
        _encryptor.DecryptCalls.Should().HaveCount(5);
    }
    [Fact]
    public async Task BatchGetResponse_GetItemAsync_ChecksTheIndex()
    {
        var response = await BatchGetAsync("p1");
        var act = async () => await response.GetItemAsync<CtxIdItem>(3);
        await act.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }
#pragma warning disable DYNDB147 // the test asserts the run-time exception of the sync accessor
    [Fact]
    public async Task BatchGetResponse_GetItem_OnAnEncryptedEntity_ThrowsAMappingExceptionThatNamesGetItemAsync()
    {
        var response = await BatchGetAsync("p1", "p2");
        var act = () => response.GetItem<CtxIdItem>(0);
        AssertNamesTheTwin(act.Should().Throw<DynamoDbMappingException>().Which,
            "BatchGetResponse.GetItem<CtxIdItem>", "BatchGetResponse.GetItemAsync<CtxIdItem>");
        var many = () => response.GetItems<CtxIdItem>(0, 1);
        AssertNamesTheTwin(many.Should().Throw<DynamoDbMappingException>().Which,
            "BatchGetResponse.GetItems<CtxIdItem>", "BatchGetResponse.GetItemsAsync<CtxIdItem>");
        var range = () => response.GetItemsRange<CtxIdItem>(0, 1);
        AssertNamesTheTwin(range.Should().Throw<DynamoDbMappingException>().Which,
            "BatchGetResponse.GetItemsRange<CtxIdItem>", "BatchGetResponse.GetItemsRangeAsync<CtxIdItem>");
        _encryptor.DecryptCalls.Should().BeEmpty();
    }
#pragma warning restore DYNDB147
    // ----- TransactionGetResponse -----
    [Fact]
    public async Task TransactionGetResponse_GetItemAsync_DecryptsAnEncryptedEntity()
    {
        var response = await TransactionGetAsync("p1");
        var item = await response.GetItemAsync<CtxIdItem>(0);
        item.Should().NotBeNull();
        item!.Ssn.Should().Be("plain");
        _encryptor.DecryptCalls.Should().ContainSingle();
    }
    [Fact]
    public async Task TransactionGetResponse_GetItemsAsync_AndGetItemsRangeAsync_DecryptEveryItem()
    {
        var response = await TransactionGetAsync("p1", "p2", "p3");
        (await response.GetItemsAsync<CtxIdItem>(new[] { 1, 2 })).Select(i => i!.Pk).Should().Equal("p2", "p3");
        (await response.GetItemsRangeAsync<CtxIdItem>(0, 1)).Select(i => i!.Pk).Should().Equal("p1", "p2");
        _encryptor.DecryptCalls.Should().HaveCount(4);
    }
#pragma warning disable DYNDB147 // the test asserts the run-time exception of the sync accessor
    [Fact]
    public async Task TransactionGetResponse_GetItem_OnAnEncryptedEntity_ThrowsAMappingExceptionThatNamesGetItemAsync()
    {
        var response = await TransactionGetAsync("p1", "p2");
        var act = () => response.GetItem<CtxIdItem>(0);
        AssertNamesTheTwin(act.Should().Throw<DynamoDbMappingException>().Which,
            "TransactionGetResponse.GetItem<CtxIdItem>", "TransactionGetResponse.GetItemAsync<CtxIdItem>");
        var many = () => response.GetItems<CtxIdItem>(0, 1);
        AssertNamesTheTwin(many.Should().Throw<DynamoDbMappingException>().Which,
            "TransactionGetResponse.GetItems<CtxIdItem>", "TransactionGetResponse.GetItemsAsync<CtxIdItem>");
        var range = () => response.GetItemsRange<CtxIdItem>(0, 1);
        AssertNamesTheTwin(range.Should().Throw<DynamoDbMappingException>().Which,
            "TransactionGetResponse.GetItemsRange<CtxIdItem>", "TransactionGetResponse.GetItemsRangeAsync<CtxIdItem>");
    }
#pragma warning restore DYNDB147
    // ----- BatchPartiQLResponse -----
    [Fact]
    public async Task BatchPartiQLResponse_GetItemAsync_AndGetItemsAsync_DecryptAnEncryptedEntity()
    {
        var response = await BatchPartiQLAsync();
        var item = await response.GetItemAsync<CtxIdItem>(0);
        item.Should().NotBeNull();
        item!.Ssn.Should().Be("plain");
        var items = await response.GetItemsAsync<CtxIdItem>(0);
        items.Should().ContainSingle().Which.Ssn.Should().Be("plain");
    }
#pragma warning disable DYNDB147 // the test asserts the run-time exception of the sync accessor
    [Fact]
    public async Task BatchPartiQLResponse_GetItem_OnAnEncryptedEntity_ThrowsAMappingExceptionThatNamesGetItemAsync()
    {
        var response = await BatchPartiQLAsync();
        var act = () => response.GetItem<CtxIdItem>(0);
        AssertNamesTheTwin(act.Should().Throw<DynamoDbMappingException>().Which,
            "BatchPartiQLResponse.GetItem<CtxIdItem>", "BatchPartiQLResponse.GetItemAsync<CtxIdItem>");
        var many = () => response.GetItems<CtxIdItem>(0);
        AssertNamesTheTwin(many.Should().Throw<DynamoDbMappingException>().Which,
            "BatchPartiQLResponse.GetItems<CtxIdItem>", "BatchPartiQLResponse.GetItemsAsync<CtxIdItem>");
    }
#pragma warning restore DYNDB147
    // ----- CompoundEntityResult -----
    [Fact]
    public async Task CompoundEntityResult_GetEntitiesAsync_AndGetFirstEntityAsync_DecryptAnEncryptedEntity()
    {
        var result = await CompoundAsync();
        var all = await result.GetEntitiesAsync<CtxIdItem>();
        all.Select(i => i.Pk).Should().Equal("p1", "p2");
        all.Should().OnlyContain(i => i.Ssn == "plain");
        var first = await result.GetFirstEntityAsync<CtxIdItem>();
        first!.Pk.Should().Be("p1");
        first.Ssn.Should().Be("plain");
    }
#pragma warning disable DYNDB147 // the test asserts the run-time exception of the sync accessor
    [Fact]
    public async Task CompoundEntityResult_GetEntities_OnAnEncryptedEntity_ThrowsANotSupportedExceptionThatNamesGetEntitiesAsync()
    {
        var result = await CompoundAsync();
        // The compound result never wrapped the sync mapper's exception, so the type stays NotSupportedException.
        var act = () => result.GetEntities<CtxIdItem>();
        act.Should().Throw<NotSupportedException>().Which.Message.Should()
            .Contain("CompoundEntityResult.GetEntities<CtxIdItem>").And.Contain("CompoundEntityResult.GetEntitiesAsync<CtxIdItem>");
        var first = () => result.GetFirstEntity<CtxIdItem>();
        first.Should().Throw<NotSupportedException>().Which.Message.Should()
            .Contain("CompoundEntityResult.GetFirstEntity<CtxIdItem>").And.Contain("CompoundEntityResult.GetFirstEntityAsync<CtxIdItem>");
    }
#pragma warning restore DYNDB147
    // ----- OperationContextData -----
    private OperationContextData ContextWithCipherItems() => new()
    {
        OperationType = "Test",
        RawItem = CipherItem("p1"),
        RawItems = new List<Dictionary<string, AttributeValue>> { CipherItem("p1"), CipherItem("p2") },
        PreOperationValues = CipherItem("pre"),
        PostOperationValues = CipherItem("post"),
    };
    [Fact]
    public async Task OperationContextData_AsyncTwins_DecryptRawItemRawItemsAndPreAndPostValues()
    {
        var context = ContextWithCipherItems();
        (await context.DeserializeRawItemAsync<CtxIdItem>(_options))!.Ssn.Should().Be("plain");
        (await context.DeserializeRawItemsAsync<CtxIdItem>(_options)).Select(i => i.Pk).Should().Equal("p1", "p2");
        (await context.DeserializePreOperationValueAsync<CtxIdItem>(_options))!.Pk.Should().Be("pre");
        (await context.DeserializePostOperationValueAsync<CtxIdItem>(_options))!.Pk.Should().Be("post");
        _encryptor.DecryptCalls.Should().HaveCount(5);
    }
    [Fact]
    public async Task OperationContextData_AsyncTwins_ReturnNullOrEmptyWhenThereIsNothingToRead()
    {
        var context = new OperationContextData();
        (await context.DeserializeRawItemAsync<CtxIdItem>(_options)).Should().BeNull();
        (await context.DeserializeRawItemsAsync<CtxIdItem>(_options)).Should().BeEmpty();
        (await context.DeserializePreOperationValueAsync<CtxIdItem>(_options)).Should().BeNull();
        (await context.DeserializePostOperationValueAsync<CtxIdItem>(_options)).Should().BeNull();
    }
#pragma warning disable DYNDB147 // the test asserts the run-time exception of the sync accessor
    [Fact]
    public void OperationContextData_SyncMethods_OnAnEncryptedEntity_ThrowAMappingExceptionThatNamesTheAsyncTwin()
    {
        var context = ContextWithCipherItems();
        var cases = new (Action Act, string Sync, string Async)[]
        {
            (() => context.DeserializeRawItem<CtxIdItem>(), "DeserializeRawItem<CtxIdItem>", "DeserializeRawItemAsync<CtxIdItem>"),
            (() => context.DeserializeRawItems<CtxIdItem>(), "DeserializeRawItems<CtxIdItem>", "DeserializeRawItemsAsync<CtxIdItem>"),
            (() => context.DeserializePreOperationValue<CtxIdItem>(), "DeserializePreOperationValue<CtxIdItem>", "DeserializePreOperationValueAsync<CtxIdItem>"),
            (() => context.DeserializePostOperationValue<CtxIdItem>(), "DeserializePostOperationValue<CtxIdItem>", "DeserializePostOperationValueAsync<CtxIdItem>"),
        };
        foreach (var (act, sync, async) in cases)
        {
            var thrown = act.Should().Throw<DynamoDbMappingException>().Which;
            thrown.Message.Should().Contain("OperationContextData." + sync).And.Contain("OperationContextData." + async);
            thrown.Message.Should().StartWith("Failed to deserialize");
        }
    }
#pragma warning restore DYNDB147
    [Fact]
    public async Task OperationContextData_AsyncTwins_NullOptions_Throw()
    {
        var context = ContextWithCipherItems();
        (await ((Func<Task>)(() => context.DeserializeRawItemAsync<CtxIdItem>(null!))).Should().ThrowAsync<ArgumentNullException>()).Which.ParamName.Should().Be("options");
        await ((Func<Task>)(() => context.DeserializeRawItemsAsync<CtxIdItem>(null!))).Should().ThrowAsync<ArgumentNullException>();
        await ((Func<Task>)(() => context.DeserializePreOperationValueAsync<CtxIdItem>(null!))).Should().ThrowAsync<ArgumentNullException>();
        await ((Func<Task>)(() => context.DeserializePostOperationValueAsync<CtxIdItem>(null!))).Should().ThrowAsync<ArgumentNullException>();
    }
    // ----- Cancellation -----
    [Fact]
    public async Task GetItemAsync_WithACancelledToken_ThrowsOperationCanceledException_NotAMappingException()
    {
        var response = await BatchGetAsync("p1");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var act = async () => await response.GetItemAsync<CtxIdItem>(0, cts.Token);
        await act.Should().ThrowAsync<OperationCanceledException>();
        _encryptor.DecryptCalls.Should().BeEmpty();
    }
    // ----- Entities without [Encrypted] or [BlobStorage] properties -----
    [Fact]
    public async Task PlainEntity_SyncMethodsAreUnchanged_AndAsyncTwinsReturnTheSameValues()
    {
        var plainTable = new AsyncTwinPlainTable(_client, "plain-items", new FluentDynamoDbOptions());
        var stored = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "p1" },
            ["label"] = new AttributeValue { S = "hello" },
        };
        _client.BatchGetItemAsync(Arg.Any<BatchGetItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(new BatchGetItemResponse
            {
                Responses = new Dictionary<string, List<Dictionary<string, AttributeValue>>> { ["plain-items"] = new() { stored } },
            });
        var batch = await DynamoDbBatch.Get.Add(plainTable.AsyncTwinPlainItems.Get("p1")).ExecuteAsync();
        var sync = batch.GetItem<AsyncTwinPlainItem>(0);
        var twin = await batch.GetItemAsync<AsyncTwinPlainItem>(0);
        sync!.Label.Should().Be("hello");
        twin!.Pk.Should().Be(sync.Pk);
        twin.Label.Should().Be(sync.Label);
        (await batch.GetItemsRangeAsync<AsyncTwinPlainItem>(0, 0)).Should().ContainSingle().Which!.Label.Should().Be("hello");
        var context = new OperationContextData { RawItem = stored, RawItems = new() { stored } };
        context.DeserializeRawItem<AsyncTwinPlainItem>()!.Label.Should().Be("hello");
        (await context.DeserializeRawItemAsync<AsyncTwinPlainItem>(new FluentDynamoDbOptions()))!.Label.Should().Be("hello");
        context.DeserializeRawItems<AsyncTwinPlainItem>().Should().ContainSingle();
        (await context.DeserializeRawItemsAsync<AsyncTwinPlainItem>(new FluentDynamoDbOptions())).Should().ContainSingle();
    }
}
