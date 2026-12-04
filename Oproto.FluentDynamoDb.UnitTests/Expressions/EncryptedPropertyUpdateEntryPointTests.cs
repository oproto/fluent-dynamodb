using System.Linq.Expressions;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Requests;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// #251, every operation of <see cref="UpdateExpressionTranslator"/> applied to an <c>[Encrypted]</c> property.
/// The update translator marks a value assigned to an encrypted property for encryption, so assigning, removing and
/// <c>IfNotExists(value)</c> keep working. An operation that DynamoDB computes on the stored value (arithmetic,
/// <c>Add</c>, <c>Delete</c>, a list append, prepend, <c>SetAt</c> or <c>RemoveAt</c>) cannot work on ciphertext and would
/// send the operand unencrypted or encrypted into a numeric or list operation, so it throws
/// <see cref="UnsupportedExpressionException"/>.
/// <code>
/// Entry point (UpdateExpressionTranslator)           Encrypted property
/// TranslateSimpleSet                                 allowed, value marked for encryption
/// TranslateRemoveOperation                           allowed, sends no value
/// TranslateIfNotExistsFunction                       allowed, default value marked for encryption
/// TranslateBinaryOperation (+ and -)                 rejected
/// TranslateIfNotExistsWithArithmetic                 rejected
/// TranslateAddOperation (number and set)             rejected
/// TranslateDeleteOperation (set)                     rejected
/// TranslateListAppendFunction / TranslateListPrependFunction (ListAppend, ListPrepend)   rejected
/// TranslateListOperationExtensionMethod (Append, Prepend, AppendRange, PrependRange)     rejected
/// TranslateSetAtOperation / TranslateRemoveAtOperation                                   rejected
/// </code>
/// </summary>
public class EncryptedPropertyUpdateEntryPointTests
{
    private class UpdateProperties
    {
        public UpdateExpressionProperty<string> Name { get; } = new();
        public UpdateExpressionProperty<int> Count { get; } = new();
        public UpdateExpressionProperty<List<string>> Tags { get; } = new();
        public UpdateExpressionProperty<HashSet<string>> Labels { get; } = new();
        public UpdateExpressionProperty<int> PlainCount { get; } = new();
        public UpdateExpressionProperty<List<string>> PlainTags { get; } = new();
        public UpdateExpressionProperty<HashSet<string>> PlainLabels { get; } = new();
    }

    private class UpdateModel
    {
        public string? Name { get; set; }
        public int? Count { get; set; }
        public List<string>? Tags { get; set; }
        public HashSet<string>? Labels { get; set; }
        public int? PlainCount { get; set; }
        public List<string>? PlainTags { get; set; }
        public HashSet<string>? PlainLabels { get; set; }
    }

    private static PropertyMetadata Prop(string name, string attribute, Type type, bool encrypted) => new()
    {
        PropertyName = name,
        AttributeName = attribute,
        PropertyType = type,
        IsEncrypted = encrypted
    };

    private static ExpressionContext NewContext() => new(
        new AttributeValueInternal(),
        new AttributeNameInternal(),
        new EntityMetadata
        {
            TableName = "t",
            Properties = new[]
            {
                Prop("Name", "name", typeof(string), true),
                Prop("Count", "count", typeof(int), true),
                Prop("Tags", "tags", typeof(List<string>), true),
                Prop("Labels", "labels", typeof(HashSet<string>), true),
                Prop("PlainCount", "plain_count", typeof(int), false),
                Prop("PlainTags", "plain_tags", typeof(List<string>), false),
                Prop("PlainLabels", "plain_labels", typeof(HashSet<string>), false),
            }
        },
        ExpressionValidationMode.None);

    private static string Translate(Expression<Func<UpdateProperties, UpdateModel>> expression, ExpressionContext? context = null)
        => new UpdateExpressionTranslator(logger: null, isSensitiveField: null, fieldEncryptor: null, encryptionContextId: null)
            .TranslateUpdateExpression(expression, context ?? NewContext());

    private static void ShouldBeRejected(Expression<Func<UpdateProperties, UpdateModel>> expression, string propertyName)
    {
        var context = NewContext();
        var error = Record.Exception(() => Translate(expression, context));
        error.Should().BeOfType<UnsupportedExpressionException>();
        error!.Message.Should().Contain($"'{propertyName}'");
        error.Message.Should().Contain("[Encrypted]");
        context.ParameterMetadata.Should().BeEmpty("nothing is captured for a rejected operation");
    }

