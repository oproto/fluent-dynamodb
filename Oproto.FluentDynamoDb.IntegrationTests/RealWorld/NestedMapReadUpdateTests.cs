using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// End-to-end tests for GitHub issue #335: reading a member of a nested map in an update lambda
/// (<c>x.Meta.Counter + 1</c>, <c>x.Meta.Keywords.Append("a")</c>, <c>x.Meta.Counter.Add(1)</c>) against DynamoDB Local.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "NestedUpdateExpressions")]
public class NestedMapReadUpdateTests : IntegrationTestBase
{
    private NestedReadProductTable _table = null!;

    public NestedMapReadUpdateTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await CreateTableAsync<NestedReadProduct>();
        _table = new NestedReadProductTable(DynamoDb, TableName);
    }

    [Fact]
    public async Task NestedArithmetic_IncrementsTheNestedNumber()
    {
        await PutAsync("p-arith", meta => meta.Counter = 5);

        await _table.Update("p-arith")
            .Set(x => new NestedReadProductUpdateModel { Meta = new NestedReadMetaUpdateModel { Counter = x.Meta.Counter + 1 } })
            .UpdateAsync();

        var loaded = await LoadAsync("p-arith");
        loaded.Meta.Counter.Should().Be(6);
    }

    [Fact]
    public async Task NestedArithmetic_SubtractsFromTheNestedNumber()
    {
        await PutAsync("p-sub", meta => meta.Counter = 5);

        await _table.Update("p-sub")
            .Set(x => new NestedReadProductUpdateModel { Meta = new NestedReadMetaUpdateModel { Counter = x.Meta.Counter - 2 } })
            .UpdateAsync();

        (await LoadAsync("p-sub")).Meta.Counter.Should().Be(3);
    }

    [Fact]
    public void NestedArithmetic_BuildsTheDocumentPathRequest()
    {
        var request = _table.Update("p-request")
            .Set(x => new NestedReadProductUpdateModel { Meta = new NestedReadMetaUpdateModel { Counter = x.Meta.Counter + 1 } })
            .ToUpdateItemRequest();

        request.UpdateExpression.Should().Be("SET #attr0.#attr1 = #attr0.#attr1 + :p0");
        request.ExpressionAttributeNames["#attr0"].Should().Be("meta");
        request.ExpressionAttributeNames["#attr1"].Should().Be("counter");
        request.ExpressionAttributeValues[":p0"].N.Should().Be("1");
    }

    [Fact]
    public async Task NestedAdd_IncrementsTheNestedNumberWithAnAddClause()
    {
        await PutAsync("p-add", meta => meta.Counter = 2);

        await _table.Update("p-add")
            .Set(x => new NestedReadProductUpdateModel { Meta = new NestedReadMetaUpdateModel { Counter = x.Meta.Counter.Add(1) } })
            .UpdateAsync();

        (await LoadAsync("p-add")).Meta.Counter.Should().Be(3);
    }

    [Fact]
    public async Task BareNestedAdd_IncrementsTheNestedNumberWithAnAddClause()
    {
        await PutAsync("p-bare-add", meta => meta.Counter = 2);
        await _table.Update("p-bare-add")
            .Set(x => x.Meta.Counter.Add(5))
            .UpdateAsync();
        (await LoadAsync("p-bare-add")).Meta.Counter.Should().Be(7);
    }
    [Fact]
    public void BareNestedAdd_BuildsTheAddRequestOnTheDocumentPath()
    {
        var request = _table.Update("p-bare-request")
            .Set(x => x.Meta.Counter.Add(1))
            .ToUpdateItemRequest();
        request.UpdateExpression.Should().Be("ADD #attr0.#attr1 :p0");
        request.ExpressionAttributeNames["#attr0"].Should().Be("meta");
        request.ExpressionAttributeNames["#attr1"].Should().Be("counter");
        request.ExpressionAttributeValues[":p0"].N.Should().Be("1");
    }
    [Fact]
    public async Task NestedIfNotExists_WithArithmetic_StartsFromTheDefault()
    {
        // The stored map has no "counter" attribute.
        await DynamoDb.PutItemAsync(TableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "p-ine" },
            ["name"] = new AttributeValue { S = "product" },
            ["meta"] = new AttributeValue { M = new Dictionary<string, AttributeValue>(), IsMSet = true }
        });

        await _table.Update("p-ine")
            .Set(x => new NestedReadProductUpdateModel { Meta = new NestedReadMetaUpdateModel { Counter = x.Meta.Counter.IfNotExists(100) + 1 } })
            .UpdateAsync();

        (await LoadAsync("p-ine")).Meta.Counter.Should().Be(101);
    }

    [Fact]
    public async Task BareNestedAppend_AppendsToTheNestedList()
    {
        await PutAsync("p-append", meta => meta.Keywords = new List<string> { "a", "b" });

        await _table.Update("p-append").Set(x => x.Meta.Keywords.Append("c")).UpdateAsync();

        (await LoadAsync("p-append")).Meta.Keywords.Should().Equal("a", "b", "c");
    }

    [Fact]
    public async Task BareNestedPrepend_AddsToTheStartOfTheNestedList()
    {
        await PutAsync("p-prepend", meta => meta.Keywords = new List<string> { "a" });

        await _table.Update("p-prepend").Set(x => x.Meta.Keywords.Prepend("z")).UpdateAsync();

        (await LoadAsync("p-prepend")).Meta.Keywords.Should().Equal("z", "a");
    }

    [Fact]
    public async Task BareNestedSetAt_ReplacesTheElement()
    {
        await PutAsync("p-setat", meta => meta.Keywords = new List<string> { "a", "b" });

        await _table.Update("p-setat").Set(x => x.Meta.Keywords.SetAt(0, "v")).UpdateAsync();

        (await LoadAsync("p-setat")).Meta.Keywords.Should().Equal("v", "b");
    }

    [Fact]
    public async Task BareNestedRemoveAt_RemovesTheElement()
    {
        await PutAsync("p-removeat", meta => meta.Keywords = new List<string> { "a", "b", "c" });

        await _table.Update("p-removeat").Set(x => x.Meta.Keywords.RemoveAt(1)).UpdateAsync();

        (await LoadAsync("p-removeat")).Meta.Keywords.Should().Equal("a", "c");
    }

    [Fact]
    public async Task NestedAppendInInitializer_AppendsToTheNestedList()
    {
        await PutAsync("p-append-init", meta => meta.Keywords = new List<string> { "a" });

        await _table.Update("p-append-init")
            .Set(x => new NestedReadProductUpdateModel { Meta = new NestedReadMetaUpdateModel { Keywords = x.Meta.Keywords.Append("b") } })
            .UpdateAsync();

        (await LoadAsync("p-append-init")).Meta.Keywords.Should().Equal("a", "b");
    }

    [Fact]
    public async Task BareNestedSetAddAndDelete_ChangeTheNestedSet()
    {
        await PutAsync("p-set", meta => meta.Labels = new HashSet<string> { "x", "y" });

        await _table.Update("p-set").Set(x => x.Meta.Labels.Add("z")).UpdateAsync();
        await _table.Update("p-set").Set(x => x.Meta.Labels.Delete("x")).UpdateAsync();

        (await LoadAsync("p-set")).Meta.Labels.Should().BeEquivalentTo(new[] { "y", "z" });
    }

    [Fact]
    public async Task NestedRemove_RemovesTheNestedAttribute()
    {
        await PutAsync("p-remove", meta => meta.Note = "temporary");

        await _table.Update("p-remove")
            .Set(x => new NestedReadProductUpdateModel { Meta = new NestedReadMetaUpdateModel { Note = x.Meta.Note.Remove() } })
            .UpdateAsync();

        (await LoadAsync("p-remove")).Meta.Note.Should().BeNull();
    }

    [Fact]
    public async Task MultiLevelNestedArithmeticAndList_UpdateTheDeepMembers()
    {
        await PutAsync("p-deep", meta =>
        {
            meta.Inner.Hits = 10;
            meta.Inner.Scores = new List<int> { 1, 2 };
        });

        await _table.Update("p-deep")
            .Set(x => new NestedReadProductUpdateModel
            {
                Meta = new NestedReadMetaUpdateModel
                {
                    Inner = new NestedReadInnerUpdateModel { Hits = x.Meta.Inner.Hits + 5, Scores = x.Meta.Inner.Scores.Append(3) }
                }
            })
            .UpdateAsync();

        var loaded = await LoadAsync("p-deep");
        loaded.Meta.Inner.Hits.Should().Be(15);
        loaded.Meta.Inner.Scores.Should().Equal(1, 2, 3);
    }

    [Fact]
    public async Task SeveralNestedOperationsAndATopLevelAssignment_RunInOneUpdate()
    {
        await PutAsync("p-mixed", meta =>
        {
            meta.Counter = 1;
            meta.Keywords = new List<string> { "a" };
            meta.Labels = new HashSet<string> { "old" };
            meta.Note = "n";
        });

        await _table.Update("p-mixed")
            .Set(x => new NestedReadProductUpdateModel
            {
                Name = "renamed",
                Meta = new NestedReadMetaUpdateModel
                {
                    Counter = x.Meta.Counter + 1,
                    Keywords = x.Meta.Keywords.Append("b"),
                    Labels = x.Meta.Labels.Delete("old"),
                    Note = x.Meta.Note.Remove()
                }
            })
            .UpdateAsync();

        var loaded = await LoadAsync("p-mixed");
        loaded.Name.Should().Be("renamed");
        loaded.Meta.Counter.Should().Be(2);
        loaded.Meta.Keywords.Should().Equal("a", "b");
        loaded.Meta.Labels.Should().BeEmpty();
        loaded.Meta.Note.Should().BeNull();
    }

    [Fact]
    public async Task NestedArithmetic_WithCondition_AppliesOnlyWhenTheConditionHolds()
    {
        await PutAsync("p-cond", meta => meta.Counter = 1);

        var act = async () => await _table.Update("p-cond")
            .Set(x => new NestedReadProductUpdateModel { Meta = new NestedReadMetaUpdateModel { Counter = x.Meta.Counter + 1 } })
            .Where(x => x.Name == "other")
            .UpdateAsync();

        var exception = await act.Should().ThrowAsync<Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException>();
        exception.Which.InnerException.Should().BeOfType<ConditionalCheckFailedException>();
        (await LoadAsync("p-cond")).Meta.Counter.Should().Be(1);
    }

    private async Task PutAsync(string id, Action<NestedReadMeta> configure)
    {
        var product = new NestedReadProduct { Id = id, Name = "product" };
        configure(product.Meta);
        await _table.Entities.Put(product).PutAsync();
    }

    private async Task<NestedReadProduct> LoadAsync(string id)
    {
        var loaded = await _table.Entities.Get(id).GetItemAsync();
        loaded.Should().NotBeNull();
        return loaded!;
    }
}
