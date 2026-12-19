using System.Linq.Expressions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Requests;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// Regression tests for GitHub issue #252, part 1: the bare form <c>Set(x => x.Tags.Append("a"))</c> compiles
/// (the generic <c>Set</c> infers the property type as the update model type) and must translate the same
/// way as <c>Set(x => new ItemUpdateModel { Tags = x.Tags.Append("a") })</c> instead of throwing
/// "Expression body must be an object initializer".
/// The lambdas below are real C# lambdas, as a caller writes them, not hand-built expression trees.
/// </summary>
public class UpdateExpressionTranslatorBareFormTests
{
    private class ItemUpdateExpressions
    {
        public UpdateExpressionProperty<string> Id { get; } = new();
        public UpdateExpressionProperty<int> Count { get; } = new();
        public UpdateExpressionProperty<string> Note { get; } = new();
        public UpdateExpressionProperty<List<string>> Tags { get; } = new();
        public UpdateExpressionProperty<List<int>> Scores { get; } = new();
        public UpdateExpressionProperty<HashSet<string>> Categories { get; } = new();
    }

    private class ItemUpdateModel
    {
        public string? Id { get; set; }
        public int? Count { get; set; }
        public string? Note { get; set; }
        public List<string>? Tags { get; set; }
        public List<int>? Scores { get; set; }
        public HashSet<string>? Categories { get; set; }
    }

    private static UpdateExpressionTranslator CreateTranslator() =>
        new(logger: null, isSensitiveField: null, fieldEncryptor: null, encryptionContextId: null);

    private static ExpressionContext CreateContext() =>
        new(new AttributeValueInternal(), new AttributeNameInternal(), CreateTestMetadata(), ExpressionValidationMode.None);

    private static EntityMetadata CreateTestMetadata() => new()
    {
        TableName = "Items",
        Properties = new[]
        {
            new PropertyMetadata { PropertyName = "Id", AttributeName = "id", PropertyType = typeof(string), IsPartitionKey = true },
            new PropertyMetadata { PropertyName = "Count", AttributeName = "count", PropertyType = typeof(int) },
            new PropertyMetadata { PropertyName = "Note", AttributeName = "note", PropertyType = typeof(string) },
            new PropertyMetadata { PropertyName = "Tags", AttributeName = "tags", PropertyType = typeof(List<string>) },
            new PropertyMetadata { PropertyName = "Scores", AttributeName = "scores", PropertyType = typeof(List<int>) },
            new PropertyMetadata { PropertyName = "Categories", AttributeName = "categories", PropertyType = typeof(HashSet<string>) }
        }
    };

    #region Bare list operations

    [Fact]
    public void BareAppend_TranslatesToListAppend()
    {
        var context = CreateContext();
        Expression<Func<ItemUpdateExpressions, List<string>>> expression = x => x.Tags.Append("new-tag");

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("SET #attr0 = list_append(#attr0, :p0)");
        context.AttributeNames.AttributeNames["#attr0"].Should().Be("tags");
        context.AttributeValues.AttributeValues[":p0"].L.Should().ContainSingle().Which.S.Should().Be("new-tag");
    }

    [Fact]
    public void BarePrepend_TranslatesToListAppendWithValueFirst()
    {
        var context = CreateContext();
        Expression<Func<ItemUpdateExpressions, List<string>>> expression = x => x.Tags.Prepend("first");

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("SET #attr0 = list_append(:p0, #attr0)");
        context.AttributeNames.AttributeNames["#attr0"].Should().Be("tags");
        context.AttributeValues.AttributeValues[":p0"].L.Should().ContainSingle().Which.S.Should().Be("first");
    }

    [Fact]
    public void BareAppendRange_TranslatesToListAppend()
    {
        var context = CreateContext();
        var items = new List<string> { "a", "b" };
        Expression<Func<ItemUpdateExpressions, List<string>>> expression = x => x.Tags.AppendRange(items);

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("SET #attr0 = list_append(#attr0, :p0)");
        context.AttributeValues.AttributeValues[":p0"].L.Select(v => v.S).Should().Equal("a", "b");
    }

    [Fact]
    public void BarePrependRange_TranslatesToListAppendWithValueFirst()
    {
        var context = CreateContext();
        var items = new List<string> { "a", "b" };
        Expression<Func<ItemUpdateExpressions, List<string>>> expression = x => x.Tags.PrependRange(items);

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("SET #attr0 = list_append(:p0, #attr0)");
        context.AttributeValues.AttributeValues[":p0"].L.Select(v => v.S).Should().Equal("a", "b");
    }

