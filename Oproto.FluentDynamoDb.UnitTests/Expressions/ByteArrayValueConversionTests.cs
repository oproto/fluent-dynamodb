using System.Linq.Expressions;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests;
namespace Oproto.FluentDynamoDb.UnitTests.Expressions;
/// <summary>
/// A <c>byte[]</c> value in an update expression, a condition expression and a format-string value is a Binary (B)
/// attribute (GitHub issue #247). It was a number set in an update (<c>NS</c>) and the text <c>System.Byte[]</c> in a
/// condition and in a format string, so a property that the mapper writes as <c>B</c> was never matched or updated.
/// </summary>
public class ByteArrayValueConversionTests
{
    private static readonly byte[] Bytes = { 0, 1, 127, 128, 255 };
    private class TestEntity
    {
        public string Id { get; set; } = string.Empty;
        public byte[] Payload { get; set; } = Array.Empty<byte>();
    }
    private class TestUpdateExpressions
    {
        public UpdateExpressionProperty<string> Id { get; } = new();
        public UpdateExpressionProperty<byte[]> Payload { get; } = new();
    }
    private class TestUpdateModel
    {
        public string? Id { get; set; }
        public byte[]? Payload { get; set; }
    }
    private static ExpressionContext CreateContext() =>
        new(new AttributeValueInternal(), new AttributeNameInternal(), null, ExpressionValidationMode.None);
    [Fact]
    public void UpdateSet_StoresTheBytesAsBinary()
    {
        var context = CreateContext();
        var translator = new UpdateExpressionTranslator(logger: null, isSensitiveField: null, fieldEncryptor: null, encryptionContextId: null);
        var bytes = Bytes;
        Expression<Func<TestUpdateExpressions, TestUpdateModel>> expression = x => new TestUpdateModel { Payload = bytes };
        var result = translator.TranslateUpdateExpression(expression, context);
        result.Should().StartWith("SET");
        var value = context.AttributeValues.AttributeValues.Values.Single();
        value.B.Should().NotBeNull();
        value.B.ToArray().Should().Equal(Bytes);
        value.NS.Should().BeNullOrEmpty();
        value.L.Should().BeNullOrEmpty();
    }
    [Fact]
    public void ConditionEquality_ComparesAgainstBinary()
    {
        var context = CreateContext();
        var bytes = Bytes;
        Expression<Func<TestEntity, bool>> expression = x => x.Payload == bytes;
        var result = new ExpressionTranslator().Translate(expression, context);
        result.Should().Be("#attr0 = :p0");
        var value = context.AttributeValues.AttributeValues[":p0"];
        value.B.Should().NotBeNull();
        value.B.ToArray().Should().Equal(Bytes);
        value.S.Should().BeNull();
    }
    [Fact]
    public void FormatStringValue_IsBinary()
    {
        var values = new AttributeValueInternal();
        var name = values.AddFormattedValue(Bytes);
        var value = values.AttributeValues[name];
        value.B.Should().NotBeNull();
        value.B.ToArray().Should().Equal(Bytes);
        value.S.Should().BeNull();
    }
    [Fact]
    public void FormatStringValue_WithAFormat_StillThrowsTheFormatError()
    {
        var act = () => new AttributeValueInternal().AddFormattedValue(Bytes, "X");
        act.Should().Throw<FormatException>();
    }
}
