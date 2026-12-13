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
/// The leak tests of the terminals that PR 6b adds (specification 5.11, 12): the projection terminals and the rejected
/// terminals. A marker (a text with characters outside 0-9a-f) is the search value and the tag of the marker is the stored text
/// that the request carries. Neither may appear in <c>Message</c>, <c>ToString()</c>, <c>Data</c>, any inner or aggregate
/// exception or any call of a recording logger. A builder typed on a projection is the case that the entity tests do not
/// reach: its own metadata does not list the index property, so the error boundary must learn the attribute name from the search.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexTerminalLeakTests : BlindIndexQueryTestBase
{
    private const string Marker = "ZQ-marker-ssn/6b7";
    private readonly RecordingLogger _logger = new();
    private string _tag = string.Empty;
    private async Task<BiqTable> TableAsync()
    {
        _tag = (await BlindIndexAlgorithm.ComputeStoredValueAsync(LocalWith(1), null, "ssn_idx", BlindIndexNormalization.None, 256, 1, Marker))!;
        return new BiqTable(Client, "t", Options().WithLogger(_logger));
    }
    private void AssertNothing(Exception? seen)
    {
        LeakChain.AssertNoMarker(seen, _logger, Marker, _tag, _tag.ToUpperInvariant());
        _logger.Entries.Should().OnlyContain(e => e.Exception == null, "no log call of a search receives the exception object");
    }
    private void QueryFails(Exception exception) =>
        Client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>()).Returns<QueryResponse>(_ => throw exception);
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
    public static IEnumerable<object[]> Failures() =>
        from terminal in new[] { "ProjectionTyped", "EntityAndProjection", "Discriminated" }
        from variant in new[] { "Message", "UpperCaseTag", "ToString", "DataKey", "DataValue", "Inner", "Aggregate" }
        select new object[] { terminal, variant };
    public static IEnumerable<object[]> Terminals() =>
        new[] { "ProjectionTyped", "EntityAndProjection", "Discriminated" }.Select(t => new object[] { t });
    private async Task<object> RunAsync(string terminal)
    {
        var table = await TableAsync();
        return terminal switch
        {
            "ProjectionTyped" => await table.SsnIndex.Query<BiqSummary>(x => x.Ssn == Marker).ToListAsync(),
            "EntityAndProjection" => await table.Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToListAsync<Biq, BiqSummary>(),
            "Discriminated" => await new BiqDiscTable(Client, "t", Options().WithLogger(_logger)).BiqDiscs.Query(x => x.Pk == "p")
                .WithFilter(x => x.Ssn == Marker).ToDiscriminatedListAsync<BiqDisc, BiqDiscSummary>(),
            _ => throw new ArgumentOutOfRangeException(nameof(terminal)),
        };
    }
    // ----- the SDK call fails after the stored text is in the request -----
    [Theory]
    [MemberData(nameof(Failures))]
    public async Task AProjectionTerminal_WhenTheSdkEchoesTheTagAndTheValue_GivesASanitizedException(string terminal, string variant)
    {
        _ = await TableAsync();
        QueryFails(WithBoth(variant));
        var caught = await Capture(() => RunAsync(terminal));
        caught.Should().BeOfType<DynamoDbMappingException>();
        caught.InnerException.Should().BeOfType<BlindIndexException>("the tag was recognized, also for a builder typed on a projection");
        caught.InnerException!.InnerException.Should().BeNull();
        AssertNothing(caught);
    }
    [Theory]
    [MemberData(nameof(Terminals))]
    public async Task AProjectionTerminal_CleanSdkFailure_KeepsItsType_AndTheLogHoldsNeitherTheTagNorTheValue(string terminal)
    {
        _ = await TableAsync();
        var sdk = new ProvisionedThroughputExceededException("slow down");
        QueryFails(sdk);
        var caught = await Capture(() => RunAsync(terminal));
        caught.Should().BeOfType<DynamoDbMappingException>();
        caught.InnerException.Should().BeSameAs(sdk);
        AssertNothing(caught);
        _logger.Entries.Should().Contain(e => e.Level == Oproto.FluentDynamoDb.Logging.LogLevel.Error);
    }
    [Theory]
    [MemberData(nameof(Terminals))]
    public async Task AProjectionTerminal_ItemMapOfAnSdkException_LosesTheIndexAttribute_InPlace(string terminal)
    {
        _ = await TableAsync();
        var sdk = new ConditionalCheckFailedException("The conditional request failed")
        {
            Item = new Dictionary<string, AttributeValue>
            {
                ["pk"] = new() { S = "p1" },
                ["ssn_idx"] = new() { S = _tag },
            },
        };
        QueryFails(sdk);
        var caught = await Capture(() => RunAsync(terminal));
        caught.InnerException.Should().BeSameAs(sdk, "the SDK type stays when only the declared attribute had to go");
        sdk.Item.Should().NotContainKey("ssn_idx").And.ContainKey("pk");
        AssertNothing(caught);
    }
    /// <summary>
    /// A cancellation is never replaced (specification 5.11, item 7; decision of PR 6a): the exception object that the SDK threw
    /// reaches the caller of a projection terminal untouched, and what the library logs holds neither the value nor the tag.
    /// </summary>
    [Theory]
    [InlineData("ProjectionTyped", "OperationCanceled")]
    [InlineData("EntityAndProjection", "TaskCanceled")]
    [InlineData("Discriminated", "Timeout")]
    public async Task AProjectionTerminal_Cancellation_PassesTheSameExceptionObjectUnchanged(string terminal, string kind)
    {
        _ = await TableAsync();
        var text = $"cancelled {Marker} {_tag}";
        Exception original = kind switch
        {
            "OperationCanceled" => new OperationCanceledException(text),
            "TaskCanceled" => new TaskCanceledException(text),
            _ => new TaskCanceledException(text, new TimeoutException("timed out")),
        };
        QueryFails(original);
        var caught = await Capture(() => RunAsync(terminal));
        caught.Should().BeSameAs(original);
        caught.InnerException.Should().BeSameAs(original.InnerException);
        _logger.Entries.Should().OnlyContain(e => e.Exception == null);
        _logger.Strings().Should().NotContain(s => s.Text.Contains(text, StringComparison.Ordinal));
        LeakChain.AssertNoMarker(null, _logger, Marker, _tag, _tag.ToUpperInvariant());
    }
    // ----- the hasher fails before a request exists -----
    [Fact]
    public async Task AProjectionTerminal_WithAFailingHasher_GivesASanitizedException_AndSendsNothing()
    {
        var hasher = new DelegateBlindIndexHasher((_, _, _, _) => throw new InvalidOperationException($"kms said no for {Marker}"));
        _tag = "0".PadLeft(64, '0');
        var table = new BiqTable(Client, "t", Options(hasher).WithLogger(_logger));
        var caught = await Capture(() => table.Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToListAsync<Biq, BiqSummary>());
        caught.Should().BeOfType<DynamoDbMappingException>();
        caught.InnerException.Should().BeOfType<BlindIndexException>();
        AssertNothing(caught);
        Searches.Should().BeEmpty();
    }
    [Fact]
    public async Task AProjectionTerminal_WithACancelledHasher_IsABareCancellation()
    {
        var hasher = new DelegateBlindIndexHasher((_, _, _, _) => throw new OperationCanceledException($"cancelled {Marker}"));
        _tag = "0".PadLeft(64, '0');
        var table = new BiqTable(Client, "t", Options(hasher).WithLogger(_logger));
        var caught = await Capture(() => table.Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToListAsync<Biq, BiqSummary>());
        caught.Should().BeAssignableTo<OperationCanceledException>();
        AssertNothing(caught);
        Searches.Should().BeEmpty();
    }
    // ----- a search that works holds neither the value nor the tag (the rejected terminals are pinned by the matrix: no inner exception, no Data, no value) -----
    [Theory]
    [MemberData(nameof(Terminals))]
    public async Task AProjectionSearchThatWorks_LogsNeitherTheValueNorTheTag(string terminal)
    {
        var table = await TableAsync();
        Stored.Add(await StoredItemAsync(() => table.Biqs.Put(new Biq { Pk = "p", Ssn = Marker }).PutAsync()));
        if (terminal == "Discriminated")
        {
            // the same table class cannot hold the discriminated entity: the item of the other table is written by its own table
            var disc = new BiqDiscTable(Client, "t", Options().WithLogger(_logger));
            Stored.Clear();
            Stored.Add(await StoredItemAsync(() => disc.BiqDiscs.Put(new BiqDisc { Pk = "p", Ssn = Marker }).PutAsync()));
        }
        var result = (System.Collections.IList)await RunAsync(terminal);
        result.Count.Should().Be(1);
        _logger.Entries.Should().NotBeEmpty("the test needs a logger that actually saw the terminal");
        LeakChain.AssertNoMarker(null, _logger, Marker, _tag, _tag.ToUpperInvariant());
    }
}
