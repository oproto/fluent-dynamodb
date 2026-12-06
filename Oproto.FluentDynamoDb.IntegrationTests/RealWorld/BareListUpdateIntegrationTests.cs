using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// End-to-end tests for the bare list update form (GitHub issue #252):
/// <c>Set(x => x.Tags.Append("a"))</c> without an update model object initializer.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ListOperations")]
public class BareListUpdateIntegrationTests : IntegrationTestBase
{
    private NestedPropertyTestTable _table = null!;

    public BareListUpdateIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await CreateTableAsync<NestedPropertyTestEntity>();
        _table = new NestedPropertyTestTable(DynamoDb, TableName);
    }

    [Fact]
    public async Task BareAppend_AppendsToEndOfList()
    {
        var entity = await PutAsync("bare-append", "a", "b");

        await _table.Update(entity.Id, entity.Type).Set(x => x.Tags.Append("c")).UpdateAsync();

        var loaded = await _table.Entities.Get(entity.Id, entity.Type).GetItemAsync();
        loaded!.Tags.Should().Equal("a", "b", "c");
    }

    [Fact]
    public async Task BarePrepend_AddsToStartOfList()
    {
        var entity = await PutAsync("bare-prepend", "a", "b");

        await _table.Update(entity.Id, entity.Type).Set(x => x.Tags.Prepend("z")).UpdateAsync();

        var loaded = await _table.Entities.Get(entity.Id, entity.Type).GetItemAsync();
        loaded!.Tags.Should().Equal("z", "a", "b");
    }

    [Fact]
    public async Task BareAppendRange_AppendsAllElements()
    {
        var entity = await PutAsync("bare-append-range", "a");

        await _table.Update(entity.Id, entity.Type).Set(x => x.Tags.AppendRange(new[] { "b", "c" })).UpdateAsync();

        var loaded = await _table.Entities.Get(entity.Id, entity.Type).GetItemAsync();
        loaded!.Tags.Should().Equal("a", "b", "c");
    }

    [Fact]
    public async Task BareSetAt_ReplacesElementAtIndex()
    {
        var entity = await PutAsync("bare-set-at", "a", "b", "c");

        await _table.Update(entity.Id, entity.Type).Set(x => x.Tags.SetAt(1, "B")).UpdateAsync();

        var loaded = await _table.Entities.Get(entity.Id, entity.Type).GetItemAsync();
        loaded!.Tags.Should().Equal("a", "B", "c");
    }

    [Fact]
    public async Task BareRemoveAt_RemovesElementAtIndex()
    {
        var entity = await PutAsync("bare-remove-at", "a", "b", "c");

        await _table.Update(entity.Id, entity.Type).Set(x => x.Tags.RemoveAt(1)).UpdateAsync();

        var loaded = await _table.Entities.Get(entity.Id, entity.Type).GetItemAsync();
        loaded!.Tags.Should().Equal("a", "c");
    }

    [Fact]
    public async Task BareAppend_WithCondition_AppliesOnlyWhenConditionHolds()
    {
        var entity = await PutAsync("bare-append-condition", "a");

        await _table.Update(entity.Id, entity.Type)
            .Set(x => x.Tags.Append("b"))
            .Where(x => x.Status == "active")
            .UpdateAsync();

        var loaded = await _table.Entities.Get(entity.Id, entity.Type).GetItemAsync();
        loaded!.Tags.Should().Equal("a", "b");
    }

    private async Task<NestedPropertyTestEntity> PutAsync(string id, params string[] tags)
    {
        var entity = new NestedPropertyTestEntity
        {
            Id = id,
            Type = "test",
            Name = "Test Entity",
            Status = "active",
            Tags = tags.ToList()
        };
        await _table.Entities.Put(entity).PutAsync();
        return entity;
    }
}
