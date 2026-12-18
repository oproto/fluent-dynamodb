#pragma warning disable SEC001 // the tests use [Encrypted] with an in-memory encryptor, no KMS package
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using FluentResults;
using Oproto.FluentDynamoDb.FluentResults;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.FluentResults.UnitTests;
/// <summary>
/// The FluentResults rows of the terminal matrix (specification 5.7): the <c>*AsyncResult</c> terminals delegate to the core
/// terminals, so each takes the decision of the terminal it calls. A row that works returns a successful result with the page that
/// the re-check leaves; a row that is rejected returns a failed result before any request is sent. No error of any row carries
/// the search value, the stored text or an item (message, reasons, metadata, inner exceptions, <c>ToString()</c>), and a
/// cancellation is rethrown, never turned into a result.
/// </summary>
public class BlindIndexSearchResultMatrixTests
{
    private const string Marker = "ZQ-marker-ssn/6b-fr";
    private const string Other = "987-65-4321";
    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();
    private readonly List<Dictionary<string, AttributeValue>> _stored = new();
    private readonly List<string> _requests = new();
    private string _tag = string.Empty;
    private static readonly byte[] MasterKey = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
    private static FluentDynamoDbOptions Options() =>
        new FluentDynamoDbOptions()
            .WithEncryption(new FrXorEncryptor())
            .WithBlindIndex(new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = MasterKey }));
    public BlindIndexSearchResultMatrixTests()
    {
        _client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _requests.Add("Query");
            return new QueryResponse { Items = _stored.Select(Clone).ToList(), Count = _stored.Count };
        });
        _client.ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            _requests.Add("Scan");
            return new ScanResponse { Items = _stored.Select(Clone).ToList(), Count = _stored.Count };
        });
    }
    private static Dictionary<string, AttributeValue> Clone(Dictionary<string, AttributeValue> item) =>
        item.ToDictionary(p => p.Key, p => new AttributeValue
        {
            S = p.Value.S,
            B = p.Value.B == null ? null : new MemoryStream(p.Value.B.ToArray()),
        });
    /// <summary>A table with a genuine item and a false positive that carries the same index text.</summary>
    private async Task<FrBiTable> SeedAsync(FrBiTable? table = null)
    {
        table ??= new FrBiTable(_client, "t", Options());
        var puts = new List<PutItemRequest>();
        _client.PutItemAsync(Arg.Do<PutItemRequest>(puts.Add), Arg.Any<CancellationToken>()).Returns(new PutItemResponse());
        await table.FrBis.Put(new FrBi { Pk = "genuine", Ssn = Marker }).PutAsync();
        await table.FrBis.Put(new FrBi { Pk = "false-positive", Ssn = Other }).PutAsync();
        _stored.Add(puts[0].Item);
        _stored.Add(puts[1].Item);
        _stored[1]["ssn_idx"] = new AttributeValue { S = _stored[0]["ssn_idx"].S };
        _tag = _stored[0]["ssn_idx"].S;
        return table;
    }
    private sealed record Row(string Id, string? RejectedWith, Func<FrBiTable, Task<IResultBase>> Run, Func<IResultBase, IReadOnlyList<string>>? Pks = null);
    private static IReadOnlyList<string> PksOf(IResultBase result) => ((Result<List<FrBi>>)result).Value.Select(e => e.Pk).ToList();
    private static readonly Row[] Rows =
    {
        new("F01-QueryToListAsyncResult", null,
            async t => await t.FrBis.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToListAsyncResult(), PksOf),
        new("F02-ScanToListAsyncResult", null,
            async t => await t.FrBis.Scan().WithFilter(x => x.Ssn == Marker).ToListAsyncResult(), PksOf),
        new("F03-QueryToCompositeEntityListAsyncResult", "ToCompositeEntityListAsync",
            async t => await t.FrBis.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToCompositeEntityListAsyncResult()),
        new("F04-QueryToCompositeEntityAsyncResult", "ToCompositeEntityAsync",
            async t => await t.FrBis.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToCompositeEntityAsyncResult()),
        new("F05-ScanToCompositeEntityListAsyncResult", "ToCompositeEntityListAsync",
            async t => await t.FrBis.Scan().WithFilter(x => x.Ssn == Marker).ToCompositeEntityListAsyncResult()),
        new("F06-QueryCountToListAsyncResult", "Count()",
            async t => await t.FrBis.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).Count().ToListAsyncResult()),
        new("F07-ScanCountToListAsyncResult", "Count()",
            async t => await t.FrBis.Scan().WithFilter(x => x.Ssn == Marker).Count().ToListAsyncResult()),
        new("F08-QueryManualProjectionToListAsyncResult", "WithProjection()",
            async t => await t.FrBis.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).WithProjection("pk").ToListAsyncResult()),
        new("F09-ScanManualProjectionToListAsyncResult", "WithProjection()",
            async t => await t.FrBis.Scan().WithFilter(x => x.Ssn == Marker).WithProjection("pk").ToListAsyncResult()),
    };
    public static IEnumerable<object[]> RowIds() => Rows.Select(r => new object[] { r.Id });
    [Theory]
    [MemberData(nameof(RowIds))]
    public async Task EveryFluentResultsRow_TakesTheDecisionOfTheTerminalItCalls(string id)
    {
        var row = Rows.Single(r => r.Id == id);
        var table = await SeedAsync();
        var result = await row.Run(table);
        if (row.RejectedWith == null)
        {
            result.IsSuccess.Should().BeTrue();
            row.Pks!(result).Should().Equal(new[] { "genuine" }, "the false positive is dropped by the re-check");
            _requests.Should().ContainSingle("one search is one request");
            return;
        }
        result.IsFailed.Should().BeTrue();
        var error = result.Errors.Should().ContainSingle().Subject.Should().BeOfType<UnexpectedError>(
            "the rejection is a plain InvalidOperationException, which the mapping must not mistake for another error").Subject;
        error.Message.Should().Contain(row.RejectedWith).And.Contain("blind index");
        error.InnerException.Should().BeOfType<InvalidOperationException>();
        AssertNoMarker(result, Marker, _tag);
        _requests.Should().BeEmpty("nothing is sent");
    }
    [Fact]
    public void TheFluentResultsTerminals_AreAllInTheRows()
    {
        var terminals = typeof(FluentResultsExtensions).GetMethods()
            .Where(m => m.IsDefined(typeof(System.Runtime.CompilerServices.ExtensionAttribute), false))
            .Where(m => m.GetParameters()[0].ParameterType.IsGenericType &&
                        (m.GetParameters()[0].ParameterType.GetGenericTypeDefinition() == typeof(QueryRequestBuilder<>) ||
                         m.GetParameters()[0].ParameterType.GetGenericTypeDefinition() == typeof(ScanRequestBuilder<>)))
            .Select(m => m.Name + "(" + m.GetParameters()[0].ParameterType.Name.Split('`')[0] + ")")
            .Distinct().OrderBy(n => n).ToList();
        terminals.Should().Equal(
            "ToCompositeEntityAsyncResult(QueryRequestBuilder)",
            "ToCompositeEntityListAsyncResult(QueryRequestBuilder)",
            "ToCompositeEntityListAsyncResult(ScanRequestBuilder)",
            "ToListAsyncResult(QueryRequestBuilder)",
            "ToListAsyncResult(ScanRequestBuilder)");
    }
    // ----- failures of the DynamoDB call: the mapping carries no tag, no value, no item content -----
    public static IEnumerable<object[]> Echoes() =>
        from terminal in new[] { "Query", "Scan" }
        from variant in new[] { "Message", "Data", "Inner", "Aggregate" }
        select new object[] { terminal, variant };
    [Theory]
    [MemberData(nameof(Echoes))]
    public async Task AFailedSearch_BecomesAFailedResult_WithoutTheValueTheTagOrTheItem(string terminal, string variant)
    {
        var table = await SeedAsync();
        _stored.Clear();
        var text = $"echo {Marker} with {_tag}";
        Exception failure = variant switch
        {
            "Message" => new AmazonDynamoDBException(text),
            "Data" => WithData(text),
            "Inner" => new AmazonDynamoDBException("outer", new InvalidOperationException("middle", new Exception(text))),
            _ => new AggregateException(new Exception($"first {Marker}"), new Exception(_tag)),
        };
        _client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>()).Returns<QueryResponse>(_ => throw failure);
        _client.ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>()).Returns<ScanResponse>(_ => throw failure);
        var result = terminal == "Query"
            ? await table.FrBis.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToListAsyncResult()
            : await table.FrBis.Scan().WithFilter(x => x.Ssn == Marker).ToListAsyncResult();
        result.IsFailed.Should().BeTrue();
        AssertNoMarker(result, Marker, _tag, _tag.ToUpperInvariant());
    }
    [Fact]
    public async Task AFailedSearch_WithAnItemMap_ReachesTheMappingWithoutTheIndexAttribute()
    {
        var table = await SeedAsync();
        var sdk = new ConditionalCheckFailedException("The conditional request failed")
        {
            Item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p1" }, ["ssn_idx"] = new() { S = _tag } },
        };
        _client.ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>()).Returns<ScanResponse>(_ => throw sdk);
        var result = await table.FrBis.Scan().WithFilter(x => x.Ssn == Marker).ToListAsyncResult();
        result.IsFailed.Should().BeTrue();
        sdk.Item.Should().NotContainKey("ssn_idx");
        AssertNoMarker(result, Marker, _tag);
    }
    [Theory]
    [InlineData("Query")]
    [InlineData("Scan")]
    public async Task ACancelledSearch_IsRethrown_NotTurnedIntoAResult(string terminal)
    {
        var table = await SeedAsync();
        var original = new TaskCanceledException($"cancelled {Marker} {_tag}", new TimeoutException("timed out"));
        _client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>()).Returns<QueryResponse>(_ => throw original);
        _client.ScanAsync(Arg.Any<ScanRequest>(), Arg.Any<CancellationToken>()).Returns<ScanResponse>(_ => throw original);
        var thrown = await Record.ExceptionAsync(() => terminal == "Query"
            ? table.FrBis.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToListAsyncResult()
            : table.FrBis.Scan().WithFilter(x => x.Ssn == Marker).ToListAsyncResult());
        thrown.Should().BeSameAs(original, "a cancellation is never replaced, wrapped or mapped");
    }
    [Fact]
    public async Task AFailingHasher_BecomesAFailedResult_WithoutTheValue()
    {
        var hasher = new FrDelegateHasher(() => throw new InvalidOperationException($"kms said no for {Marker}"));
        var table = new FrBiTable(_client, "t", new FluentDynamoDbOptions().WithEncryption(new FrXorEncryptor()).WithBlindIndex(hasher));
        var result = await table.FrBis.Scan().WithFilter(x => x.Ssn == Marker).ToListAsyncResult();
        result.IsFailed.Should().BeTrue();
        AssertNoMarker(result, Marker);
        _requests.Should().BeEmpty();
    }
    private static Exception WithData(string text)
    {
        var exception = new AmazonDynamoDBException("clean");
        exception.Data[text] = text;
        return exception;
    }
    private static void AssertNoMarker(IResultBase result, params string[] markers)
    {
        var strings = new List<string>();
        foreach (var error in result.Errors)
        {
            Collect(error, strings);
            if (error is DynamoDbError dynamoError)
            {
                for (var inner = dynamoError.InnerException; inner != null; inner = inner.InnerException)
                {
                    strings.Add(inner.Message);
                    strings.Add(inner.ToString());
                    foreach (System.Collections.DictionaryEntry entry in inner.Data)
                    {
                        strings.Add($"{entry.Key}={entry.Value}");
                    }
                    if (inner is AggregateException aggregate)
                    {
                        strings.AddRange(aggregate.InnerExceptions.SelectMany(e => new[] { e.Message, e.ToString() }));
                    }
                }
            }
        }
        strings.Where(s => markers.Any(m => s.Contains(m, StringComparison.OrdinalIgnoreCase))).Should().BeEmpty();
    }
    private static void Collect(IReason reason, List<string> strings)
    {
        strings.Add(reason.Message);
        foreach (var metadata in reason.Metadata)
        {
            strings.Add($"{metadata.Key}={metadata.Value}");
        }
        if (reason is IError error)
        {
            strings.Add(error.ToString() ?? string.Empty);
            foreach (var child in error.Reasons)
            {
                Collect(child, strings);
            }
        }
    }
}
/// <summary>A hasher whose MAC is a delegate, to make it fail.</summary>
internal sealed class FrDelegateHasher : IBlindIndexHasher
{
    private readonly Func<byte[]> _mac;
    public FrDelegateHasher(Func<byte[]> mac) => _mac = mac;
    public IReadOnlyList<int> KeyVersions => new[] { 1 };
    public Task<byte[]> ComputeMacAsync(ReadOnlyMemory<byte> message, int keyVersion, string? effectiveContextId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_mac());
}
