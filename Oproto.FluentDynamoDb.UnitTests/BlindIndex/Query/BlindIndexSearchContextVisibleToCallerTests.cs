using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Query;

/// <summary>
/// Issue #418 and specification 5.7 ("Side channels of the response"): after a blind index search the caller reads
/// <see cref="DynamoDbOperationContext.Current"/> itself, and its <c>RawItems</c> holds the items that passed the re-check
/// only. The count, the scanned count and the continuation key stay DynamoDB's.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexSearchContextVisibleToCallerTests : BlindIndexQueryTestBase
{
    private const string Marker = "ZQ-visible-ssn/418";
    private const string Other = "987-65-4321";

    private async Task<BiqTable> SeedAsync()
    {
        var table = new BiqTable(Client, "t", Options());
        Stored.Add(await StoredItemAsync(() => table.Biqs.Put(new Biq { Pk = "genuine", Ssn = Marker, Label = "l" }).PutAsync()));
        Stored.Add(await StoredItemAsync(() => table.Biqs.Put(new Biq { Pk = "false-positive", Ssn = Other, Label = "l" }).PutAsync()));
        Stored[1]["ssn_idx"] = new AttributeValue { S = Stored[0]["ssn_idx"].S };
        NextLastEvaluatedKey = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "continue-after" } };
        return table;
    }

    private static void AssertSurvivorsOnly(OperationContextData? context, string operation)
    {
        context.Should().NotBeNull();
        context!.OperationType.Should().Be(operation);
        context.RawItems.Should().NotBeNull();
        context.RawItems!.Select(i => i["pk"].S).Should().Equal(new[] { "genuine" }, "RawItems holds the survivors of the re-check only");
        context.ItemCount.Should().Be(2, "the count is DynamoDB's");
        context.ScannedCount.Should().Be(2, "the scanned count is DynamoDB's");
        context.LastEvaluatedKey!["pk"].S.Should().Be("continue-after", "the continuation key is DynamoDB's");
    }

    [Fact]
    public async Task AnEntityQuerySearchLeavesTheSurvivorsInCurrent()
    {
        var table = await SeedAsync();
        DynamoDbOperationContext.Clear();

        var found = await table.SsnIndex.Query<Biq>(x => x.Ssn == Marker).ToListAsync();

        found.Select(e => e.Pk).Should().Equal("genuine");
        AssertSurvivorsOnly(DynamoDbOperationContext.Current, "Query");
    }

    [Fact]
    public async Task AnEntityScanSearchLeavesTheSurvivorsInCurrent()
    {
        var table = await SeedAsync();
        DynamoDbOperationContext.Clear();

        var found = await table.Biqs.Scan().WithFilter(x => x.Ssn == Marker).ToListAsync();

        found.Select(e => e.Pk).Should().Equal("genuine");
        AssertSurvivorsOnly(DynamoDbOperationContext.Current, "Scan");
    }

    [Fact]
    public async Task AProjectionSearchLeavesTheSurvivorsInCurrent()
    {
        var table = await SeedAsync();
        DynamoDbOperationContext.Clear();

        var found = await table.SsnIndex.Query<BiqSummary>(x => x.Ssn == Marker).ToListAsync();

        found.Select(e => e.Pk).Should().Equal("genuine");
        AssertSurvivorsOnly(DynamoDbOperationContext.Current, "Query");
    }
}