    [Fact]
    public void BareListAppend_TranslatesToListAppend()
    {
        var context = CreateContext();
        Expression<Func<ItemUpdateExpressions, List<string>>> expression = x => x.Tags.ListAppend("a", "b");

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("SET #attr0 = list_append(#attr0, :p0)");
        context.AttributeValues.AttributeValues[":p0"].L.Select(v => v.S).Should().Equal("a", "b");
    }

    [Fact]
    public void BareListPrepend_TranslatesToListAppendWithValueFirst()
    {
        var context = CreateContext();
        Expression<Func<ItemUpdateExpressions, List<string>>> expression = x => x.Tags.ListPrepend("a", "b");

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("SET #attr0 = list_append(:p0, #attr0)");
        context.AttributeValues.AttributeValues[":p0"].L.Select(v => v.S).Should().Equal("a", "b");
    }

    [Fact]
    public void BareSetAt_TranslatesToIndexedSet()
    {
        var context = CreateContext();
        Expression<Func<ItemUpdateExpressions, List<string>>> expression = x => x.Tags.SetAt(0, "updated");

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("SET #attr0[0] = :p0");
        context.AttributeNames.AttributeNames["#attr0"].Should().Be("tags");
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("updated");
    }

    [Fact]
    public void BareSetAtWithCapturedIndex_TranslatesToIndexedSet()
    {
        var context = CreateContext();
        var index = 3;
        Expression<Func<ItemUpdateExpressions, List<int>>> expression = x => x.Scores.SetAt(index, 42);

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("SET #attr0[3] = :p0");
        context.AttributeNames.AttributeNames["#attr0"].Should().Be("scores");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("42");
    }

    [Fact]
    public void BareChainedSetAt_TranslatesToOneSetClause()
    {
        var context = CreateContext();
        Expression<Func<ItemUpdateExpressions, List<string>>> expression = x => x.Tags.SetAt(0, "a").SetAt(1, "b");

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("SET #attr0[0] = :p0, #attr0[1] = :p1");
        context.AttributeNames.AttributeNames["#attr0"].Should().Be("tags");
    }

    [Fact]
    public void BareRemoveAt_TranslatesToIndexedRemove()
    {
        var context = CreateContext();
        Expression<Func<ItemUpdateExpressions, List<string>>> expression = x => x.Tags.RemoveAt(2);

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("REMOVE #attr0[2]");
        context.AttributeNames.AttributeNames["#attr0"].Should().Be("tags");
    }

    #endregion

    #region Bare set operations

    [Fact]
    public void BareSetAdd_TranslatesToAdd()
    {
        var context = CreateContext();
        Expression<Func<ItemUpdateExpressions, HashSet<string>>> expression = x => x.Categories.Add("electronics");

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("ADD #attr0 :p0");
        context.AttributeNames.AttributeNames["#attr0"].Should().Be("categories");
        context.AttributeValues.AttributeValues[":p0"].SS.Should().Equal("electronics");
    }

    [Fact]
    public void BareSetAddMultiple_TranslatesToAdd()
    {
        var context = CreateContext();
        Expression<Func<ItemUpdateExpressions, HashSet<string>>> expression = x => x.Categories.Add("a", "b");

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("ADD #attr0 :p0");
        context.AttributeValues.AttributeValues[":p0"].SS.Should().BeEquivalentTo(new[] { "a", "b" });
    }

    [Fact]
    public void BareSetDelete_TranslatesToDelete()
    {
        var context = CreateContext();
        Expression<Func<ItemUpdateExpressions, HashSet<string>>> expression = x => x.Categories.Delete("clearance");

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("DELETE #attr0 :p0");
        context.AttributeNames.AttributeNames["#attr0"].Should().Be("categories");
        context.AttributeValues.AttributeValues[":p0"].SS.Should().Equal("clearance");
    }

    #endregion

    #region Other helpers are not accepted as the whole body

    [Fact]
    public void BareNumericAdd_Throws()
    {
        Expression<Func<ItemUpdateExpressions, int>> expression = x => x.Count.Add(1);
        AssertThrowsObjectInitializerMessage(expression);
    }

