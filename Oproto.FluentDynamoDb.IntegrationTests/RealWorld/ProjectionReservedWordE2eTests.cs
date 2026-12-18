using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Requests;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// End-to-end tests for attributes that are DynamoDB reserved words ("status", "name").
/// Tracking issue: #264.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ProjectionE2e")]
public class ProjectionReservedWordE2eTests : ProjectionE2eTestBase
{
    public ProjectionReservedWordE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    // Proves: a lambda filter on reserved-word properties is aliased (#attrN) and accepted.
    [Fact]
    public async Task Query_LambdaFilterOnReservedWords_ReturnsMatchingItem()
    {
        var items = await Table.ProjectionE2eItems.Query(x => x.Pk == "p1")
            .WithFilter(x => x.Status == "active" && x.Name == "n1")
            .ToListAsync();
        items.Should().ContainSingle().Which.Sk.Should().Be("s1");
    }
    // Proves: a manual projection with explicit #aliases is accepted for reserved words.
    [Fact]
    public async Task Get_ManualProjectionWithAliases_PopulatesReservedWordAttributes()
    {
        var item = await Table.ProjectionE2eItems.Get("p1", "s1")
            .WithProjection("pk, sk, #s, #n")
            .WithAttribute("#s", "status")
            .WithAttribute("#n", "name")
            .GetItemAsync();
        item.Should().NotBeNull();
        item!.Status.Should().Be("active");
        item.Name.Should().Be("n1");
        item.Title.Should().BeNull();
    }
    // Proves: DynamoDB rejects a manual projection that names a reserved word without an alias.
    // The expression is user-supplied text, so this is DynamoDB behavior, not a library defect.
    [Fact]
    public async Task Get_ManualProjectionWithoutAliases_IsRejectedByDynamoDb()
    {
        var act = () => Table.ProjectionE2eItems.Get("p1", "s1")
            .WithProjection("pk, sk, status, name")
            .GetItemAsync();
        await act.Should().ThrowAsync<Exception>().WithMessage("*reserved keyword*");
    }
    // Proves #265: a hand-written projection that includes reserved words returns its attributes (the names are aliased).
    [Fact]
    public async Task Query_HandWrittenProjectionWithReservedWords_PopulatesProjectedAttributes()
    {
        var summaries = await Table.ProjectionE2eItems.Query(x => x.Pk == "p1")
            .ToListAsync<ProjectionE2eItem, ProjectionE2eReservedSummary>();
        summaries.Should().HaveCount(2);
        summaries.Select(s => s.Status).Should().BeEquivalentTo("active", "inactive");
        summaries.Select(s => s.Name).Should().BeEquivalentTo("n1", "n2");
    }

    // Proves: a manual projection with aliases replaces the generated default and leaves no unused names,
    // which DynamoDB would reject. The manual projection is set before the terminal.
    [Fact]
    public async Task ManualProjection_SetBeforeTheTerminal_OverridesDefault_NoUnusedNames()
    {
        var summaries = await Table.ProjectionE2eItems.Query(x => x.Pk == "p1")
            .WithProjection("pk, sk, #s")
            .WithAttribute("#s", "status")
            .ToListAsync<ProjectionE2eItem, ProjectionE2eReservedSummary>();

        summaries.Should().HaveCount(2);
        summaries.Select(s => s.Status).Should().BeEquivalentTo("active", "inactive");
        summaries.Should().AllSatisfy(s => s.Name.Should().BeNull("the manual projection does not request name"));
    }

    // Proves: the manual projection is set after the request was built once (aliases were added), the aliases go away.
    [Fact]
    public async Task ManualProjection_SetAfterTheRequestWasBuilt_OverridesDefault_NoUnusedNames()
    {
        var builder = Table.ProjectionE2eItems.Query(x => x.Pk == "p1");
        builder.ToQueryRequest();
        builder.WithProjection("pk, sk, #n").WithAttribute("#n", "name");

        var summaries = await builder.ToListAsync<ProjectionE2eItem, ProjectionE2eReservedSummary>();

        summaries.Select(s => s.Name).Should().BeEquivalentTo("n1", "n2");
        summaries.Should().AllSatisfy(s => s.Status.Should().BeNull("the manual projection does not request status"));
    }

    // Proves: a raw SDK request that carries its own projection is kept unchanged (guard, passes on the base commit).
    [Fact]
    public async Task RawRequestProjection_IsKept()
    {
        var raw = new QueryRequest
        {
            TableName = TableName,
            KeyConditionExpression = "pk = :pk",
            ExpressionAttributeValues = new Dictionary<string, AttributeValue> { [":pk"] = new() { S = "p1" } },
            ProjectionExpression = "pk, sk, #n",
            ExpressionAttributeNames = new Dictionary<string, string> { ["#n"] = "name" },
        };

        var summaries = await new QueryRequestBuilder<ProjectionE2eItem>(DynamoDb)
            .WithRequest(raw)
            .ToListAsync<ProjectionE2eItem, ProjectionE2eReservedSummary>();

        summaries.Select(s => s.Name).Should().BeEquivalentTo("n1", "n2");
        summaries.Should().AllSatisfy(s => s.Status.Should().BeNull());
    }

    // Proves: one builder serves two result types, the second terminal wins (names are not carried over).
    [Fact]
    public async Task OneBuilder_TwoResultTypes_LastTerminalWins()
    {
        var builder = Table.ProjectionE2eItems.Query(x => x.Pk == "p1");

        var reserved = await builder.ToListAsync<ProjectionE2eItem, ProjectionE2eReservedSummary>();
        var prices = await builder.ToListAsync<ProjectionE2eItem, ProjectionE2ePriceSummary>();

        reserved.Select(s => s.Status).Should().BeEquivalentTo("active", "inactive");
        prices.Select(s => s.Price).Should().BeEquivalentTo(new int?[] { 10, 20 });
    }
}
