using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// End-to-end tests for projection redesign stage 4 against DynamoDB Local: reserved words and hyphenated names
/// work through the generated projection paths (#265), a [UseProjection] index requests the projection's
/// attributes (#258), and an entity query on an index returns whole items.
/// Tracking issue: #264.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ProjectionE2e")]
public class ProjectionAliasingE2eTests : ProjectionE2eTestBase
{
    private ProjectionE2eAliasTable AliasTable { get; set; } = null!;

    public ProjectionAliasingE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    protected override async Task CreateAndSeedAsync()
    {
        await ProjectionE2eAliasTable.CreateTableAsync(DynamoDb, TableName,
            new TableCreationOptions { WaitForActive = true });
        AliasTable = new ProjectionE2eAliasTable(DynamoDb, TableName, options: null);
        await AliasTable.ProjectionE2eAliasItems.Put(Item("p1", "s1", "books", "active", "n1", "u1", "t1")).PutAsync();
        await AliasTable.ProjectionE2eAliasItems.Put(Item("p1", "s2", "books", "inactive", "n2", "u2", "t1")).PutAsync();
        await AliasTable.ProjectionE2eAliasItems.Put(Item("p2", "s1", "toys", "active", "n3", "u3", "t2")).PutAsync();
    }

    private static ProjectionE2eAliasItem Item(
        string pk, string sk, string category, string status, string name, string userName, string tag) => new()
    {
        Pk = pk, Sk = sk, Category = category, Status = status, Name = name, UserName = userName, Tag = tag, Note = "note-" + pk + sk
    };

    // Proves #265 and #258: the [UseProjection] index returns a projection with reserved-word attributes ("status",
    // "name") and a hyphenated one ("user-name"), all populated.
    [Fact]
    public async Task UseProjectionIndex_ReservedWordAndHyphenatedProjection_PopulatesAllAttributes()
    {
        var summaries = await AliasTable.CategoryIndex
            .Query<ProjectionE2eAliasSummary>("category = {0}", "books")
            .ToListAsync();

        summaries.Should().HaveCount(2);
        summaries.Select(s => s.Status).Should().BeEquivalentTo("active", "inactive");
        summaries.Select(s => s.Name).Should().BeEquivalentTo("n1", "n2");
        summaries.Select(s => s.UserName).Should().BeEquivalentTo("u1", "u2");
        summaries.Should().AllSatisfy(s => s.Pk.Should().Be("p1"));
    }

    // Proves #265: the non-generic Query() of the typed index class uses the projection type the same way.
    [Fact]
    public async Task UseProjectionIndex_NonGenericQuery_PopulatesReservedWordAttributes()
    {
        var summaries = await AliasTable.CategoryIndex
            .Query()
            .Where("category = {0}", "toys")
            .ToListAsync();

        var summary = summaries.Should().ContainSingle().Subject;
        summary.Status.Should().Be("active");
        summary.UserName.Should().Be("u3");
    }

    // Proves #258: the entity type on a [UseProjection] index returns whole entities, not keys only.
    [Fact]
    public async Task UseProjectionIndex_EntityQuery_ReturnsWholeEntities()
    {
        var items = await AliasTable.CategoryIndex
            .Query<ProjectionE2eAliasItem>("category = {0}", "books")
            .ToListAsync();

        items.Should().HaveCount(2);
        items.Select(i => i.Note).Should().BeEquivalentTo("note-p1s1", "note-p1s2");
        items.Select(i => i.UserName).Should().BeEquivalentTo("u1", "u2");
        items.Select(i => i.Status).Should().BeEquivalentTo("active", "inactive");
    }

    // Proves #265 for a KeysOnly record whose partition key "status" is a reserved word: the record's names are aliased.
    // This test uses a manual key condition. The lambda forms are covered by the tests below (#259).
    [Fact]
    public async Task KeysOnlyIndex_ReservedWordKey_ReturnsKeys()
    {
        var keys = await AliasTable.StateIndex
            .Query<ProjectionE2eAliasTable.StateIndexKeysProjection>()
            .Where("#s = :s")
            .WithAttribute("#s", "status")
            .WithValue(":s", "active")
            .ToListAsync();

        keys.Should().HaveCount(2);
        keys.Should().AllSatisfy(k => k.Status.Should().Be("active"));
        keys.Select(k => k.Pk + "/" + k.Sk).Should().BeEquivalentTo("p1/s1", "p2/s1");
    }

