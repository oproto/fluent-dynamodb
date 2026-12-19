using System.Linq.Expressions;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Requests;
namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// Regression tests for GitHub issue #335: reading a member of a nested map inside an update lambda
/// (<c>x.Meta.Counter + 1</c>, <c>x.Meta.Keywords.Append("a")</c>, <c>x.Meta.Counter.Add(1)</c>).
/// The generator now emits a <c>{Type}UpdateExpressions</c> property for a map whose update model is nested,
/// and the translator turns a read of such a member into a document path.
/// The lambdas below are real C# lambdas, as a caller writes them, over classes with the same shape as the generated ones.
/// </summary>
public class UpdateExpressionTranslatorNestedReadTests
{
    private class ProductUpdateExpressions
    {
        public UpdateExpressionProperty<string> Id { get; } = new();
        public UpdateExpressionProperty<string> Name { get; } = new();
        public UpdateExpressionProperty<List<string>> Tags { get; } = new();
        public MetaUpdateExpressions Meta { get; } = new();
    }

    private class MetaUpdateExpressions
    {
        public UpdateExpressionProperty<int> Counter { get; } = new();
        public UpdateExpressionProperty<List<string>> Keywords { get; } = new();
        public UpdateExpressionProperty<HashSet<string>> Labels { get; } = new();
        public UpdateExpressionProperty<string> Note { get; } = new();
        [Encrypted] public UpdateExpressionProperty<int> Pin { get; } = new();
        [Encrypted] public UpdateExpressionProperty<List<string>> SecretKeywords { get; } = new();
        [Encrypted] public UpdateExpressionProperty<HashSet<string>> SecretLabels { get; } = new();
        [Encrypted] public UpdateExpressionProperty<string> SecretNote { get; } = new();
        public InnerUpdateExpressions Inner { get; } = new();
    }

    private class InnerUpdateExpressions
    {
        public UpdateExpressionProperty<int> Hits { get; } = new();
        public UpdateExpressionProperty<List<int>> Scores { get; } = new();
        public UpdateExpressionProperty<List<string>> Tags { get; } = new();
        [Encrypted] public UpdateExpressionProperty<int> Secret { get; } = new();
    }

    private class ProductUpdateModel
    {
        public string? Id { get; set; }
        public string? Name { get; set; }
        public List<string>? Tags { get; set; }
        public MetaUpdateModel? Meta { get; set; }
    }

    private class MetaUpdateModel
    {
        public int? Counter { get; set; }
        public List<string>? Keywords { get; set; }
        public HashSet<string>? Labels { get; set; }
        public string? Note { get; set; }
        public int? Pin { get; set; }
        public List<string>? SecretKeywords { get; set; }
        public HashSet<string>? SecretLabels { get; set; }
        public string? SecretNote { get; set; }
        public InnerUpdateModel? Inner { get; set; }
    }

    private class InnerUpdateModel
    {
        public int? Hits { get; set; }
        public List<int>? Scores { get; set; }
        public List<string>? Tags { get; set; }
        public int? Secret { get; set; }
    }

    private static UpdateExpressionTranslator CreateTranslator() =>
        new(logger: null, isSensitiveField: null, fieldEncryptor: null, encryptionContextId: null);

    private static ExpressionContext CreateContext() =>
        new(new AttributeValueInternal(), new AttributeNameInternal(), CreateTestMetadata(), ExpressionValidationMode.None);

    private static EntityMetadata CreateTestMetadata() => new()
    {
        TableName = "Products",
        Properties = new[]
        {
            new PropertyMetadata { PropertyName = "Id", AttributeName = "id", PropertyType = typeof(string), IsPartitionKey = true },
            new PropertyMetadata { PropertyName = "Name", AttributeName = "name", PropertyType = typeof(string) },
            new PropertyMetadata { PropertyName = "Tags", AttributeName = "tags", PropertyType = typeof(List<string>) },
            new PropertyMetadata { PropertyName = "Meta", AttributeName = "meta", PropertyType = typeof(object) }
        }
    };

