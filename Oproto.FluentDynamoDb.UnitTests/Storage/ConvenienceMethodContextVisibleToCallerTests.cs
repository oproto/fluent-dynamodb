using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Storage;
namespace Oproto.FluentDynamoDb.UnitTests.Storage;

/// <summary>
/// Issue #421: the generated convenience methods (<c>table.Users.GetAsync(id)</c>, <c>PutAsync</c>, <c>DeleteAsync</c>,
/// <c>UpdateAsync</c>, their typed, constant-key and <see cref="KeyCondition"/> variants, the table-level shortcuts and
/// the pre-built request shortcuts) must leave <see cref="DynamoDbOperationContext.Current"/> readable by the caller
/// after the <c>await</c>, like the builder terminals (#418). Every test reads <c>Current</c> in the test method itself.
/// </summary>
[Collection("OperationContext")]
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
        _client.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new UpdateItemResponse { ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 2.5 } }));
        _client.DeleteItemAsync(Arg.Any<DeleteItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new DeleteItemResponse { ConsumedCapacity = new ConsumedCapacity { CapacityUnits = 3.5 } }));
        _client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new QueryResponse { Items = new List<Dictionary<string, AttributeValue>> { StoredItem }, Count = 1, ScannedCount = 4 }));
        _client.ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new ScanResponse { Items = new List<Dictionary<string, AttributeValue>> { StoredItem }, Count = 1, ScannedCount = 5 }));
        DynamoDbOperationContext.Clear();
    }
    private CtxConvSimpleTable Simple() => new(_client, "ctx-simple", options: null);
    private CtxConvCompositeTable Composite() => new(_client, "ctx-composite", options: null);
    private CtxConvComputedTable Computed() => new(_client, "ctx-computed", options: null);
    private CtxConvConstantTable Constant() => new(_client, "ctx-constant", options: null);
    private static void CurrentShouldBe(string operationType, string tableName, double capacity)
    {
        var context = DynamoDbOperationContext.Current;
        context.Should().NotBeNull("the convenience method must leave the context readable after the await");
        context!.OperationType.Should().Be(operationType);
        context.TableName.Should().Be(tableName);
        context.ConsumedCapacity!.CapacityUnits.Should().Be(capacity);
    }
    // ----- entity accessor, single partition key -----
    [Fact]
    public async Task AccessorGetAsync_CurrentIsReadableAfterAwait()
    {
        var entity = await Simple().CtxConvSimples.GetAsync("id1");
        entity.Should().NotBeNull();
        CurrentShouldBe("GetItem", "ctx-simple", 0.5);
        DynamoDbOperationContext.Current!.RawItem.Should().BeSameAs(StoredItem);
    }
    [Fact]
    public async Task AccessorPutAsync_CurrentIsReadableAfterAwait()
    {
        await Simple().CtxConvSimples.PutAsync(new CtxConvSimple { Pk = "id1", Name = "n1" });
        CurrentShouldBe("PutItem", "ctx-simple", 1.5);
    }
    [Fact]
    public async Task AccessorPutAsync_RawItemOverload_CurrentIsReadableAfterAwait()
    {
        await Simple().CtxConvSimples.PutAsync(StoredItem);
        CurrentShouldBe("PutItem", "ctx-simple", 1.5);
    }
    [Fact]
    public async Task AccessorPutAsync_KeyConditionVariant_CurrentIsReadableAfterAwait()
    {
        await Simple().CtxConvSimples.PutAsync(new CtxConvSimple { Pk = "id1", Name = "n1" }, KeyCondition.MustNotExist);
        CurrentShouldBe("PutItem", "ctx-simple", 1.5);
    }
    [Fact]
    public async Task AccessorDeleteAsync_KeyConditionVariant_CurrentIsReadableAfterAwait()
    {
        await Simple().CtxConvSimples.DeleteAsync("id1", KeyCondition.MustExist);
        CurrentShouldBe("DeleteItem", "ctx-simple", 3.5);
    }
    [Fact]
    public async Task AccessorUpdateAsync_CurrentIsReadableAfterAwait()
    {
        await Simple().CtxConvSimples.UpdateAsync("id1", u => u.Set(x => new CtxConvSimpleUpdateModel { Name = "x" }));
        CurrentShouldBe("UpdateItem", "ctx-simple", 2.5);
    }
    // ----- entity accessor, composite key -----
    [Fact]
    public async Task CompositeGetAsync_CurrentIsReadableAfterAwait()
    {
        await Composite().CtxConvComposites.GetAsync("p1", "s1");
        CurrentShouldBe("GetItem", "ctx-composite", 0.5);
    }
    [Fact]
    public async Task CompositeDeleteAsync_KeyConditionVariant_CurrentIsReadableAfterAwait()
    {
        await Composite().CtxConvComposites.DeleteAsync("p1", "s1", KeyCondition.MustExist);
        CurrentShouldBe("DeleteItem", "ctx-composite", 3.5);
    }
    [Fact]
    public async Task CompositeUpdateAsync_CurrentIsReadableAfterAwait()
    {
        await Composite().CtxConvComposites.UpdateAsync("p1", "s1", u => u.Set(x => new CtxConvCompositeUpdateModel { Name = "x" }));
        CurrentShouldBe("UpdateItem", "ctx-composite", 2.5);
    }
    // ----- typed computed-key variants -----
    [Fact]
    public async Task TypedComputedKeyGetAsync_CurrentIsReadableAfterAwait()
    {
        await Computed().CtxConvComputeds.GetAsync(2024, 12, 25, "sk1");
        CurrentShouldBe("GetItem", "ctx-computed", 0.5);
    }
    [Fact]
    public async Task TypedComputedKeyDeleteAsync_KeyConditionVariant_CurrentIsReadableAfterAwait()
    {
        await Computed().CtxConvComputeds.DeleteAsync(2024, 12, 25, "sk1", KeyCondition.MustExist);
        CurrentShouldBe("DeleteItem", "ctx-computed", 3.5);
    }
    // ----- constant-key variants -----
    [Fact]
    public async Task ConstantKeyGetAsync_CurrentIsReadableAfterAwait()
    {
        await Constant().CtxConvConstants.GetAsync();
        CurrentShouldBe("GetItem", "ctx-constant", 0.5);
    }
    [Fact]
    public async Task ConstantKeyDeleteAsync_CurrentIsReadableAfterAwait()
    {
        await Constant().CtxConvConstants.DeleteAsync(KeyCondition.MustExist);
        CurrentShouldBe("DeleteItem", "ctx-constant", 3.5);
    }
    [Fact]
    public async Task ConstantKeyUpdateAsync_CurrentIsReadableAfterAwait()
    {
        await Constant().CtxConvConstants.UpdateAsync(u => u.Set(x => new CtxConvConstantUpdateModel { Name = "x" }));
        CurrentShouldBe("UpdateItem", "ctx-constant", 2.5);
    }
    // ----- table-level shortcuts -----
    [Fact]
    public async Task TableLevelGetAsync_CurrentIsReadableAfterAwait()
    {
        await Simple().GetAsync("id1");
        CurrentShouldBe("GetItem", "ctx-simple", 0.5);
    }
    [Fact]
    public async Task TableLevelPutAsync_CurrentIsReadableAfterAwait()
    {
        await Simple().PutAsync(new CtxConvSimple { Pk = "id1", Name = "n1" });
        CurrentShouldBe("PutItem", "ctx-simple", 1.5);
    }
    [Fact]
    public async Task TableLevelDeleteAsync_CurrentIsReadableAfterAwait()
    {
        await Simple().DeleteAsync("id1", KeyCondition.MustExist);
        CurrentShouldBe("DeleteItem", "ctx-simple", 3.5);
    }
    [Fact]
    public async Task TableLevelTypedComputedKeyGetAsync_CurrentIsReadableAfterAwait()
    {
        await Computed().GetAsync(2024, 12, 25, "sk1");
        CurrentShouldBe("GetItem", "ctx-computed", 0.5);
    }
    // ----- generated table class: generic and pre-built request shortcuts -----
    [Fact]
    public async Task GeneratedTableGenericPutAsync_CurrentIsReadableAfterAwait()
    {
        await Simple().PutAsync<CtxConvSimple>(new CtxConvSimple { Pk = "id1", Name = "n1" });
        CurrentShouldBe("PutItem", "ctx-simple", 1.5);
    }
    [Fact]
    public async Task GeneratedTableGenericPutAsync_RawItemOverload_CurrentIsReadableAfterAwait()
    {
        await Simple().PutAsync<CtxConvSimple>(StoredItem);
        CurrentShouldBe("PutItem", "ctx-simple", 1.5);
    }
    [Fact]
    public async Task GeneratedTablePrebuiltRequestShortcuts_CurrentIsReadableAfterAwait()
    {
        var table = Simple();
        var key = new Dictionary<string, AttributeValue> { ["pk"] = new AttributeValue { S = "id1" } };
        await table.GetAsync<CtxConvSimple>(new GetItemRequest { TableName = "ctx-simple", Key = key });
        CurrentShouldBe("GetItem", "ctx-simple", 0.5);
        DynamoDbOperationContext.Clear();
        await table.PutAsync<CtxConvSimple>(new PutItemRequest { TableName = "ctx-simple", Item = StoredItem });
        CurrentShouldBe("PutItem", "ctx-simple", 1.5);
        DynamoDbOperationContext.Clear();
        await table.UpdateAsync<CtxConvSimple>(new UpdateItemRequest { TableName = "ctx-simple", Key = key, UpdateExpression = "SET #n = :n" });
        CurrentShouldBe("UpdateItem", "ctx-simple", 2.5);
        DynamoDbOperationContext.Clear();
        await table.DeleteAsync<CtxConvSimple>(new DeleteItemRequest { TableName = "ctx-simple", Key = key });
        CurrentShouldBe("DeleteItem", "ctx-simple", 3.5);
        DynamoDbOperationContext.Clear();
        var queried = await table.QueryAsync<CtxConvSimple>(new QueryRequest { TableName = "ctx-simple", KeyConditionExpression = "pk = :pk" });
        queried.Should().ContainSingle();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("Query");
        DynamoDbOperationContext.Current.RawItems.Should().ContainSingle().Which.Should().BeSameAs(StoredItem);
        DynamoDbOperationContext.Clear();
        var scanned = await table.ScanAsync<CtxConvSimple>(new ScanRequest { TableName = "ctx-simple" });
        scanned.Should().ContainSingle();
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("Scan");
    }
    // ----- hand-written wrappers in the library -----
    [Fact]
    public async Task GenericTableShortcuts_CurrentIsReadableAfterAwait()
    {
        var table = new GenericTable(_client, "ctx-simple");
        var key = new Dictionary<string, AttributeValue> { ["pk"] = new AttributeValue { S = "id1" } };
        await table.GetAsync<CtxConvSimple>(new GetItemRequest { TableName = "ctx-simple", Key = key });
        CurrentShouldBe("GetItem", "ctx-simple", 0.5);
        DynamoDbOperationContext.Clear();
        await table.PutAsync(new CtxConvSimple { Pk = "id1", Name = "n1" });
        CurrentShouldBe("PutItem", "ctx-simple", 1.5);
        DynamoDbOperationContext.Clear();
        await table.PutAsync<CtxConvSimple>(new PutItemRequest { TableName = "ctx-simple", Item = StoredItem });
        CurrentShouldBe("PutItem", "ctx-simple", 1.5);
        DynamoDbOperationContext.Clear();
        await table.UpdateAsync<CtxConvSimple>(new UpdateItemRequest { TableName = "ctx-simple", Key = key, UpdateExpression = "SET #n = :n" });
        CurrentShouldBe("UpdateItem", "ctx-simple", 2.5);
        DynamoDbOperationContext.Clear();
        await table.DeleteAsync<CtxConvSimple>(new DeleteItemRequest { TableName = "ctx-simple", Key = key });
        CurrentShouldBe("DeleteItem", "ctx-simple", 3.5);
        DynamoDbOperationContext.Clear();
        await table.QueryAsync<CtxConvSimple>(new QueryRequest { TableName = "ctx-simple", KeyConditionExpression = "pk = :pk" });
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("Query");
        DynamoDbOperationContext.Clear();
        await table.ScanAsync<CtxConvSimple>(new ScanRequest { TableName = "ctx-simple" });
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("Scan");
    }
    [Fact]
    public async Task DynamicTableQueryAndScanShortcuts_CurrentIsReadableAfterAwait()
    {
        var table = new DynamicTable(_client, "ctx-dynamic");
        await table.QueryAsync(new QueryRequest { TableName = "ctx-dynamic", KeyConditionExpression = "pk = :pk" });
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("Query");
        DynamoDbOperationContext.Current.TableName.Should().Be("ctx-dynamic");
        DynamoDbOperationContext.Clear();
        await table.ScanAsync(new ScanRequest { TableName = "ctx-dynamic" });
        DynamoDbOperationContext.Current.Should().NotBeNull();
        DynamoDbOperationContext.Current!.OperationType.Should().Be("Scan");
    }
    // ----- what the caller sees besides the result -----
    [Fact]
    public async Task ConvenienceMethod_KeepsTheEncryptionContextIdOfTheCaller()
    {
        DynamoDbOperationContext.EncryptionContextId = "tenant-421";
        await Simple().CtxConvSimples.GetAsync("id1");
        DynamoDbOperationContext.Current!.OperationType.Should().Be("GetItem");
        DynamoDbOperationContext.EncryptionContextId.Should().Be("tenant-421");
    }
    [Fact]
    public async Task ConvenienceMethod_ReturnsTheEntityAndSendsTheSameRequest()
    {
        GetItemRequest? sent = null;
        _client.GetItemAsync(Arg.Any<GetItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => { sent = call.Arg<GetItemRequest>(); return Task.FromResult(new GetItemResponse { Item = StoredItem }); });
        var entity = await Simple().CtxConvSimples.GetAsync("id1");
        entity.Should().NotBeNull();
        entity!.Pk.Should().Be("id1");
        entity.Name.Should().Be("n1");
        sent.Should().NotBeNull();
        sent!.TableName.Should().Be("ctx-simple");
        sent.Key["pk"].S.Should().Be("id1");
    }
    // ----- failures -----
    [Fact]
    public async Task ConvenienceMethod_WhenTheTerminalThrows_LeavesCurrentAsTheLastCompletedOperation()
    {
        // A builder terminal completes the operation that Current must keep
        await Simple().CtxConvSimples.Get("id1").GetItemAsync();
        var completed = DynamoDbOperationContext.Current;
        completed.Should().NotBeNull();
        _client.PutItemAsync(Arg.Any<PutItemRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<PutItemResponse>(new InvalidOperationException("boom")));
        var act = async () => await Simple().CtxConvSimples.PutAsync(new CtxConvSimple { Pk = "id1", Name = "n1" });
        await act.Should().ThrowAsync<Exception>();
        DynamoDbOperationContext.Current.Should().BeSameAs(completed);
    }
    [Fact]
    public async Task ConvenienceMethod_WhenTheArgumentsAreRejectedBeforeTheTerminal_ReturnsAFaultedTaskAndLeavesCurrentUnchanged()
    {
        // A builder terminal completes the operation that Current must keep
        await Simple().CtxConvSimples.Get("id1").GetItemAsync();
        var completed = DynamoDbOperationContext.Current;
        completed.Should().NotBeNull();
        // The key action runs while the builder is configured, before the terminal starts
        // The call itself must not throw: an async convenience method reports a failure through its task
        Task task = Simple().CtxConvSimples.UpdateAsync("id1", _ => throw new ArgumentException("rejected"));
        var act = async () => await task;
        (await act.Should().ThrowAsync<ArgumentException>()).WithMessage("rejected");
        DynamoDbOperationContext.Current.Should().BeSameAs(completed);
        await _client.DidNotReceive().UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>());
    }

    // A configure callback that throws OperationCanceledException: the old async method returned a canceled task
    // (the async state machine maps OperationCanceledException to Canceled), and it must still be canceled.
    public static IEnumerable<object[]> CancellingUpdateCalls()
    {
        yield return new object[] { "accessor" };
        yield return new object[] { "composite" };
        yield return new object[] { "constant" };
    }

    private Task StartUpdateWhoseCallbackIsCancelled(string shape, OperationCanceledException cancellation)
    {
        switch (shape)
        {
            case "accessor":
                return Simple().CtxConvSimples.UpdateAsync("id1", _ => throw cancellation);
            case "composite":
                return Composite().CtxConvComposites.UpdateAsync("p1", "s1", _ => throw cancellation);
            default:
                return Constant().CtxConvConstants.UpdateAsync(_ => throw cancellation);
        }
    }

    [Theory]
    [MemberData(nameof(CancellingUpdateCalls))]
    public async Task ConvenienceMethod_WhenTheConfigureCallbackIsCancelled_ReturnsACanceledTaskAndLeavesCurrentUnchanged(string shape)
    {
        // A builder terminal completes the operation that Current must keep
        await Simple().CtxConvSimples.Get("id1").GetItemAsync();
        var completed = DynamoDbOperationContext.Current;
        completed.Should().NotBeNull();

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var cancellation = new OperationCanceledException("cancelled by the callback", cts.Token);

        var task = StartUpdateWhoseCallbackIsCancelled(shape, cancellation);

        task.IsCanceled.Should().BeTrue("a cancellation is reported as a canceled task, not a faulted one");
        task.IsFaulted.Should().BeFalse();
        var act = async () => await task;
        (await act.Should().ThrowAsync<OperationCanceledException>()).Which.Should().BeSameAs(cancellation);
        DynamoDbOperationContext.Current.Should().BeSameAs(completed);
        await _client.DidNotReceive().UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ConvenienceMethod_WhenTheConfigureCallbackIsCancelledWithoutAToken_ReturnsACanceledTask()
    {
        // new OperationCanceledException() carries CancellationToken.None: Task.FromCanceled would reject it
        var cancellation = new OperationCanceledException();

        var task = StartUpdateWhoseCallbackIsCancelled("accessor", cancellation);

        task.IsCanceled.Should().BeTrue();
        var act = async () => await task;
        (await act.Should().ThrowAsync<OperationCanceledException>()).Which.Should().BeSameAs(cancellation);
    }
}
public partial class CtxConvSimpleTable;
[DynamoDbTable(typeof(CtxConvSimpleTable))]
public partial class CtxConvSimple
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("label")] public string Name { get; set; } = string.Empty;
}
public partial class CtxConvCompositeTable;
[DynamoDbTable(typeof(CtxConvCompositeTable))]
public partial class CtxConvComposite
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("label")] public string Name { get; set; } = string.Empty;
}
public partial class CtxConvComputedTable;
[DynamoDbTable(typeof(CtxConvComputedTable))]
public partial class CtxConvComputed
{
    [PartitionKey] [DynamoDbAttribute("pk")] [Computed("Year", "Month", "Day", Separator = "#")]
    public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [Extracted("Pk", 0)] public int Year { get; set; }
    [Extracted("Pk", 1)] public int Month { get; set; }
    [Extracted("Pk", 2)] public int Day { get; set; }
    [DynamoDbAttribute("label")] public string Name { get; set; } = string.Empty;
}
public partial class CtxConvConstantTable;
[DynamoDbTable(typeof(CtxConvConstantTable))]
public partial class CtxConvConstant
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; } = "CTX_CONFIG";
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; } = "SETTINGS";
    [DynamoDbAttribute("label")] public string Name { get; set; } = string.Empty;
}
