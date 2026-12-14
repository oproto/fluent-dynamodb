using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.UnitTests.Storage;

/// <summary>
/// Issue #421 (maintainer decision on the review): the <c>ExecuteAsync</c> of the batch get, batch write, transaction get and
/// transaction write builders, and their <c>ExecuteAndMapAsync</c> overloads, fill <see cref="DynamoDbOperationContext.Current"/>
/// like <c>DynamoDbBatch.GetAsync/WriteAsync(client, request)</c> and <c>DynamoDbTransactions.GetAsync/WriteAsync(client, request)</c>
/// do (<c>OperationType</c>, <c>EncryptionContextId</c>, the first <c>ConsumedCapacity</c> and <c>ResponseMetadata</c>), and the
/// caller reads it after the <c>await</c>. Every test reads <c>Current</c> in the test method itself.
/// </summary>
[Collection("OperationContext")]
public class BatchTransactionContextVisibleToCallerTests
{
    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();

    public BatchTransactionContextVisibleToCallerTests()
    {
        DynamoDbOperationContext.Clear();
    }

    private static ConsumedCapacity Capacity(double units) => new() { CapacityUnits = units };

    private static ResponseMetadata Metadata(string requestId) => new() { RequestId = requestId };

    private static Dictionary<string, AttributeValue> Item(string id) => new()
    {
        ["pk"] = new AttributeValue { S = id },
        ["label"] = new AttributeValue { S = "n-" + id }
    };

