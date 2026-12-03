using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using NSubstitute;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.UnitTests.Storage;

/// <summary>
/// Runtime tests for the generated KeysOnly projection record (issue #250). The record is queried through
/// the index with the same <c>Query&lt;T&gt;().ToListAsync()</c> calls a hand-written projection uses.
/// The attribute names are deliberately not DynamoDB reserved words, because the record's projection
/// expression is sent without expression attribute name placeholders.
/// </summary>
[Collection("OperationContext")]
public class KeysOnlyProjectionQueryTests
{
    private readonly IAmazonDynamoDB _client = Substitute.For<IAmazonDynamoDB>();
    private QueryRequest? _request;

    public KeysOnlyProjectionQueryTests()
    {
        _client.QueryAsync(Arg.Any<QueryRequest>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                _request = call.Arg<QueryRequest>();
                return new QueryResponse
                {
                    Items = new List<Dictionary<string, AttributeValue>>
                    {
                        new()
                        {
                            ["gsi1pk"] = new AttributeValue { S = "books" },
                            ["gsi1sk"] = new AttributeValue { S = "2024-01-01" },
                            ["pk"] = new AttributeValue { S = "item-1" },
                            ["sk"] = new AttributeValue { S = "meta" },
                        },
                        new()
                        {
                            ["gsi1pk"] = new AttributeValue { S = "books" },
                            ["gsi1sk"] = new AttributeValue { S = "2024-02-02" },
                            ["pk"] = new AttributeValue { S = "item-2" },
                            ["sk"] = new AttributeValue { S = "meta" },
                        },
                    }
                };
            });
    }

    private KeysOnlyRuntimeTable CreateTable() => new(_client, "keysonly-runtime", options: null);

    // The builder aliases the generated names (#proj0, ...): resolve them through ExpressionAttributeNames.
    private static string[] ProjectedAttributes(QueryRequest request) =>
        request.ProjectionExpression
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(alias => request.ExpressionAttributeNames[alias])
            .ToArray();

    [Fact]
    public async Task GsiKeysOnlyRecord_FormatStringQuery_SendsIndexAndExactKeyProjection()
    {
        var results = await CreateTable().CategoryIndex
            .Query<KeysOnlyRuntimeTable.CategoryIndexKeysProjection>("gsi1pk = {0}", "books")
            .ToListAsync();

        _request.Should().NotBeNull();
        _request!.TableName.Should().Be("keysonly-runtime");
        _request.IndexName.Should().Be("category-index");
        _request.KeyConditionExpression.Should().NotBeNullOrEmpty();
        _request.Select.Should().Be(Select.SPECIFIC_ATTRIBUTES);
        ProjectedAttributes(_request).Should().BeEquivalentTo(new[] { "gsi1pk", "gsi1sk", "pk", "sk" });

        results.Should().HaveCount(2);
        results[0].Category.Should().Be("books");
        results[0].CreatedOn.Should().Be("2024-01-01");
        results[0].Pk.Should().Be("item-1");
        results[0].Sk.Should().Be("meta");
        results[1].Pk.Should().Be("item-2");
    }

    [Fact]
    public async Task GsiKeysOnlyRecord_WhereWithPlaceholders_SendsSameProjection()
    {
        var results = await CreateTable().CategoryIndex
            .Query<KeysOnlyRuntimeTable.CategoryIndexKeysProjection>()
            .Where("#c = :c")
            .WithAttribute("#c", "gsi1pk")
            .WithValue(":c", "books")
            .ToListAsync();

        _request!.IndexName.Should().Be("category-index");
        _request.KeyConditionExpression.Should().Be("#c = :c");
        ProjectedAttributes(_request).Should().BeEquivalentTo(new[] { "gsi1pk", "gsi1sk", "pk", "sk" });
        results.Should().HaveCount(2);
    }

    [Fact]
    public async Task GsiKeysOnlyRecord_ManualProjection_IsNotOverwritten()
    {
        await CreateTable().CategoryIndex
            .Query<KeysOnlyRuntimeTable.CategoryIndexKeysProjection>("gsi1pk = {0}", "books")
            .WithProjection("pk")
            .ToListAsync();

        _request!.ProjectionExpression.Should().Be("pk");
        _request.ExpressionAttributeNames?.Keys.Should().NotContain(k => k.StartsWith("#proj"));
    }

    [Fact]
    public async Task LsiKeysOnlyRecord_FormatStringQuery_SendsIndexAndExactKeyProjection()
    {
        var results = await CreateTable().LsiUpdated
            .Query<KeysOnlyRuntimeTable.LsiUpdatedKeysProjection>("pk = {0}", "item-1")
            .ToListAsync();

        _request!.IndexName.Should().Be("lsi-updated");
        // LSI: base table keys plus the LSI sort key.
        ProjectedAttributes(_request).Should().BeEquivalentTo(new[] { "pk", "updated", "sk" });
        results.Should().HaveCount(2);
        results[0].Pk.Should().Be("item-1");
        results[0].Sk.Should().Be("meta");
    }

    [Fact]
    public void KeysOnlyRecord_ImplementsProjectionInterfaces_AndProjectedAttributeNamesMatchKeys()
    {
        var interfaces = typeof(KeysOnlyRuntimeTable.CategoryIndexKeysProjection).GetInterfaces();

        interfaces.Should().Contain(typeof(IReadOnlyEntity));
        interfaces.Should().Contain(typeof(IProjectionModel<KeysOnlyRuntimeTable.CategoryIndexKeysProjection>));
        interfaces.Should().NotContain(typeof(IDynamoDbEntity));
        KeysOnlyRuntimeTable.CategoryIndexKeysProjection.ProjectedAttributeNames
            .Should().Equal("gsi1pk", "gsi1sk", "pk", "sk");
    }

    [Fact]
    public void KeysOnlyRecord_FromDynamoDb_UsesInterfaceEntryPointAndKeepsExistingOverload()
    {
        var item = new Dictionary<string, AttributeValue>
        {
            ["gsi1pk"] = new AttributeValue { S = "books" },
            ["pk"] = new AttributeValue { S = "item-1" },
        };

        var viaInterface = Hydrate<KeysOnlyRuntimeTable.CategoryIndexKeysProjection>(item);
        var viaExistingOverload = KeysOnlyRuntimeTable.CategoryIndexKeysProjection.FromDynamoDb(item, options: null);

        viaInterface.Should().Be(viaExistingOverload);
        viaInterface.Category.Should().Be("books");
        viaInterface.Pk.Should().Be("item-1");
        viaInterface.CreatedOn.Should().BeEmpty("missing attributes keep the property default");
    }

    private static T Hydrate<T>(Dictionary<string, AttributeValue> item) where T : IProjectionModel<T> =>
        T.FromDynamoDb<T>(item);
}

/// <summary>Type-based table reference for <see cref="KeysOnlyRuntimeEntity"/>.</summary>
public partial class KeysOnlyRuntimeTable { }

/// <summary>
/// Entity with a KeysOnly GSI (partition and sort key) and a KeysOnly LSI. Attribute names are not reserved words.
/// </summary>
[DynamoDbTable(typeof(KeysOnlyRuntimeTable))]
public partial class KeysOnlyRuntimeEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [GsiPartitionKey("category-index", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
    [DynamoDbAttribute("gsi1pk")]
    public string Category { get; set; } = string.Empty;

    [GsiSortKey("category-index")]
    [DynamoDbAttribute("gsi1sk")]
    public string CreatedOn { get; set; } = string.Empty;

    [LsiSortKey("lsi-updated", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
    [DynamoDbAttribute("updated")]
    public string Updated { get; set; } = string.Empty;

    [DynamoDbAttribute("title")]
    public string Title { get; set; } = string.Empty;
}
