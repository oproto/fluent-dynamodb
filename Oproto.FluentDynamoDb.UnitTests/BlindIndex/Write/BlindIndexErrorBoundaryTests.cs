using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;

/// <summary>
/// The error boundary scope on its own (specification, 5.11): which tags it records, where it finds them, what it removes from
/// an item map in place and when it replaces an exception.
/// </summary>
[Trait("Category", "BlindIndex")]
public class BlindIndexErrorBoundaryTests
{
    // 64 and 16 lowercase hex digits: recognizable. "146c" is the stored text of a 13-bit index: not recognizable.
    private const string Tag64 = "a3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860";
    private const string Tag16 = "a3663c16c499ac0c";
    private const string Short = "146c";
    private const string OtherTag = "b3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860";

    private static BlindIndexErrorScope Scope(params (string Attribute, string Value)[] sent)
    {
        var scope = BlindIndexErrorScope.Create<BiPlain>()!;
        scope.RecordSentTags(sent.ToDictionary(s => s.Attribute, s => new AttributeValue { S = s.Value }));
        return scope;
    }

    private static Dictionary<string, AttributeValue> OldItem(string? tagAttribute = "ssn_idx", string tag = Tag64) => new()
    {
        ["pk"] = new AttributeValue { S = "p1" },
        ["ssn"] = new AttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) },
        [tagAttribute ?? "unused"] = new AttributeValue { S = tag },
    };

    [Fact]
    public void AnEntityWithoutABlindIndex_HasNoScope()
    {
        BlindIndexErrorScope.Create<BiControl>().Should().BeNull();
        BlindIndexErrorScope.Create<BiPlain>().Should().NotBeNull();
    }

    [Fact]
    public void TheScopeKnowsTheDeclaredIndexAttributeNamesOfEveryEntityTypeAdded()
    {
        var scope = BlindIndexErrorScope.Create<BiPlain>();
        BlindIndexErrorScope.Add<BiControl>(ref scope);
        BlindIndexErrorScope.Add<BiRotation>(ref scope);

        scope!.IndexAttributeNames.Should().BeEquivalentTo("ssn_idx", "ssn_idx2");
    }

    [Theory]
    [InlineData(Tag64, true)]
    [InlineData(Tag16, true)]
    [InlineData("A3663C16C499AC0C", true)]
    [InlineData("a3663c16c499ac0", false)]
    [InlineData(Short, false)]
    [InlineData("a3663c16c499ac0g", false)]
    [InlineData(null, false)]
    public void ATagIsRecognizableFrom16HexDigits(string? text, bool expected)
        => BlindIndexErrorScope.IsRecognizableTag(text).Should().Be(expected);

    [Fact]
    public void ARecordedTagInTheMessage_ReplacesTheException_WithoutTheTagOrTheCauseMessage()
    {
        var scope = Scope(("ssn_idx", Tag64));
        var original = new InvalidOperationException($"boom {Tag64.ToUpperInvariant()}");

        var replacement = scope.Process(original, "PutItem");

        replacement.Should().BeOfType<BlindIndexException>();
        replacement!.Message.Should().Be("DynamoDB PutItem failed for index 'ssn_idx': InvalidOperationException");
        replacement.InnerException.Should().BeNull();
        replacement.Data.Count.Should().Be(0);
        replacement.ToString().Should().NotContainEquivalentOf(Tag64);
    }

    [Fact]
    public void AnExceptionWithoutARecordedTag_IsLeftAlone()
    {
        var scope = Scope(("ssn_idx", Tag64));

        scope.Process(new InvalidOperationException("clean"), "PutItem").Should().BeNull();
        scope.Process(new InvalidOperationException($"other {Tag64[..40]}"), "PutItem").Should().BeNull("only the full text of a sent tag counts");
    }

    [Fact]
    public void ATagInADataKeyADataValueTheInnerChainOrAnAggregateMember_ReplacesTheException()
    {
        var scope = Scope(("ssn_idx", Tag64));
        var dataKey = new Exception("x"); dataKey.Data[Tag64] = "v";
        var dataValue = new Exception("x"); dataValue.Data["k"] = $"value {Tag64}";
        var inner = new Exception("outer", new Exception("middle", new Exception($"deep {Tag64}")));
        var aggregate = new AggregateException(new Exception("a"), new Exception($"b {Tag64}"));

        foreach (var exception in new[] { dataKey, dataValue, inner, aggregate })
        {
            scope.Process(exception, "BatchWriteItem").Should().BeOfType<BlindIndexException>();
        }
    }

    [Fact]
    public void ATagInAnOverriddenToString_ReplacesTheException()
    {
        Scope(("ssn_idx", Tag64)).Process(new ToStringException(Tag64), "PutItem").Should().BeOfType<BlindIndexException>();
    }

    [Fact]
    public void ADeepInnerChain_IsWalkedWithoutLooping_AndStillMatched()
    {
        var scope = Scope(("ssn_idx", Tag64));
        Exception chain = new Exception($"deep {Tag64}");
        for (var i = 0; i < 20; i++)
        {
            chain = new Exception("level", chain);
        }

        // ToString() of the root repeats every inner message, so the tag is found through the root, and the walk is limited to
        // 16 levels so that a long or cyclic chain ends.
        scope.Process(chain, "PutItem").Should().BeOfType<BlindIndexException>();
    }

    [Fact]
    public void AConditionalCheckFailedException_HasTheIndexAttributeRemovedInPlace_AndStaysTheSameObject()
    {
        var scope = Scope(("ssn_idx", Tag64));
        var original = new ConditionalCheckFailedException("The conditional request failed") { Item = OldItem() };

        var replacement = scope.Process(original, "PutItem");

        replacement.Should().BeNull("the caller rethrows the SDK exception");
        original.Item.Keys.Should().BeEquivalentTo("pk", "ssn");
        original.Message.Should().Be("The conditional request failed");
    }

    [Fact]
    public void ADeclaredIndexAttributeIsRemovedWhetherOrNotTheOperationSentATag()
    {
        var scope = BlindIndexErrorScope.Create<BiPlain>()!;
        var original = new ConditionalCheckFailedException("The conditional request failed") { Item = OldItem() };

        scope.Process(original, "DeleteItem").Should().BeNull();

        original.Item.Should().NotContainKey("ssn_idx");
        original.Item.Should().ContainKey("pk");
    }

    [Fact]
    public void ATransactionCancelledException_HasTheIndexAttributeRemovedFromEveryReasonItem()
    {
        var scope = Scope(("ssn_idx", Tag64));
        var reasons = new List<CancellationReason>
        {
            new() { Code = "None" },
            new() { Code = "ConditionalCheckFailed", Item = OldItem() },
            new() { Code = "ConditionalCheckFailed", Item = OldItem() },
        };
        var original = new TransactionCanceledException("Transaction cancelled, please refer cancellation reasons for specific reasons [None, ConditionalCheckFailed, ConditionalCheckFailed]")
        {
            CancellationReasons = reasons
        };

        scope.Process(original, "TransactWriteItems").Should().BeNull();

        reasons[0].Item.Should().BeNull();
        reasons[1].Item.Keys.Should().BeEquivalentTo("pk", "ssn");
        reasons[2].Item.Keys.Should().BeEquivalentTo("pk", "ssn");
        original.CancellationReasons.Should().BeSameAs(reasons);
    }

    [Fact]
    public void ARecordedTagUnderAnUnknownAttributeName_ReplacesTheException_AlsoInANestedMapOrList()
    {
        var scope = Scope(("ssn_idx", Tag64));
        foreach (var value in new[]
        {
            new AttributeValue { S = Tag64 },
            new AttributeValue { SS = new List<string> { "x", Tag64.ToUpperInvariant() } },
            new AttributeValue { L = new List<AttributeValue> { new() { M = new Dictionary<string, AttributeValue> { ["k"] = new() { S = Tag64 } } } } },
            new AttributeValue { M = new Dictionary<string, AttributeValue> { ["k"] = new() { L = new List<AttributeValue> { new() { S = Tag64 } } } } },
        })
        {
            var item = OldItem();
            item["dynamic"] = value;
            var original = new ConditionalCheckFailedException("The conditional request failed") { Item = item };

            var replacement = scope.Process(original, "PutItem");

            replacement.Should().BeOfType<BlindIndexException>();
            item.Should().NotContainKey("ssn_idx", "the declared name is removed first");
        }
    }

    [Fact]
    public void ATagTextThatTheOperationDidNotSend_UnderAnUnknownName_PassesAsTheSdkThrewIt()
    {
        var scope = Scope(("ssn_idx", Tag64));
        var item = OldItem();
        item["dynamic"] = new AttributeValue { S = "b" + Tag64[1..] };
        var original = new ConditionalCheckFailedException("The conditional request failed") { Item = item };

        scope.Process(original, "DeleteItem").Should().BeNull();

        item.Should().ContainKey("dynamic", "the residual of the specification, 5.11 step 8 (i)");
    }

    [Fact]
    public void AShortTag_IsNotMatchedByContent_ButItsDeclaredAttributeIsStillRemoved()
    {
        var scope = Scope(("ssn_idx", Short));
        var item = OldItem(tag: Short);
        item["dynamic"] = new AttributeValue { S = Short };
        var original = new ConditionalCheckFailedException($"failed {Short}") { Item = item };

        scope.Process(original, "PutItem").Should().BeNull();

        item.Should().NotContainKey("ssn_idx");
        item.Should().ContainKey("dynamic");
    }

    [Fact]
    public void TheMessageOfAReplacement_NamesTheErrorCodeAndStatusOfAServiceException_AndNothingElse()
    {
        var scope = Scope(("ssn_idx", Tag64));
        var original = new AmazonDynamoDBException($"boom {Tag64}", Amazon.Runtime.ErrorType.Receiver, "ThrottlingException", "req", System.Net.HttpStatusCode.BadRequest);

        var replacement = scope.Process(original, "PutItem");

        replacement!.Message.Should().Be("DynamoDB PutItem failed for index 'ssn_idx': AmazonDynamoDBException, error code ThrottlingException, status 400");
    }

    [Fact]
    public void LogFailure_LogsTheCauseTypeTheCodeAndTheStatus_NeverTheExceptionOrItsMessage()
    {
        var scope = Scope(("ssn_idx", Tag64));
        var logger = new TestHelpers.RecordingLogger();
        var original = new AmazonDynamoDBException($"boom {Tag64}", Amazon.Runtime.ErrorType.Receiver, "ThrottlingException", "req", System.Net.HttpStatusCode.BadRequest);

        scope.LogFailure(logger, "PutItem", "orders", original);

        logger.Entries.Should().ContainSingle();
        logger.Entries[0].Exception.Should().BeNull();
        logger.Strings().Should().NotContain(s => s.Text.Contains(Tag64, StringComparison.OrdinalIgnoreCase));
        var line = string.Join(" ", logger.Strings().Select(s => s.Text));
        line.Should().Contain("PutItem").And.Contain("orders").And.Contain("ssn_idx").And.Contain("AmazonDynamoDBException")
            .And.Contain("ThrottlingException").And.Contain("400");
    }

    [Fact]
    public void ARawItemOrRequest_IsRecordedLikeTheItemOfTheMapper()
    {
        var scope = BlindIndexErrorScope.Create<BiPlain>()!;
        scope.RecordSentTags(new Dictionary<string, AttributeValue>
        {
            ["ssn_idx"] = new() { S = Tag16 },
            ["other"] = new() { S = OtherTag },
        });

        scope.Process(new Exception($"x {Tag16}"), "PutItem").Should().BeOfType<BlindIndexException>();
        scope.Process(new Exception($"x {OtherTag}"), "PutItem").Should().BeNull("only the value under a declared index attribute name is a sent tag");
    }

    private sealed class ToStringException : Exception
    {
        private readonly string _text;
        public ToStringException(string text) : base("clean") => _text = text;
        public override string ToString() => $"custom {_text}";
    }
}