    private static string Translate(
        Expression<Func<ProductUpdateExpressions, ProductUpdateModel>> expression, ExpressionContext context) =>
        CreateTranslator().TranslateUpdateExpression(expression, context);

    private static string TranslateBare<T>(
        Expression<Func<ProductUpdateExpressions, T>> expression, ExpressionContext context) =>
        CreateTranslator().TranslateUpdateExpression(expression, context);

    #region Arithmetic on a nested number

    [Fact]
    public void NestedAdd_Arithmetic_TranslatesToSetOnTheDocumentPath()
    {
        var context = CreateContext();

        var result = Translate(x => new ProductUpdateModel { Meta = new MetaUpdateModel { Counter = x.Meta.Counter + 1 } }, context);

        result.Should().Be("SET #attr0.#attr1 = #attr0.#attr1 + :p0");
        context.AttributeNames.AttributeNames["#attr0"].Should().Be("meta");
        context.AttributeNames.AttributeNames["#attr1"].Should().Be("counter");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("1");
    }

    [Fact]
    public void NestedSubtract_Arithmetic_TranslatesToSetOnTheDocumentPath()
    {
        var context = CreateContext();

        var result = Translate(x => new ProductUpdateModel { Meta = new MetaUpdateModel { Counter = x.Meta.Counter - 3 } }, context);

        result.Should().Be("SET #attr0.#attr1 = #attr0.#attr1 - :p0");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("3");
    }

    [Fact]
    public void NestedAdd_ArithmeticWithCapturedVariable_CapturesTheValue()
    {
        var context = CreateContext();
        var step = 7;

        var result = Translate(x => new ProductUpdateModel { Meta = new MetaUpdateModel { Counter = x.Meta.Counter + step } }, context);

        result.Should().Be("SET #attr0.#attr1 = #attr0.#attr1 + :p0");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("7");
    }

    [Fact]
    public void NestedIfNotExists_WithArithmetic_TranslatesToIfNotExists()
    {
        var context = CreateContext();

        var result = Translate(
            x => new ProductUpdateModel { Meta = new MetaUpdateModel { Counter = x.Meta.Counter.IfNotExists(100) + 1 } }, context);

        result.Should().Be("SET #attr0.#attr1 = if_not_exists(#attr0.#attr1, :p0) + :p1");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("100");
        context.AttributeValues.AttributeValues[":p1"].N.Should().Be("1");
    }

    [Fact]
    public void MultiLevelNestedArithmetic_TranslatesToTheDeepDocumentPath()
    {
        var context = CreateContext();

        var result = Translate(
            x => new ProductUpdateModel
            {
                Meta = new MetaUpdateModel { Inner = new InnerUpdateModel { Hits = x.Meta.Inner.Hits + 1 } }
            },
            context);

        result.Should().Be("SET #attr0.#attr1.#attr2 = #attr0.#attr1.#attr2 + :p0");
        context.AttributeNames.AttributeNames["#attr0"].Should().Be("meta");
        context.AttributeNames.AttributeNames["#attr1"].Should().Be("inner");
        context.AttributeNames.AttributeNames["#attr2"].Should().Be("hits");
    }

    #endregion

    #region ADD, REMOVE and DELETE on a nested member

    [Fact]
    public void NestedNumericAdd_TranslatesToAddOnTheDocumentPath()
    {
        var context = CreateContext();

        var result = Translate(x => new ProductUpdateModel { Meta = new MetaUpdateModel { Counter = x.Meta.Counter.Add(1) } }, context);

        result.Should().Be("ADD #attr0.#attr1 :p0");
        context.AttributeNames.AttributeNames["#attr1"].Should().Be("counter");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("1");
    }

    [Fact]
    public void NestedRemove_TranslatesToRemoveOnTheDocumentPath()
    {
        var context = CreateContext();

        var result = Translate(x => new ProductUpdateModel { Meta = new MetaUpdateModel { Note = x.Meta.Note.Remove() } }, context);

        result.Should().Be("REMOVE #attr0.#attr1");
        context.AttributeNames.AttributeNames["#attr1"].Should().Be("note");
    }

