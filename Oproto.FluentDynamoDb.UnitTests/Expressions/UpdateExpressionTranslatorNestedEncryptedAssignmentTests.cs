using System.Linq.Expressions;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Requests;
namespace Oproto.FluentDynamoDb.UnitTests.Expressions;
/// <summary>
/// Regression tests for GitHub issue #392: assigning a value to an <c>[Encrypted]</c> member of a nested map in an update lambda
/// used to capture the value without encryption (the request builder encrypts only the parameters that the metadata of a
/// top-level property marks), so the clear text was stored. A Put cannot write such a member either (the nested mapper has only
/// the async form), so the assignment is rejected with <see cref="UnsupportedExpressionException"/> before any value is captured.
/// The metadata below has the shape that the generator emits: <see cref="PropertyMetadata.NestedMetadata"/> providers whose
/// members carry <see cref="PropertyMetadata.IsEncrypted"/>.
/// </summary>
public class UpdateExpressionTranslatorNestedEncryptedAssignmentTests
{
    // Not a marker that could be a hex digit string: it holds characters outside 0-9a-f
    private const string Secret = "NSECRET-qq7/31";
    private class ItemUpdateExpressions
    {
        public UpdateExpressionProperty<string> Id { get; } = new();
        public UpdateExpressionProperty<string> TopSecret { get; } = new();
        public MetaUpdateExpressions Meta { get; } = new();
    }
    private class MetaUpdateExpressions
    {
        public UpdateExpressionProperty<string> PlainNote { get; } = new();
        [Encrypted] public UpdateExpressionProperty<string> SecretNote { get; } = new();
        [Encrypted] public UpdateExpressionProperty<int> SecretPin { get; } = new();
        public DeepUpdateExpressions Deep { get; } = new();
    }
    private class DeepUpdateExpressions
    {
        public UpdateExpressionProperty<string> DeepPlain { get; } = new();
        [Encrypted] public UpdateExpressionProperty<string> DeepSecret { get; } = new();
    }
    private class ItemUpdateModel
    {
        public string? Id { get; set; }
        public string? TopSecret { get; set; }
        public MetaUpdateModel? Meta { get; set; }
    }
    private class MetaUpdateModel
    {
        public string? PlainNote { get; set; }
        public string? SecretNote { get; set; }
        public int? SecretPin { get; set; }
        public DeepUpdateModel? Deep { get; set; }
    }
    private class DeepUpdateModel
    {
        public string? DeepPlain { get; set; }
        public string? DeepSecret { get; set; }
    }
    private static readonly EntityMetadata DeepMetadata = new()
    {
        TableName = "_entity_Deep",
        Properties = new[]
        {
            new PropertyMetadata { PropertyName = "DeepPlain", AttributeName = "deep_plain", PropertyType = typeof(string) },
            new PropertyMetadata { PropertyName = "DeepSecret", AttributeName = "deep_secret", PropertyType = typeof(string), IsEncrypted = true },
        }
    };
    private static readonly EntityMetadata MetaMetadata = new()
    {
        TableName = "_entity_Meta",
        Properties = new[]
        {
            new PropertyMetadata { PropertyName = "PlainNote", AttributeName = "plain_note", PropertyType = typeof(string) },
            new PropertyMetadata { PropertyName = "SecretNote", AttributeName = "secret_note", PropertyType = typeof(string), IsEncrypted = true },
            new PropertyMetadata { PropertyName = "SecretPin", AttributeName = "secret_pin", PropertyType = typeof(int), IsEncrypted = true },
            new PropertyMetadata
            {
                PropertyName = "Deep", AttributeName = "deep", PropertyType = typeof(object), NestedMetadata = static () => DeepMetadata,
            },
        }
    };
    private static readonly EntityMetadata ItemMetadata = new()
    {
        TableName = "Items",
        Properties = new[]
        {
            new PropertyMetadata { PropertyName = "Id", AttributeName = "id", PropertyType = typeof(string), IsPartitionKey = true },
            new PropertyMetadata { PropertyName = "TopSecret", AttributeName = "top_secret", PropertyType = typeof(string), IsEncrypted = true },
            new PropertyMetadata
            {
                PropertyName = "Meta", AttributeName = "meta", PropertyType = typeof(object), NestedMetadata = static () => MetaMetadata,
            },
        }
    };
    private static ExpressionContext CreateContext() =>
        new(new AttributeValueInternal(), new AttributeNameInternal(), ItemMetadata, ExpressionValidationMode.None);
    private static string Translate(Expression<Func<ItemUpdateExpressions, ItemUpdateModel>> expression, ExpressionContext context) =>
        new UpdateExpressionTranslator(logger: null, isSensitiveField: null, fieldEncryptor: null, encryptionContextId: null)
            .TranslateUpdateExpression(expression, context);
    // The rejection names the property, holds no part of the value anywhere, and leaves nothing in the context.
    // A plain member that comes before the rejected one has already been captured (the helper is shared with the builder, as for
    // any other translation error), so a case with such a sibling passes expectEmptyContext: false and checks that no value is the secret.
    private static void AssertRejected(Action act, ExpressionContext context, string path, bool expectEmptyContext = true)
    {
        var thrown = act.Should().Throw<UnsupportedExpressionException>().Which;
        thrown.Message.Should().Contain($"'{path}'").And.Contain("[Encrypted]");
        thrown.Message.Should().NotContain("NSECRET").And.NotContain("qq7");
        thrown.InnerException.Should().BeNull();
        thrown.Data.Count.Should().Be(0);
        thrown.OriginalExpression.Should().BeNull("the expression of the lambda can hold the literal value");
        thrown.ToString().Should().NotContain("NSECRET").And.NotContain("qq7");
        if (expectEmptyContext)
        {
            context.AttributeValues.AttributeValues.Should().BeEmpty();
        }
        context.AttributeValues.AttributeValues.Values.Select(v => v.S ?? string.Empty).Should().NotContain(v => v.Contains("qq7"));
        context.ParameterMetadata.Should().BeEmpty();
    }
    [Fact]
    public void NestedEncrypted_LiteralAssignment_IsRejected()
    {
        var context = CreateContext();
        AssertRejected(
            () => Translate(x => new ItemUpdateModel { Meta = new MetaUpdateModel { SecretNote = "NSECRET-qq7/31" } }, context),
            context, "Meta.SecretNote");
    }
    [Fact]
    public void NestedEncrypted_CapturedVariableAssignment_IsRejected()
    {
        var context = CreateContext();
        var secret = Secret;
        AssertRejected(
            () => Translate(x => new ItemUpdateModel { Meta = new MetaUpdateModel { SecretNote = secret } }, context),
            context, "Meta.SecretNote");
    }
    [Fact]
    public void NestedEncrypted_NumberAssignment_IsRejected()
    {
        var context = CreateContext();
        AssertRejected(
            () => Translate(x => new ItemUpdateModel { Meta = new MetaUpdateModel { SecretPin = 1234 } }, context),
            context, "Meta.SecretPin");
    }
    [Fact]
    public void NestedEncrypted_SecondLevelAssignment_IsRejected()
    {
        var context = CreateContext();
        var secret = Secret;
        AssertRejected(
            () => Translate(x => new ItemUpdateModel { Meta = new MetaUpdateModel { Deep = new DeepUpdateModel { DeepSecret = secret } } }, context),
            context, "Meta.Deep.DeepSecret");
    }
    [Fact]
    public void NestedEncrypted_NextToPlainMembers_RejectsTheWholeUpdate()
    {
        var context = CreateContext();
        var secret = Secret;
        AssertRejected(
            () => Translate(x => new ItemUpdateModel { Meta = new MetaUpdateModel { PlainNote = "changed", SecretNote = secret } }, context),
            context, "Meta.SecretNote", expectEmptyContext: false);
    }
    [Fact]
    public void NestedEncrypted_ConditionalAssignment_IsRejectedWhenTheValueBranchIsChosen()
    {
        var context = CreateContext();
        var secret = Secret;
        var update = true;
        AssertRejected(
            () => Translate(x => new ItemUpdateModel { Meta = new MetaUpdateModel { SecretNote = update ? secret : x.Meta.SecretNote.NoUpdate() } }, context),
            context, "Meta.SecretNote");
    }
    [Fact]
    public void NestedEncrypted_ConditionalAssignment_IsSkippedWhenNoUpdateIsChosen()
    {
        var context = CreateContext();
        var secret = Secret;
        var update = false;
        var result = Translate(
            x => new ItemUpdateModel { Meta = new MetaUpdateModel { PlainNote = "kept", SecretNote = update ? secret : x.Meta.SecretNote.NoUpdate() } }, context);
        result.Should().Be("SET #attr0.#attr1 = :p0");
        context.AttributeValues.AttributeValues.Should().ContainSingle().Which.Value.S.Should().Be("kept");
    }
    [Fact]
    public void NestedEncrypted_NullAssignment_IsStillAllowed()
    {
        var context = CreateContext();
        var result = Translate(x => new ItemUpdateModel { Meta = new MetaUpdateModel { SecretNote = null } }, context);
        result.Should().Be("SET #attr0.#attr1 = :p0");
        context.AttributeValues.AttributeValues[":p0"].NULL.Should().BeTrue();
    }
    [Fact]
    public void NestedEncrypted_Remove_IsStillAllowed()
    {
        var context = CreateContext();
        var result = Translate(x => new ItemUpdateModel { Meta = new MetaUpdateModel { SecretNote = x.Meta.SecretNote.Remove() } }, context);
        result.Should().Be("REMOVE #attr0.#attr1");
        context.AttributeValues.AttributeValues.Should().BeEmpty();
    }
    [Fact]
    public void NestedPlainMembers_AreStillTranslated()
    {
        var context = CreateContext();
        var result = Translate(
            x => new ItemUpdateModel { Meta = new MetaUpdateModel { PlainNote = "a", Deep = new DeepUpdateModel { DeepPlain = "b" } } }, context);
        result.Should().Be("SET #attr0.#attr1 = :p0, #attr0.#attr2.#attr3 = :p1");
        context.AttributeValues.AttributeValues.Values.Select(v => v.S).Should().Equal("a", "b");
    }
    [Fact]
    public void TopLevelEncrypted_Assignment_IsStillMarkedForEncryption()
    {
        var context = CreateContext();
        var result = Translate(x => new ItemUpdateModel { TopSecret = Secret }, context);
        result.Should().Be("SET #attr0 = :p0");
        var parameter = context.ParameterMetadata.Should().ContainSingle().Which;
        parameter.RequiresEncryption.Should().BeTrue();
        parameter.PropertyName.Should().Be("TopSecret");
    }
}
