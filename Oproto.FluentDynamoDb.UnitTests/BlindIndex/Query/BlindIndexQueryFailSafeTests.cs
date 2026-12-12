using AwesomeAssertions;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Query;

/// <summary>
/// The terminals that this version does not support with a blind index search fail safe (decisions 27 and 28): each throws
/// before any request is sent, names the terminal, holds no value, and never returns the unchecked candidates. The terminals
/// for projections, <c>Count()</c>, the raw response and the composite results are not available for a search yet; the
/// search by <c>ToListAsync()</c> of an entity is.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexQueryFailSafeTests : BlindIndexQueryTestBase
{
    private const string Marker = "ZQ-marker-ssn/987";
    private BiqTable Table() => new(Client, "t", Options());

    private async Task AssertRejected(Func<Task> terminal, string terminalName)
    {
        var failure = await Capture(terminal);

        failure.Should().BeOfType<InvalidOperationException>("the rejection is not wrapped as a mapping failure");
        failure.Message.Should().Contain(terminalName).And.Contain("blind index");
        failure.ToString().Should().NotContain(Marker);
        failure.InnerException.Should().BeNull();
        failure.Data.Count.Should().Be(0);
        Searches.Should().BeEmpty("nothing is sent");
    }

    [Fact]
    public async Task Query_ToDynamoDbResponseAsync_IsRejected() =>
        await AssertRejected(() => Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToDynamoDbResponseAsync(),
            "ToDynamoDbResponseAsync");

    [Fact]
    public async Task Scan_ToDynamoDbResponseAsync_IsRejected() =>
        await AssertRejected(() => Table().Biqs.Scan().WithFilter(x => x.Ssn == Marker).ToDynamoDbResponseAsync(),
            "ToDynamoDbResponseAsync");

    [Fact]
    public async Task Query_Count_IsRejected() =>
        await AssertRejected(() => Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).Count().ToListAsync(),
            "Count()");

    [Fact]
    public async Task Scan_Count_IsRejected() =>
        await AssertRejected(() => Table().Biqs.Scan().WithFilter(x => x.Ssn == Marker).Count().ToListAsync(), "Count()");

    [Fact]
    public async Task Query_ManualProjection_IsRejected() =>
        await AssertRejected(
            () => Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).WithProjection("pk").ToListAsync(),
            "WithProjection");

    [Fact]
    public async Task Scan_ManualProjection_IsRejected() =>
        await AssertRejected(() => Table().Biqs.Scan().WithFilter(x => x.Ssn == Marker).WithProjection("pk").ToListAsync(),
            "WithProjection");

    [Fact]
    public async Task Query_CompositeTerminals_AreRejected()
    {
        await AssertRejected(
            () => Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToCompositeEntityListAsync(),
            "ToCompositeEntityListAsync");
        await AssertRejected(
            () => Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToCompositeEntityAsync(),
            "ToCompositeEntityAsync");
    }

    [Fact]
    public async Task Scan_CompositeTerminal_IsRejected() =>
        await AssertRejected(() => Table().Biqs.Scan().WithFilter(x => x.Ssn == Marker).ToCompositeEntityListAsync(),
            "ToCompositeEntityListAsync");

    [Fact]
    public async Task Query_ProjectionTerminal_IsRejected() =>
        await AssertRejected(
            () => Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToListAsync<Biq, BiqSummary>(),
            "ToListAsync");

    [Fact]
    public async Task APlainQuery_WithTheSameTerminals_IsNotAffected()
    {
        var table = Table();
        await table.Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Label == "a").Count().ToListAsync();
        await table.Biqs.Query(x => x.Pk == "p").WithProjection("pk").ToListAsync();
        await table.Biqs.Query(x => x.Pk == "p").ToDynamoDbResponseAsync();
        await table.Biqs.Query(x => x.Pk == "p").ToListAsync<Biq, BiqSummary>();
        await table.Biqs.Scan().ToDynamoDbResponseAsync();

        SearchCount.Should().Be(5);
    }

    [Fact]
    public async Task Rejection_DoesNotConsumeTheBuilder_TheEntityTerminalStillWorks()
    {
        var builder = Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker);

        await Capture(() => builder.ToDynamoDbResponseAsync());
        Searches.Should().BeEmpty();
        await builder.ToListAsync();

        SearchCount.Should().Be(1);
    }
}