    [Fact]
    public void NestedSetAddAndDelete_TranslateToAddAndDeleteOnTheDocumentPath()
    {
        var addContext = CreateContext();
        var add = Translate(x => new ProductUpdateModel { Meta = new MetaUpdateModel { Labels = x.Meta.Labels.Add("new") } }, addContext);
        add.Should().Be("ADD #attr0.#attr1 :p0");
        addContext.AttributeValues.AttributeValues[":p0"].SS.Should().Equal("new");

        var deleteContext = CreateContext();
        var delete = Translate(x => new ProductUpdateModel { Meta = new MetaUpdateModel { Labels = x.Meta.Labels.Delete("old") } }, deleteContext);
        delete.Should().Be("DELETE #attr0.#attr1 :p0");
        deleteContext.AttributeValues.AttributeValues[":p0"].SS.Should().Equal("old");
    }

    [Fact]
    public void NestedSet_AndNestedAdd_InOneInitializer_GoToTheirOwnClauses()
    {
        var context = CreateContext();

        var result = Translate(
            x => new ProductUpdateModel
            {
                Name = "renamed",
                Meta = new MetaUpdateModel
                {
                    Note = "n",
                    Counter = x.Meta.Counter.Add(1),
                    Keywords = x.Meta.Keywords.Append("a"),
                    Labels = x.Meta.Labels.Delete("old")
                }
            },
            context);

        result.Should().StartWith("SET ");
        result.Should().Contain("list_append(");
        var addClause = result.Substring(result.IndexOf(" ADD ", StringComparison.Ordinal));
        addClause.Should().MatchRegex(@"^ ADD #attr\d+\.#attr\d+ :p\d+ DELETE #attr\d+\.#attr\d+ :p\d+$");
        result.IndexOf("DELETE", StringComparison.Ordinal).Should().BeGreaterThan(result.IndexOf(" ADD ", StringComparison.Ordinal));
        context.AttributeNames.AttributeNames.Values.Should().Contain(new[] { "meta", "note", "counter", "keywords", "labels" });
    }

    #endregion

    #region Lists of a nested map

    [Fact]
    public void BareNestedAppend_TranslatesToListAppendOnTheDocumentPath()
    {
        var context = CreateContext();

        var result = TranslateBare(x => x.Meta.Keywords.Append("sale"), context);

        result.Should().Be("SET #attr0.#attr1 = list_append(#attr0.#attr1, :p0)");
        context.AttributeNames.AttributeNames["#attr0"].Should().Be("meta");
        context.AttributeNames.AttributeNames["#attr1"].Should().Be("keywords");
        context.AttributeValues.AttributeValues[":p0"].L.Should().ContainSingle().Which.S.Should().Be("sale");
    }

    [Fact]
    public void BareNestedPrepend_TranslatesToListAppendWithValueFirst()
    {
        var context = CreateContext();

        var result = TranslateBare(x => x.Meta.Keywords.Prepend("first"), context);

        result.Should().Be("SET #attr0.#attr1 = list_append(:p0, #attr0.#attr1)");
    }

    [Fact]
    public void BareNestedSetAt_TranslatesToIndexedSet()
    {
        var context = CreateContext();

        var result = TranslateBare(x => x.Meta.Keywords.SetAt(0, "v"), context);

        result.Should().Be("SET #attr0.#attr1[0] = :p0");
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("v");
    }

    [Fact]
    public void BareNestedChainedSetAt_TranslatesToOneSetClause()
    {
        var context = CreateContext();

        var result = TranslateBare(x => x.Meta.Keywords.SetAt(0, "a").SetAt(1, "b"), context);

        result.Should().Be("SET #attr0.#attr1[0] = :p0, #attr0.#attr1[1] = :p1");
    }

    [Fact]
    public void BareNestedRemoveAt_TranslatesToIndexedRemove()
    {
        var context = CreateContext();

        var result = TranslateBare(x => x.Meta.Keywords.RemoveAt(2), context);

        result.Should().Be("REMOVE #attr0.#attr1[2]");
    }

