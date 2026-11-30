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
    // matching items with their key attributes (works today).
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
    // Proves: the non-key property of the declared projection comes back populated.
    [Fact(Skip = "Blocked by #258: the typed index class requests only the index and table key attributes, so ProjectionE2eCategorySummary.Price comes back null (generated base projection is \"category, pk, sk\", not the projection model's \"pk, category, price\").")]
    public async Task UseProjectionIndex_FormatStringKeyCondition_PopulatesNonKeyProjectionProperty()
    {
        var summaries = await Table.CategoryIndex
            .Query<ProjectionE2eCategorySummary>("category = {0}", "books")
            .ToListAsync();
        summaries.Should().HaveCount(2);
        summaries.Select(s => s.Price).Should().BeEquivalentTo(new int?[] { 10, 20 });
    }
    // Proves: a lambda key condition on the projection type runs against DynamoDB.
    [Fact(Skip = "Blocked by #259: lambda overloads on projection types throw UnsupportedExpressionException because the generated projection metadata has no SupportedOperations. UnsupportedExpressionException: Property 'Category' is marked as non-queryable and cannot be used in expressions.")]
    public async Task UseProjectionIndex_LambdaKeyCondition_ReturnsMatchingItems()
    {
        var summaries = await Table.CategoryIndex
            .Query<ProjectionE2eCategorySummary>(x => x.Category == "books")
            .ToListAsync();
        summaries.Should().HaveCount(2);
        summaries.Should().AllSatisfy(s => s.Category.Should().Be("books"));
    }
}
