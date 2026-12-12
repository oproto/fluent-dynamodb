using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;
namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;
/// <summary>
/// The SDK-failure leak tests of the specification (5.11) with a marker that is not a hexadecimal text. Each failure carries the
/// marker (a text with characters outside 0-9a-f, so it can never be mistaken for a tag) and the stored index text that the
/// operation actually sent, in every place an exception can hold a string: <c>Message</c>, an overridden <c>ToString()</c>,
/// the key and the value of <c>Data</c>, an inner exception, a member of an <see cref="AggregateException"/> and an item map.
/// The observable surfaces are the exception that the caller sees (the whole chain), every call of a recording logger, and
/// the exception that the blob strategy callback receives.
///
/// What is pinned as approved behavior: the exception is replaced when it holds a sent tag (and then holds nothing else of the
/// cause, so not the marker either); the declared index attributes are removed from the item maps in place and the exception
/// stays the same object, with the marker that the SDK put in the message of a clean exception (the library does not own that
/// text); and no log call receives the exception or its message of an operation of an entity with a blind index.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexSdkMarkerLeakTests : BlindIndexWriteTestBase
{
    private const string Marker = "BIDX-marker-qz9/ssn";
    private static readonly string Tag = Stored("V01")!;
    private readonly RecordingLogger _logger = new();
    private readonly RecordingBlobStrategy _strategy = new();
    private FluentDynamoDbOptions LoggedOptions() => Options().WithLogger(_logger);
    private void PutFails(Exception exception) =>
        Client.PutItemAsync(Arg.Any<PutItemRequest>(), Arg.Any<CancellationToken>()).Returns<PutItemResponse>(_ => throw exception);
    private void DeleteFails(Exception exception) =>
        Client.DeleteItemAsync(Arg.Any<DeleteItemRequest>(), Arg.Any<CancellationToken>()).Returns<DeleteItemResponse>(_ => throw exception);
    private void BatchFails(Exception exception) =>
        Client.BatchWriteItemAsync(Arg.Any<BatchWriteItemRequest>(), Arg.Any<CancellationToken>()).Returns<BatchWriteItemResponse>(_ => throw exception);
    private void TransactionFails(Exception exception) =>
        Client.TransactWriteItemsAsync(Arg.Any<TransactWriteItemsRequest>(), Arg.Any<CancellationToken>()).Returns<TransactWriteItemsResponse>(_ => throw exception);
    private static Dictionary<string, AttributeValue> OldItem(string note = "kept") => new()
    {
        ["pk"] = new AttributeValue { S = "p1" },
        ["ssn"] = new AttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) },
        ["label"] = new AttributeValue { S = note },
        ["ssn_idx"] = new AttributeValue { S = Tag },
    };
    /// <summary>The text that carries both the marker and the sent tag.</summary>
    private static string Both => $"echo {Marker} with {Tag}";
    private static Exception WithBoth(string variant) => variant switch
    {
        "Message" => new AmazonDynamoDBException(Both),
        "UpperCaseTag" => new AmazonDynamoDBException($"echo {Marker} with {Tag.ToUpperInvariant()}"),
        "ToString" => new ToStringException(Both),
        "DataKey" => WithData(key: Both, value: "v"),
        "DataValue" => WithData(key: "k", value: Both),
        "Inner" => new AmazonDynamoDBException("outer", new InvalidOperationException("middle", new Exception(Both))),
        "Aggregate" => new AggregateException(new Exception($"first {Marker}"), new Exception(Tag)),
        _ => throw new ArgumentOutOfRangeException(nameof(variant)),
    };
    private static Exception WithData(string key, string value)
    {
        var exception = new AmazonDynamoDBException("clean");
        exception.Data[key] = value;
        return exception;
    }
    public static IEnumerable<object[]> Variants() =>
        new[] { "Message", "UpperCaseTag", "ToString", "DataKey", "DataValue", "Inner", "Aggregate" }.Select(v => new object[] { v });
    private void AssertNothing(Exception? seen, params string[] extra)
    {
        LeakChain.AssertNoMarker(seen, _logger, new[] { Marker, Tag, Tag.ToUpperInvariant() }.Concat(extra).ToArray());
        _logger.Entries.Should().OnlyContain(e => e.Exception == null, "no log call of an entity with a blind index receives the exception object");
    }
    /// <summary>The log holds neither the tag nor the marker, also when the exception that the caller sees keeps its message.</summary>
    private void AssertLogHoldsNeither()
    {
        LeakChain.AssertNoMarker(null, _logger, Marker, Tag, Tag.ToUpperInvariant());
        _logger.Entries.Should().OnlyContain(e => e.Exception == null);
    }
    // ----- the exception holds the marker and the sent tag: replaced, and neither is left anywhere -----
    [Theory]
    [MemberData(nameof(Variants))]
    public async Task Put_ToDynamoDbResponseAsync_ReplacesTheExceptionAndLeavesNeitherMarkerNorTag(string variant)
    {
        PutFails(WithBoth(variant));
        var table = new BiPlainTable(Client, "t", LoggedOptions());
        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).ToDynamoDbResponseAsync());
        caught.Should().BeOfType<BlindIndexException>();
        caught.InnerException.Should().BeNull();
        caught.Data.Count.Should().Be(0);
        AssertNothing(caught);
    }
    [Theory]
    [MemberData(nameof(Variants))]
    public async Task Put_TypedPutAsync_WrapsOnlyTheReplacement(string variant)
    {
        PutFails(WithBoth(variant));
        var table = new BiPlainTable(Client, "t", LoggedOptions());
        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).PutAsync());
        caught.Should().BeOfType<DynamoDbMappingException>();
        caught.InnerException.Should().BeOfType<BlindIndexException>();
        AssertNothing(caught);
    }
    [Theory]
    [MemberData(nameof(Variants))]
    public async Task Batch_ReplacesTheExceptionAndLeavesNeitherMarkerNorTag(string variant)
    {
        BatchFails(WithBoth(variant));
        var table = new BiPlainTable(Client, "t", LoggedOptions());
        var caught = await Capture(() => DynamoDbBatch.Write.WithLogger(_logger).Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn })).ExecuteAsync());
        caught.Should().BeOfType<BlindIndexException>();
        AssertNothing(caught);
    }
    [Theory]
    [MemberData(nameof(Variants))]
    public async Task Transaction_ReplacesTheExceptionAndLeavesNeitherMarkerNorTag(string variant)
    {
        TransactionFails(WithBoth(variant));
        var table = new BiPlainTable(Client, "t", LoggedOptions());
        var caught = await Capture(() => DynamoDbTransactions.Write.WithLogger(_logger).Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn })).ExecuteAsync());
        caught.Should().BeOfType<BlindIndexException>();
        AssertNothing(caught);
    }
    // the raw forms: the tag of the caller's own item is recorded, and the same rule applies
    [Theory]
    [InlineData("item")]
    [InlineData("request")]
    public async Task Put_OfARawItemOrAPrebuiltRequest_ReplacesAnExceptionThatHoldsTheTagOfTheItem(string form)
    {
        var item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p1" }, ["ssn_idx"] = new() { S = Tag } };
        PutFails(new AmazonDynamoDBException(Both));
        var table = new BiPlainTable(Client, "t", LoggedOptions());
        var caught = await Capture(() => form == "item"
            ? table.BiPlains.Put().WithItem(item).ToDynamoDbResponseAsync()
            : table.BiPlains.Put().WithRequest(new PutItemRequest { TableName = "t", Item = item }).ToDynamoDbResponseAsync());
        caught.Should().BeOfType<BlindIndexException>();
        AssertNothing(caught);
    }
    // ----- a clean message that carries the marker, the tag only in an item map: the declared attribute is removed in place -----
    [Fact]
    public async Task Put_AConditionalFailure_KeepsItsObject_WithoutTheIndexAttribute_AndTheLogHoldsNeitherMarkerNorTag()
    {
        var original = new ConditionalCheckFailedException($"The conditional request failed {Marker}") { Item = OldItem(note: Marker) };
        PutFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());
        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).ToDynamoDbResponseAsync());
        caught.Should().BeSameAs(original);
        original.Item.Should().NotContainKey("ssn_idx");
        original.Item["label"].S.Should().Be(Marker, "an attribute that is not a blind index is not the library's to remove");
        original.Message.Should().Contain(Marker, "the message of a clean SDK exception is the SDK's");
        AssertLogHoldsNeither();
        Tag.Should().NotBeNull();
        LeakChain.ChainStrings(caught).Should().NotContain(s => s.Text.Contains(Tag, StringComparison.OrdinalIgnoreCase));
    }
    [Fact]
    public async Task Put_TypedPutAsync_AConditionalFailure_IsTheInnerExceptionOfTheWrapper_Redacted()
    {
        var original = new ConditionalCheckFailedException($"failed {Marker}") { Item = OldItem() };
        PutFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());
        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).IfNotExists().PutAsync());
        caught.Should().BeOfType<DynamoDbMappingException>();
        caught.InnerException.Should().BeSameAs(original);
        original.Item.Should().NotContainKey("ssn_idx");
        LeakChain.ChainStrings(caught).Should().NotContain(s => s.Text.Contains(Tag, StringComparison.OrdinalIgnoreCase));
        AssertLogHoldsNeither();
    }
    [Fact]
    public async Task Delete_AConditionalFailure_HasTheIndexAttributeRemoved_AndTheLogHoldsNeitherMarkerNorTag()
    {
        var original = new ConditionalCheckFailedException($"The conditional request failed {Marker}") { Item = OldItem() };
        DeleteFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());
        var raw = await Capture(() => table.BiPlains.Delete("p1").ReturnOldValuesOnConditionCheckFailure().ToDynamoDbResponseAsync());
        raw.Should().BeSameAs(original);
        original.Item.Should().NotContainKey("ssn_idx").And.ContainKey("label");
        LeakChain.ChainStrings(raw).Should().NotContain(s => s.Text.Contains(Tag, StringComparison.OrdinalIgnoreCase));
        AssertLogHoldsNeither();
    }
    [Fact]
    public async Task Delete_TypedDeleteAsync_HasTheIndexAttributeRemoved_AndTheLogHoldsNeitherMarkerNorTag()
    {
        var original = new ConditionalCheckFailedException($"failed {Marker}") { Item = OldItem() };
        DeleteFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());
        var caught = await Capture(() => table.BiPlains.Delete("p1").ReturnOldValuesOnConditionCheckFailure().DeleteAsync());
        caught.InnerException.Should().BeSameAs(original);
        original.Item.Should().NotContainKey("ssn_idx");
        LeakChain.ChainStrings(caught).Should().NotContain(s => s.Text.Contains(Tag, StringComparison.OrdinalIgnoreCase));
        AssertLogHoldsNeither();
    }
    [Fact]
    public async Task Delete_ADeleteSendsNoTag_SoAnExceptionTextIsNotReplaced_ButTheLogStillHoldsNoMessage()
    {
        // The approved residual: a delete sends no index text, so a text that merely contains one is the SDK's own.
        var original = new AmazonDynamoDBException(Both);
        DeleteFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());
        var caught = await Capture(() => table.BiPlains.Delete("p1").ToDynamoDbResponseAsync());
        caught.Should().BeSameAs(original);
        AssertLogHoldsNeither();
    }
    [Fact]
    public async Task Transaction_EveryCancellationReasonItem_HasTheIndexAttributeRemoved_AndTheLogHoldsNeitherMarkerNorTag()
    {
        var reasons = new List<CancellationReason>
        {
            new() { Code = "None" },
            new() { Code = "ConditionalCheckFailed", Message = Marker, Item = OldItem() },
            new() { Code = "ConditionalCheckFailed", Item = OldItem() },
        };
        var original = new TransactionCanceledException($"Transaction cancelled {Marker}") { CancellationReasons = reasons };
        TransactionFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());
        var caught = await Capture(() => DynamoDbTransactions.Write.WithLogger(_logger)
            .Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).IfNotExists()).ExecuteAsync());
        caught.Should().BeSameAs(original);
        reasons.Select(r => r.Item?.ContainsKey("ssn_idx")).Should().Equal(null, false, false);
        LeakChain.ChainStrings(caught).Should().NotContain(s => s.Text.Contains(Tag, StringComparison.OrdinalIgnoreCase));
        AssertLogHoldsNeither();
    }
    [Fact]
    public async Task Batch_AnItemMapFailure_HasTheIndexAttributeRemoved_AndTheLogHoldsNeitherMarkerNorTag()
    {
        var original = new ConditionalCheckFailedException($"failed {Marker}") { Item = OldItem() };
        BatchFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());
        var caught = await Capture(() => DynamoDbBatch.Write.WithLogger(_logger).Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn })).ExecuteAsync());
        caught.Should().BeSameAs(original);
        original.Item.Should().NotContainKey("ssn_idx");
        AssertLogHoldsNeither();
    }
    [Fact]
    public async Task ATagUnderAnUnknownName_NestedInAnItemMap_ReplacesTheExceptionWithoutTheMarker()
    {
        var item = OldItem();
        item["dyn"] = new AttributeValue { M = new Dictionary<string, AttributeValue> { ["inner"] = new() { L = new List<AttributeValue> { new() { S = Tag } } } } };
        var original = new ConditionalCheckFailedException($"failed {Marker}") { Item = item };
        PutFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());
        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).ToDynamoDbResponseAsync());
        caught.Should().BeOfType<BlindIndexException>();
        AssertNothing(caught);
    }
    // ----- the blob strategy callback receives the sanitized exception -----
    // The batch and the transaction hand the strategy the exception that the boundary produced (AddBlobWriteContext is how a blob
    // context reaches them). The Put builder hands the strategy the exception of its own SDK call, which already went through the
    // boundary; a Put of an entity with a pending blob has no strategy callback at all, because the generated mapper uploads the
    // blob and clears the pending data before the strategy looks at the entity (behavior of develop, not changed here).
    [Theory]
    [MemberData(nameof(Variants))]
    public async Task Batch_TheStrategyCallbackReceivesTheReplacement(string variant)
    {
        BatchFails(WithBoth(variant));
        var options = LoggedOptions().WithBlobStorageStrategy(_strategy);
        var table = new BiPlainTable(Client, "t", options);
        var batch = DynamoDbBatch.Write.WithLogger(_logger).Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }));
        batch.AddBlobWriteContext(BlobContext());
        var caught = await Capture(() => batch.ExecuteAsync());
        caught.Should().BeOfType<BlindIndexException>();
        _strategy.Failures.Should().ContainSingle().Which.Should().BeOfType<BlindIndexException>();
        AssertNothing(caught);
        LeakChain.AssertNoMarker(_strategy.Failures[0], null, Marker, Tag, Tag.ToUpperInvariant());
    }
    [Theory]
    [MemberData(nameof(Variants))]
    public async Task Transaction_TheStrategyCallbackReceivesTheReplacement(string variant)
    {
        TransactionFails(WithBoth(variant));
        var options = LoggedOptions().WithBlobStorageStrategy(_strategy);
        var table = new BiPlainTable(Client, "t", options);
        var transaction = DynamoDbTransactions.Write.WithLogger(_logger).Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }));
        transaction.AddBlobWriteContext(BlobContext());
        var caught = await Capture(() => transaction.ExecuteAsync());
        caught.Should().BeOfType<BlindIndexException>();
        _strategy.Failures.Should().ContainSingle().Which.Should().BeOfType<BlindIndexException>();
        AssertNothing(caught);
        LeakChain.AssertNoMarker(_strategy.Failures[0], null, Marker, Tag, Tag.ToUpperInvariant());
    }
    [Fact]
    public async Task Batch_TheStrategyCallbackReceivesTheRedactedOriginalOfAnItemMapFailure()
    {
        var original = new ConditionalCheckFailedException($"failed {Marker}") { Item = OldItem() };
        BatchFails(original);
        var options = LoggedOptions().WithBlobStorageStrategy(_strategy);
        var table = new BiPlainTable(Client, "t", options);
        var batch = DynamoDbBatch.Write.WithLogger(_logger).Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }));
        batch.AddBlobWriteContext(BlobContext());
        await Capture(() => batch.ExecuteAsync());
        _strategy.Failures.Should().ContainSingle().Which.Should().BeSameAs(original);
        original.Item.Should().NotContainKey("ssn_idx");
    }
    private static BlobWriteContext BlobContext() => new()
    {
        EntityType = nameof(BiPlain),
        BlobProperties = new List<BlobPropertyContext>
        {
            new() { PropertyName = "Document", AttributeName = "docRef", Data = new MemoryStream(new byte[] { 1 }) },
        },
    };
    private static async Task<Exception> Capture(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            return ex;
        }
        throw new Xunit.Sdk.XunitException("The operation did not fail.");
    }
    private sealed class ToStringException : Exception
    {
        private readonly string _text;
        public ToStringException(string text) : base("clean") => _text = text;
        public override string ToString() => $"custom {_text}";
    }
    private sealed class RecordingBlobStrategy : IBlobStorageStrategy
    {
        public List<Exception> Failures { get; } = new();
        public Task<BlobWriteResult> OnBeforeDynamoDbWriteAsync(BlobWriteContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(new BlobWriteResult { ReferenceKeys = new Dictionary<string, string> { ["Document"] = "blobs/doc" } });
        public Task OnAfterDynamoDbWriteSuccessAsync(BlobWriteContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task OnAfterDynamoDbWriteFailureAsync(BlobWriteContext context, Exception exception, CancellationToken cancellationToken = default)
        {
            Failures.Add(exception);
            return Task.CompletedTask;
        }
        public Task<BlobDeleteContext> OnBeforeDynamoDbDeleteAsync(BlobDeleteContext context, CancellationToken cancellationToken = default) => Task.FromResult(context);
        public Task OnAfterDynamoDbDeleteSuccessAsync(BlobDeleteContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