    private void StubBatchGet(int count)
    {
        var items = Enumerable.Range(1, count).Select(i => Item("id" + i)).ToList();
        _client.BatchGetItemAsync(Arg.Any<BatchGetItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new BatchGetItemResponse
            {
                Responses = new Dictionary<string, List<Dictionary<string, AttributeValue>>> { ["T"] = items },
                ConsumedCapacity = new List<ConsumedCapacity> { Capacity(4.5), Capacity(9) },
                ResponseMetadata = Metadata("batch-get")
            }));
    }

    private void StubTransactGet(int count)
    {
        var responses = Enumerable.Range(1, count).Select(i => new ItemResponse { Item = Item("id" + i) }).ToList();
        _client.TransactGetItemsAsync(Arg.Any<TransactGetItemsRequest>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult(new TransactGetItemsResponse
            {
                Responses = responses,
                ConsumedCapacity = new List<ConsumedCapacity> { Capacity(5.5), Capacity(9) },
                ResponseMetadata = Metadata("tx-get")
            }));
    }

    private BatchGetBuilder BatchGetOf(int count)
    {
        var batch = new BatchGetBuilder();
        for (var i = 1; i <= count; i++)
        {
            batch.Add(new GetItemRequestBuilder<CtxConvSimple>(_client).ForTable("T").WithKey("pk", "id" + i));
        }
        return batch;
    }

    private TransactionGetBuilder TransactionGetOf(int count)
    {
        var transaction = new TransactionGetBuilder();
        for (var i = 1; i <= count; i++)
        {
            transaction.Add(new GetItemRequestBuilder<CtxConvSimple>(_client).ForTable("T").WithKey("pk", "id" + i));
        }
        return transaction;
    }

    private static void CurrentShouldBe(string operationType, double capacity, string requestId)
    {
        var context = DynamoDbOperationContext.Current;
        context.Should().NotBeNull("the builder terminal must leave the context readable after the await");
        context!.OperationType.Should().Be(operationType);
        context.ConsumedCapacity!.CapacityUnits.Should().Be(capacity, "the first ConsumedCapacity, as DynamoDbBatch/DynamoDbTransactions assign it");
        context.ResponseMetadata!.RequestId.Should().Be(requestId);
        context.TableName.Should().BeNull("the static request-based methods do not set a table name");
        context.RawItem.Should().BeNull();
        context.RawItems.Should().BeNull();
        context.ItemCount.Should().BeNull();
    }

    // ----- ExecuteAsync of the four builders -----

    [Fact]
    public async Task BatchGetExecuteAsync_CurrentIsReadableAfterAwait()
    {
        StubBatchGet(2);
        await BatchGetOf(2).ExecuteAsync();
        CurrentShouldBe("BatchGetItem", 4.5, "batch-get");
    }

    [Fact]
    public async Task BatchWriteExecuteAsync_CurrentIsReadableAfterAwait()
    {
        _client.BatchWriteItemAsync(Arg.Any<BatchWriteItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new BatchWriteItemResponse
            {
                ConsumedCapacity = new List<ConsumedCapacity> { Capacity(6.5), Capacity(9) },
                ResponseMetadata = Metadata("batch-write")
            }));
        var batch = new BatchWriteBuilder().Add(new PutItemRequestBuilder<CtxConvSimple>(_client).ForTable("T").WithItem(Item("id1")));
        await batch.ExecuteAsync();
        CurrentShouldBe("BatchWriteItem", 6.5, "batch-write");
    }

    [Fact]
    public async Task TransactionWriteExecuteAsync_CurrentIsReadableAfterAwait()
    {
        _client.TransactWriteItemsAsync(Arg.Any<TransactWriteItemsRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TransactWriteItemsResponse
            {
                ConsumedCapacity = new List<ConsumedCapacity> { Capacity(7.5), Capacity(9) },
                ResponseMetadata = Metadata("tx-write")
            }));
        var transaction = new TransactionWriteBuilder().Add(new PutItemRequestBuilder<CtxConvSimple>(_client).ForTable("T").WithItem(Item("id1")));
        await transaction.ExecuteAsync();
        CurrentShouldBe("TransactWriteItems", 7.5, "tx-write");
    }

    [Fact]
    public async Task TransactionGetExecuteAsync_CurrentIsReadableAfterAwait()
    {
        StubTransactGet(2);
        await TransactionGetOf(2).ExecuteAsync();
        CurrentShouldBe("TransactGetItems", 5.5, "tx-get");
    }

    // ----- ExecuteAndMapAsync -----

    [Fact]
    public async Task BatchGetExecuteAndMapAsync_OneEntity_CurrentIsReadableAfterAwait()
    {
        StubBatchGet(1);
        var entity = await BatchGetOf(1).ExecuteAndMapAsync<CtxConvSimple>();
        entity.Should().NotBeNull();
        entity!.Name.Should().Be("n-id1");
        CurrentShouldBe("BatchGetItem", 4.5, "batch-get");
    }

    [Fact]
    public async Task BatchGetExecuteAndMapAsync_TwoEntities_CurrentIsReadableAfterAwait()
    {
        StubBatchGet(2);
        var (first, second) = await BatchGetOf(2).ExecuteAndMapAsync<CtxConvSimple, CtxConvSimple>();
        first!.Name.Should().Be("n-id1");
        second!.Name.Should().Be("n-id2");
        CurrentShouldBe("BatchGetItem", 4.5, "batch-get");
    }

    [Fact]
    public async Task BatchGetExecuteAndMapAsync_EightEntities_CurrentIsReadableAfterAwait()
    {
        StubBatchGet(8);
        var result = await BatchGetOf(8).ExecuteAndMapAsync<CtxConvSimple, CtxConvSimple, CtxConvSimple, CtxConvSimple, CtxConvSimple, CtxConvSimple, CtxConvSimple, CtxConvSimple>();
        result.Item8!.Name.Should().Be("n-id8");
        CurrentShouldBe("BatchGetItem", 4.5, "batch-get");
    }

    [Fact]
    public async Task TransactionGetExecuteAndMapAsync_OneEntity_CurrentIsReadableAfterAwait()
    {
        StubTransactGet(1);
        var entity = await TransactionGetOf(1).ExecuteAndMapAsync<CtxConvSimple>();
        entity!.Name.Should().Be("n-id1");
        CurrentShouldBe("TransactGetItems", 5.5, "tx-get");
    }

    [Fact]
    public async Task TransactionGetExecuteAndMapAsync_TwoEntities_CurrentIsReadableAfterAwait()
    {
        StubTransactGet(2);
        var (first, second) = await TransactionGetOf(2).ExecuteAndMapAsync<CtxConvSimple, CtxConvSimple>();
        first!.Name.Should().Be("n-id1");
        second!.Name.Should().Be("n-id2");
        CurrentShouldBe("TransactGetItems", 5.5, "tx-get");
    }

    [Fact]
    public async Task TransactionGetExecuteAndMapAsync_EightEntities_CurrentIsReadableAfterAwait()
    {
        StubTransactGet(8);
        var result = await TransactionGetOf(8).ExecuteAndMapAsync<CtxConvSimple, CtxConvSimple, CtxConvSimple, CtxConvSimple, CtxConvSimple, CtxConvSimple, CtxConvSimple, CtxConvSimple>();
        result.Item8!.Name.Should().Be("n-id8");
        CurrentShouldBe("TransactGetItems", 5.5, "tx-get");
    }

    // ----- the same shape as the request-based static methods -----

    [Fact]
    public async Task BuilderAndStaticRequestMethod_AssignTheSameFields()
    {
        StubBatchGet(1);
        await DynamoDbBatch.GetAsync(_client, new BatchGetItemRequest());
        var fromStatic = DynamoDbOperationContext.Current!;
        DynamoDbOperationContext.Clear();

        await BatchGetOf(1).ExecuteAsync();
        var fromBuilder = DynamoDbOperationContext.Current!;

        fromBuilder.OperationType.Should().Be(fromStatic.OperationType);
        fromBuilder.ConsumedCapacity!.CapacityUnits.Should().Be(fromStatic.ConsumedCapacity!.CapacityUnits);
        fromBuilder.ResponseMetadata!.RequestId.Should().Be(fromStatic.ResponseMetadata!.RequestId);
        fromBuilder.TableName.Should().Be(fromStatic.TableName);
        fromBuilder.RawItems.Should().BeNull();
        fromStatic.RawItems.Should().BeNull();
    }

    [Fact]
    public async Task ExecuteAsync_KeepsTheEncryptionContextId()
    {
        StubTransactGet(1);
        DynamoDbOperationContext.EncryptionContextId = "tenant-421";
        var before = DynamoDbOperationContext.Current;

        await TransactionGetOf(1).ExecuteAsync();

        DynamoDbOperationContext.Current.Should().NotBeSameAs(before).And.NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("TransactGetItems");
        DynamoDbOperationContext.Current.EncryptionContextId.Should().Be("tenant-421");
    }

    // ----- failures leave Current as the last completed operation (#420) -----

    [Fact]
    public async Task ExecuteAsync_WhenTheClientThrows_LeavesCurrentAsTheLastCompletedOperation()
    {
        StubBatchGet(1);
        await BatchGetOf(1).ExecuteAsync();
        var completed = DynamoDbOperationContext.Current;
        completed.Should().NotBeNull();
        _client.TransactGetItemsAsync(Arg.Any<TransactGetItemsRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<TransactGetItemsResponse>(new InvalidOperationException("boom")));

        var act = async () => await TransactionGetOf(1).ExecuteAsync();

        await act.Should().ThrowAsync<InvalidOperationException>();
        DynamoDbOperationContext.Current.Should().BeSameAs(completed);
    }

    [Fact]
    public async Task ExecuteAsync_WhenTheBatchIsEmpty_LeavesCurrentAsTheLastCompletedOperation()
    {
        StubBatchGet(1);
        await BatchGetOf(1).ExecuteAsync();
        var completed = DynamoDbOperationContext.Current;
        completed.Should().NotBeNull();

        var act = async () => await new BatchGetBuilder().WithClient(_client).ExecuteAsync();

        await act.Should().ThrowAsync<InvalidOperationException>();
        DynamoDbOperationContext.Current.Should().BeSameAs(completed);
    }

    [Fact]
    public async Task ExecuteAndMapAsync_WhenTheMappingFails_LeavesCurrentAsTheLastCompletedOperation()
    {
        StubTransactGet(1);
        await TransactionGetOf(1).ExecuteAsync();
        var completed = DynamoDbOperationContext.Current;
        completed.Should().NotBeNull();
        // Two get operations were requested but the response holds none: reading the second one fails
        _client.TransactGetItemsAsync(Arg.Any<TransactGetItemsRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new TransactGetItemsResponse { Responses = new List<ItemResponse>() }));

        var act = async () => await TransactionGetOf(2).ExecuteAndMapAsync<CtxConvSimple, CtxConvSimple>();

        await act.Should().ThrowAsync<Exception>();
        DynamoDbOperationContext.Current.Should().BeSameAs(completed);
    }
}
