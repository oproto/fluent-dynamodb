using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Requests;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// End-to-end tests for the typed index class generated for a [UseProjection] index.
/// Tracking issue: #264.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ProjectionE2e")]
public class ProjectionIndexE2eTests : ProjectionE2eTestBase
{
    public ProjectionIndexE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    // Proves: the typed index class accepts a format-string key condition and returns the
    // matching items with their key attributes.
    [Fact]
    public async Task UseProjectionIndex_FormatStringKeyCondition_ReturnsMatchingItemsWithKeys()
    {
        var summaries = await Table.CategoryIndex
            .Query<ProjectionE2eCategorySummary>("category = {0}", "books")
            .ToListAsync();
        summaries.Should().HaveCount(2);
        summaries.Should().AllSatisfy(s =>
        {
            s.Pk.Should().Be("p1");
            s.Category.Should().Be("books");
        });
    }
    // Proves #258: the non-key property of the declared projection comes back populated. The typed index class
    // sends no projection of its own, and the projection type requests its own attributes.
    [Fact]
    public async Task UseProjectionIndex_FormatStringKeyCondition_PopulatesNonKeyProjectionProperty()
    {
        var summaries = await Table.CategoryIndex
            .Query<ProjectionE2eCategorySummary>("category = {0}", "books")
            .ToListAsync();
        summaries.Should().HaveCount(2);
        summaries.Select(s => s.Price).Should().BeEquivalentTo(new int?[] { 10, 20 });
    }
    // Proves: a lambda key condition on the projection type runs against DynamoDB (stage 5).
    [Fact(Skip = "Blocked by #259: lambda overloads on projection types throw UnsupportedExpressionException because the generated projection metadata has no SupportedOperations. UnsupportedExpressionException: Property 'Category' is marked as non-queryable and cannot be used in expressions.")]
    public async Task UseProjectionIndex_LambdaKeyCondition_ReturnsMatchingItems()
    {
        var summaries = await Table.CategoryIndex
            .Query<ProjectionE2eCategorySummary>(x => x.Category == "books")
            .ToListAsync();
        summaries.Should().HaveCount(2);
        summaries.Should().AllSatisfy(s => s.Category.Should().Be("books"));
    }

    // Proves #258 (second half): querying the entity type on a [UseProjection] index returns whole entities.
    // The index requests nothing special (before: only the index and table keys, so Title, Name and Status were null).
    [Fact]
    public async Task EntityQueryOnUseProjectionIndex_ReturnsWholeEntities()
    {
        var items = await Table.CategoryIndex
            .Query<ProjectionE2eItem>("category = {0}", "books")
            .ToListAsync();

        items.Should().HaveCount(2);
        items.Select(i => i.Title).Should().BeEquivalentTo("Dune", "Emma");
        items.Select(i => i.Name).Should().BeEquivalentTo("n1", "n2");
        items.Select(i => i.Status).Should().BeEquivalentTo("active", "inactive");
        items.Select(i => i.Price).Should().BeEquivalentTo(new int?[] { 10, 20 });
    }

    // Proves: a manual projection on an index query is sent verbatim and wins over the projection type's names.
    [Fact]
    public async Task UseProjectionIndex_ManualProjection_WinsOverTheProjectionTypesNames()
    {
        var summaries = await Table.CategoryIndex
            .Query<ProjectionE2eCategorySummary>("category = {0}", "books")
            .WithProjection("pk, category")
            .ToListAsync();

        summaries.Should().HaveCount(2);
        summaries.Should().AllSatisfy(s =>
        {
            s.Category.Should().Be("books");
            s.Price.Should().BeNull("the manual projection does not request price");
        });
    }
}
