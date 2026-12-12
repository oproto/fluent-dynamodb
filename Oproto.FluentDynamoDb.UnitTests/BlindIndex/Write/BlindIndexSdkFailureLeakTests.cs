using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;

/// <summary>
/// The SDK-failure leak tests of the specification (5.11): the DynamoDB call fails after the stored index text is in the
/// request. The tag is the 64-digit text of vector V01. Text, item maps, entities and operations, short tags, the residual
/// that the specification states, the raw-item and prebuilt-request forms, and the logger.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexSdkFailureLeakTests : BlindIndexWriteTestBase
{
    private static readonly string Tag = Stored("V01")!;
    private const string Residual = "b3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860";

    private readonly RecordingLogger _logger = new();

    private FluentDynamoDbOptions LoggedOptions(Oproto.FluentDynamoDb.Providers.Encryption.IBlindIndexHasher? hasher = null)
        => Options(hasher).WithLogger(_logger);

    private void PutFails(Exception exception) =>
        Client.PutItemAsync(Arg.Any<PutItemRequest>(), Arg.Any<CancellationToken>()).Returns<PutItemResponse>(_ => throw exception);

    private void DeleteFails(Exception exception) =>
        Client.DeleteItemAsync(Arg.Any<DeleteItemRequest>(), Arg.Any<CancellationToken>()).Returns<DeleteItemResponse>(_ => throw exception);

    private void BatchFails(Exception exception) =>
        Client.BatchWriteItemAsync(Arg.Any<BatchWriteItemRequest>(), Arg.Any<CancellationToken>()).Returns<BatchWriteItemResponse>(_ => throw exception);

    private void TransactionFails(Exception exception) =>
        Client.TransactWriteItemsAsync(Arg.Any<TransactWriteItemsRequest>(), Arg.Any<CancellationToken>()).Returns<TransactWriteItemsResponse>(_ => throw exception);

    private static Dictionary<string, AttributeValue> OldItem(string tag = "") => new()
    {
        ["pk"] = new AttributeValue { S = "p1" },
        ["ssn"] = new AttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) },
        ["label"] = new AttributeValue { S = "kept" },
        ["ssn_idx"] = new AttributeValue { S = tag.Length == 0 ? Tag : tag },
    };

    private static Exception WithTag(string variant) => variant switch
    {
        "Message" => new AmazonDynamoDBException($"request failed for {Tag}"),
        "UpperCaseMessage" => new AmazonDynamoDBException($"request failed for {Tag.ToUpperInvariant()}"),
        "DataKey" => WithData(key: Tag, value: "v"),
        "DataValue" => WithData(key: "k", value: Tag),
        "Inner" => new AmazonDynamoDBException("outer", new InvalidOperationException("middle", new Exception(Tag))),
        "Aggregate" => new AggregateException(new Exception("a"), new Exception(Tag)),
        "ToString" => new ToStringException(Tag),
        _ => throw new ArgumentOutOfRangeException(nameof(variant)),
    };

    private static Exception WithData(string key, string value)
    {
        var exception = new AmazonDynamoDBException("clean");
        exception.Data[key] = value;
        return exception;
    }

    private void AssertNoTag(Exception caught)
    {
        LeakChain.AssertNoMarker(caught, _logger, Tag, Tag.ToUpperInvariant());
        _logger.Entries.Should().OnlyContain(e => e.Exception == null, "the logger never receives the exception object");
    }

    public static IEnumerable<object[]> TextVariants() =>
        new[] { "Message", "UpperCaseMessage", "DataKey", "DataValue", "Inner", "Aggregate", "ToString" }.Select(v => new object[] { v });

    // ----- (a) the tag in the text of the exception: the whole exception is replaced -----

    [Theory]
    [MemberData(nameof(TextVariants))]
    public async Task Put_ToDynamoDbResponseAsync_ReplacesAnExceptionThatHoldsTheSentTag(string variant)
    {
        PutFails(WithTag(variant));
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<BlindIndexException>();
        caught.Message.Should().Contain("PutItem").And.Contain("'ssn_idx'");
        caught.InnerException.Should().BeNull();
        AssertNoTag(caught);
        Puts.Should().ContainSingle("the request reached the SDK once, and the SDK failed");
    }

    [Theory]
    [MemberData(nameof(TextVariants))]
    public async Task Put_TypedPutAsync_SeesTheReplacementInsideItsWrapper(string variant)
    {
        PutFails(WithTag(variant));
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).PutAsync());

        caught.Should().BeOfType<DynamoDbMappingException>();
        caught.InnerException.Should().BeOfType<BlindIndexException>();
        AssertNoTag(caught);
    }

    [Theory]
    [MemberData(nameof(TextVariants))]
    public async Task Batch_ReplacesAnExceptionThatHoldsASentTag(string variant)
    {
        BatchFails(WithTag(variant));
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => DynamoDbBatch.Write.WithLogger(_logger).Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn })).ExecuteAsync());

        caught.Should().BeOfType<BlindIndexException>();
        caught.Message.Should().Contain("BatchWriteItem");
        AssertNoTag(caught);
    }

    [Theory]
    [MemberData(nameof(TextVariants))]
    public async Task Transaction_ReplacesAnExceptionThatHoldsASentTag(string variant)
    {
        TransactionFails(WithTag(variant));
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => DynamoDbTransactions.Write.WithLogger(_logger).Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn })).ExecuteAsync());

        caught.Should().BeOfType<BlindIndexException>();
        caught.Message.Should().Contain("TransactWriteItems");
        AssertNoTag(caught);
    }

    // ----- (b) a clean message, the tag in an item map: redacted in place, the SDK exception stays -----

    [Fact]
    public async Task Put_AConditionalCheckFailedException_KeepsItsTypeAndObject_WithoutTheIndexAttribute()
    {
        var original = new ConditionalCheckFailedException("The conditional request failed") { Item = OldItem() };
        PutFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).ToDynamoDbResponseAsync());

        caught.Should().BeSameAs(original);
        original.Item.Keys.Should().BeEquivalentTo("pk", "ssn", "label");
        original.Item["label"].S.Should().Be("kept");
        AssertNoTag(caught);
        _logger.Entries.Should().ContainSingle(e => e.Level == Oproto.FluentDynamoDb.Logging.LogLevel.Error);
    }

    [Fact]
    public async Task Put_TypedPutAsync_AConditionalCheckFailedException_IsTheInnerExceptionOfTheWrapper_Redacted()
    {
        var original = new ConditionalCheckFailedException("The conditional request failed") { Item = OldItem() };
        PutFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).IfNotExists().PutAsync());

        caught.Should().BeOfType<DynamoDbMappingException>();
        caught.InnerException.Should().BeSameAs(original);
        original.Item.Should().NotContainKey("ssn_idx");
        AssertNoTag(caught);
    }

    [Fact]
    public async Task Delete_AConditionalCheckFailedException_HasTheIndexAttributeRemoved_WithoutASentTag()
    {
        var original = new ConditionalCheckFailedException("The conditional request failed") { Item = OldItem() };
        DeleteFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var raw = await Capture(() => table.BiPlains.Delete("p1").ReturnOldValuesOnConditionCheckFailure().ToDynamoDbResponseAsync());

        raw.Should().BeSameAs(original);
        original.Item.Should().NotContainKey("ssn_idx").And.ContainKey("label");
        AssertNoTag(raw);
    }

    [Fact]
    public async Task Delete_TypedDeleteAsync_HasTheIndexAttributeRemoved()
    {
        var original = new ConditionalCheckFailedException("The conditional request failed") { Item = OldItem() };
        DeleteFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiPlains.Delete("p1").ReturnOldValuesOnConditionCheckFailure().DeleteAsync());

        caught.InnerException.Should().BeSameAs(original);
        original.Item.Should().NotContainKey("ssn_idx");
        AssertNoTag(caught);
    }

    [Fact]
    public async Task Transaction_ATransactionCanceledException_HasTheIndexAttributeRemovedFromEveryReasonItem()
    {
        var reasons = new List<CancellationReason>
        {
            new() { Code = "None" },
            new() { Code = "ConditionalCheckFailed", Item = OldItem() },
        };
        var original = new TransactionCanceledException("Transaction cancelled, please refer cancellation reasons for specific reasons [None, ConditionalCheckFailed]") { CancellationReasons = reasons };
        TransactionFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => DynamoDbTransactions.Write.WithLogger(_logger)
            .Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).IfNotExists()).ExecuteAsync());

        caught.Should().BeSameAs(original);
        reasons[1].Item.Should().NotContainKey("ssn_idx").And.ContainKey("label");
        AssertNoTag(caught);
    }

    [Fact]
    public async Task Transaction_AnUpdateItem_RegistersTheIndexAttributeNamesOfItsEntity()
    {
        var reasons = new List<CancellationReason> { new() { Code = "ConditionalCheckFailed", Item = OldItem() } };
        var original = new TransactionCanceledException("cancelled") { CancellationReasons = reasons };
        TransactionFails(original);
        Client.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>()).Returns(new UpdateItemResponse());
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => DynamoDbTransactions.Write.WithLogger(_logger)
            .Add(table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Label = "x" })).ExecuteAsync());

        caught.Should().BeSameAs(original);
        reasons[0].Item.Should().NotContainKey("ssn_idx").And.ContainKey("label");
        AssertNoTag(caught);
    }

    [Fact]
    public async Task Batch_AnItemMapFailure_HasTheIndexAttributeRemoved()
    {
        var original = new ConditionalCheckFailedException("clean") { Item = OldItem() };
        BatchFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => DynamoDbBatch.Write.WithLogger(_logger).Add(table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn })).ExecuteAsync());

        caught.Should().BeSameAs(original);
        original.Item.Should().NotContainKey("ssn_idx");
        AssertNoTag(caught);
    }

    [Fact]
    public async Task Put_ATagUnderAnUnknownAttributeName_NestedInAMap_ReplacesTheException()
    {
        var item = OldItem();
        item["dyn"] = new AttributeValue { M = new Dictionary<string, AttributeValue> { ["inner"] = new() { L = new List<AttributeValue> { new() { S = Tag } } } } };
        var original = new ConditionalCheckFailedException("The conditional request failed") { Item = item };
        PutFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<BlindIndexException>();
        caught.Message.Should().Contain("ConditionalCheckFailedException");
        AssertNoTag(caught);
    }

    // ----- (c) entities and operations -----

    [Fact]
    public async Task AnEntityWithoutABlindIndex_PassesTheSdkExceptionAsItIs_AndKeepsItsLogLine()
    {
        var original = new ConditionalCheckFailedException($"echo {Tag}") { Item = OldItem() };
        PutFails(original);
        var table = new BiControlTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiControls.Put(new BiControl { Pk = "p1", Ssn = Ssn }).ToDynamoDbResponseAsync());

        caught.Should().BeSameAs(original);
        original.Item.Should().ContainKey("ssn_idx", "no blind index is declared on this entity");
        _logger.Entries.Single(e => e.Level == Oproto.FluentDynamoDb.Logging.LogLevel.Error).Exception.Should().BeSameAs(original);
    }

    [Fact]
    public async Task ATransactionOfAnEntityWithAndOneWithoutABlindIndex_RedactsTheDeclaredNamesOfBoth()
    {
        var plain = new BiPlainTable(Client, "t1", LoggedOptions());
        var control = new BiControlTable(Client, "t2", LoggedOptions());
        var reasons = new List<CancellationReason>
        {
            new() { Code = "ConditionalCheckFailed", Item = OldItem() },
            new() { Code = "ConditionalCheckFailed", Item = OldItem() },
        };
        var original = new TransactionCanceledException("cancelled") { CancellationReasons = reasons };
        TransactionFails(original);

        var caught = await Capture(() => DynamoDbTransactions.Write.WithLogger(_logger)
            .Add(plain.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }))
            .Add(control.BiControls.Put(new BiControl { Pk = "p1", Ssn = Ssn })).ExecuteAsync());

        caught.Should().BeSameAs(original);
        reasons.Select(r => r.Item.ContainsKey("ssn_idx")).Should().Equal(false, false);
    }

    // ----- short tags (decision 6) and the documented residual -----

    [Fact]
    public async Task AShortTag_IsNotMatchedByContent_ButItsDeclaredAttributeIsStillRemoved()
    {
        var short13 = Stored("V06")!;
        short13.Should().HaveLength(4);
        var original = new ConditionalCheckFailedException($"failed {short13}") { Item = OldItem(short13) };
        PutFails(original);
        var table = new BiBits13Table(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiBits13s.Put(new BiBits13 { Pk = "p1", Ssn = Ssn }).ToDynamoDbResponseAsync());

        caught.Should().BeSameAs(original, "a 4-digit text is not matched by content");
        original.Item.Should().NotContainKey("ssn_idx");
        original.Message.Should().Contain(short13);
    }

    [Fact]
    public async Task A64BitTag_IsMatchedByContent()
    {
        var tag64 = Stored("V04")!;
        tag64.Should().HaveLength(16);
        PutFails(new AmazonDynamoDBException($"failed {tag64}"));
        var table = new BiBits64Table(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiBits64s.Put(new BiBits64 { Pk = "p1", Ssn = Ssn }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<BlindIndexException>();
        caught.ToString().Should().NotContain(tag64);
    }

    [Fact]
    public async Task TheDocumentedResidual_ATextThatTheOperationDidNotSend_UnderAnUnknownName_PassesAsTheSdkThrewIt()
    {
        var item = OldItem();
        item["dynamic_field"] = new AttributeValue { S = Residual };
        var original = new ConditionalCheckFailedException("The conditional request failed") { Item = item };
        DeleteFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiPlains.Delete("p1").ReturnOldValuesOnConditionCheckFailure().ToDynamoDbResponseAsync());

        caught.Should().BeSameAs(original);
        original.Item["dynamic_field"].S.Should().Be(Residual, "5.11 step 8 (i): closing this is the stronger boundary of decision 36 option C");
    }

    // ----- cancellation -----

    [Fact]
    public async Task ACancellation_IsNeverReplaced()
    {
        var original = new OperationCanceledException($"cancelled {Tag}");
        PutFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).ToDynamoDbResponseAsync());

        caught.Should().BeSameAs(original);
        AssertLoggerHasNeitherExceptionNorTag();
    }

    [Fact]
    public async Task ACancelledTypedPut_IsNeverReplaced_AndTheLoggerSeesNoTag()
    {
        var original = new OperationCanceledException($"cancelled {Tag}");
        PutFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiPlains.Put(new BiPlain { Pk = "p1", Ssn = Ssn }).PutAsync());

        caught.Should().BeSameAs(original);
        _logger.Entries.Should().OnlyContain(e => e.Exception == null);
        _logger.Strings().Should().NotContain(s => s.Text.Contains(Tag));
    }

    [Fact]
    public async Task ACancelledDelete_IsNeverReplaced_AndIsLoggedWithoutTheExceptionObjectOrItsMessage()
    {
        var original = new OperationCanceledException($"cancelled {Tag}");
        DeleteFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiPlains.Delete("p1").ToDynamoDbResponseAsync());

        caught.Should().BeSameAs(original);
        AssertLoggerHasNeitherExceptionNorTag();
    }

    private void AssertLoggerHasNeitherExceptionNorTag()
    {
        _logger.Entries.Should().Contain(e => e.Level == Oproto.FluentDynamoDb.Logging.LogLevel.Error, "the failure is logged, without the exception");
        _logger.Entries.Should().OnlyContain(e => e.Exception == null, "BI4-005: the logger never receives the exception object");
        _logger.Strings().Should().NotContain(s => s.Text.Contains(Tag) || s.Text.Contains(Tag.ToUpperInvariant()) || s.Text.Contains("cancelled"),
            "nor the message of the exception");
    }

    // ----- (d0) raw item and prebuilt request: the tag in the caller's item is recorded -----

    [Fact]
    public async Task W9_ARawItemWithAnIndexText_IsSentUnchanged_AndItsTagIsRecorded()
    {
        var raw = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "p1" },
            ["ssn_idx"] = new() { S = Tag },
        };
        var copy = raw.ToDictionary(kv => kv.Key, kv => kv.Value.S);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        await table.BiPlains.Put().WithItem(raw).ToDynamoDbResponseAsync();
        Puts.Single().Item.Should().BeSameAs(raw);
        raw.ToDictionary(kv => kv.Key, kv => kv.Value.S).Should().Equal(copy, "the library does not change the caller's item");

        PutFails(new AmazonDynamoDBException($"failed {Tag}"));
        var caught = await Capture(() => table.BiPlains.Put().WithItem(raw).ToDynamoDbResponseAsync());
        caught.Should().BeOfType<BlindIndexException>();
        AssertNoTag(caught);
    }

    [Fact]
    public async Task W21_APrebuiltRequestWithAnIndexText_IsSentUnchanged_AndItsTagIsRecorded()
    {
        var request = new PutItemRequest
        {
            TableName = "t",
            Item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p1" }, ["ssn_idx"] = new() { S = Tag } },
        };
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        await table.BiPlains.Put().WithRequest(request).ToDynamoDbResponseAsync();
        Puts.Single().Should().BeSameAs(request);
        request.Item["ssn_idx"].S.Should().Be(Tag);

        PutFails(new AmazonDynamoDBException($"failed {Tag}"));
        var caught = await Capture(() => table.BiPlains.Put().WithRequest(request).ToDynamoDbResponseAsync());
        caught.Should().BeOfType<BlindIndexException>();
        AssertNoTag(caught);
    }

    [Fact]
    public async Task W9_W21_ARawItemWithoutAnIndexAttribute_GetsNone_AndItsItemMapFailureIsRedacted()
    {
        var raw = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p1" } };
        var table = new BiPlainTable(Client, "t", LoggedOptions());
        await table.BiPlains.Put().WithItem(raw).ToDynamoDbResponseAsync();
        Puts.Single().Item.Should().NotContainKey("ssn_idx");

        var original = new ConditionalCheckFailedException("The conditional request failed") { Item = OldItem() };
        PutFails(original);
        var caught = await Capture(() => table.BiPlains.Put().WithItem(raw).ToDynamoDbResponseAsync());
        caught.Should().BeSameAs(original);
        original.Item.Should().NotContainKey("ssn_idx");
    }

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
}