    // Proves #259: the lambda key condition on a KeysOnly record whose key "status" is a reserved word works.
    [Fact]
    public async Task KeysOnlyIndex_LambdaKeyCondition_ReturnsKeys()
    {
        var keys = await AliasTable.StateIndex
            .Query<ProjectionE2eAliasTable.StateIndexKeysProjection>(x => x.Status == "active")
            .ToListAsync();

        keys.Should().HaveCount(2);
        keys.Should().AllSatisfy(k => k.Status.Should().Be("active"));
        keys.Select(k => k.Pk + "/" + k.Sk).Should().BeEquivalentTo("p1/s1", "p2/s1");
    }

    // Proves #259: the lambda forms on a KeysOnly record accept a key lambda with a filter lambda on a table key
    // attribute, and Where() on the builder.
    [Fact]
    public async Task KeysOnlyIndex_LambdaKeyConditionWithLambdaFilter_NarrowsTheResult()
    {
        var keys = await AliasTable.StateIndex
            .Query<ProjectionE2eAliasTable.StateIndexKeysProjection>(x => x.Status == "active", x => x.Pk == "p2")
            .ToListAsync();

        var key = keys.Should().ContainSingle().Subject;
        key.Pk.Should().Be("p2");
        key.Sk.Should().Be("s1");

        var viaWhere = await AliasTable.StateIndex
            .Query<ProjectionE2eAliasTable.StateIndexKeysProjection>()
            .Where(x => x.Status == "inactive")
            .ToListAsync();
        viaWhere.Should().ContainSingle().Which.Sk.Should().Be("s2");
    }

    // Proves #259: a lambda key condition with a lambda filter on a [UseProjection] index whose projection holds
    // reserved words (status, name) and a hyphenated name.
    [Fact]
    public async Task UseProjectionIndex_LambdaFilterOnReservedWordProperty_NarrowsTheResult()
    {
        var summaries = await AliasTable.CategoryIndex
            .Query(x => x.Category == "books", x => x.Status == "inactive" && x.Name == "n2")
            .ToListAsync();

        var summary = summaries.Should().ContainSingle().Subject;
        summary.UserName.Should().Be("u2");
    }

    // Proves: a plain index of a single-entity table returns whole entities (guard, passes on the base commit).
    [Fact]
    public async Task SingleEntityTypedIndex_ReturnsWholeEntities()
    {
        var items = await AliasTable.TagIndex
            .Query()
            .Where("tag = {0}", "t1")
            .ToListAsync();

        items.Should().HaveCount(2);
        items.Select(i => i.Name).Should().BeEquivalentTo("n1", "n2");
        items.Select(i => i.UserName).Should().BeEquivalentTo("u1", "u2");
    }

    // Proves #265 for a hyphenated attribute on the base table: a Query of the entity with a projection type.
    [Fact]
    public async Task TableQuery_HyphenatedAttribute_IsProjected()
    {
        var summaries = await AliasTable.ProjectionE2eAliasItems.Query(x => x.Pk == "p1")
            .ToListAsync<ProjectionE2eAliasItem, ProjectionE2eAliasSummary>();

        summaries.Should().HaveCount(2);
        summaries.Select(s => s.UserName).Should().BeEquivalentTo("u1", "u2");
        summaries.Select(s => s.Name).Should().BeEquivalentTo("n1", "n2");
    }

    // Proves: a manual projection on the index query replaces the generated projection of the result type.
    [Fact]
    public async Task UseProjectionIndex_ManualProjectionOverride_ReplacesTheGeneratedProjection()
    {
        var summaries = await AliasTable.CategoryIndex
            .Query<ProjectionE2eAliasSummary>("category = {0}", "books")
            .WithProjection("pk, #s")
            .WithAttribute("#s", "status")
            .ToListAsync();

        summaries.Select(s => s.Status).Should().BeEquivalentTo("active", "inactive");
        summaries.Should().AllSatisfy(s =>
        {
            s.Name.Should().BeNull();
            s.UserName.Should().BeNull();
        });
    }
}

