using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Requests;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// End-to-end baseline for projections: queries that work today, run against DynamoDB Local.
/// Manual projections include "pk" and "sk" because the entity's key properties are not nullable
/// and hydration fails when they are missing.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ProjectionE2e")]
public class ProjectionBaselineE2eTests : ProjectionE2eTestBase
{
    public ProjectionBaselineE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    // Proves: a lambda key condition on a table with a GSI returns whole entities.
    [Fact]
    public async Task Query_ByKeyLambda_ReturnsWholeEntities()
    {
        var items = await Table.ProjectionE2eItems.Query(x => x.Pk == "p1").ToListAsync();
        items.Should().HaveCount(2);
        items.Select(i => i.Sk).Should().BeEquivalentTo("s1", "s2");
        items.Should().AllSatisfy(i =>
        {
            i.Category.Should().Be("books");
            i.Price.Should().NotBeNull();
            i.Title.Should().NotBeNullOrEmpty();
        });
    }
    // Proves: the format-string key condition returns the same whole entities.
    [Fact]
    public async Task Query_ByKeyFormatString_ReturnsWholeEntities()
    {
        var items = await Table.ProjectionE2eItems.Query("pk = {0}", "p1").ToListAsync();
        items.Should().HaveCount(2);
        items.Should().AllSatisfy(i =>
        {
            i.Category.Should().Be("books");
            i.Title.Should().NotBeNullOrEmpty();
        });
    }
    // Proves: Get with a manual projection on non-reserved names populates only those attributes.
    [Fact]
    public async Task Get_WithProjection_PopulatesOnlyProjectedAttributes()
    {
        var item = await Table.ProjectionE2eItems.Get("p1", "s1").WithProjection("pk, sk, price").GetItemAsync();
        item.Should().NotBeNull();
        item!.Price.Should().Be(10);
        item.Category.Should().BeNull();
        item.Title.Should().BeNull();
    }
    // Proves: Query with a manual projection sends only those attributes back.
    [Fact]
    public async Task Query_WithProjection_ReturnsOnlyProjectedAttributes()
    {
        var response = await Table.ProjectionE2eItems.Query(x => x.Pk == "p1")
            .WithProjection("pk, sk, price")
            .ToDynamoDbResponseAsync();
        response.Items.Should().HaveCount(2);
        response.Items.Should().AllSatisfy(i => i.Keys.Should().BeEquivalentTo("pk", "sk", "price"));
        var items = await Table.ProjectionE2eItems.Query(x => x.Pk == "p1")
            .WithProjection("pk, sk, price")
            .ToListAsync();
        items.Should().AllSatisfy(i =>
        {
            i.Price.Should().NotBeNull();
            i.Category.Should().BeNull();
            i.Title.Should().BeNull();
        });
    }
    // Proves: Scan with a manual projection populates only those attributes.
    [Fact]
    public async Task Scan_WithProjection_PopulatesOnlyProjectedAttributes()
    {
        var items = await Table.ProjectionE2eItems.Scan().WithProjection("pk, sk, price").ToListAsync();
        items.Should().HaveCount(3);
        items.Should().AllSatisfy(i =>
        {
            i.Price.Should().NotBeNull();
            i.Category.Should().BeNull();
            i.Title.Should().BeNull();
        });
    }
    // Proves: a hand-written [DynamoDbProjection] queried through the entity accessor returns
    // projection objects with the projected attribute populated.
    [Fact]
    public async Task Query_ToListAsyncWithHandWrittenProjection_PopulatesProjectedAttributes()
    {
        var summaries = await Table.ProjectionE2eItems.Query(x => x.Pk == "p1")
            .ToListAsync<ProjectionE2eItem, ProjectionE2ePriceSummary>();
        summaries.Should().HaveCount(2);
        summaries.Should().AllSatisfy(s => s.Pk.Should().Be("p1"));
        summaries.Select(s => s.Price).Should().BeEquivalentTo(new int?[] { 10, 20 });
    }
}