    // ---------------------------------------------------------------- allowed

    [Fact]
    public void Set_OnEncryptedProperties_MarksTheValueForEncryption()
    {
        var context = NewContext();

        Translate(x => new UpdateModel { Name = "secret", Count = 5 }, context).Should().Be("SET #attr0 = :p0, #attr1 = :p1");

        context.ParameterMetadata.Should().HaveCount(2).And.OnlyContain(p => p.RequiresEncryption);
    }

    [Fact]
    public void RemoveAndIfNotExistsWithADefaultValue_OnEncryptedProperties_KeepWorking()
    {
        var removeContext = NewContext();
        Translate(x => new UpdateModel { Name = x.Name.Remove() }, removeContext).Should().Be("REMOVE #attr0");
        removeContext.ParameterMetadata.Should().BeEmpty();

        var ifNotExistsContext = NewContext();
        Translate(x => new UpdateModel { Name = x.Name.IfNotExists("v") }, ifNotExistsContext).Should().Be("SET #attr0 = if_not_exists(#attr0, :p0)");
        ifNotExistsContext.ParameterMetadata.Should().ContainSingle().Which.RequiresEncryption.Should().BeTrue();
    }

    [Fact]
    public void ServerSideOperations_OnPropertiesThatAreNotEncrypted_AreUnchanged()
    {
        Translate(x => new UpdateModel { PlainCount = x.PlainCount + 1 }).Should().Be("SET #attr0 = #attr0 + :p0");
        Translate(x => new UpdateModel { PlainCount = x.PlainCount.Add(1) }).Should().Be("ADD #attr0 :p0");
        Translate(x => new UpdateModel { PlainCount = x.PlainCount.IfNotExists(5) + 1 }).Should().Be("SET #attr0 = if_not_exists(#attr0, :p0) + :p1");
        Translate(x => new UpdateModel { PlainTags = x.PlainTags.Append("a") }).Should().Be("SET #attr0 = list_append(#attr0, :p0)");
        Translate(x => new UpdateModel { PlainTags = x.PlainTags.SetAt(0, "a") }).Should().Be("SET #attr0[0] = :p0");
        Translate(x => new UpdateModel { PlainTags = x.PlainTags.RemoveAt(1) }).Should().Be("REMOVE #attr0[1]");
        Translate(x => new UpdateModel { PlainLabels = x.PlainLabels.Add("a") }).Should().Be("ADD #attr0 :p0");
        Translate(x => new UpdateModel { PlainLabels = x.PlainLabels.Delete("a") }).Should().Be("DELETE #attr0 :p0");
    }

    // ---------------------------------------------------------------- rejected

    [Fact]
    public void Arithmetic_OnAnEncryptedProperty_IsRejected()
    {
        ShouldBeRejected(x => new UpdateModel { Count = x.Count + 1 }, "Count");
        ShouldBeRejected(x => new UpdateModel { Count = x.Count - 1 }, "Count");
        ShouldBeRejected(x => new UpdateModel { Count = x.Count.IfNotExists(5) + 1 }, "Count");
    }

    [Fact]
    public void AddAndDelete_OnAnEncryptedProperty_AreRejected()
    {
        ShouldBeRejected(x => new UpdateModel { Count = x.Count.Add(1) }, "Count");
        ShouldBeRejected(x => new UpdateModel { Labels = x.Labels.Add("a") }, "Labels");
        ShouldBeRejected(x => new UpdateModel { Labels = x.Labels.Delete("a") }, "Labels");
    }

    [Fact]
    public void ListOperations_OnAnEncryptedProperty_AreRejected()
    {
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.ListAppend("a") }, "Tags");
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.ListPrepend("a") }, "Tags");
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.Append("a") }, "Tags");
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.Prepend("a") }, "Tags");
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.AppendRange(new[] { "a", "b" }) }, "Tags");
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.PrependRange(new[] { "a", "b" }) }, "Tags");
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.SetAt(0, "a") }, "Tags");
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.SetAt(0, "a").SetAt(1, "b") }, "Tags");
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.RemoveAt(0) }, "Tags");
    }

    [Fact]
    public void ARejectedOperation_InsideAMultiPropertyUpdate_RejectsTheWholeUpdate()
    {
        ShouldBeRejected(x => new UpdateModel { PlainCount = 1, Count = x.Count + 1, Name = "ok" }, "Count");
    }
}
