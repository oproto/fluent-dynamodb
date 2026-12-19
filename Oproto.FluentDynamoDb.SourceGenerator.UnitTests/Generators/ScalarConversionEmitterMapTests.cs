using Oproto.FluentDynamoDb.SourceGenerator.Generators;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// The scalar value conversions of a <c>Dictionary&lt;string, T&gt;</c> map, the enum list element read and the enum
/// <c>Format</c> read of <see cref="ScalarConversionEmitter"/> (GitHub issue #248). A map value is converted like a
/// property of the same type, so the expressions are the ones of <see cref="ScalarConversionEmitter.AttributeValueWrite"/>
/// and <see cref="ScalarConversionEmitter.AttributeValueRead"/>.
/// </summary>
[Trait("Category", "Unit")]
public class ScalarConversionEmitterMapTests
{
    [Theory]
    [InlineData("int", false)]
    [InlineData("decimal", false)]
    [InlineData("bool", false)]
    [InlineData("System.Guid", false)]
    [InlineData("System.DateTime", false)]
    [InlineData("System.DateTimeOffset", false)]
    [InlineData("System.TimeSpan", false)]
    [InlineData("byte[]", false)]
    [InlineData("Gold.Color", true)]
    public void MapValueWrite_IsThePropertyConversionOfTheValueType(string valueType, bool isEnum)
    {
        ScalarConversionEmitter.MapValueWrite(valueType, isEnum, "kvp.Value")
            .Should().Be(ScalarConversionEmitter.AttributeValueWrite(valueType, isEnum, null, null, "kvp.Value"));
    }

    [Theory]
    [InlineData("int", false)]
    [InlineData("decimal", false)]
    [InlineData("bool", false)]
    [InlineData("System.Guid", false)]
    [InlineData("System.DateTime", false)]
    [InlineData("System.TimeOnly", false)]
    [InlineData("byte[]", false)]
    [InlineData("Gold.Color", true)]
    public void MapValueRead_IsThePropertyConversionOfTheValueType(string valueType, bool isEnum)
    {
        ScalarConversionEmitter.MapValueRead(valueType, isEnum, "kvp.Value")
            .Should().Be(ScalarConversionEmitter.AttributeValueRead(valueType, isEnum, false, null, "kvp.Value"));
    }

    [Fact]
    public void MapValueWrite_Decimal_IsInvariant() =>
        ScalarConversionEmitter.MapValueWrite("decimal", false, "kvp.Value")
            .Should().Be("new AttributeValue { N = kvp.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) }");

    [Fact]
    public void MapValueRead_Enum_ParsesTheName() =>
        ScalarConversionEmitter.MapValueRead("Gold.Color", true, "kvp.Value")
            .Should().Be("Enum.Parse<Gold.Color>(kvp.Value.S)");

    [Fact]
    public void MapValueWrite_ByteArray_IsBinary() =>
        ScalarConversionEmitter.MapValueWrite("byte[]", false, "kvp.Value")
            .Should().Be("new AttributeValue { B = new System.IO.MemoryStream(kvp.Value) }");

    [Fact]
    public void AttributeValueReadElement_ForAnEnum_ParsesTheName() =>
        ScalarConversionEmitter.AttributeValueReadElement("Gold.Color", isEnum: true)
            .Should().Be("x => Enum.Parse<Gold.Color>(x.S)");

    [Theory]
    [InlineData("string")]
    [InlineData("int")]
    [InlineData("System.Guid")]
    public void AttributeValueReadElement_ForANonEnum_IsUnchanged(string elementType) =>
        ScalarConversionEmitter.AttributeValueReadElement(elementType, isEnum: false)
            .Should().Be(ScalarConversionEmitter.AttributeValueReadElement(elementType));

    [Fact]
    public void EnumFormattedAttributeValueRead_ParsesNamesNumbersAndFlagLists() =>
        ScalarConversionEmitter.EnumFormattedAttributeValueRead("Gold.Color", "goldenpropValue")
            .Should().Be("Enum.Parse<Gold.Color>(goldenpropValue.S)");
}