    [Fact]
    public void BareMultiLevelNestedAppend_TranslatesToTheDeepDocumentPath()
    {
        var context = CreateContext();

        var result = TranslateBare(x => x.Meta.Inner.Scores.SetAt(0, 5), context);

        result.Should().Be("SET #attr0.#attr1.#attr2[0] = :p0");
        context.AttributeNames.AttributeNames["#attr1"].Should().Be("inner");
        context.AttributeNames.AttributeNames["#attr2"].Should().Be("scores");
    }

    [Fact]
    public void NestedAppendInInitializer_UsesTheDocumentPathOnce()
    {
        var context = CreateContext();

        var result = Translate(
            x => new ProductUpdateModel { Meta = new MetaUpdateModel { Keywords = x.Meta.Keywords.Append("sale") } }, context);

        result.Should().Be("SET #attr0.#attr1 = list_append(#attr0.#attr1, :p0)");
        context.AttributeNames.AttributeNames.Should().HaveCount(2);
    }

    [Fact]
    public void NestedSetAtAndRemoveAtInInitializer_TranslateToSetAndRemoveClauses()
    {
        var context = CreateContext();

        var result = Translate(
            x => new ProductUpdateModel
            {
                Meta = new MetaUpdateModel
                {
                    Keywords = x.Meta.Keywords.SetAt(0, "v"),
                    Inner = new InnerUpdateModel { Scores = x.Meta.Inner.Scores.RemoveAt(1) }
                }
            },
            context);

        result.Should().StartWith("SET #attr0.#attr1[0] = :p0");
        result.Should().Contain(" REMOVE ").And.EndWith("[1]");
    }

    [Fact]
    public void MultiLevelNestedAppendInInitializer_UsesTheDocumentPathOnce()
    {
        var context = CreateContext();

        var result = Translate(
            x => new ProductUpdateModel
            {
                Meta = new MetaUpdateModel { Inner = new InnerUpdateModel { Tags = x.Meta.Inner.Tags.Append("t") } }
            },
            context);

        result.Should().Be("SET #attr0.#attr1.#attr2 = list_append(#attr0.#attr1.#attr2, :p0)");
        context.AttributeNames.AttributeNames["#attr2"].Should().Be("tags");
    }

    [Fact]
    public void BareNestedSetAdd_TranslatesToAddOnTheDocumentPath()
    {
        var context = CreateContext();

        var result = TranslateBare(x => x.Meta.Labels.Add("a", "b"), context);

        result.Should().Be("ADD #attr0.#attr1 :p0");
        context.AttributeNames.AttributeNames["#attr1"].Should().Be("labels");
        context.AttributeValues.AttributeValues[":p0"].SS.Should().BeEquivalentTo(new[] { "a", "b" });
    }

    [Fact]
    public void BareNestedSetDelete_TranslatesToDeleteOnTheDocumentPath()
    {
        var context = CreateContext();

        var result = TranslateBare(x => x.Meta.Labels.Delete("old"), context);

        result.Should().Be("DELETE #attr0.#attr1 :p0");
    }

    #endregion

    #region Conditional skip

    [Theory]
    [InlineData(true, "SET #attr0.#attr1 = #attr0.#attr1 + :p0")]
    [InlineData(false, "")]
    public void NestedArithmeticWithNoUpdate_SkipsWhenTheFlagIsFalse(bool apply, string expected)
    {
        var context = CreateContext();

        var result = Translate(
            x => new ProductUpdateModel
            {
                Meta = new MetaUpdateModel { Counter = apply ? x.Meta.Counter + 1 : x.Meta.Counter.NoUpdate() }
            },
            context);

        result.Should().Be(expected);
    }

    #endregion

    #region Shapes that must be rejected

    [Fact]
    public void NestedArithmetic_OnAnotherMember_Throws()
    {
        var context = CreateContext();
        Expression<Func<ProductUpdateExpressions, ProductUpdateModel>> expression =
            x => new ProductUpdateModel { Meta = new MetaUpdateModel { Inner = new InnerUpdateModel { Hits = x.Meta.Counter + 1 } } };

        var act = () => CreateTranslator().TranslateUpdateExpression(expression, context);

        act.Should().Throw<UnsupportedExpressionException>().WithMessage("*Meta.Inner.Hits*");
    }

