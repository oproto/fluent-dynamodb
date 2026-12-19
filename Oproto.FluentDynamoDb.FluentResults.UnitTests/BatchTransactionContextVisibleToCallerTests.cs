using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.FluentResults.UnitTests;

/// <summary>
/// Issue #421 (maintainer decision on the review): the FluentResults batch and transaction wrappers call builders that now fill
/// <see cref="DynamoDbOperationContext.Current"/> (like <c>DynamoDbBatch.GetAsync(client, request)</c>), so the caller must read it
/// after the <c>await</c> of the <c>...AsyncResult()</c> call. Every test reads <c>Current</c> in the test method itself.
/// </summary>
public class BatchTransactionContextVisibleToCallerTests
{
    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();

    private static ConsumedCapacity Capacity(double units) => new() { CapacityUnits = units };

    private static Dictionary<string, AttributeValue> Item(string id) => new()
    {
        ["pk"] = new AttributeValue { S = id },
        ["name"] = new AttributeValue { S = "n-" + id }
    };

    private void StubBatchGet(int count)
    {
        var items = Enumerable.Range(1, count).Select(i => Item("id" + i)).ToList();
        _client.BatchGetItemAsync(Arg.Any<BatchGetItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new BatchGetItemResponse
            {
                Responses = new Dictionary<string, List<Dictionary<string, AttributeValue>>> { ["T"] = items },
                ConsumedCapacity = new List<ConsumedCapacity> { Capacity(4.5) },
                ResponseMetadata = new ResponseMetadata { RequestId = "batch-get" }
            }));
    }

    private void StubTransactGet(int count)
    {
        var responses = Enumerable.Range(1, count).Select(i => new ItemResponse { Item = Item("id" + i) }).ToList();
        _client.TransactGetItemsAsync(Arg.Any<TransactGetItemsRequest>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new TransactGetItemsResponse
            {
                Responses = responses,
                ConsumedCapacity = new List<ConsumedCapacity> { Capacity(5.5) },
                ResponseMetadata = new ResponseMetadata { RequestId = "tx-get" }
            }));
    }

    private BatchGetBuilder BatchGetOf(int count)
    {
        var batch = new BatchGetBuilder();
        for (var i = 1; i <= count; i++)
        {
            batch.Add(new GetItemRequestBuilder<TestEntity>(_client).ForTable("T").WithKey("pk", "id" + i));
        }
        return batch;
    }

    private TransactionGetBuilder TransactionGetOf(int count)
    {
        var transaction = new TransactionGetBuilder();
        for (var i = 1; i <= count; i++)
        {
            transaction.Add(new GetItemRequestBuilder<TestEntity>(_client).ForTable("T").WithKey("pk", "id" + i));
        }
        return transaction;
    }

    private static void CurrentShouldBe(string operationType, double capacity, string requestId)
    {
        var context = DynamoDbOperationContext.Current;
        context.Should().NotBeNull("the wrapper must leave the context readable after the await");
        context!.OperationType.Should().Be(operationType);
        context.ConsumedCapacity!.CapacityUnits.Should().Be(capacity);
        context.ResponseMetadata!.RequestId.Should().Be(requestId);
    }

    [Fact]
    public async Task BatchGetExecuteAsyncResult_CurrentIsReadableAfterAwait()
    {
        StubBatchGet(1);
        DynamoDbOperationContext.Clear();
        var result = await BatchGetOf(1).ExecuteAsyncResult();
        result.IsSuccess.Should().BeTrue();
        CurrentShouldBe("BatchGetItem", 4.5, "batch-get");
    }

    [Fact]
    public async Task BatchWriteExecuteAsyncResult_CurrentIsReadableAfterAwait()
    {
        _client.BatchWriteItemAsync(Arg.Any<BatchWriteItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new BatchWriteItemResponse
            {
                ConsumedCapacity = new List<ConsumedCapacity> { Capacity(6.5) },
                ResponseMetadata = new ResponseMetadata { RequestId = "batch-write" }
            }));
        DynamoDbOperationContext.Clear();
        var result = await new BatchWriteBuilder()
            .Add(new PutItemRequestBuilder<TestEntity>(_client).ForTable("T").WithItem(Item("id1")))
            .ExecuteAsyncResult();
        result.IsSuccess.Should().BeTrue();
        CurrentShouldBe("BatchWriteItem", 6.5, "batch-write");
    }

    [Fact]
    public async Task TransactionWriteExecuteAsyncResult_CurrentIsReadableAfterAwait()
    {
        _client.TransactWriteItemsAsync(Arg.Any<TransactWriteItemsRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TransactWriteItemsResponse
            {
                ConsumedCapacity = new List<ConsumedCapacity> { Capacity(7.5) },
                ResponseMetadata = new ResponseMetadata { RequestId = "tx-write" }
            }));
        DynamoDbOperationContext.Clear();
        var result = await new TransactionWriteBuilder()
            .Add(new PutItemRequestBuilder<TestEntity>(_client).ForTable("T").WithItem(Item("id1")))
            .ExecuteAsyncResult();
        result.IsSuccess.Should().BeTrue();
        CurrentShouldBe("TransactWriteItems", 7.5, "tx-write");
    }

    [Fact]
    public async Task TransactionGetExecuteAsyncResult_CurrentIsReadableAfterAwait()
    {
        StubTransactGet(1);
        DynamoDbOperationContext.Clear();
        var result = await TransactionGetOf(1).ExecuteAsyncResult();
        result.IsSuccess.Should().BeTrue();
        CurrentShouldBe("TransactGetItems", 5.5, "tx-get");
    }

    [Fact]
    public async Task BatchGetExecuteAndMapAsyncResult_OneEntity_CurrentIsReadableAfterAwait()
    {
        StubBatchGet(1);
        DynamoDbOperationContext.Clear();
        var result = await BatchGetOf(1).ExecuteAndMapAsyncResult<TestEntity>();
        result.IsSuccess.Should().BeTrue();
        result.Value!.Name.Should().Be("n-id1");
        CurrentShouldBe("BatchGetItem", 4.5, "batch-get");
    }

    [Fact]
    public async Task BatchGetExecuteAndMapAsyncResult_TwoEntities_CurrentIsReadableAfterAwait()
    {
        StubBatchGet(2);
        DynamoDbOperationContext.Clear();
        var result = await BatchGetOf(2).ExecuteAndMapAsyncResult<TestEntity, TestEntity>();
        result.IsSuccess.Should().BeTrue();
        CurrentShouldBe("BatchGetItem", 4.5, "batch-get");
    }

    [Fact]
    public async Task TransactionGetExecuteAndMapAsyncResult_OneEntity_CurrentIsReadableAfterAwait()
    {
        StubTransactGet(1);
        DynamoDbOperationContext.Clear();
        var result = await TransactionGetOf(1).ExecuteAndMapAsyncResult<TestEntity>();
        result.IsSuccess.Should().BeTrue();
        result.Value!.Name.Should().Be("n-id1");
        CurrentShouldBe("TransactGetItems", 5.5, "tx-get");
    }

    [Fact]
    public async Task TransactionGetExecuteAndMapAsyncResult_TwoEntities_CurrentIsReadableAfterAwait()
    {
        StubTransactGet(2);
        DynamoDbOperationContext.Clear();
        var result = await TransactionGetOf(2).ExecuteAndMapAsyncResult<TestEntity, TestEntity>();
        result.IsSuccess.Should().BeTrue();
        CurrentShouldBe("TransactGetItems", 5.5, "tx-get");
    }

    [Fact]
    public async Task AFailedBatchAsyncResult_ReturnsAFailedResultAndLeavesCurrentUnchanged()
    {
        StubBatchGet(1);
        await BatchGetOf(1).ExecuteAsyncResult();
        var completed = DynamoDbOperationContext.Current;
        completed.Should().NotBeNull();
        _client.TransactGetItemsAsync(Arg.Any<TransactGetItemsRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<TransactGetItemsResponse>(new InvalidOperationException("boom")));

        var result = await TransactionGetOf(1).ExecuteAsyncResult();

        result.IsFailed.Should().BeTrue();
        DynamoDbOperationContext.Current.Should().BeSameAs(completed);
    }
}
