using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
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
    // Proves: a hand-written projection that includes reserved words returns its attributes.
    [Fact(Skip = "Blocked by #264 (reserved words in generated projection expressions): DynamoDbMappingException: Invalid ProjectionExpression: Attribute name is a reserved keyword; reserved keyword: status")]
    public async Task Query_HandWrittenProjectionWithReservedWords_PopulatesProjectedAttributes()
    {
        var summaries = await Table.ProjectionE2eItems.Query(x => x.Pk == "p1")
            .ToListAsync<ProjectionE2eItem, ProjectionE2eReservedSummary>();
        summaries.Should().HaveCount(2);
        summaries.Select(s => s.Status).Should().BeEquivalentTo("active", "inactive");
        summaries.Select(s => s.Name).Should().BeEquivalentTo("n1", "n2");
    }
}
