using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.FluentResults;
namespace Oproto.FluentDynamoDb.FluentResults.UnitTests;

/// <summary>
/// Issue #421: the generated FluentResults convenience methods (<c>table.Users.GetAsyncResult(id)</c>,
/// <c>PutAsyncResult</c>, <c>DeleteAsyncResult</c>, <c>QueryAsyncResult</c>, their typed and
/// <see cref="KeyCondition"/> variants and the table-level shortcuts) must leave
/// <see cref="DynamoDbOperationContext.Current"/> readable by the caller after the <c>await</c>.
/// </summary>
public class ConvenienceMethodContextVisibleToCallerTests
{
    private static readonly Dictionary<string, AttributeValue> StoredItem = new()
    {
        ["pk"] = new AttributeValue { S = "id1" },
        ["label"] = new AttributeValue { S = "n1" }
    };
    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();
    public ConvenienceMethodContextVisibleToCallerTests()
    {
        _client.GetItemAsync(Arg.Any<GetItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new GetItemResponse { Item = StoredItem, ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 0.5 } }));
        _client.PutItemAsync(Arg.Any<PutItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new PutItemResponse { ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 1.5 } }));
        _client.DeleteItemAsync(Arg.Any<DeleteItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new DeleteItemResponse { ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 3.5 } }));
        _client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new QueryResponse { Items = new List<Dictionary<string, AttributeValue>> { StoredItem }, Count = 1 }));
        DynamoDbOperationContext.Clear();
    }
    private CtxFrTable Table() => new(_client, "ctx-fr", options: null);
    private CtxFrComputedTable ComputedTable() => new(_client, "ctx-fr-computed", options: null);
    private static void CurrentShouldBe(string operationType, string tableName, double capacity)
    {
        var context = DynamoDbOperationContext.Current;
        context.Should().NotBeNull("the convenience method must leave the context readable after the await");
        context!.OperationType.Should().Be(operationType);
        context.TableName.Should().Be(tableName);
        context.ConsumedCapacity!.CapacityUnits.Should().Be(capacity);
    }
    [Fact]
    public async Task AccessorGetAsyncResult_CurrentIsReadableAfterAwait()
    {
        var result = await Table().CtxFrs.GetAsyncResult("id1");
        result.IsSuccess.Should().BeTrue();
        CurrentShouldBe("GetItem", "ctx-fr", 0.5);
    }
    [Fact]
    public async Task AccessorPutAsyncResult_KeyConditionVariant_CurrentIsReadableAfterAwait()
    {
        var result = await Table().CtxFrs.PutAsyncResult(new CtxFr { Pk = "id1", Name = "n1" }, KeyCondition.MustNotExist);
        result.IsSuccess.Should().BeTrue();
        CurrentShouldBe("PutItem", "ctx-fr", 1.5);
    }
    [Fact]
    public async Task AccessorDeleteAsyncResult_KeyConditionVariant_CurrentIsReadableAfterAwait()
    {
        var result = await Table().CtxFrs.DeleteAsyncResult("id1", KeyCondition.MustExist);
        result.IsSuccess.Should().BeTrue();
        CurrentShouldBe("DeleteItem", "ctx-fr", 3.5);
    }
    [Fact]
    public async Task AccessorQueryAsyncResult_CurrentIsReadableAfterAwait()
    {
        var result = await Table().CtxFrs.QueryAsyncResult(x => x.Pk == "id1");
        result.IsSuccess.Should().BeTrue();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("Query");
        DynamoDbOperationContext.Current.RawItems.Should().ContainSingle().Which.Should().BeSameAs(StoredItem);
    }
    [Fact]
    public async Task TypedComputedKeyGetAsyncResult_CurrentIsReadableAfterAwait()
    {
        var result = await ComputedTable().CtxFrComputeds.GetAsyncResult(2024, 12, 25, "sk1");
        result.IsSuccess.Should().BeTrue();
        CurrentShouldBe("GetItem", "ctx-fr-computed", 0.5);
    }
    [Fact]
    public async Task TypedComputedKeyDeleteAsyncResult_CurrentIsReadableAfterAwait()
    {
        var result = await ComputedTable().CtxFrComputeds.DeleteAsyncResult(2024, 12, 25, "sk1", KeyCondition.MustExist);
        result.IsSuccess.Should().BeTrue();
        CurrentShouldBe("DeleteItem", "ctx-fr-computed", 3.5);
    }
    [Fact]
    public async Task TableLevelGetAsyncResult_CurrentIsReadableAfterAwait()
    {
        var result = await Table().GetAsyncResult("id1");
        result.IsSuccess.Should().BeTrue();
        CurrentShouldBe("GetItem", "ctx-fr", 0.5);
    }
    [Fact]
    public async Task TableLevelTypedComputedKeyGetAsyncResult_CurrentIsReadableAfterAwait()
    {
        var result = await ComputedTable().GetAsyncResult(2024, 12, 25, "sk1");
        result.IsSuccess.Should().BeTrue();
        CurrentShouldBe("GetItem", "ctx-fr-computed", 0.5);
    }
    [Fact]
    public async Task AccessorGetAsyncResult_WhenTheTerminalFails_ReturnsAFailedResultAndLeavesCurrentUnchanged()
    {
        (await Table().CtxFrs.GetAsyncResult("id1")).IsSuccess.Should().BeTrue();
        var completed = DynamoDbOperationContext.Current;
        completed.Should().NotBeNull();
        _client.GetItemAsync(Arg.Any<GetItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<GetItemResponse>(new InvalidOperationException("boom")));
        var result = await Table().CtxFrs.GetAsyncResult("id1");
        result.IsFailed.Should().BeTrue();
        DynamoDbOperationContext.Current.Should().BeSameAs(completed);
    }
}
public partial class CtxFrTable;
[DynamoDbTable(typeof(CtxFrTable))]
[UseFluentResults(HideGeneratedAsyncMethods = false)]
public partial class CtxFr
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("label")] public string Name { get; set; } = string.Empty;
}
public partial class CtxFrComputedTable;
[DynamoDbTable(typeof(CtxFrComputedTable))]
[UseFluentResults(HideGeneratedAsyncMethods = false)]
public partial class CtxFrComputed
{
    [PartitionKey] [DynamoDbAttribute("pk")] [Computed("Year", "Month", "Day", Separator = "#")]
    public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [Extracted("Pk", 0)] public int Year { get; set; }
    [Extracted("Pk", 1)] public int Month { get; set; }
    [Extracted("Pk", 2)] public int Day { get; set; }
}