/// <summary>
/// End-to-end tests of a multi-entity table whose discriminator attribute "type" is a reserved word, against
/// DynamoDB Local (projection redesign stage 4).
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ProjectionE2e")]
public class ProjectionDiscriminatorE2eTests : ProjectionE2eTestBase
{
    private ProjectionE2eShapeTable ShapeTable { get; set; } = null!;

    public ProjectionDiscriminatorE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    protected override async Task CreateAndSeedAsync()
    {
        await ProjectionE2eShapeTable.CreateTableAsync(DynamoDb, TableName,
            new TableCreationOptions { WaitForActive = true });
        ShapeTable = new ProjectionE2eShapeTable(DynamoDb, TableName, options: null);
        await ShapeTable.ProjectionE2eShapeOrders.Put(new ProjectionE2eShapeOrder
            { Pk = "p1", Sk = "ORDER#1", Category = "books", Status = "open", Note = "first" }).PutAsync();
        await ShapeTable.ProjectionE2eShapeOrders.Put(new ProjectionE2eShapeOrder
            { Pk = "p1", Sk = "ORDER#2", Category = "books", Status = "closed", Note = "second" }).PutAsync();
        await ShapeTable.ProjectionE2eShapeCustomers.Put(new ProjectionE2eShapeCustomer
            { Pk = "p1", Sk = "CUSTOMER#1", Category = "books", Email = "a@example.com" }).PutAsync();
    }

    // Proves #265: a discriminated projection whose discriminator attribute ("type") is a reserved word returns only
    // the matching items, with the discriminator requested through an alias.
    [Fact]
    public async Task DiscriminatedProjection_ReservedDiscriminatorAttribute_ReturnsMatchingItems()
    {
        var views = await ShapeTable.ProjectionE2eShapeOrders.Query(x => x.Pk == "p1")
            .ToDiscriminatedListAsync<ProjectionE2eShapeOrder, ProjectionE2eShapeOrderView>();

        views.Should().HaveCount(2);
        views.Select(v => v.Status).Should().BeEquivalentTo("open", "closed");
    }

    // Proves #259 for a multi-entity table: a lambda key condition and a lambda filter on a discriminated projection
    // of the base table, with the discriminator "type" (a reserved word) requested through an alias.
    [Fact]
    public async Task MultiEntityTable_LambdaOnDiscriminatedProjection_ReturnsMatchingItems()
    {
        var views = await ShapeTable.Query<ProjectionE2eShapeOrderView>()
            .Where(x => x.Pk == "p1" && x.Sk.StartsWith("ORDER#"))
            .WithFilter(x => x.Status == "closed")
            .ToListAsync();

        var view = views.Should().ContainSingle().Subject;
        view.Sk.Should().Be("ORDER#2");
    }

    // Proves #258 for a multi-entity table: the typed index class sends no default projection, so the entity type
    // gets whole index items, and the discriminator "type" (not a key attribute) lets MatchesEntity pick the orders.
    [Fact]
    public async Task MultiEntityTypedIndex_EntityQuery_ReturnsFullIndexItems()
    {
        var orders = await ShapeTable.CategoryIndex
            .Query<ProjectionE2eShapeOrder>("category = {0}", "books")
            .ToListAsync();

        orders.Should().HaveCount(2);
        orders.Select(o => o.Note).Should().BeEquivalentTo("first", "second");
        orders.Select(o => o.Status).Should().BeEquivalentTo("open", "closed");
        orders.Should().AllSatisfy(o => o.Kind.Should().Be("ORDER"));
    }

    // Proves: the other entity of the shared index gets its whole items, too.
    [Fact]
    public async Task MultiEntityTypedIndex_OtherEntityQuery_ReturnsWholeItems()
    {
        var customers = await ShapeTable.CategoryIndex
            .Query<ProjectionE2eShapeCustomer>("category = {0}", "books")
            .ToListAsync();

        var customer = customers.Should().ContainSingle().Subject;
        customer.Email.Should().Be("a@example.com");
    }
}
