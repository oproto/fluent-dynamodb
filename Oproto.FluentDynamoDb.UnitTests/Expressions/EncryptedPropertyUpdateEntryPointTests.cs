using System.Linq.Expressions;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Requests;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// #251, every operation of <see cref="UpdateExpressionTranslator"/> applied to an <c>[Encrypted]</c> property.
/// An operation that captures its value with the property metadata marks the value for encryption, and the request
/// builder encrypts it (an existing behaviour that this change keeps). The list operations Append, Prepend,
/// AppendRange, PrependRange and SetAt capture their value without the property metadata, so the value would reach
/// DynamoDB unencrypted: they throw <see cref="UnsupportedExpressionException"/> on an encrypted property.
/// <code>
/// Entry point (UpdateExpressionTranslator)                    Encrypted property
/// TranslateSimpleSet                                          value marked for encryption
/// TranslateRemoveOperation                                    allowed, sends no value
/// TranslateIfNotExistsFunction                                default value marked for encryption
/// TranslateBinaryOperation (+ and -), IfNotExistsWithArithmetic   operand marked for encryption (DynamoDB rejects arithmetic on ciphertext at run time)
/// TranslateAddOperation, TranslateDeleteOperation (numeric)   operand marked for encryption; the set form (Labels.Add, Labels.Delete) is rejected
/// TranslateListAppendFunction / TranslateListPrependFunction (ListAppend, ListPrepend)   rejected (the operand is wrapped in a list, which the request builder does not encrypt)
/// TranslateListOperationExtensionMethod (Append, Prepend, AppendRange, PrependRange)     rejected
/// TranslateSetAtOperation                                     rejected
/// TranslateRemoveAtOperation                                  allowed, sends no value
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
        public UpdateExpressionProperty<byte[]> Blob { get; } = new();
        public UpdateExpressionProperty<byte[]> PlainBlob { get; } = new();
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
        public byte[]? Blob { get; set; }
        public byte[]? PlainBlob { get; set; }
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
                Prop("Blob", "blob", typeof(byte[]), true),
                Prop("PlainBlob", "plain_blob", typeof(byte[]), false),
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
    public void ComputationsWithAnOperand_OnAnEncryptedProperty_MarkTheOperandForEncryption()
    {
        // Existing behaviour, kept: the operand is encrypted by the request builder. DynamoDB rejects arithmetic on
        // ciphertext at run time, so none of these can work against a stored value, but none sends plaintext.
        Expression<Func<UpdateProperties, UpdateModel>>[] expressions =
        {
            x => new UpdateModel { Count = x.Count + 1 },
            x => new UpdateModel { Count = x.Count - 1 },
            x => new UpdateModel { Count = x.Count.IfNotExists(5) + 1 },
            x => new UpdateModel { Count = x.Count.Add(1) },
        };

        foreach (var expression in expressions)
        {
            var context = NewContext();
            Translate(expression, context);
            context.ParameterMetadata.Should().NotBeEmpty().And.OnlyContain(p => p.RequiresEncryption);
        }
    }

    [Fact]
    public void RemoveAt_OnAnEncryptedProperty_SendsNoValue()
    {
        var context = NewContext();
        Translate(x => new UpdateModel { Tags = x.Tags.RemoveAt(0) }, context).Should().Be("REMOVE #attr0[0]");
        context.ParameterMetadata.Should().BeEmpty();
    }

    // ---------------------------------------------------------------- rejected

    [Fact]
    public void ListOperationsWithAValue_OnAnEncryptedProperty_AreRejected()
    {
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.Append("a") }, "Tags");
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.Prepend("a") }, "Tags");
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.AppendRange(new[] { "a", "b" }) }, "Tags");
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.PrependRange(new[] { "a", "b" }) }, "Tags");
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.SetAt(0, "a") }, "Tags");
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.SetAt(0, "a").SetAt(1, "b") }, "Tags");
    }

    [Fact]
    public void ListOperationRejection_DoesNotRecommendSetOfAWholeList()
    {
        // Set() of a collection is rejected too, so the message must point at what works
        var expression = (Expression<Func<UpdateProperties, UpdateModel>>)(x => new UpdateModel { Tags = x.Tags.Append("a") });
        var error = Record.Exception(() => Translate(expression, NewContext()));
        error.Should().BeOfType<UnsupportedExpressionException>();
        error!.Message.Should().NotContain("Set()");
        error.Message.Should().Contain("separate [Encrypted] string properties");
    }
    [Fact]
    public void ACollectionValue_AssignedToAnEncryptedProperty_IsRejected()
    {
        // The request builder encrypts only a string value, so a collection would keep every element in plaintext.
        ShouldBeRejected(x => new UpdateModel { Tags = new List<string> { "a", "b" } }, "Tags");
        ShouldBeRejected(x => new UpdateModel { Labels = new HashSet<string> { "a", "b" } }, "Labels");
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.IfNotExists(new List<string> { "a" }) }, "Tags");
        // Add() and Delete() wrap the single element in a set, which DynamoDB would receive as a plaintext SS
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.ListAppend("a") }, "Tags");
        ShouldBeRejected(x => new UpdateModel { Tags = x.Tags.ListPrepend("a") }, "Tags");
        ShouldBeRejected(x => new UpdateModel { Labels = x.Labels.Add("a") }, "Labels");
        ShouldBeRejected(x => new UpdateModel { Labels = x.Labels.Delete("a") }, "Labels");
    }
    [Fact]
    public void ACollectionValue_AssignedToAPropertyThatIsNotEncrypted_IsUnchanged()
    {
        Translate(x => new UpdateModel { PlainTags = new List<string> { "a" } }).Should().Be("SET #attr0 = :p0");
    }
    [Fact]
    public void ARejectedOperation_InsideAMultiPropertyUpdate_RejectsTheWholeUpdate()
    {
        ShouldBeRejected(x => new UpdateModel { PlainCount = 1, Tags = x.Tags.Append("a"), Name = "ok" }, "Tags");
    }
    // ---------------------------------------------------------------- byte[] (#365)
    [Fact]
    public void ByteArrayValue_AssignedToAnEncryptedProperty_MarksTheValueForEncryption()
    {
        var bytes = new byte[] { 0xFF, 0xFE, 0x00, 0x80 };
        var context = NewContext();
        Translate(x => new UpdateModel { Blob = bytes }, context).Should().Be("SET #attr0 = :p0");
        var parameter = context.ParameterMetadata.Should().ContainSingle().Subject;
        parameter.RequiresEncryption.Should().BeTrue();
        parameter.PropertyName.Should().Be("Blob");
        parameter.Value.B.ToArray().Should().Equal(bytes);
        parameter.Value.S.Should().BeNull();
    }
    [Fact]
    public void NullByteArray_AssignedToAnEncryptedProperty_IsAttributeNull()
    {
        var context = NewContext();
        Translate(x => new UpdateModel { Blob = null }, context).Should().Be("SET #attr0 = :p0");
        var parameter = context.ParameterMetadata.Should().ContainSingle().Subject;
        parameter.RequiresEncryption.Should().BeTrue("a null is marked like a null string, and the request builder skips it");
        parameter.Value.NULL.Should().BeTrue();
    }
    [Fact]
    public void ByteArrayValue_AssignedToAPlainByteProperty_IsUnchanged()
    {
        var context = NewContext();
        Translate(x => new UpdateModel { PlainBlob = new byte[] { 1, 2 } }, context).Should().Be("SET #attr0 = :p0");
        context.ParameterMetadata.Should().BeEmpty();
        context.AttributeValues.AttributeValues[":p0"].B.ToArray().Should().Equal(1, 2);
    }
}
