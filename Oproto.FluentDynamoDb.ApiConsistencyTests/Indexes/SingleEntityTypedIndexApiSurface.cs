using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using NSubstitute;
using Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Indexes;

/// <summary>
/// Runtime tests for the typed index of a single-entity table with a plain GSI (issue #238).
/// The non-generic Query overloads return the entity, and the query must not carry a projection
/// expression so whole items come back.
/// </summary>
public class SingleEntityTypedIndexApiSurface
{
    private static (SingleEntityTypedIndexTable Table, IAmazonDynamoDB Client) CreateTable()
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
                        ["createdAt"] = new AttributeValue { S = "2024-05-01" },
                        ["name"] = new AttributeValue { S = "first" },
                        ["total"] = new AttributeValue { N = "12.5" }
                    }
                }
            });
        return (new SingleEntityTypedIndexTable(client, "singleEntityTypedIndex", options: null), client);
    }

    private static QueryRequest CapturedRequest(IAmazonDynamoDB client) =>
        client.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IAmazonDynamoDB.QueryAsync))
            .Select(c => (QueryRequest)c.GetArguments()[0]!)
            .Single();

    private static void AssertFullEntity(SingleEntityTypedIndexOrder item)
    {
        Assert.Equal("pk1", item.Pk);
        Assert.Equal("sk1", item.Sk);
        Assert.Equal("pending", item.Status);
        Assert.Equal("2024-05-01", item.CreatedAt);
        // Non-key, non-index attributes prove the whole item is requested and mapped.
        Assert.Equal("first", item.Name);
        Assert.Equal(12.5m, item.Total);
    }

    [Fact]
    public async Task SingleEntityIndex_QueryWithLambda_RequestsWholeItemsAndMapsFullEntities()
    {
        var (table, client) = CreateTable();

        List<SingleEntityTypedIndexOrder> results = await table.StatusIndex
            .Query(x => x.Status == "pending")
            .ToListAsync();

        var request = CapturedRequest(client);
        Assert.Equal("status-index", request.IndexName);
        Assert.Equal("singleEntityTypedIndex", request.TableName);
        Assert.NotNull(request.KeyConditionExpression);
        Assert.Equal("#attr0 = :p0", request.KeyConditionExpression);
        Assert.Equal("status", request.ExpressionAttributeNames["#attr0"]);
        Assert.Equal("pending", request.ExpressionAttributeValues[":p0"].S);
        Assert.True(string.IsNullOrEmpty(request.ProjectionExpression),
            $"Whole items must be returned, but ProjectionExpression was '{request.ProjectionExpression}'.");
        AssertFullEntity(Assert.Single(results));
    }

    [Fact]
    public async Task SingleEntityIndex_QueryWithKeyAndFilterLambdas_AppliesBothAndMapsFullEntities()
    {
        var (table, client) = CreateTable();

        var results = await table.StatusIndex
            .Query(x => x.Status == "pending" && x.CreatedAt.StartsWith("2024"), x => x.Name == "first")
            .ToListAsync();

        var request = CapturedRequest(client);
        Assert.Equal("status-index", request.IndexName);
        Assert.NotNull(request.KeyConditionExpression);
        Assert.Contains("begins_with", request.KeyConditionExpression);
        Assert.NotNull(request.FilterExpression);
        Assert.True(string.IsNullOrEmpty(request.ProjectionExpression));
        AssertFullEntity(Assert.Single(results));
    }

    [Fact]
    public async Task SingleEntityIndex_QueryWithoutArguments_RequestsWholeItemsAndMapsFullEntities()
    {
        var (table, client) = CreateTable();

        List<SingleEntityTypedIndexOrder> results = await table.StatusIndex.Query()
            .Where(x => x.Status == "pending")
            .ToListAsync();

        var request = CapturedRequest(client);
        Assert.Equal("status-index", request.IndexName);
        Assert.NotNull(request.KeyConditionExpression);
        Assert.True(string.IsNullOrEmpty(request.ProjectionExpression));
        AssertFullEntity(Assert.Single(results));
    }

    [Fact]
    public async Task SingleEntityIndex_GenericQueryOfEntity_RequestsWholeItems()
    {
        var (table, client) = CreateTable();

        var results = await table.StatusIndex
            .Query<SingleEntityTypedIndexOrder>("status = {0}", "pending")
            .ToListAsync();

        Assert.True(string.IsNullOrEmpty(CapturedRequest(client).ProjectionExpression));
        AssertFullEntity(Assert.Single(results));
    }
}
