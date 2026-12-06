using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Requests.Extensions;

// SetOperationTestEntity.Categories is HashSet<string>?, so the generated UpdateExpressionProperty<HashSet<string>?> does not match
// the non-nullable parameter of the Add/Delete extensions (CS8620). The object initializer form has the same warning.
#pragma warning disable CS8620
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// End-to-end tests for the bare set update form (GitHub issue #252):
/// <c>Set(x => x.Categories.Add("a"))</c> without an update model object initializer.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "SetOperations")]
public class BareSetUpdateIntegrationTests : IntegrationTestBase
{
    private SetOperationTestTable _table = null!;

    public BareSetUpdateIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await CreateTableAsync<SetOperationTestEntity>();
        _table = new SetOperationTestTable(DynamoDb, TableName);
    }

    [Fact]
    public async Task BareSetAdd_AddsElementToSet()
    {
        var entity = await PutAsync("bare-set-add", "books");

        await _table.Update(entity.Id).Set(x => x.Categories.Add("music")).UpdateAsync();

        var loaded = await _table.Entities.Get(entity.Id).GetItemAsync();
        loaded!.Categories.Should().BeEquivalentTo(new[] { "books", "music" });
    }

    [Fact]
    public async Task BareSetAdd_CreatesSetWhenAttributeIsMissing()
    {
        var entity = await PutAsync("bare-set-add-missing");

        await _table.Update(entity.Id).Set(x => x.Categories.Add("music")).UpdateAsync();

        var loaded = await _table.Entities.Get(entity.Id).GetItemAsync();
        loaded!.Categories.Should().BeEquivalentTo(new[] { "music" });
    }

    [Fact]
    public async Task BareSetDelete_RemovesElementFromSet()
    {
        var entity = await PutAsync("bare-set-delete", "books", "music");

        await _table.Update(entity.Id).Set(x => x.Categories.Delete("books")).UpdateAsync();

        var loaded = await _table.Entities.Get(entity.Id).GetItemAsync();
        loaded!.Categories.Should().BeEquivalentTo(new[] { "music" });
    }

    private async Task<SetOperationTestEntity> PutAsync(string id, params string[] categories)
    {
        var entity = new SetOperationTestEntity
        {
            Id = id,
            Name = "Test Entity",
            Categories = categories.Length == 0 ? null : new HashSet<string>(categories)
        };
        await _table.Entities.Put(entity).PutAsync();
        return entity;
    }
}
