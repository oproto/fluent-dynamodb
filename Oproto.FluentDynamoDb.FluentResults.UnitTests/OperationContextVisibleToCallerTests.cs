using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.FluentResults.UnitTests;

/// <summary>
/// Issue #418: the FluentResults terminals call the builder terminals, so the operation context that those fill must be
/// readable by the caller after the <c>await</c> of the <c>...AsyncResult()</c> call.
/// </summary>
public class OperationContextVisibleToCallerTests
{
    private static readonly Dictionary<string, AttributeValue> StoredItem = new()
    {
        ["pk"] = new AttributeValue { S = "id1" },
        ["name"] = new AttributeValue { S = "n1" }
    };

    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();

    [Fact]
    public async Task GetItemAsyncResultCurrentIsReadableAfterAwait()
    {
        _client.GetItemAsync(Arg.Any<GetItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GetItemResponse { Item = StoredItem }));
        DynamoDbOperationContext.Clear();

        var result = await new GetItemRequestBuilder<TestEntity>(_client).ForTable("T1").WithKey("pk", "id1").GetItemAsyncResult();

        result.IsSuccess.Should().BeTrue();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("GetItem");
        DynamoDbOperationContext.Current.RawItem.Should().BeSameAs(StoredItem);
    }

    [Fact]
    public async Task QueryToListAsyncResultCurrentIsReadableAfterAwait()
    {
        _client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new QueryResponse
            {
                Items = new List<Dictionary<string, AttributeValue>> { StoredItem },
                Count = 1
            }));
        DynamoDbOperationContext.Clear();

        var result = await new QueryRequestBuilder<TestEntity>(_client).ForTable("T2").ToListAsyncResult();

        result.IsSuccess.Should().BeTrue();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("Query");
        DynamoDbOperationContext.Current.RawItems.Should().ContainSingle().Which.Should().BeSameAs(StoredItem);
    }

    [Fact]
    public async Task QueryToCompositeEntityAsyncResultCurrentIsReadableAfterAwait()
    {
        _client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new QueryResponse
            {
                Items = new List<Dictionary<string, AttributeValue>> { StoredItem },
                Count = 1
            }));
        DynamoDbOperationContext.Clear();

        var result = await new QueryRequestBuilder<TestEntity>(_client).ForTable("T2").ToCompositeEntityAsyncResult();

        result.IsSuccess.Should().BeTrue();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.RawItems.Should().ContainSingle().Which.Should().BeSameAs(StoredItem);
    }

    [Fact]
    public async Task ScanToListAsyncResultCurrentIsReadableAfterAwait()
    {
        _client.ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ScanResponse
            {
                Items = new List<Dictionary<string, AttributeValue>> { StoredItem },
                Count = 1,
                ScannedCount = 7
            }));
        DynamoDbOperationContext.Clear();

        var result = await new ScanRequestBuilder<TestEntity>(_client).ForTable("T3").ToListAsyncResult();

        result.IsSuccess.Should().BeTrue();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("Scan");
        DynamoDbOperationContext.Current.ScannedCount.Should().Be(7);
    }

    [Fact]
    public async Task PutAsyncResultCurrentIsReadableAfterAwait()
    {
        _client.PutItemAsync(Arg.Any<PutItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new PutItemResponse { Attributes = StoredItem }));
        DynamoDbOperationContext.Clear();

        var result = await new PutItemRequestBuilder<TestEntity>(_client).ForTable("T4")
            .WithItem(new TestEntity { Id = "id1", Name = "n1" }).PutAsyncResult();

        result.IsSuccess.Should().BeTrue();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("PutItem");
        DynamoDbOperationContext.Current.PreOperationValues.Should().BeSameAs(StoredItem);
    }

    [Fact]
    public async Task UpdateAsyncResultCurrentIsReadableAfterAwait()
    {
        _client.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new UpdateItemResponse { Attributes = StoredItem }));
        DynamoDbOperationContext.Clear();

        var result = await new UpdateItemRequestBuilder<TestEntity>(_client).ForTable("T5").WithKey("pk", "id1")
            .Set("SET #name = :name").ReturnAllNewValues().UpdateAsyncResult();

        result.IsSuccess.Should().BeTrue();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("UpdateItem");
        DynamoDbOperationContext.Current.PostOperationValues.Should().BeSameAs(StoredItem);
    }

    [Fact]
    public async Task DeleteAsyncResultCurrentIsReadableAfterAwait()
    {
        _client.DeleteItemAsync(Arg.Any<DeleteItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new DeleteItemResponse { Attributes = StoredItem }));
        DynamoDbOperationContext.Clear();

        var result = await new DeleteItemRequestBuilder<TestEntity>(_client).ForTable("T6").WithKey("pk", "id1")
            .ReturnAllOldValues().DeleteAsyncResult();

        result.IsSuccess.Should().BeTrue();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("DeleteItem");
        DynamoDbOperationContext.Current.PreOperationValues.Should().BeSameAs(StoredItem);
    }

    [Fact]
    public async Task PartiQLToListAsyncResultCurrentIsReadableAfterAwait()
    {
        _client.ExecuteStatementAsync(Arg.Any<ExecuteStatementRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ExecuteStatementResponse { Items = new List<Dictionary<string, AttributeValue>> { StoredItem } }));
        DynamoDbOperationContext.Clear();

        var result = await new PartiQLRequestBuilder<TestEntity>(_client).WithStatement("SELECT * FROM T").ToListAsyncResult();

        result.IsSuccess.Should().BeTrue();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("PartiQL");
        DynamoDbOperationContext.Current.RawItems.Should().ContainSingle().Which.Should().BeSameAs(StoredItem);
    }

    [Fact]
    public async Task PartiQLExecuteAsyncResultCurrentIsReadableAfterAwait()
    {
        _client.ExecuteStatementAsync(Arg.Any<ExecuteStatementRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ExecuteStatementResponse { ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 2 } }));
        DynamoDbOperationContext.Clear();

        var result = await new PartiQLRequestBuilder<TestEntity>(_client).WithStatement("DELETE FROM T WHERE pk = 'x'").ExecuteAsyncResult();

        result.IsSuccess.Should().BeTrue();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("PartiQL");
        DynamoDbOperationContext.Current.ConsumedCapacity!.CapacityUnits.Should().Be(2);
    }

    [Fact]
    public async Task BatchPartiQLExecuteAsyncResultCurrentIsReadableAfterAwait()
    {
        _client.BatchExecuteStatementAsync(Arg.Any<BatchExecuteStatementRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new BatchExecuteStatementResponse
            {
                Responses = new List<BatchStatementResponse> { new() { Item = StoredItem } },
                ConsumedCapacity = new List<ConsumedCapacity> { new() { CapacityUnits = 3 } }
            }));
        DynamoDbOperationContext.Clear();

        var result = await DynamoDbBatch.PartiQL
            .Add(new PartiQLRequestBuilder<TestEntity>(_client).WithStatement("SELECT * FROM T"))
            .ExecuteAsyncResult();

        result.IsSuccess.Should().BeTrue();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("BatchPartiQL");
        DynamoDbOperationContext.Current.ConsumedCapacity!.CapacityUnits.Should().Be(3);
    }

    [Fact]
    public async Task AFailedAsyncResultLeavesTheLastCompletedContextInPlace()
    {
        _client.GetItemAsync(Arg.Any<GetItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GetItemResponse { Item = StoredItem }));
        await new GetItemRequestBuilder<TestEntity>(_client).ForTable("T1").WithKey("pk", "id1").GetItemAsyncResult();
        var completed = DynamoDbOperationContext.Current;
        _client.GetItemAsync(Arg.Any<GetItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<GetItemResponse>(new InvalidOperationException("boom")));

        var result = await new GetItemRequestBuilder<TestEntity>(_client).ForTable("T1").WithKey("pk", "id2").GetItemAsyncResult();

        result.IsFailed.Should().BeTrue();
        DynamoDbOperationContext.Current.Should().BeSameAs(completed);
    }

    [Fact]
    public async Task APartiQLToListAsyncResultOnANullBuilderReturnsAFailedResult()
    {
        var result = await ((PartiQLRequestBuilder<TestEntity>)null!).ToListAsyncResult();

        result.IsFailed.Should().BeTrue();
    }

    [Fact]
    public async Task APartiQLExecuteAsyncResultOnANullBuilderReturnsAFailedResult()
    {
        var result = await ((PartiQLRequestBuilder<TestEntity>)null!).ExecuteAsyncResult();

        result.IsFailed.Should().BeTrue();
    }

    [Fact]
    public async Task ABatchPartiQLExecuteAsyncResultOnANullBuilderReturnsAFailedResult()
    {
        var result = await ((BatchPartiQLBuilder)null!).ExecuteAsyncResult();

        result.IsFailed.Should().BeTrue();
    }
}
