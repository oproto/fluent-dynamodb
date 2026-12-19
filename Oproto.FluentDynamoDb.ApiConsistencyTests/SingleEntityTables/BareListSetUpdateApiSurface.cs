using Amazon.DynamoDBv2;
using NSubstitute;
using Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.ApiConsistencyTests.SingleEntityTables;

/// <summary>
/// Compile-only pin of the bare list and set update forms (GitHub issue #252):
/// <c>Set(x => x.Tags.Append("a"))</c> next to <c>Set(x => new ListSetUpdateEntityUpdateModel { Tags = x.Tags.Append("a") })</c>.
/// </summary>
public class BareListSetUpdateApiSurface
{
    [Fact(Skip = "API Surface Validation")]
    public async Task BareListAndSetUpdateForms_ShouldCompile()
    {
        var client = Substitute.For<IAmazonDynamoDB>();
        ListSetUpdateTable table = new ListSetUpdateTable(client, "listSetUpdate", options: null);

        // === Bare form: one list or set operation per Set call ===
        await table.ListSetUpdateEntitys.Update("1").Set(x => x.Tags.Append("new-tag")).UpdateAsync();
        await table.ListSetUpdateEntitys.Update("1").Set(x => x.Tags.Prepend("first")).UpdateAsync();
        await table.ListSetUpdateEntitys.Update("1").Set(x => x.Tags.AppendRange(new[] { "a", "b" })).UpdateAsync();
        await table.ListSetUpdateEntitys.Update("1").Set(x => x.Tags.ListAppend("a", "b")).UpdateAsync();
        await table.ListSetUpdateEntitys.Update("1").Set(x => x.Tags.ListPrepend("a", "b")).UpdateAsync();
        await table.ListSetUpdateEntitys.Update("1").Set(x => x.Tags.SetAt(0, "updated")).UpdateAsync();
        await table.ListSetUpdateEntitys.Update("1").Set(x => x.Tags.SetAt(0, "a").SetAt(1, "b")).UpdateAsync();
        await table.ListSetUpdateEntitys.Update("1").Set(x => x.Tags.RemoveAt(2)).UpdateAsync();
        await table.ListSetUpdateEntitys.Update("1").Set(x => x.Scores.SetAt(1, 7)).UpdateAsync();
        await table.ListSetUpdateEntitys.Update("1").Set(x => x.Categories.Add("electronics")).UpdateAsync();
        await table.ListSetUpdateEntitys.Update("1").Set(x => x.Categories.Delete("clearance")).UpdateAsync();

        // Bare form with a condition
        await table.ListSetUpdateEntitys.Update("1")
            .Set(x => x.Tags.Append("new-tag"))
            .Where(x => x.Pk == "1")
            .UpdateAsync();

        // === Object initializer form (several operations in one Set call) ===
        await table.ListSetUpdateEntitys.Update("1")
            .Set(x => new ListSetUpdateEntityUpdateModel
            {
                Tags = x.Tags.Append("new-tag"),
                Scores = x.Scores.RemoveAt(0),
                Categories = x.Categories.Add("electronics")
            })
            .UpdateAsync();
    }
}
