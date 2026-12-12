using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Storage;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;

/// <summary>
/// The writers that do not go through the generated mapper (specification, 5.5): the request that reaches the SDK is the
/// caller's request, with no index attribute added, changed or removed, so the library does not claim to maintain an index
/// that it cannot see. The writers that hold no entity (W11, W12, W23, W24, W25) hand the SDK exception to the caller as it is.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexBypassTests : BlindIndexWriteTestBase
{
    private static readonly string Tag = Stored("V01")!;

    private static Dictionary<string, AttributeValue> Raw(bool withIndex) => withIndex
        ? new() { ["pk"] = new() { S = "p1" }, ["ssn"] = new() { S = "plain" }, ["ssn_idx"] = new() { S = "caller-written" } }
        : new() { ["pk"] = new() { S = "p1" }, ["ssn"] = new() { S = "plain" } };

    private static string Snapshot(Dictionary<string, AttributeValue> item) =>
        string.Join("|", item.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}={kv.Value.S}"));

    // ----- W9: a raw item -----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task W9_WithItemOfADictionary_SendsTheCallersItemUnchanged(bool withIndex)
    {
        var raw = Raw(withIndex);
        var before = Snapshot(raw);
        var table = new BiPlainTable(Client, "t", Options());

        await table.BiPlains.Put().WithItem(raw).PutAsync();

        Puts.Single().Item.Should().BeSameAs(raw);
        Snapshot(raw).Should().Be(before);
        Encryptor.EncryptedFields.Should().BeEmpty("the raw item is not encrypted either");
    }

    [Fact]
    public async Task W9_WithItemAndAMapper_SendsTheMappersResultUnchanged()
    {
        var table = new BiPlainTable(Client, "t", Options());
        var mapped = Raw(false);

        await table.BiPlains.Put().WithItem(new BiPlain { Pk = "p1", Ssn = Ssn }, _ => mapped).PutAsync();

        Puts.Single().Item.Should().BeSameAs(mapped);
        mapped.Should().NotContainKey("ssn_idx");
    }

    // ----- W21: a prebuilt PutItemRequest -----

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task W21_WithRequestOfAPutItemRequest_SendsTheCallersRequestUnchanged(bool withIndex)
    {
        var request = new PutItemRequest { TableName = "t", Item = Raw(withIndex) };
        var before = Snapshot(request.Item);
        var table = new BiPlainTable(Client, "t", Options());

        await table.BiPlains.Put().WithRequest(request).PutAsync();

        Puts.Single().Should().BeSameAs(request);
        Snapshot(request.Item).Should().Be(before);
        request.ConditionExpression.Should().BeNull();
    }

    // ----- W22: a prebuilt UpdateItemRequest -----

    [Fact]
    public async Task W22_WithRequestOfAnUpdateItemRequest_SendsTheCallersRequestUnchanged()
    {
        var updates = new List<UpdateItemRequest>();
        Client.UpdateItemAsync(Arg.Do<UpdateItemRequest>(updates.Add), Arg.Any<CancellationToken>()).Returns(new UpdateItemResponse());
        var request = new UpdateItemRequest
        {
            TableName = "t",
            Key = new() { ["pk"] = new() { S = "p1" } },
            UpdateExpression = "SET #s = :s",
            ExpressionAttributeNames = new() { ["#s"] = "ssn" },
            ExpressionAttributeValues = new() { [":s"] = new() { S = "plain" } },
        };
        var table = new BiPlainTable(Client, "t", Options());

        await table.BiPlains.Update("p1").WithRequest(request).ToDynamoDbResponseAsync();

        updates.Single().Should().BeSameAs(request);
        request.UpdateExpression.Should().Be("SET #s = :s");
        request.ExpressionAttributeNames.Keys.Should().BeEquivalentTo("#s");
        request.ExpressionAttributeValues.Keys.Should().BeEquivalentTo(":s");
    }

    // ----- W5 (the update path of a later release): an update of the source does not touch the index -----

    [Fact]
    public async Task AnUpdateThatSetsTheSource_DoesNotWriteOrRemoveTheIndexAttribute_UntilTheUpdatePathMaintainsIt()
    {
        var updates = new List<UpdateItemRequest>();
        Client.UpdateItemAsync(Arg.Do<UpdateItemRequest>(updates.Add), Arg.Any<CancellationToken>()).Returns(new UpdateItemResponse());
        var table = new BiPlainTable(Client, "t", Options());

        await table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn }).UpdateAsync();

        var request = updates.Single();
        request.ExpressionAttributeNames.Values.Should().BeEquivalentTo("ssn");
        request.UpdateExpression.Should().NotContain("ssn_idx");
        request.UpdateExpression.Should().NotContain("REMOVE");
    }

    // ----- W23, W24: the static raw writers hold no entity -----

    [Fact]
    public async Task W23_ARawBatchRequest_IsSentUnchanged_AndAFailureReachesTheCallerAsItIs()
    {
        var request = new BatchWriteItemRequest
        {
            RequestItems = new() { ["t"] = new() { new WriteRequest { PutRequest = new PutRequest { Item = Raw(false) } } } },
        };
        await DynamoDbBatch.WriteAsync(Client, request);
        Batches.Single().Should().BeSameAs(request);
        request.RequestItems["t"][0].PutRequest.Item.Should().NotContainKey("ssn_idx");

        var failure = new ConditionalCheckFailedException($"echo {Tag}") { Item = Raw(true) };
        Client.BatchWriteItemAsync(Arg.Any<BatchWriteItemRequest>(), Arg.Any<CancellationToken>()).Returns<BatchWriteItemResponse>(_ => throw failure);

        var caught = await Assert.ThrowsAsync<ConditionalCheckFailedException>(() => DynamoDbBatch.WriteAsync(Client, request));

        caught.Should().BeSameAs(failure);
        caught.Item.Should().ContainKey("ssn_idx", "the writer holds no entity, so nothing is redacted (5.11, group c)");
    }

    [Fact]
    public async Task W24_ARawTransactionRequest_IsSentUnchanged_AndAFailureReachesTheCallerAsItIs()
    {
        var request = new TransactWriteItemsRequest
        {
            TransactItems = new() { new TransactWriteItem { Put = new Put { TableName = "t", Item = Raw(false) } } },
        };
        await DynamoDbTransactions.WriteAsync(Client, request);
        Transactions.Single().Should().BeSameAs(request);
        request.TransactItems[0].Put.Item.Should().NotContainKey("ssn_idx");

        var failure = new TransactionCanceledException("cancelled")
        {
            CancellationReasons = new() { new CancellationReason { Code = "ConditionalCheckFailed", Item = Raw(true) } },
        };
        Client.TransactWriteItemsAsync(Arg.Any<TransactWriteItemsRequest>(), Arg.Any<CancellationToken>()).Returns<TransactWriteItemsResponse>(_ => throw failure);

        var caught = await Assert.ThrowsAsync<TransactionCanceledException>(() => DynamoDbTransactions.WriteAsync(Client, request));

        caught.Should().BeSameAs(failure);
        caught.CancellationReasons[0].Item.Should().ContainKey("ssn_idx");
    }

    // ----- W11, W12, W25: PartiQL and the dynamic table hold no entity -----

    [Fact]
    public async Task W11_PartiQL_PassesTheSdkExceptionAsItIs()
    {
        var failure = new ConditionalCheckFailedException($"echo {Tag}") { Item = Raw(true) };
        Client.ExecuteStatementAsync(Arg.Any<ExecuteStatementRequest>(), Arg.Any<CancellationToken>()).Returns<ExecuteStatementResponse>(_ => throw failure);
        var table = new BiPlainTable(Client, "t", Options());

        var caught = await Capture(() => table.ExecutePartiQL("INSERT INTO \"t\" VALUE {'pk': {0}}", "p1").ExecuteAsync());

        UnwrapTo(caught, failure).Should().BeTrue();
        failure.Item.Should().ContainKey("ssn_idx");
    }

    [Fact]
    public async Task W12_W25_TheDynamicTable_PassesTheSdkExceptionAsItIs()
    {
        var failure = new ConditionalCheckFailedException($"echo {Tag}") { Item = Raw(true) };
        Client.PutItemAsync(Arg.Any<PutItemRequest>(), Arg.Any<CancellationToken>()).Returns<PutItemResponse>(_ => throw failure);
        Client.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>()).Returns<UpdateItemResponse>(_ => throw failure);
        Client.DeleteItemAsync(Arg.Any<DeleteItemRequest>(), Arg.Any<CancellationToken>()).Returns<DeleteItemResponse>(_ => throw failure);
        var table = new DynamicTable(Client, "t");

        (await Capture(() => table.PutAsync(new PutItemRequest { TableName = "t", Item = Raw(true) }))).Should().BeSameAs(failure);
        (await Capture(() => table.UpdateAsync(new UpdateItemRequest { TableName = "t" }))).Should().BeSameAs(failure);
        (await Capture(() => table.DeleteAsync(new DeleteItemRequest { TableName = "t" }))).Should().BeSameAs(failure);
        var dynamic = new Oproto.FluentDynamoDb.Entities.DynamicEntity();
        dynamic.DynamicFields.SetString("pk", "p1");
        dynamic.DynamicFields.SetString("ssn_idx", "caller-written");
        (await Capture(() => table.PutAsync(dynamic))).Should().BeSameAs(failure);
        failure.Item.Should().ContainKey("ssn_idx");
    }

    [Fact]
    public async Task W25_TheDynamicTable_SendsTheCallersPutRequestUnchanged()
    {
        var request = new PutItemRequest { TableName = "t", Item = Raw(true) };
        var before = Snapshot(request.Item);

        await new DynamicTable(Client, "t").PutAsync(request);

        Puts.Single().Should().BeSameAs(request);
        Snapshot(request.Item).Should().Be(before);
    }

    private static bool UnwrapTo(Exception caught, Exception expected)
    {
        for (var current = caught; current != null; current = current.InnerException)
        {
            if (ReferenceEquals(current, expected))
            {
                return true;
            }
        }
        return false;
    }

    private static async Task<Exception> Capture(Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex) { return ex; }
        throw new Xunit.Sdk.XunitException("The operation did not fail.");
    }
}
