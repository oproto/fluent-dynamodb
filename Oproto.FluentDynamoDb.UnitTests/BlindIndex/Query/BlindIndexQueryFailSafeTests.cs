using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Query;

/// <summary>
/// The terminals that this version does not support with a blind index search fail safe (decisions 27 and 28): each throws
/// before any request is sent, names the terminal, holds no value, and never returns the unchecked candidates. The matrix of
/// <see cref="BlindIndexTerminalMatrixTests"/> pins one row per terminal; these tests add the variants of the rejected rows.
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
    public async Task Query_ProjectionTerminal_WithAProjectionThatLacksTheSource_IsRejected_NamingTheProjectionAndTheProperty()
    {
        await AssertRejected(
            () => Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToListAsync<Biq, BiqLabelOnly>(),
            "ToListAsync");
        var failure = await Capture(() => Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToListAsync<Biq, BiqLabelOnly>());
        failure.Message.Should().Contain("BiqLabelOnly").And.Contain("'Ssn'").And.Contain("ssn_idx");
    }

    [Fact]
    public async Task Query_DiscriminatedProjectionTerminal_IsRejected() =>
        await AssertRejected(
            () => Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToDiscriminatedListAsync<Biq, BiqDiscriminated>(),
            "ToDiscriminatedListAsync()");

    [Fact]
    public async Task Query_PrebuiltRequestWithAProjection_IsRejected_WhateverTheOrder()
    {
        var withProjection = () => new QueryRequest { ProjectionExpression = "pk" };
        await AssertRejected(
            () => Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).WithRequest(withProjection()).ToListAsync(),
            "WithProjection");
        await AssertRejected(
            () => Table().Biqs.Query().WithRequest(withProjection()).Where(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).ToListAsync(),
            "WithProjection");
    }

    [Fact]
    public async Task Scan_PrebuiltRequestWithAProjection_IsRejected_WhateverTheOrder()
    {
        var withProjection = () => new ScanRequest { ProjectionExpression = "pk" };
        await AssertRejected(
            () => Table().Biqs.Scan().WithFilter(x => x.Ssn == Marker).WithRequest(withProjection()).ToListAsync(),
            "WithProjection");
        await AssertRejected(
            () => Table().Biqs.Scan().WithRequest(withProjection()).WithFilter(x => x.Ssn == Marker).ToListAsync(),
            "WithProjection");
    }

    [Fact]
    public async Task Query_CountOfAPrebuiltRequest_IsRejected() =>
        await AssertRejected(
            () => Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).WithRequest(new QueryRequest { Select = Amazon.DynamoDBv2.Select.COUNT }).ToListAsync(),
            "Count()");

    [Fact]
    public async Task Query_CountThenTheRawResponse_IsRejected() =>
        await AssertRejected(
            () => Table().Biqs.Query(x => x.Pk == "p").WithFilter(x => x.Ssn == Marker).Count().ToDynamoDbResponseAsync(),
            "ToDynamoDbResponseAsync");

    [Fact]
    public async Task AProjectionTypedSearch_OfASourceWithTwoIndexes_IsRejectedWhenTheLambdaIsTranslated_WithoutTheValue()
    {
        // a projection cannot name an index property (BIDX011), so the ambiguity of two bound indexes cannot be resolved on it
        var table = new BiqRotationTable(Client, "t", Options());
        var failure = await Capture(() =>
            table.SsnIndex.Query<BiqRotationSummary>(x => x.Ssn == Marker).ToListAsync());
        failure.Should().BeOfType<UnsupportedExpressionException>();
        failure.Message.Should().Contain("ssn_idx").And.Contain("ssn_idx2").And.Contain("projection cannot name an index property");
        failure.ToString().Should().NotContain(Marker);
        failure.Data.Count.Should().Be(0);
        Searches.Should().BeEmpty("nothing is sent");
    }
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

/// <summary>A discriminated projection of <see cref="Biq"/> for the fail-safe test of <c>ToDiscriminatedListAsync</c>.</summary>
public sealed class BiqDiscriminated : IReadOnlyEntity, IDiscriminatedProjection<BiqDiscriminated>
{
    public static IReadOnlyList<string> ProjectedAttributeNames => new[] { "pk", "kind" };
    public static string? DiscriminatorProperty => "kind";
    public static string? DiscriminatorValue => "biq";

    public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
        where TSelf : IReadOnlyEntity => (TSelf)(object)new BiqDiscriminated();

    public static string GetPartitionKey(Dictionary<string, AttributeValue> item) => item["pk"].S;

    public static Metadata.EntityMetadata GetEntityMetadata() => Biq.GetEntityMetadata();
}
