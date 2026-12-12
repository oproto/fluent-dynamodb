using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Expressions;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;

/// <summary>
/// The error boundary of the specification (5.11) on the update path: <c>Update(...).UpdateAsync()</c>,
/// <c>ToDynamoDbResponseAsync()</c> and an update inside a transaction. The stored index text of the update is a sent tag. The
/// marker has characters outside 0-9a-f (so it can never be mistaken for a tag), and it is also the plaintext of the source.
/// Observable surfaces: the exception that the caller sees (message, <c>ToString()</c>, <c>Data</c>, inner chain, aggregate
/// members, item maps) and every call of a recording logger.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexUpdateFailureLeakTests : BlindIndexUpdateTestBase
{
    private const string Marker = "BIDX-marker-qz9/ssn";
    private static readonly string Tag = Stored("V01")!;
    private readonly RecordingLogger _logger = new();

    private FluentDynamoDbOptions LoggedOptions(IBlindIndexHasher? hasher = null) => Options(hasher).WithLogger(_logger);

    private void UpdateFails(Exception exception) =>
        Client.UpdateItemAsync(Arg.Any<UpdateItemRequest>(), Arg.Any<CancellationToken>()).Returns<UpdateItemResponse>(_ => throw exception);

    private void TransactionFails(Exception exception) =>
        Client.TransactWriteItemsAsync(Arg.Any<TransactWriteItemsRequest>(), Arg.Any<CancellationToken>()).Returns<TransactWriteItemsResponse>(_ => throw exception);

    private static Dictionary<string, AttributeValue> OldItem(string note = "kept") => new()
    {
        ["pk"] = new AttributeValue { S = "p1" },
        ["ssn"] = new AttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) },
        ["label"] = new AttributeValue { S = note },
        ["ssn_idx"] = new AttributeValue { S = Tag },
    };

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
        LeakChain.AssertNoMarker(seen, _logger, new[] { Marker, Tag, Tag.ToUpperInvariant(), Ssn }.Concat(extra).ToArray());
        _logger.Entries.Should().OnlyContain(e => e.Exception == null, "no log call of an entity with a blind index receives the exception object");
    }

    // ----- (a) the sent tag in the text of the exception: the whole exception is replaced -----

    [Theory]
    [MemberData(nameof(Variants))]
    public async Task Update_ToDynamoDbResponseAsync_ReplacesAnExceptionThatHoldsTheSentTag(string variant)
    {
        UpdateFails(WithBoth(variant));
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<BlindIndexException>();
        caught.Message.Should().Contain("UpdateItem").And.Contain("'ssn_idx'");
        caught.InnerException.Should().BeNull();
        caught.Data.Count.Should().Be(0);
        AssertNothing(caught);
        Updates.Should().ContainSingle("the request reached the SDK once, and the SDK failed");
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public async Task Update_TypedUpdateAsync_WrapsOnlyTheReplacement(string variant)
    {
        UpdateFails(WithBoth(variant));
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn }).UpdateAsync());

        caught.Should().BeOfType<DynamoDbMappingException>();
        caught.InnerException.Should().BeOfType<BlindIndexException>();
        AssertNothing(caught);
    }

    [Fact]
    public async Task Update_OfARotationWindow_ReplacesAnExceptionThatHoldsTheSecondTag()
    {
        var second = await BlindIndexAlgorithm.ComputeStoredValueAsync(LocalWith(2), null, "ssn_idx2", BlindIndexNormalization.DigitsOnly, 64, 2, Ssn);
        // the 64-bit tag has 16 digits, so it is recognizable too
        UpdateFails(new AmazonDynamoDBException($"echo {Marker} with {second}"));
        var table = new BiRotationTable(Client, "t", RotationOptions().WithLogger(_logger));

        var caught = await Capture(() => table.BiRotations.Update("p1").Set(x => new BiRotationUpdateModel { Ssn = Ssn }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<BlindIndexException>();
        caught.Message.Should().Contain("'ssn_idx2'");
        AssertNothing(caught, second);
    }

    [Fact]
    public async Task Update_OfANullSource_SendsNoTag_SoAnEchoedTagOfTheOldItemIsNotMatchedByContent()
    {
        // the residual of the specification (5.11, step 8): a tag that the operation did not send is not recognized by content
        var original = new AmazonDynamoDBException($"old item had {Tag}");
        UpdateFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = null }).ToDynamoDbResponseAsync());

        caught.Should().BeSameAs(original, "the update sent no tag, so nothing is recognized by content");
        _logger.Entries.Should().OnlyContain(e => e.Exception == null);
        LeakChain.AssertNoMarker(null, _logger, Tag);
    }

    // ----- (b) item maps: redacted in place, the SDK exception stays -----

    [Fact]
    public async Task Update_ThatDoesNotTouchTheIndex_StillRedactsTheIndexAttributeOfTheOldItem_AndKeepsTheSdkException()
    {
        var original = new ConditionalCheckFailedException($"The conditional request failed {Marker}") { Item = OldItem() };
        UpdateFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiPlains.Update("p1").IfExists().Set(x => new BiPlainUpdateModel { Label = "new" })
            .ReturnOldValuesOnConditionCheckFailure().ToDynamoDbResponseAsync());

        caught.Should().BeSameAs(original);
        original.Item.Should().NotContainKey("ssn_idx").And.ContainKey("label").And.ContainKey("ssn");
        LeakChain.AssertNoMarker(null, _logger, Tag, Tag.ToUpperInvariant());
        _logger.Entries.Should().OnlyContain(e => e.Exception == null);
    }

    [Fact]
    public async Task Update_TypedUpdateAsync_KeepsTheSdkExceptionAsTheInnerOfItsWrapper_WithTheItemRedacted()
    {
        var original = new ConditionalCheckFailedException("clean") { Item = OldItem() };
        UpdateFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn }).UpdateAsync());

        caught.Should().BeOfType<DynamoDbMappingException>();
        caught.InnerException.Should().BeSameAs(original);
        original.Item.Should().NotContainKey("ssn_idx");
        AssertNothing(caught);
    }

    [Fact]
    public async Task Update_ThatSetsTheSource_ReplacesTheExceptionWhenTheSentTagRemainsInAnItemMapUnderAnUnknownName()
    {
        var item = OldItem();
        item["audit"] = new AttributeValue { M = new() { ["copy"] = new AttributeValue { L = new() { new AttributeValue { S = Tag } } } } };
        var original = new ConditionalCheckFailedException("clean") { Item = item };
        UpdateFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn }).ToDynamoDbResponseAsync());

        caught.Should().BeOfType<BlindIndexException>();
        AssertNothing(caught);
        original.Item.Should().NotContainKey("ssn_idx", "the declared attribute is redacted before the replacement");
    }

    [Fact]
    public async Task Update_ThatDoesNotSetTheSource_PassesAnUnknownAttributeThatHoldsAStoredLookingText_AsTheDocumentedResidual()
    {
        var item = OldItem();
        item["audit"] = new AttributeValue { S = Tag };
        var original = new ConditionalCheckFailedException("clean") { Item = item };
        UpdateFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Label = "n" }).ToDynamoDbResponseAsync());

        caught.Should().BeSameAs(original, "the operation sent no tag: the residual of 5.11 step 8, pinned on purpose");
        original.Item.Should().NotContainKey("ssn_idx").And.ContainKey("audit");
    }

    [Fact]
    public async Task AnEntityWithoutABlindIndex_KeepsTheSdkExceptionAndItsItemUntouched()
    {
        var item = OldItem();
        var original = new ConditionalCheckFailedException($"clean {Marker}") { Item = item };
        UpdateFails(original);
        var table = new BiControlTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => table.BiControls.Update("p1").Set(x => new BiControlUpdateModel { Ssn = Ssn, SsnIndex = Tag }).ToDynamoDbResponseAsync());

        caught.Should().BeSameAs(original);
        original.Item.Should().ContainKey("ssn_idx", "an entity without a blind index declares no index attribute");
    }

    // ----- cancellation -----

    [Fact]
    public async Task ACancellation_IsNeverReplaced_AndIsLoggedWithoutTheExceptionObjectOrItsMessage()
    {
        var original = new TaskCanceledException($"cancelled {Marker} {Tag}");
        UpdateFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var builder = table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn });
        var caught = await Capture(() => builder.ToDynamoDbResponseAsync());
        var typed = await Capture(() => table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn }).UpdateAsync());

        caught.Should().BeSameAs(original);
        typed.Should().BeSameAs(original, "the typed terminal does not wrap a cancellation");
        _logger.Entries.Where(e => e.Level == Oproto.FluentDynamoDb.Logging.LogLevel.Error).Should().NotBeEmpty();
        LeakChain.AssertNoMarker(null, _logger, Marker, Tag, Ssn);
        _logger.Entries.Should().OnlyContain(e => e.Exception == null);
    }

    [Fact]
    public async Task ACancelledHasher_StaysACancellation_AndSendsNothing()
    {
        var hasher = new DelegateBlindIndexHasher((_, _, _, ct) => throw new OperationCanceledException($"cancelled {Marker}"));
        var table = new BiPlainTable(Client, "t", LoggedOptions(hasher));

        var caught = await Capture(() => table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Marker }).ToDynamoDbResponseAsync());

        caught.Should().BeAssignableTo<OperationCanceledException>();
        Client.ReceivedCalls().Should().BeEmpty();
        LeakChain.AssertNoMarker(null, _logger, Marker);
    }

    // ----- failures of the library before the call -----

    public static IEnumerable<object[]> HasherFailures() => new[]
    {
        new object[] { "message" }, new object[] { "data" }, new object[] { "inner" },
        new object[] { "aggregate" }, new object[] { "nullMac" }, new object[] { "shortMac" },
    };

    private static DelegateBlindIndexHasher HasherFailing(string kind) => kind switch
    {
        "message" => new((_, _, _, _) => throw new InvalidOperationException($"kms said {LeakChain.Secret}")),
        "data" => new((_, _, _, _) => { var e = new Exception("x"); e.Data["k"] = LeakChain.Secret; throw e; }),
        "inner" => new((_, _, _, _) => throw new Exception("outer", new Exception(LeakChain.Secret))),
        "aggregate" => new((_, _, _, _) => throw new AggregateException(new Exception(LeakChain.Secret))),
        "nullMac" => new((_, _, _, _) => Task.FromResult<byte[]>(null!)),
        "shortMac" => new((_, _, _, _) => Task.FromResult(new byte[16])),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    private void AssertSanitized(Exception caught)
    {
        LeakChain.AssertNoMarker(caught, _logger, LeakChain.Secret);
        _logger.Entries.Should().OnlyContain(e => e.Exception == null || !LeakChain.ChainStrings(e.Exception).Any(s => s.Text.Contains("SECRET-")));
        Client.ReceivedCalls().Should().BeEmpty("a failed hash means no request is sent");
    }

    [Theory]
    [MemberData(nameof(HasherFailures))]
    public async Task AHasherFailure_BecomesASanitizedBlindIndexException_InEveryUpdateTerminal(string kind)
    {
        var table = new BiPlainTable(Client, "t", LoggedOptions(HasherFailing(kind)));

        var raw = await Capture(() => table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = LeakChain.Secret }).ToDynamoDbResponseAsync());
        var typed = await Capture(() => table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = LeakChain.Secret }).UpdateAsync());
        var transaction = await Capture(() => DynamoDbTransactions.Write
            .Add(table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = LeakChain.Secret })).ExecuteAsync());

        raw.Should().BeOfType<BlindIndexException>();
        raw.Message.Should().Contain("'ssn_idx'");
        raw.InnerException.Should().BeNull();
        raw.Data.Count.Should().Be(0);
        typed.Should().BeOfType<DynamoDbMappingException>();
        typed.InnerException.Should().BeOfType<BlindIndexException>();
        transaction.Should().BeOfType<BlindIndexException>();
        AssertSanitized(raw);
        AssertSanitized(typed);
        AssertSanitized(transaction);
    }

    [Fact]
    public void AnInvalidUnicodeSource_FailsAtTranslation_WithoutTheValueOrAnySdkCall()
    {
        var table = new BiPlainTable(Client, "t", LoggedOptions());
        var value = $"{Marker}\ud800";

        var caught = CaptureSync(() => table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = value }));

        caught.Should().BeOfType<BlindIndexException>();
        caught.Message.Should().Contain("not valid Unicode");
        AssertSanitized(caught);
    }

    [Fact]
    public async Task ASuccessfulUpdate_LogsNeitherThePlaintextNorTheTag()
    {
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        await table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Marker }).UpdateAsync();
        await DynamoDbTransactions.Write.WithLogger(_logger).Add(table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Marker })).ExecuteAsync();

        _logger.Entries.Should().NotBeEmpty();
        var tag = Updates.Single().ExpressionAttributeValues.Values.Single(v => v.S != null).S;
        LeakChain.AssertNoMarker(null, _logger, Marker, tag, Tag);
    }

    // ----- transaction updates -----

    [Theory]
    [MemberData(nameof(Variants))]
    public async Task TransactionUpdate_ReplacesAnExceptionThatHoldsTheSentTag(string variant)
    {
        TransactionFails(WithBoth(variant));
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => DynamoDbTransactions.Write.WithLogger(_logger)
            .Add(table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn })).ExecuteAsync());

        caught.Should().BeOfType<BlindIndexException>();
        caught.Message.Should().Contain("TransactWriteItems").And.Contain("'ssn_idx'");
        AssertNothing(caught);
    }

    [Fact]
    public async Task TransactionUpdate_RedactsTheIndexAttributeOfEveryReason_AndKeepsTheSdkException()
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
            .Add(table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn }))
            .Add(table.BiPlains.Update("p2").Set(x => new BiPlainUpdateModel { Label = "k" })).ExecuteAsync());

        caught.Should().BeSameAs(original);
        reasons[1].Item.Should().NotContainKey("ssn_idx").And.ContainKey("label");
        AssertNothing(caught);
    }

    [Fact]
    public async Task TransactionUpdate_ReplacesTheExceptionWhenTheSentTagRemainsInAReasonItem()
    {
        var item = OldItem();
        item["audit"] = new AttributeValue { SS = new() { "x", Tag } };
        var original = new TransactionCanceledException("cancelled") { CancellationReasons = new() { new() { Code = "ConditionalCheckFailed", Item = item } } };
        TransactionFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => DynamoDbTransactions.Write.WithLogger(_logger)
            .Add(table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = Ssn })).ExecuteAsync());

        caught.Should().BeOfType<BlindIndexException>();
        AssertNothing(caught);
    }

    [Fact]
    public async Task TransactionUpdate_OfANullSource_SendsNoTag_SoOnlyTheDeclaredAttributeIsRedacted()
    {
        var item = OldItem();
        item["audit"] = new AttributeValue { S = Tag };
        var original = new TransactionCanceledException("cancelled") { CancellationReasons = new() { new() { Code = "ConditionalCheckFailed", Item = item } } };
        TransactionFails(original);
        var table = new BiPlainTable(Client, "t", LoggedOptions());

        var caught = await Capture(() => DynamoDbTransactions.Write.WithLogger(_logger)
            .Add(table.BiPlains.Update("p1").Set(x => new BiPlainUpdateModel { Ssn = null })).ExecuteAsync());

        caught.Should().BeSameAs(original);
        item.Should().NotContainKey("ssn_idx");
    }

    private sealed class ToStringException : Exception
    {
        private readonly string _text;
        public ToStringException(string text) : base("clean") => _text = text;
        public override string ToString() => $"custom {_text}";
    }
}
