using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using NSubstitute;
using Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Indexes;

/// <summary>
/// API surface tests for generated typed index classes with projection types.
/// 
/// **Validates: Requirement 2.6 from enhanced-index-table-generation spec**
/// 
/// Note: The non-generic Query methods (Query(), Query(Expression), Query(Expression, Expression))
/// are only generated when a projection type is defined via [UseProjection] attribute on the index.
/// 
/// These methods are validated through property-based tests in the source generator unit tests:
/// - IndexProjectionQueryMethodsPropertyTests.cs (Property 8)
/// 
/// The property-based tests verify that:
/// 1. When a projection type is defined, non-generic Query() method is generated
/// 2. When a projection type is defined, non-generic Query(Expression) method is generated
/// 3. When a projection type is defined, non-generic Query(Expression, Expression) method is generated
/// 4. When NO projection type is defined, non-generic Query methods are NOT generated
/// 
/// This file serves as documentation of the expected API surface for projection types.
/// </summary>
/// <remarks>
/// Example usage when projection type is defined:
/// <code>
/// // Entity with [UseProjection(typeof(ProductProjection))] on GSI
/// [DynamoDbTable("products")]
/// public partial class Product
/// {
///     [GsiPartitionKey("gsi1", Name = "CategoryIndex")]
///     [UseProjection(typeof(ProductProjection))]
///     [DynamoDbAttribute("gsi1pk")]
///     public string CategoryId { get; set; }
/// }
/// 
/// // Generated non-generic Query methods on CategoryIndex:
/// // - Query() returns QueryRequestBuilder&lt;ProductProjection&gt;
/// // - Query(Expression&lt;Func&lt;ProductProjection, bool&gt;&gt;) returns QueryRequestBuilder&lt;ProductProjection&gt;
/// // - Query(Expression, Expression) returns QueryRequestBuilder&lt;ProductProjection&gt;
/// 
/// // Usage:
/// var results = await table.CategoryIndex.Query()
///     .Where(x => x.CategoryId == "electronics")
///     .ToListAsync();
/// </code>
/// </remarks>
public class IndexProjectionApiSurface
{
    /// <summary>
    /// Documents that non-generic Query() method exists when projection type is defined.
    /// This is validated by property-based tests in IndexProjectionQueryMethodsPropertyTests.
    /// **Validates: Requirement 2.6**
    /// </summary>
    [Fact(Skip = "Documentation only - validated by property-based tests")]
    public void IndexWithProjection_NonGenericQuery_ExistsWhenProjectionTypeDefined()
    {
        // This test documents the expected API surface.
        // Actual validation is done in IndexProjectionQueryMethodsPropertyTests.cs
        // 
        // When [UseProjection(typeof(TProjection))] is applied to a GSI property,
        // the generated index class will have:
        //   public QueryRequestBuilder<TProjection> Query()
        //
        // This allows querying without specifying the type parameter:
        //   var results = await table.CategoryIndex.Query().Where(...).ToListAsync();
    }

    /// <summary>
    /// Documents that non-generic Query(Expression) method exists when projection type is defined.
    /// This is validated by property-based tests in IndexProjectionQueryMethodsPropertyTests.
    /// **Validates: Requirement 2.6**
    /// </summary>
    [Fact(Skip = "Documentation only - validated by property-based tests")]
    public void IndexWithProjection_NonGenericQueryWithExpression_ExistsWhenProjectionTypeDefined()
    {
        // This test documents the expected API surface.
        // Actual validation is done in IndexProjectionQueryMethodsPropertyTests.cs
        //
        // When [UseProjection(typeof(TProjection))] is applied to a GSI property,
        // the generated index class will have:
        //   public QueryRequestBuilder<TProjection> Query(Expression<Func<TProjection, bool>> keyCondition)
        //
        // This allows querying with a lambda expression without specifying the type parameter:
        //   var results = await table.CategoryIndex.Query(x => x.CategoryId == "electronics").ToListAsync();
    }

