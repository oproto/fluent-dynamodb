using Oproto.FluentDynamoDb.SourceGenerator.Generators;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// The <c>byte[]</c> conversions of <see cref="ScalarConversionEmitter"/> (GitHub issues #247 and #279): Binary (B)
/// for a plain property, and the raw bytes for an encrypted one.
/// </summary>
[Trait("Category", "Unit")]
public class ScalarConversionEmitterByteArrayTests
{
    [Theory]
    [InlineData("byte[]")]
    [InlineData("System.Byte[]")]
    public void IsByteArray_RecognizesBothSpellings(string type) =>
        ScalarConversionEmitter.IsByteArray(type).Should().BeTrue();

    [Theory]
    [InlineData("string")]
    [InlineData("byte")]
    [InlineData("int[]")]
    [InlineData("List<byte>")]
    public void IsByteArray_RejectsOtherTypes(string type) =>
        ScalarConversionEmitter.IsByteArray(type).Should().BeFalse();

    [Fact]
    public void AttributeValueWrite_StoresAByteArrayAsB() =>
        ScalarConversionEmitter.AttributeValueWrite("byte[]", false, null, null, "typedEntity.Data")
            .Should().Be("new AttributeValue { B = new System.IO.MemoryStream(typedEntity.Data) }");

    [Fact]
    public void AttributeValueRead_ReadsAByteArrayFromB() =>
        ScalarConversionEmitter.AttributeValueRead("byte[]", false, false, null, "dataValue")
            .Should().Be("dataValue.B.ToArray()");

    [Fact]
    public void EncryptedBytesWrite_CopiesTheBytes() =>
        ScalarConversionEmitter.EncryptedBytesWrite("typedEntity.Secret", nullForgiving: false)
            .Should().Be("(byte[])typedEntity.Secret.Clone()");

    [Fact]
    public void EncryptedBytesWrite_ForANullableArrayAfterTheNullCheck_UsesTheNullForgivingOperator() =>
        ScalarConversionEmitter.EncryptedBytesWrite("typedEntity.Secret", nullForgiving: true)
            .Should().Be("(byte[])typedEntity.Secret!.Clone()");

    [Fact]
    public void EncryptedBytesRead_AssignsTheDecryptedBytesWithoutParsing() =>
        ScalarConversionEmitter.EncryptedBytesRead("entity.Secret", "SecretPlaintext")
            .Should().Be("entity.Secret = SecretPlaintext;");
}