    [Fact]
    public void BareRemove_Throws()
    {
        Expression<Func<ItemUpdateExpressions, string>> expression = x => x.Note.Remove();
        AssertThrowsObjectInitializerMessage(expression);
    }

    [Fact]
    public void BareIfNotExists_Throws()
    {
        Expression<Func<ItemUpdateExpressions, string>> expression = x => x.Note.IfNotExists("none");
        AssertThrowsObjectInitializerMessage(expression);
    }

    [Fact]
    public void BareNoUpdate_Throws()
    {
        // Accepting NoUpdate would produce an empty UpdateExpression that DynamoDB rejects.
        Expression<Func<ItemUpdateExpressions, string>> expression = x => x.Note.NoUpdate();
        AssertThrowsObjectInitializerMessage(expression);
    }

    private static void AssertThrowsObjectInitializerMessage<T>(Expression<Func<ItemUpdateExpressions, T>> expression)
    {
        var act = () => CreateTranslator().TranslateUpdateExpression(expression, CreateContext());

        act.Should().Throw<UnsupportedExpressionException>()
            .WithMessage("*object initializer*")
            .WithMessage("*single list operation*")
            .WithMessage("*Every other helper (numeric Add, Remove, IfNotExists, NoUpdate) needs the object initializer*");
    }

    #endregion

    #region Object initializer form is unchanged

    [Fact]
    public void ObjectInitializerAppend_StillTranslatesToListAppend()
    {
        var context = CreateContext();
        Expression<Func<ItemUpdateExpressions, ItemUpdateModel>> expression =
            x => new ItemUpdateModel { Tags = x.Tags.Append("new-tag") };

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("SET #attr0 = list_append(#attr0, :p0)");
        context.AttributeNames.AttributeNames["#attr0"].Should().Be("tags");
    }

    [Fact]
    public void ObjectInitializerSetAtAndRemoveAt_StillTranslate()
    {
        var context = CreateContext();
        Expression<Func<ItemUpdateExpressions, ItemUpdateModel>> expression =
            x => new ItemUpdateModel { Scores = x.Scores.SetAt(1, 7), Tags = x.Tags.RemoveAt(2) };

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("SET #attr0[1] = :p0 REMOVE #attr1[2]");
    }

    [Fact]
    public void ObjectInitializerSetAdd_StillTranslates()
    {
        var context = CreateContext();
        Expression<Func<ItemUpdateExpressions, ItemUpdateModel>> expression =
            x => new ItemUpdateModel { Categories = x.Categories.Add("a") };

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("ADD #attr0 :p0");
    }

    #endregion

    #region Bodies that are neither form

    [Fact]
    public void BodyThatIsNotAnUpdateOperation_ThrowsAndNamesTheObjectInitializerForm()
    {
        Expression<Func<ItemUpdateExpressions, string>> expression = x => "constant";

        var act = () => CreateTranslator().TranslateUpdateExpression(expression, CreateContext());

        act.Should().Throw<UnsupportedExpressionException>()
            .WithMessage("*object initializer*");
    }

    [Fact]
    public void BodyThatIsNotAnUpdateOperation_MessageShowsTheWorkingForms()
    {
        Expression<Func<ItemUpdateExpressions, ItemUpdateModelStub>> expression = x => null!;
        var act = () => CreateTranslator().TranslateUpdateExpression(expression, CreateContext());
        act.Should().Throw<UnsupportedExpressionException>()
            .WithMessage("*new ItemUpdateModel { ... }*x => x.Tags.Append(\"a\")*Set(x => new ItemUpdateModel { Name = \"value\", Tags = x.Tags.Append(\"a\") })*");
    }
    [Fact]
    public void BareCallOnSomethingOtherThanAnUpdateProperty_ThrowsAndNamesTheObjectInitializerForm()
    {
        var local = new List<string> { "a" };
        Expression<Func<ItemUpdateExpressions, List<string>>> expression = x => local.Append2("b");

        var act = () => CreateTranslator().TranslateUpdateExpression(expression, CreateContext());

        act.Should().Throw<UnsupportedExpressionException>()
            .WithMessage("*object initializer*");
    }

    #endregion
}

internal class ItemUpdateModelStub { }
internal static class BareFormTestListExtensions
{
    public static List<string> Append2(this List<string> list, string item) => new(list) { item };
}