    /// <summary>
    /// Documents that non-generic Query(Expression, Expression) method exists when projection type is defined.
    /// This is validated by property-based tests in IndexProjectionQueryMethodsPropertyTests.
    /// **Validates: Requirement 2.6**
    /// </summary>
    [Fact(Skip = "Documentation only - validated by property-based tests")]
    public void IndexWithProjection_NonGenericQueryWithTwoExpressions_ExistsWhenProjectionTypeDefined()
    {
        // This test documents the expected API surface.
        // Actual validation is done in IndexProjectionQueryMethodsPropertyTests.cs
        //
        // When [UseProjection(typeof(TProjection))] is applied to a GSI property,
        // the generated index class will have:
        //   public QueryRequestBuilder<TProjection> Query(
        //       Expression<Func<TProjection, bool>> keyCondition,
        //       Expression<Func<TProjection, bool>> filterCondition)
        //
        // This allows querying with key and filter expressions without specifying the type parameter:
        //   var results = await table.CategoryIndex.Query(
        //       x => x.CategoryId == "electronics",
        //       x => x.ProductName.Contains("Pro")
        //   ).ToListAsync();
    }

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
                        ["status"] = new AttributeValue { S = "active" },
                        ["name"] = new AttributeValue { S = "first" }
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

    // Regression tests for #234: the generated typed index class for an index with [UseProjection]
    // failed to compile (CS0311). These tests run the generated methods against a mocked client.

    [Fact]
    public async Task UseProjectionIndex_QueryGeneric_ExecutesAgainstIndexAndMapsResults()
    {
        var (table, client) = CreateTable();

        var results = await table.StatusIndex.Query<UseProjectionIndexSummary>()
            .Where("status = {0}", "active")
            .ToListAsync();

        var request = CapturedRequest(client);
        Assert.Equal("status-index", request.IndexName);
        Assert.Equal("useProjectionIndex", request.TableName);
        Assert.NotNull(request.KeyConditionExpression);
        var item = Assert.Single(results);
        Assert.Equal("pk1", item.Pk);
        Assert.Equal("active", item.Status);
        Assert.Equal("first", item.Name);
    }

    [Fact]
    public async Task UseProjectionIndex_QueryGenericWithFormatString_ExecutesAgainstIndexAndMapsResults()
    {
        var (table, client) = CreateTable();

        var results = await table.StatusIndex.Query<UseProjectionIndexSummary>("status = {0}", "active")
            .ToListAsync();

        var request = CapturedRequest(client);
        Assert.Equal("status-index", request.IndexName);
        Assert.NotNull(request.KeyConditionExpression);
        Assert.Equal("first", Assert.Single(results).Name);
    }

    [Fact]
    public async Task UseProjectionIndex_QueryGenericWithLambdas_ExecutesAgainstIndexAndMapsResults()
    {
        var (table, client) = CreateTable();

        // Lambda overloads need queryable property metadata, which the full entity has.
        var results = await table.StatusIndex
            .Query<UseProjectionIndexEntity>(x => x.Status == "active")
            .ToListAsync();
        Assert.Equal("first", Assert.Single(results).Name);

        client.ClearReceivedCalls();
        var filtered = await table.StatusIndex
            .Query<UseProjectionIndexEntity>(x => x.Status == "active", x => x.Name == "first")
            .ToListAsync();

        var request = CapturedRequest(client);
        Assert.Equal("status-index", request.IndexName);
        Assert.NotNull(request.KeyConditionExpression);
        Assert.NotNull(request.FilterExpression);
        Assert.Equal("first", Assert.Single(filtered).Name);
    }

    [Fact]
    public async Task UseProjectionIndex_QueryNonGeneric_UsesProjectionTypeAndMapsResults()
    {
        var (table, client) = CreateTable();

        // Non-generic Query() returns QueryRequestBuilder<UseProjectionIndexSummary>
        List<UseProjectionIndexSummary> results = await table.StatusIndex.Query()
            .Where("status = {0}", "active")
            .ToListAsync();

        var request = CapturedRequest(client);
        Assert.Equal("status-index", request.IndexName);
        var item = Assert.Single(results);
        Assert.Equal("active", item.Status);
        Assert.Equal("first", item.Name);
    }

    /// <summary>
    /// Compile-only check for the lambda overloads that take the projection type. They are not
    /// executed because lambda translation of projection types is outside the scope of #234.
    /// </summary>
    [Fact]
    public void UseProjectionIndex_LambdaOverloadsOnProjectionType_Compile()
    {
        var (table, _) = CreateTable();

        Func<QueryRequestBuilder<UseProjectionIndexSummary>>[] overloads =
        {
            () => table.StatusIndex.Query<UseProjectionIndexSummary>(x => x.Status == "active"),
            () => table.StatusIndex.Query<UseProjectionIndexSummary>(x => x.Status == "active", x => x.Name == "first"),
            () => table.StatusIndex.Query(x => x.Status == "active"),
            () => table.StatusIndex.Query(x => x.Status == "active", x => x.Name == "first"),
        };

        Assert.Equal(4, overloads.Length);
    }
}
