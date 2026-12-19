using Amazon.DynamoDBv2;
using NSubstitute;
using Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.ApiConsistencyTests.SingleEntityTables;

/// <summary>
/// Compile pin of the nested map read forms in update lambdas (GitHub issue #335):
/// <c>x.Meta.Counter + 1</c>, <c>x.Meta.Keywords.Append("a")</c>, <c>x.Meta.Counter.Add(1)</c>.
/// </summary>
public class NestedReadUpdateApiSurface
{
    [Fact(Skip = "API Surface Validation")]
    public async Task NestedReadForms_ShouldCompile()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        NestedReadHostTable table = new NestedReadHostTable(client, "nestedReadHost", options: null);

        // === Object initializer form: arithmetic, ADD, REMOVE and list operations on nested members ===
        await table.NestedReadHosts.Update("1")
            .Set(x => new NestedReadHostUpdateModel { Meta = new NestedReadMetaUpdateModel { Counter = x.Meta.Counter + 1 } })
            .UpdateAsync();
        await table.NestedReadHosts.Update("1")
            .Set(x => new NestedReadHostUpdateModel { Meta = new NestedReadMetaUpdateModel { Counter = x.Meta.Counter - 1 } })
            .UpdateAsync();
        await table.NestedReadHosts.Update("1")
            .Set(x => new NestedReadHostUpdateModel { Meta = new NestedReadMetaUpdateModel { Counter = x.Meta.Counter.IfNotExists(0) + 1 } })
            .UpdateAsync();
        await table.NestedReadHosts.Update("1")
            .Set(x => new NestedReadHostUpdateModel { Meta = new NestedReadMetaUpdateModel { Counter = x.Meta.Counter.Add(1) } })
            .UpdateAsync();
        await table.NestedReadHosts.Update("1")
            .Set(x => new NestedReadHostUpdateModel { Meta = new NestedReadMetaUpdateModel { Note = x.Meta.Note.Remove() } })
            .UpdateAsync();
        await table.NestedReadHosts.Update("1")
            .Set(x => new NestedReadHostUpdateModel { Meta = new NestedReadMetaUpdateModel { Keywords = x.Meta.Keywords.Append("sale") } })
            .UpdateAsync();
        await table.NestedReadHosts.Update("1")
            .Set(x => new NestedReadHostUpdateModel { Meta = new NestedReadMetaUpdateModel { Labels = x.Meta.Labels.Add("new") } })
            .UpdateAsync();
        await table.NestedReadHosts.Update("1")
            .Set(x => new NestedReadHostUpdateModel
            {
                Name = "renamed",
                Meta = new NestedReadMetaUpdateModel
                {
                    Counter = x.Meta.Counter + 1,
                    Inner = new NestedReadInnerUpdateModel { Hits = x.Meta.Inner.Hits + 1, Scores = x.Meta.Inner.Scores.SetAt(0, 7) }
                }
            })
            .UpdateAsync();

        // === Bare form: one list, set or numeric Add operation per Set call ===
        await table.NestedReadHosts.Update("1").Set(x => x.Meta.Counter.Add(1)).UpdateAsync();
        await table.NestedReadHosts.Update("1").Set(x => x.Meta.Inner.Hits.Add(1)).UpdateAsync();
        await table.NestedReadHosts.Update("1").Set(x => x.Meta.Keywords.Append("sale")).UpdateAsync();
        await table.NestedReadHosts.Update("1").Set(x => x.Meta.Keywords.Prepend("first")).UpdateAsync();
        await table.NestedReadHosts.Update("1").Set(x => x.Meta.Keywords.SetAt(0, "v")).UpdateAsync();
        await table.NestedReadHosts.Update("1").Set(x => x.Meta.Keywords.RemoveAt(2)).UpdateAsync();
        await table.NestedReadHosts.Update("1").Set(x => x.Meta.Labels.Add("a", "b")).UpdateAsync();
        await table.NestedReadHosts.Update("1").Set(x => x.Meta.Labels.Delete("old")).UpdateAsync();
        await table.NestedReadHosts.Update("1").Set(x => x.Meta.Inner.Scores.SetAt(0, 7)).UpdateAsync();
    }

    [Fact]
    public void UpdateExpressionsOfASelfReferencingMap_CanBeConstructedAndWalked()
    {
        var expressions = new NestedReadHostUpdateExpressions();

        Assert.NotNull(expressions.Meta.Inner.Hits);
        Assert.NotNull(expressions.Node.Child.Child.Child.Label);
        Assert.Same(expressions.Node.Child, expressions.Node.Child);
    }
}
