using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;

namespace Oproto.FluentDynamoDb.IntegrationTests.TableGeneration;

/// <summary>
/// Creates the table of an entity whose Include indexes list <c>ProjectedProperties</c> and checks, against
/// DynamoDB Local, that each index carries the NonKeyAttributes and returns only the projected attributes
/// (GitHub issue #300).
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "TableCreation")]
public class IncludeProjectionTableCreationTests : IntegrationTestBase
{
    public IncludeProjectionTableCreationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await TestIncludeProjectionTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
    }

    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    [Fact]
    public async Task CreateTableAsync_IncludeIndexes_HaveTheListedNonKeyAttributes()
    {
        var table = (await DynamoDb.DescribeTableAsync(TableName)).Table;

        var gsi = table.GlobalSecondaryIndexes.Single(g => g.IndexName == "status-index");
        gsi.Projection.ProjectionType.Should().Be(Amazon.DynamoDBv2.ProjectionType.INCLUDE);
        gsi.Projection.NonKeyAttributes.Should().BeEquivalentTo(new[] { "total", "cust_name" });

        var lsi = table.LocalSecondaryIndexes.Single(l => l.IndexName == "created-index");
        lsi.Projection.ProjectionType.Should().Be(Amazon.DynamoDBv2.ProjectionType.INCLUDE);
        lsi.Projection.NonKeyAttributes.Should().BeEquivalentTo(new[] { "total" });
    }

    [Fact]
    public async Task QueryIndex_ReturnsTheKeysAndOnlyTheListedAttributes()
    {
        await DynamoDb.PutItemAsync(TableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "INC#p1" },
            ["sk"] = new() { S = "s1" },
            ["status"] = new() { S = "open" },
            ["created_at"] = new() { S = "2025-01-01" },
            ["total"] = new() { N = "12.5" },
            ["cust_name"] = new() { S = "Ada" },
            ["internal_note"] = new() { S = "not projected" }
        });

        var response = await DynamoDb.QueryAsync(new QueryRequest
        {
            TableName = TableName,
            IndexName = "status-index",
            KeyConditionExpression = "#s = :s",
            ExpressionAttributeNames = new Dictionary<string, string> { ["#s"] = "status" },
            ExpressionAttributeValues = new Dictionary<string, AttributeValue> { [":s"] = new() { S = "open" } }
        });

        var item = response.Items.Should().ContainSingle().Subject;
        item.Keys.Should().BeEquivalentTo(new[] { "pk", "sk", "status", "total", "cust_name" });
    }

    [Fact]
    public void EntityMetadata_CarriesTheAttributeNamesOfTheListedProperties()
    {
        var indexes = IncludeProjectionEntity.GetEntityMetadata().Indexes;

        indexes.Single(i => i.IndexName == "status-index").ProjectedProperties
            .Should().Equal("total", "cust_name");
        indexes.Single(i => i.IndexName == "created-index").ProjectedProperties
            .Should().Equal("total");
    }
}