    [Fact]
    public void NestedAppend_OnAnotherMember_Throws()
    {
        var context = CreateContext();
        Expression<Func<ProductUpdateExpressions, ProductUpdateModel>> expression =
            x => new ProductUpdateModel { Meta = new MetaUpdateModel { Inner = new InnerUpdateModel { Tags = x.Meta.Keywords.Append("a") } } };

        var act = () => CreateTranslator().TranslateUpdateExpression(expression, context);

        act.Should().Throw<UnsupportedExpressionException>().WithMessage("*Meta.Inner.Tags*");
    }

    [Fact]
    public void BareNestedNumericAdd_TranslatesToAddOnTheDocumentPath()
    {
        var context = CreateContext();
        var result = TranslateBare(x => x.Meta.Counter.Add(1), context);
        result.Should().Be("ADD #attr0.#attr1 :p0");
        context.AttributeNames.AttributeNames["#attr0"].Should().Be("meta");
        context.AttributeNames.AttributeNames["#attr1"].Should().Be("counter");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("1");
    }
    [Fact]
    public void BareNestedNumericAdd_OnASecondLevelMember_TranslatesToAddOnTheDocumentPath()
    {
        var context = CreateContext();
        var result = TranslateBare(x => x.Meta.Inner.Hits.Add(2), context);
        result.Should().Be("ADD #attr0.#attr1.#attr2 :p0");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("2");
    }
    [Fact]
    public void BareNestedListAppendFunction_ThrowsInsteadOfWritingTheWholeMap()
    {
        var context = CreateContext();
        Expression<Func<ProductUpdateExpressions, List<string>>> expression = x => x.Meta.Keywords.ListAppend("a");

        var act = () => CreateTranslator().TranslateUpdateExpression(expression, context);

        act.Should().Throw<UnsupportedExpressionException>().WithMessage("*ListAppend*nested*");
    }

    [Fact]
    public void NestedIfNotExists_WithoutArithmetic_StillThrows()
    {
        var context = CreateContext();
        Expression<Func<ProductUpdateExpressions, ProductUpdateModel>> expression =
            x => new ProductUpdateModel { Meta = new MetaUpdateModel { Note = x.Meta.Note.IfNotExists("none") } };

        var act = () => CreateTranslator().TranslateUpdateExpression(expression, context);

        act.Should().Throw<UnsupportedExpressionException>().WithMessage("*IfNotExists*not supported for nested properties*");
    }

    #endregion

    #region Shapes that compiled before the change keep their output

    [Fact]
    public void NestedLiteralAssignment_IsUnchanged()
    {
        var context = CreateContext();

        var result = Translate(x => new ProductUpdateModel { Meta = new MetaUpdateModel { Counter = 5, Note = "n" } }, context);

        result.Should().Be("SET #attr0.#attr1 = :p0, #attr0.#attr2 = :p1");
    }

    [Fact]
    public void NestedListOperationOnATopLevelListProperty_IsUnchanged()
    {
        // Compiled before the change (x.Tags is the top-level list) and wrote the assigned nested path as source and target.
        var context = CreateContext();

        var result = Translate(
            x => new ProductUpdateModel { Meta = new MetaUpdateModel { Keywords = x.Tags.Append("a") } }, context);

        result.Should().Be("SET #attr0.#attr1 = list_append(#attr0.#attr1, :p0)");
        context.AttributeNames.AttributeNames["#attr1"].Should().Be("tags");
    }

    [Fact]
    public void NestedRemoveAtOnATopLevelListProperty_ProducesARemoveClause()
    {
        // Compiled before the change and threw "Only SET operations are supported for nested property updates".
        var context = CreateContext();

        var result = Translate(
            x => new ProductUpdateModel { Meta = new MetaUpdateModel { Keywords = x.Tags.RemoveAt(0) } }, context);

        result.Should().Be("REMOVE #attr0.#attr1[0]");
    }

