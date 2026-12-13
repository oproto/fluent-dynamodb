using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Pagination;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Context;
namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Query;
/// <summary>
/// One row of the terminal and result-shape matrix of the specification (5.7): the terminal or option, and what a search by a
/// blind index does with it. <see cref="RejectedWith"/> is <c>null</c> for a row that works (the terminal sends one request and
/// re-checks every item), and otherwise the text that the rejection names (the terminal), thrown before any request is sent.
/// </summary>
public sealed record MatrixRow(
    string Id,
    string Terminal,
    string? RejectedWith,
    Func<BlindIndexTerminalMatrixTests, Task<IReadOnlyList<string>>> Run)
{
    public bool Works => RejectedWith == null;
    public override string ToString() => Id;
}
/// <summary>
/// The table-driven test of the terminal matrix (specification 5.7, 12): one test per row. A row that works returns the page
/// that the re-check leaves (the server returned a genuine item and a false positive that carries the same index text), sends
/// exactly one request and records only the surviving items in the operation context. A row that is rejected throws
/// <see cref="InvalidOperationException"/> that names the terminal, before any request is sent, without the search value, an
/// inner exception or <c>Data</c>. The guard test <see cref="BlindIndexTerminalMatrixGuardTests"/> fails when a public
/// terminal of the Query or Scan builders is not classified in this matrix.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexTerminalMatrixTests : BlindIndexQueryTestBase
{
    internal const string Marker = "ZQ-matrix-ssn/321";
    private const string Other = "987-65-4321";
    internal BiqTable Table() => new(Client, "t", Options());
    /// <summary>
    /// A table with a genuine item and a false positive: both carry the index text of the search, only the first one's
    /// decrypted source is the search value (the second is the case of a collision or of a stale index).
    /// </summary>
    internal async Task<BiqTable> SeedAsync()
    {
        var table = Table();
        Stored.Add(await StoredItemAsync(() => table.Biqs.Put(new Biq { Pk = "genuine", Ssn = Marker, Label = "l" }).PutAsync()));
        Stored.Add(await StoredItemAsync(() => table.Biqs.Put(new Biq { Pk = "false-positive", Ssn = Other, Label = "l" }).PutAsync()));
        Stored[1]["ssn_idx"] = new AttributeValue { S = Stored[0]["ssn_idx"].S };
        return table;
    }
    internal async Task<BiqDiscTable> SeedDiscriminatedAsync()
    {
        var table = new BiqDiscTable(Client, "t", Options());
        Stored.Add(await StoredItemAsync(() => table.BiqDiscs.Put(new BiqDisc { Pk = "genuine", Ssn = Marker }).PutAsync()));
        Stored.Add(await StoredItemAsync(() => table.BiqDiscs.Put(new BiqDisc { Pk = "false-positive", Ssn = Other }).PutAsync()));
        Stored[1]["ssn_idx"] = new AttributeValue { S = Stored[0]["ssn_idx"].S };
        // an item of another entity type with the same index text: a discriminated projection skips it
        Stored.Add(Clone(Stored[0]));
        Stored[2]["pk"] = new AttributeValue { S = "other-kind" };
        Stored[2]["kind"] = new AttributeValue { S = "other" };
        return table;
    }
    internal static IReadOnlyList<string> Pks(IEnumerable<string> pks) => pks.ToList();
    private static async Task<IReadOnlyList<string>> Drop<T>(Task<T> terminal)
    {
        await terminal.ConfigureAwait(false);
        return Array.Empty<string>();
    }
    private static readonly AsyncLocal<object?> ContextOwner = new();
    /// <summary>
    /// The context that the last operation of the flow assigned. The rows seed their table with <c>Put</c> first, which assigns a
    /// context of its own, so the first context (what <see cref="OperationContextCapture"/> returns) is not the search's.
    /// </summary>
    private static async Task<OperationContextData?> LastContextAsync(Func<Task> operation)
    {
        var owner = new object();
        OperationContextData? last = null;
        void Handler(OperationContextData? context)
        {
            if (ReferenceEquals(ContextOwner.Value, owner))
            {
                last = context;
            }
        }
        DynamoDbOperationContextDiagnostics.ContextAssigned += Handler;
        ContextOwner.Value = owner;
        try
        {
            await operation().ConfigureAwait(false);
            return last;
        }
        finally
        {
            DynamoDbOperationContextDiagnostics.ContextAssigned -= Handler;
            ContextOwner.Value = null;
        }
    }
    private static Task<IReadOnlyList<string>> Sync(Action action)
    {
        action();
        return Task.FromResult<IReadOnlyList<string>>(Array.Empty<string>());
    }
    private static QueryRequest PrebuiltWithProjection() => new() { ProjectionExpression = "pk" };
    /// <summary>The rows of the matrix. The ids are the names of the tests.</summary>
    internal static readonly MatrixRow[] Rows =
    {
        // ----- rows that work: one request, every item re-checked -----
        new("Q01-QueryEntityToListAsync-GsiKeyCondition", "ToListAsync() of an entity Query, a key condition of the GSI", null,
            async t => Pks((await (await t.SeedAsync()).SsnIndex.Query<Biq>(x => x.Ssn == Marker).ToListAsync()).Select(e => e.Pk))),
        new("Q02-QueryEntityToListAsync-Filter", "ToListAsync() of an entity Query, a filter", null,
            async t => Pks((await (await t.SeedAsync()).Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToListAsync()).Select(e => e.Pk))),
        new("Q03-ScanEntityToListAsync-Filter", "ToListAsync() of an entity Scan", null,
            async t => Pks((await (await t.SeedAsync()).Biqs.Scan().WithFilter(x => x.Ssn == Marker).ToListAsync()).Select(e => e.Pk))),
        new("Q04-ProjectionTypedQueryToListAsync", "ToListAsync() of a Query typed on a projection that lists the source", null,
            async t => Pks((await (await t.SeedAsync()).SsnIndex.Query<BiqSummary>(x => x.Ssn == Marker).ToListAsync()).Select(e => e.Pk))),
        new("Q05-QueryToListAsyncEntityAndProjection", "ToListAsync<TEntity, TResult>() with a projection that lists the source", null,
            async t => Pks((await (await t.SeedAsync()).Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToListAsync<Biq, BiqSummary>()).Select(e => e.Pk))),
        new("Q06-QueryToDiscriminatedListAsync", "ToDiscriminatedListAsync<TEntity, TResult>() with a projection that lists the source", null,
            async t => Pks((await (await t.SeedDiscriminatedAsync()).BiqDiscs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker)
                .ToDiscriminatedListAsync<BiqDisc, BiqDiscSummary>()).Select(e => e.Pk))),
        new("Q07-Take", "Take(n) on a search", null,
            async t => Pks((await (await t.SeedAsync()).Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).Take(5).ToListAsync()).Select(e => e.Pk))),
        new("Q08-StartAt", "StartAt(key) on a search", null,
            async t => Pks((await (await t.SeedAsync()).Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker)
                .StartAt(new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "continue-after" } }).ToListAsync()).Select(e => e.Pk))),
        new("Q09-Paginate", "Paginate(request) on a search", null,
            async t =>
            {
                var table = await t.SeedAsync();
                var token = new QueryResponse { LastEvaluatedKey = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "continue-after" } } }
                    .GetEncodedPaginationToken();
                return Pks((await table.Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker)
                    .Paginate(new PaginationRequest(5, token)).ToListAsync()).Select(e => e.Pk));
            }),
        // ----- rows that are rejected: nothing is sent -----
        new("R01-QueryToCompositeEntityListAsync", "ToCompositeEntityListAsync() of a Query", "ToCompositeEntityListAsync",
            t => Drop(t.Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToCompositeEntityListAsync())),
        new("R02-QueryToCompositeEntityAsync", "ToCompositeEntityAsync() of a Query", "ToCompositeEntityAsync",
            t => Drop(t.Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToCompositeEntityAsync())),
        new("R03-ScanToCompositeEntityListAsync", "ToCompositeEntityListAsync() of a Scan", "ToCompositeEntityListAsync",
            t => Drop(t.Table().Biqs.Scan().WithFilter(x => x.Ssn == Marker).ToCompositeEntityListAsync())),
        new("R04-QueryCount", "Count() on a Query", "Count()",
            async t => Pks((await t.Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).Count().ToListAsync()).Select(e => e.Pk))),
        new("R05-ScanCount", "Count() on a Scan", "Count()",
            async t => Pks((await t.Table().Biqs.Scan().WithFilter(x => x.Ssn == Marker).Count().ToListAsync()).Select(e => e.Pk))),
        new("R06-QueryCountWithAProjectionTerminal", "Count() with a projection terminal", "Count()",
            async t => Pks((await t.Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).Count().ToListAsync<Biq, BiqSummary>()).Select(e => e.Pk))),
        new("R07-QueryToDynamoDbResponseAsync", "ToDynamoDbResponseAsync() of a Query (public)", "ToDynamoDbResponseAsync()",
            t => Drop(t.Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToDynamoDbResponseAsync())),
        new("R08-ScanToDynamoDbResponseAsync", "ToDynamoDbResponseAsync() of a Scan (public)", "ToDynamoDbResponseAsync()",
            t => Drop(t.Table().Biqs.Scan().WithFilter(x => x.Ssn == Marker).ToDynamoDbResponseAsync())),
        new("R09-QueryManualProjection", "WithProjection(string) on a Query", "WithProjection()",
            async t => Pks((await t.Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).WithProjection("pk").ToListAsync()).Select(e => e.Pk))),
        new("R10-ScanManualProjection", "WithProjection(string) on a Scan", "WithProjection()",
            async t => Pks((await t.Table().Biqs.Scan().WithFilter(x => x.Ssn == Marker).WithProjection("pk").ToListAsync()).Select(e => e.Pk))),
        new("R11-QueryManualProjectionWithAProjectionTerminal", "WithProjection(string) with a projection terminal", "WithProjection()",
            async t => Pks((await t.Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).WithProjection("pk").ToListAsync<Biq, BiqSummary>()).Select(e => e.Pk))),
        new("R12-QueryPrebuiltRequestWithAProjection", "WithRequest(request with a projection) on a Query", "WithProjection()",
            async t => Pks((await t.Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).WithRequest(PrebuiltWithProjection()).ToListAsync()).Select(e => e.Pk))),
        new("R13-ProjectionWithoutTheSource", "ToListAsync<TEntity, TResult>() with a projection that does not list the source", "BiqLabelOnly",
            async t => Pks((await t.Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToListAsync<Biq, BiqLabelOnly>()).Select(e => e.Pk))),
        new("R14-DiscriminatedProjectionWithoutTheSource", "ToDiscriminatedListAsync() with a projection that does not list the source", "BiqDiscriminated",
            t => Drop(t.Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToDiscriminatedListAsync<Biq, BiqDiscriminated>())),
        new("R17-ScanPrebuiltRequestWithAProjection", "WithRequest(request with a projection) on a Scan", "WithProjection()",
            async t => Pks((await t.Table().Biqs.Scan().WithFilter(x => x.Ssn == Marker).WithRequest(new ScanRequest { ProjectionExpression = "pk" }).ToListAsync()).Select(e => e.Pk))),
        new("R15-QueryToQueryRequest", "ToQueryRequest() of a Query (public)", "ToQueryRequest()",
            t => Sync(() => t.Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToQueryRequest())),
        new("R16-ScanToScanRequest", "ToScanRequest() of a Scan (public)", "ToScanRequest()",
            t => Sync(() => t.Table().Biqs.Scan().WithFilter(x => x.Ssn == Marker).ToScanRequest())),
    };
    private static readonly Dictionary<string, MatrixRow> RowsById = Rows.ToDictionary(r => r.Id, StringComparer.Ordinal);
    public static IEnumerable<object[]> RowIds() => Rows.Select(r => new object[] { r.Id });
    [Theory]
    [MemberData(nameof(RowIds))]
    public async Task EveryMatrixRow_IsDecidedAndPinned(string id)
    {
        var row = RowsById[id];
        if (row.Works)
        {
            IReadOnlyList<string> pks = null!;
            var context = (await LastContextAsync(async () => pks = await row.Run(this)))!;
            pks.Should().Equal(new[] { "genuine" }, $"{row.Terminal}: the false positive is dropped by the re-check");
            Searches.Should().ContainSingle($"{row.Terminal}: one search is one request, and no request fills a short page");
            var raw = context.RawItems!;
            raw.Select(i => i["pk"].S).Should().Equal(new[] { "genuine" }, "RawItems holds the survivors only");
            return;
        }
        var failure = await Capture(() => row.Run(this));
        failure.Should().BeOfType<InvalidOperationException>($"{row.Terminal}: the rejection is not wrapped as a mapping failure");
        failure.Message.Should().Contain(row.RejectedWith!).And.Contain("blind index");
        failure.ToString().Should().NotContain(Marker);
        failure.InnerException.Should().BeNull();
        failure.Data.Count.Should().Be(0);
        Searches.Should().BeEmpty($"{row.Terminal}: nothing is sent");
    }
    [Fact]
    public void TheMatrix_HasUniqueIds_AndBothKindsOfRow()
    {
        Rows.Select(r => r.Id).Should().OnlyHaveUniqueItems();
        Rows.Should().Contain(r => r.Works).And.Contain(r => !r.Works);
    }
    // ----- what the options of the works-rows send -----
    [Fact]
    public async Task Take_StartAt_AndPaginate_ArePassedToTheRequest_AsWithoutASearch()
    {
        await Rows.Single(r => r.Id.StartsWith("Q07")).Run(this);
        Searches.Single().Limit.Should().Be(5);
        Searches.Clear();
        await Rows.Single(r => r.Id.StartsWith("Q08")).Run(this);
        Searches.Single().StartKeyPk.Should().Be("continue-after");
        Searches.Clear();
        await Rows.Single(r => r.Id.StartsWith("Q09")).Run(this);
        Searches.Single().StartKeyPk.Should().Be("continue-after");
        Searches.Single().Limit.Should().Be(5);
    }
    [Fact]
    public async Task AProjectionTerminal_RequestsTheProjectedAttributes_AndTheFilterOnTheIndexAttribute()
    {
        await Rows.Single(r => r.Id.StartsWith("Q05")).Run(this);
        var search = Searches.Single();
        search.Projection.Should().NotBeNull();
        search.Names.Values.Should().Contain("ssn_idx").And.Contain("ssn").And.Contain("pk");
        ValueSentFor(search, "ssn_idx").Should().Be(Stored[0]["ssn_idx"].S);
    }
}
