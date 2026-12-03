using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using NSubstitute;
using Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Indexes;

/// <summary>
/// Runtime tests for the typed index class of a <c>[UseProjection]</c> index (projection redesign stage 4,
/// issue #258): the class passes no projection, the projection type requests its own attributes (aliased), and the
/// entity type requests nothing.
/// </summary>
public class UseProjectionIndexRequestApiSurface
{
    private static (UseProjectionIndexTable Table, IAmazonDynamoDB Client) CreateTable()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>())
            .Returns(new QueryResponse
            {
                Items = new List<Dictionary<string, AttributeValue>>
                {
                    new()
                    {
                        ["pk"] = new AttributeValue { S = "pk1" },
                        ["sk"] = new AttributeValue { S = "sk1" },
                        ["status"] = new AttributeValue { S = "pending" },
                        ["name"] = new AttributeValue { S = "first" },
                    }
                }
            });
        return (new UseProjectionIndexTable(client, "useProjectionIndex", options: null), client);
    }

    private static QueryRequest CapturedRequest(IAmazonDynamoDB client) =>
        client.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IAmazonDynamoDB.QueryAsync))
            .Select(c => (QueryRequest)c.GetArguments()[0]!)
            .Single();

    private static string[] ProjectedNames(QueryRequest request) =>
        request.ProjectionExpression
            .Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(alias => request.ExpressionAttributeNames[alias])
            .ToArray();

    [Fact]
    public async Task UseProjectionIndex_QueryOfProjection_RequestsTheProjectionsAttributesAliased()
    {
        var (table, client) = CreateTable();

        var results = await table.StatusIndex
            .Query<UseProjectionIndexSummary>("status = {0}", "pending")
            .ToListAsync();

        var request = CapturedRequest(client);
        Assert.Equal("status-index", request.IndexName);
        Assert.Equal(new[] { "pk", "status", "name" }, ProjectedNames(request));
        Assert.True(SelectEquals(request));
        var summary = Assert.Single(results);
        Assert.Equal("first", summary.Name);
    }

    [Fact]
    public async Task UseProjectionIndex_NonGenericQuery_UsesTheProjectionType()
    {
        var (table, client) = CreateTable();

        var results = await table.StatusIndex.Query().Where("status = {0}", "pending").ToListAsync();

        Assert.Equal(new[] { "pk", "status", "name" }, ProjectedNames(CapturedRequest(client)));
        Assert.Equal("pending", Assert.Single(results).Status);
    }

    [Fact]
    public async Task UseProjectionIndex_QueryOfEntity_RequestsNothingSpecial()
    {
        var (table, client) = CreateTable();

        var results = await table.StatusIndex
            .Query<UseProjectionIndexEntity>("status = {0}", "pending")
            .ToListAsync();

        var request = CapturedRequest(client);
        Assert.True(string.IsNullOrEmpty(request.ProjectionExpression),
            $"Whole items must be requested, but ProjectionExpression was '{request.ProjectionExpression}'.");
        Assert.Null(request.ExpressionAttributeNames);
        Assert.Equal("first", Assert.Single(results).Name);
    }

    private static bool SelectEquals(QueryRequest request) => request.Select == Select.SPECIFIC_ATTRIBUTES;
}