    #endregion
    #region [Encrypted] members of a nested map
    // The nested update expressions classes carry [Encrypted] on the members that are encrypted on the map type.
    // An operation on such a member sends a value to DynamoDB that the request builder cannot encrypt for a nested path,
    // and DynamoDB cannot do arithmetic or list operations on ciphertext, so the lambda is rejected before any value is captured.
    private static void AssertRejectedAsEncrypted(Action act, ExpressionContext context, string path)
    {
        act.Should().Throw<UnsupportedExpressionException>().WithMessage($"*'{path}'*[Encrypted]*");
        context.AttributeValues.AttributeValues.Should().BeEmpty();
    }
    [Fact]
    public void NestedEncrypted_Arithmetic_Throws()
    {
        var context = CreateContext();
        AssertRejectedAsEncrypted(
            () => Translate(x => new ProductUpdateModel { Meta = new MetaUpdateModel { Pin = x.Meta.Pin + 1 } }, context),
            context, "Meta.Pin");
    }
    [Fact]
    public void NestedEncrypted_IfNotExistsArithmetic_Throws()
    {
        var context = CreateContext();
        AssertRejectedAsEncrypted(
            () => Translate(x => new ProductUpdateModel { Meta = new MetaUpdateModel { Pin = x.Meta.Pin.IfNotExists(5) + 1 } }, context),
            context, "Meta.Pin");
    }
    [Fact]
    public void NestedEncrypted_NumericAddInTheObjectInitializer_Throws()
    {
        var context = CreateContext();
        AssertRejectedAsEncrypted(
            () => Translate(x => new ProductUpdateModel { Meta = new MetaUpdateModel { Pin = x.Meta.Pin.Add(1) } }, context),
            context, "Meta.Pin");
    }
    [Fact]
    public void NestedEncrypted_BareNumericAdd_Throws()
    {
        var context = CreateContext();
        AssertRejectedAsEncrypted(() => TranslateBare(x => x.Meta.Pin.Add(1), context), context, "Meta.Pin");
    }
    [Fact]
    public void NestedEncrypted_SecondLevelMember_Throws()
    {
        var context = CreateContext();
        AssertRejectedAsEncrypted(() => TranslateBare(x => x.Meta.Inner.Secret.Add(1), context), context, "Meta.Inner.Secret");
    }
    [Fact]
    public void NestedEncrypted_ListOperations_Throw()
    {
        var context = CreateContext();
        AssertRejectedAsEncrypted(() => TranslateBare(x => x.Meta.SecretKeywords.Append("a"), context), context, "Meta.SecretKeywords");
        AssertRejectedAsEncrypted(() => TranslateBare(x => x.Meta.SecretKeywords.Prepend("a"), context), context, "Meta.SecretKeywords");
        AssertRejectedAsEncrypted(() => TranslateBare(x => x.Meta.SecretKeywords.SetAt(0, "a"), context), context, "Meta.SecretKeywords");
        AssertRejectedAsEncrypted(
            () => Translate(x => new ProductUpdateModel { Meta = new MetaUpdateModel { SecretKeywords = x.Meta.SecretKeywords.Append("a") } }, context),
            context, "Meta.SecretKeywords");
    }
    [Fact]
    public void NestedEncrypted_SetAddAndDelete_Throw()
    {
        var context = CreateContext();
        AssertRejectedAsEncrypted(() => TranslateBare(x => x.Meta.SecretLabels.Add("a"), context), context, "Meta.SecretLabels");
        AssertRejectedAsEncrypted(() => TranslateBare(x => x.Meta.SecretLabels.Delete("a"), context), context, "Meta.SecretLabels");
    }
    [Fact]
    public void NestedEncrypted_Remove_IsAllowedBecauseNoValueIsSent()
    {
        var context = CreateContext();
        var result = Translate(x => new ProductUpdateModel { Meta = new MetaUpdateModel { SecretNote = x.Meta.SecretNote.Remove() } }, context);
        result.Should().Be("REMOVE #attr0.#attr1");
        context.AttributeValues.AttributeValues.Should().BeEmpty();
    }
    [Fact]
    public void NestedNotEncrypted_NextToAnEncryptedMember_IsStillTranslated()
    {
        var context = CreateContext();
        var result = TranslateBare(x => x.Meta.Counter.Add(1), context);
        result.Should().Be("ADD #attr0.#attr1 :p0");
    }
    #endregion
}
