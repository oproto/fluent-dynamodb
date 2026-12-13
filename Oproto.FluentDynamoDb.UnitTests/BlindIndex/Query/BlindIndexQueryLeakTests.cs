using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.UnitTests.TestHelpers;
namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Query;

/// <summary>
/// The leak tests of the search path (specification 5.11, 12). A marker (a text with characters outside 0-9a-f) is the search
/// value, and the tag of the marker is the stored text that the request carries. Neither may appear in <c>Message</c>,
/// <c>ToString()</c>, <c>Data</c>, any inner or aggregate exception, or any call of a recording logger, for every failure
/// of a search: the hasher, the value, the SDK call, a cancellation.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexQueryLeakTests : BlindIndexQueryTestBase
{
    private const string Marker = "ZQ-marker-ssn/qz9";
    private readonly RecordingLogger _logger = new();
    private string _tag = string.Empty;

    private async Task<BiqTable> TableAsync()
    {
        var local = LocalWith(1);
        _tag = (await BlindIndexAlgorithm.ComputeStoredValueAsync(local, null, "ssn_idx", BlindIndexNormalization.None, 256, 1, Marker))!;
        return new BiqTable(Client, "t", Options().WithLogger(_logger));
    }

    private void AssertNothing(Exception? seen)
    {
        LeakChain.AssertNoMarker(seen, _logger, Marker, _tag, _tag.ToUpperInvariant());
        _logger.Entries.Should().OnlyContain(e => e.Exception == null, "no log call of a search receives the exception object");
    }

    private void SearchFails(Exception exception)
    {
        Client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>()).Returns<QueryResponse>(_ => throw exception);
        Client.ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>()).Returns<ScanResponse>(_ => throw exception);
    }

    private string Both => $"echo {Marker} with {_tag}";

    private Exception WithBoth(string variant) => variant switch
    {
        "Message" => new AmazonDynamoDBException(Both),
        "UpperCaseTag" => new AmazonDynamoDBException($"echo {Marker} with {_tag.ToUpperInvariant()}"),
        "ToString" => new ToStringException(Both),
        "DataKey" => WithData(Both, "v"),
        "DataValue" => WithData("k", Both),
        "Inner" => new AmazonDynamoDBException("outer", new InvalidOperationException("middle", new Exception(Both))),
        "Aggregate" => new AggregateException(new Exception($"first {Marker}"), new Exception(_tag)),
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

    // ----- the SDK call fails after the stored text is in the request -----

    [Theory]
    [MemberData(nameof(Variants))]
    public async Task Query_WhenTheSdkEchoesTheTagAndTheValue_TheCallerGetsASanitizedException(string variant)
    {
        var table = await TableAsync();
        SearchFails(WithBoth(variant));

        var caught = await Capture(() => table.SsnIndex.Query<Biq>(x => x.Ssn == Marker).ToListAsync());

        caught.Should().BeOfType<DynamoDbMappingException>();
        caught.InnerException.Should().BeOfType<BlindIndexException>();
        caught.InnerException!.InnerException.Should().BeNull();
        AssertNothing(caught);
    }

    [Theory]
    [MemberData(nameof(Variants))]
    public async Task Scan_WhenTheSdkEchoesTheTagAndTheValue_TheCallerGetsASanitizedException(string variant)
    {
        var table = await TableAsync();
        SearchFails(WithBoth(variant));

        var caught = await Capture(() => table.Biqs.Scan().WithFilter(x => x.SsnIndex == Marker).ToListAsync());

        caught.Should().BeOfType<DynamoDbMappingException>();
        caught.InnerException.Should().BeOfType<BlindIndexException>();
        AssertNothing(caught);
    }

    [Fact]
    public async Task ACleanSdkFailure_KeepsItsType_AndTheLogHoldsNeitherTheTagNorTheValue()
    {
        var table = await TableAsync();
        var sdk = new ProvisionedThroughputExceededException("slow down");
        SearchFails(sdk);

        var caught = await Capture(() => table.Biqs.Scan().WithFilter(x => x.Ssn == Marker).ToListAsync());

        caught.Should().BeOfType<DynamoDbMappingException>();
        caught.InnerException.Should().BeSameAs(sdk, "the SDK exception type stays when it holds nothing that was sent");
        LeakChain.AssertNoMarker(null, _logger, Marker, _tag);
        _logger.Entries.Should().OnlyContain(e => e.Exception == null);
        _logger.Entries.Should().Contain(e => e.Level == Oproto.FluentDynamoDb.Logging.LogLevel.Error,
            "the failure is logged with the cause type and the error code only");
    }

    [Fact]
    public async Task AnItemMapOfAnSdkException_LosesTheIndexAttribute_InPlace_AndTheTypeStays()
    {
        var table = await TableAsync();
        var sdk = new ConditionalCheckFailedException("The conditional request failed")
        {
            Item = new Dictionary<string, AttributeValue>
            {
                ["pk"] = new() { S = "p1" },
                ["label"] = new() { S = "kept" },
                ["ssn_idx"] = new() { S = _tag },
            },
        };
        SearchFails(sdk);

        var caught = await Capture(() => table.Biqs.Scan().WithFilter(x => x.Ssn == Marker).ToListAsync());

        caught.InnerException.Should().BeSameAs(sdk);
        sdk.Item.Should().NotContainKey("ssn_idx");
        sdk.Item.Should().ContainKey("label");
        AssertNothing(caught);
    }

    /// <summary>
    /// Maintainer decision on BI-6A-RF-001: a cancellation is never replaced (specification 5.11, item 7), as on the write
    /// paths. An HTTP timeout is a <see cref="TaskCanceledException"/> with a <see cref="TimeoutException"/> inside, and callers
    /// tell it from their own cancellation by that shape. The exception object that the SDK threw reaches the caller untouched.
    /// What the library itself produces for the failure (its log calls) holds neither the value nor the tag. An exception that
    /// a token source or a custom transport creates with request content in its message is outside what the library can
    /// sanitize.
    /// </summary>
    [Theory]
    [InlineData("Query", "OperationCanceled")]
    [InlineData("Query", "TaskCanceled")]
    [InlineData("Query", "Timeout")]
    [InlineData("Scan", "OperationCanceled")]
    [InlineData("Scan", "TaskCanceled")]
    [InlineData("Scan", "Timeout")]
    public async Task ACancelledSearch_PassesTheSameExceptionObjectUnchanged_AndTheLibraryOutputsHoldNeitherTheValueNorTheTag(
        string operation, string kind)
    {
        var table = await TableAsync();
        var text = $"cancelled {Marker} {_tag}";
        Exception original = kind switch
        {
            "OperationCanceled" => new OperationCanceledException(text),
            "TaskCanceled" => new TaskCanceledException(text),
            _ => new TaskCanceledException(text, new TimeoutException("timed out")),
        };
        original.Data["probe"] = "kept";
        SearchFails(original);

        var caught = await Capture(() => operation == "Query"
            ? table.SsnIndex.Query<Biq>(x => x.Ssn == Marker).ToListAsync()
            : table.Biqs.Scan().WithFilter(x => x.Ssn == Marker).ToListAsync());

        caught.Should().BeSameAs(original, "a cancellation is never replaced and never wrapped");
        caught.Message.Should().Be(text, "the exception is the one the SDK threw, untouched");
        caught.InnerException.Should().BeSameAs(original.InnerException, "the timeout shape that callers rely on stays");
        caught.Data.Count.Should().Be(1, "Data is not touched");
        caught.Data["probe"].Should().Be("kept");
        // what the library produced for this failure: the recording logger saw it once, without the exception object
        _logger.Entries.Where(e => e.Level == Oproto.FluentDynamoDb.Logging.LogLevel.Error).Should().ContainSingle(
            "the cancellation is logged once like every other failure of the call");
        _logger.Entries.Should().OnlyContain(e => e.Exception == null, "no log call receives the exception object");
        var logged = _logger.Strings().ToList();
        logged.Should().NotContain(s => s.Text.Contains(text, StringComparison.Ordinal), "nor the message of the exception");
        logged.Should().Contain(s => s.Text.Contains(original.GetType().Name), "the safe line names the type of the cause");
        // the library's own outputs are the log calls: the terminal does not convert a cancellation into another exception
        LeakChain.AssertNoMarker(null, _logger, Marker, _tag, _tag.ToUpperInvariant());
    }

    // ----- the hasher and the value -----

    [Fact]
    public async Task AFailingHasher_GivesASanitizedException_WithoutTheValueTheTagOrTheCauseMessage()
    {
        var hasher = new DelegateBlindIndexHasher((_, _, _, _) => throw new InvalidOperationException($"kms said no for {Marker}"));
        _tag = "0".PadLeft(64, '0');
        var table = new BiqTable(Client, "t", Options(hasher).WithLogger(_logger));

        var caught = await Capture(() => table.Biqs.Scan().WithFilter(x => x.Ssn == Marker).ToListAsync());

        caught.Should().BeOfType<DynamoDbMappingException>();
        caught.InnerException.Should().BeOfType<BlindIndexException>();
        caught.InnerException!.Message.Should().Contain("ssn_idx").And.Contain(nameof(InvalidOperationException));
        AssertNothing(caught);
        Searches.Should().BeEmpty("no request is sent when the hash cannot be computed");
    }

    [Fact]
    public async Task ACancelledHasher_IsABareCancellation()
    {
        var hasher = new DelegateBlindIndexHasher((_, _, _, _) => throw new OperationCanceledException($"cancelled {Marker}"));
        _tag = "0".PadLeft(64, '0');
        var table = new BiqTable(Client, "t", Options(hasher).WithLogger(_logger));

        var caught = await Capture(() => table.Biqs.Scan().WithFilter(x => x.Ssn == Marker).ToListAsync());

        caught.Should().BeAssignableTo<OperationCanceledException>();
        AssertNothing(caught);
        Searches.Should().BeEmpty();
    }

    [Fact]
    public async Task AHasherThatReturnsAWrongMac_GivesASanitizedException()
    {
        var hasher = new DelegateBlindIndexHasher((_, _, _, _) => Task.FromResult(new byte[5]));
        _tag = "0".PadLeft(64, '0');
        var table = new BiqTable(Client, "t", Options(hasher).WithLogger(_logger));

        var caught = await Capture(() => table.Biqs.Scan().WithFilter(x => x.Ssn == Marker).ToListAsync());

        caught.InnerException.Should().BeOfType<BlindIndexException>();
        AssertNothing(caught);
    }

    [Fact]
    public async Task AValueThatIsNotValidUnicode_Throws_WithoutTheValue()
    {
        var table = await TableAsync();
        var bad = Marker + "\udc00";

        var caught = await Capture(() => { table.Biqs.Scan().WithFilter(x => x.Ssn == bad); return Task.CompletedTask; });

        caught.Should().BeOfType<BlindIndexException>();
        AssertNothing(caught);
    }

    [Fact]
    public async Task AnEmptyValue_AfterNormalization_Throws_WithoutTheValue()
    {
        var table = new BiqDualTable(Client, "t", Options().WithLogger(_logger));
        _tag = "0".PadLeft(64, '0');
        var letters = "ZQ-marker-xyz";

        var caught = await Capture(() => { table.BiqDuals.Scan().WithFilter(x => x.Ssn == letters); return Task.CompletedTask; });

        caught.Should().BeOfType<BlindIndexException>();
        LeakChain.AssertNoMarker(caught, _logger, letters, "marker");
    }

    // ----- a search that works logs neither the value nor the tag -----

    [Fact]
    public async Task ASearchThatWorks_LogsNeitherTheValueNorTheTag()
    {
        var table = await TableAsync();
        Stored.Add(await StoredItemAsync(() => table.Biqs.Put(new Biq { Pk = "p", Ssn = Marker }).PutAsync()));

        var result = await table.SsnIndex.Query<Biq>(x => x.Ssn == Marker).ToListAsync();

        result.Should().ContainSingle();
        _logger.Entries.Should().NotBeEmpty("the test needs a logger that actually saw the translation");
        LeakChain.AssertNoMarker(null, _logger, Marker, _tag, _tag.ToUpperInvariant());
    }

    // ----- the rejected terminals hold no value -----

    [Fact]
    public async Task ARejectedTerminal_HoldsNeitherTheValueNorTheTag()
    {
        var table = await TableAsync();

        var caught = await Capture(() => table.Biqs.Scan().WithFilter(x => x.Ssn == Marker).ToDynamoDbResponseAsync());

        AssertNothing(caught);
        Searches.Should().BeEmpty();
    }
}

/// <summary>An exception whose <c>ToString()</c> is a fixed text, to put a tag where only <c>ToString()</c> shows it.</summary>
internal sealed class ToStringException : AmazonDynamoDBException
{
    private readonly string _text;
    public ToStringException(string text) : base("clean") => _text = text;
    public override string ToString() => _text;
}
