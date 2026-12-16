using System.Globalization;
using System.Linq.Expressions;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests;
using EntityMetadata = Oproto.FluentDynamoDb.Metadata.EntityMetadata;
using PropertyMetadata = Oproto.FluentDynamoDb.Metadata.PropertyMetadata;

// The tests compare a property with a constant outside its type on purpose: the translator rejects it.
#pragma warning disable CS0652

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// GitHub issue #436: the C# compiler widens a <c>short</c>, <c>byte</c>, <c>sbyte</c> or <c>ushort</c> property to <c>int</c> in a comparison
/// (and an <c>int</c> or <c>uint</c> property to <c>long</c>, a <c>float</c> property to <c>double</c>, when the value has the wider type), so the
/// property side is <c>Convert(x.Prop, int)</c> and the translator did not find the property. A property with a <c>Format</c> is stored as the
/// formatted text in <c>S</c>, and the value was sent as the number in <c>N</c>, so the condition never matched. These tests pin the request
/// value of every shape: the formatted <c>S</c> for a property with a <c>Format</c>, and the number as before for every other property.
/// </summary>
public class ExpressionTranslatorFormattedWideningTests
{
    private enum Status
    {
        Pending = 0,
        Shipped = 1
    }

    private class Item
    {
        public string Id { get; set; } = string.Empty;
        public short Short { get; set; }
        public byte Byte { get; set; }
        public sbyte Sbyte { get; set; }
        public ushort Ushort { get; set; }
        public short? ShortN { get; set; }
        public byte? ByteN { get; set; }
        public sbyte? SbyteN { get; set; }
        public ushort? UshortN { get; set; }
        public int Int { get; set; }
        public uint Uint { get; set; }
        public long Long { get; set; }
        public ulong Ulong { get; set; }
        public float Float { get; set; }
        public float? FloatN { get; set; }
        public double Double { get; set; }
        public short PlainShort { get; set; }
        public int PlainInt { get; set; }
        public Status State { get; set; }
        public Status? StateN { get; set; }
        public char Letter { get; set; }
    }

    private static PropertyMetadata Property(string name, string attribute, Type type, string? format = null) =>
        new() { PropertyName = name, AttributeName = attribute, PropertyType = type, Format = format, SupportedOperations = null! };

    private static EntityMetadata Metadata() => new()
    {
        TableName = "Items",
        Properties = new[]
        {
            Property("Id", "pk", typeof(string)),
            Property("Short", "short", typeof(short), "D5"),
            Property("Byte", "byte", typeof(byte), "D5"),
            Property("Sbyte", "sbyte", typeof(sbyte), "D3"),
            Property("Ushort", "ushort", typeof(ushort), "N0"),
            Property("ShortN", "short_n", typeof(short?), "D5"),
            Property("ByteN", "byte_n", typeof(byte?), "D5"),
            Property("SbyteN", "sbyte_n", typeof(sbyte?), "D3"),
            Property("UshortN", "ushort_n", typeof(ushort?), "N0"),
            Property("Int", "int", typeof(int), "D5"),
            Property("Uint", "uint", typeof(uint), "N0"),
            Property("Long", "long", typeof(long), "D8"),
            Property("Ulong", "ulong", typeof(ulong), "0"),
            Property("Float", "float", typeof(float), "F3"),
            Property("FloatN", "float_n", typeof(float?), "F3"),
            Property("Double", "double", typeof(double), "F1"),
            Property("PlainShort", "plain_short", typeof(short)),
            Property("PlainInt", "plain_int", typeof(int)),
            Property("State", "state", typeof(Status), "D"),
            Property("StateN", "state_n", typeof(Status?), "D"),
            Property("Letter", "letter", typeof(char)),
        }
    };

    private static ExpressionContext Context() =>
        new(new AttributeValueInternal(), new AttributeNameInternal(), Metadata(), ExpressionValidationMode.None);

    private static string Show(Amazon.DynamoDBv2.Model.AttributeValue value) =>
        value.S != null ? "S:" + value.S
        : value.N != null ? "N:" + value.N
        : value.NULL == true ? "NULL"
        : "?";

    /// <summary>The captured values of the lambda as <c>S:text</c>, <c>N:number</c> or <c>NULL</c>, in the order of the parameters.</summary>
    private static string[] Values(Expression<Func<Item, bool>> lambda)
    {
        var context = Context();
        new ExpressionTranslator().Translate(lambda, context);
        return context.AttributeValues.AttributeValues.Values.Select(Show).ToArray();
    }

    private static string One(Expression<Func<Item, bool>> lambda) => Values(lambda).Single();

    private static string Text(Expression<Func<Item, bool>> lambda) => new ExpressionTranslator().Translate(lambda, Context());

    private static int GetInt() => 7;
    private static short GetShort() => 7;

    // ---- short, byte, sbyte and ushort: not nullable property ----

    [Fact]
    public void ShortProperty_EveryOperator_AgainstAShortValue_IsTheFormattedText()
    {
        short value = 7;
        One(x => x.Short == value).Should().Be("S:00007");
        One(x => x.Short != value).Should().Be("S:00007");
        One(x => x.Short < value).Should().Be("S:00007");
        One(x => x.Short <= value).Should().Be("S:00007");
        One(x => x.Short > value).Should().Be("S:00007");
        One(x => x.Short >= value).Should().Be("S:00007");
        One(x => value == x.Short).Should().Be("S:00007", "the value on the left");
        One(x => value < x.Short).Should().Be("S:00007");
    }

    [Fact]
    public void ShortProperty_AgainstAnIntegerConstantAndACast_IsTheFormattedText()
    {
        One(x => x.Short == 7).Should().Be("S:00007");
        One(x => x.Short == (short)7).Should().Be("S:00007");
        One(x => 7 == x.Short).Should().Be("S:00007");
        One(x => x.Short >= -3).Should().Be("S:-00003");
    }

    [Fact]
    public void ShortProperty_AgainstAnIntVariable_AMethodCallAndAConditional_IsTheFormattedText()
    {
        var number = 7;
        var flag = number > 0;
        One(x => x.Short == number).Should().Be("S:00007");
        One(x => x.Short == GetInt()).Should().Be("S:00007");
        One(x => x.Short == GetShort()).Should().Be("S:00007");
        One(x => x.Short == (short)number).Should().Be("S:00007");
        One(x => x.Short == (flag ? number : 0)).Should().Be("S:00007");
        One(x => x.Int == (flag ? number : 0)).Should().Be("S:00007", "a conditional value is formatted for every formatted number property");
    }

    [Fact]
    public void ShortProperty_AgainstANullableValue_IsTheFormattedText_AndNullIsNull()
    {
        short? present = 7;
        short? absent = null;
        int? presentInt = 7;
        One(x => x.Short == present).Should().Be("S:00007");
        One(x => present == x.Short).Should().Be("S:00007");
        One(x => x.Short >= present).Should().Be("S:00007");
        One(x => x.Short == presentInt).Should().Be("S:00007");
        One(x => x.Short == absent).Should().Be("NULL");
    }

    [Fact]
    public void ByteSbyteAndUshortProperties_AreTheFormattedText_InEveryShape()
    {
        byte b = 7;
        sbyte sb = -7;
        ushort us = 65535;
        byte? bMaybe = 7;
        sbyte? sbMaybe = -7;
        ushort? usMaybe = 65535;
        var number = 200;
        One(x => x.Byte == b).Should().Be("S:00007");
        One(x => x.Byte == 7).Should().Be("S:00007");
        One(x => x.Byte == number).Should().Be("S:00200");
        One(x => x.Byte == bMaybe).Should().Be("S:00007");
        One(x => x.Byte != b).Should().Be("S:00007");
        One(x => x.Byte >= b).Should().Be("S:00007");
        One(x => x.Sbyte == sb).Should().Be("S:-007");
        One(x => x.Sbyte == -7).Should().Be("S:-007");
        One(x => x.Sbyte == sbMaybe).Should().Be("S:-007");
        One(x => x.Sbyte < sb).Should().Be("S:-007");
        One(x => x.Ushort == us).Should().Be("S:65,535");
        One(x => x.Ushort == 65535).Should().Be("S:65,535");
        One(x => x.Ushort == usMaybe).Should().Be("S:65,535");
        One(x => x.Ushort <= us).Should().Be("S:65,535");
    }

    // ---- nullable property ----

    [Fact]
    public void NullableSmallProperties_AreTheFormattedText_AgainstEveryValueShape()
    {
        short s = 7;
        short? sMaybe = 7;
        int number = 7;
        int? numberMaybe = 7;
        byte b = 7;
        byte? bMaybe = 7;
        sbyte sb = -7;
        sbyte? sbMaybe = -7;
        ushort us = 1234;
        ushort? usMaybe = 1234;
        One(x => x.ShortN == s).Should().Be("S:00007");
        One(x => x.ShortN == sMaybe).Should().Be("S:00007");
        One(x => x.ShortN == 7).Should().Be("S:00007");
        One(x => x.ShortN == number).Should().Be("S:00007");
        One(x => x.ShortN == numberMaybe).Should().Be("S:00007");
        One(x => x.ShortN != sMaybe).Should().Be("S:00007");
        One(x => x.ShortN >= sMaybe).Should().Be("S:00007");
        One(x => x.ByteN == b).Should().Be("S:00007");
        One(x => x.ByteN == bMaybe).Should().Be("S:00007");
        One(x => x.SbyteN == sb).Should().Be("S:-007");
        One(x => x.SbyteN == sbMaybe).Should().Be("S:-007");
        One(x => x.UshortN == us).Should().Be("S:1,234");
        One(x => x.UshortN == usMaybe).Should().Be("S:1,234");
        One(x => x.UshortN == 1234).Should().Be("S:1,234");
    }

    [Fact]
    public void NullableSmallProperties_AgainstNull_AreTheNullTest_AsBefore()
    {
        short? none = null;
        One(x => x.ShortN == null).Should().Be("NULL");
        One(x => x.ShortN != null).Should().Be("NULL");
        One(x => x.ShortN == none).Should().Be("NULL");
        One(x => x.UshortN == null).Should().Be("NULL");
    }

    // ---- a value that is not of the property type ----

    [Fact]
    public void AValueThatDoesNotFitThePropertyType_Throws_AndNamesThePropertyAndTheFormat_NotTheValue()
    {
        var tooBig = 70000;
        var negativeForByte = -1;
        long wide = 5_000_000_000;
        var failure = Record.Exception(() => One(x => x.Short == tooBig));
        failure.Should().BeOfType<ExpressionTranslationException>();
        failure!.Message.Should().Contain("'Short'").And.Contain("D5").And.Contain("short").And.NotContain("70000");
        Record.Exception(() => One(x => x.Short == 70000)).Should().BeOfType<ExpressionTranslationException>();
        Record.Exception(() => One(x => x.Short != tooBig)).Should().BeOfType<ExpressionTranslationException>("!= is checked too");
        Record.Exception(() => One(x => x.Short < tooBig)).Should().BeOfType<ExpressionTranslationException>("a range operator is checked too");
        Record.Exception(() => One(x => x.Byte == 256)).Should().BeOfType<ExpressionTranslationException>();
        Record.Exception(() => One(x => x.Byte == negativeForByte)).Should().BeOfType<ExpressionTranslationException>();
        Record.Exception(() => One(x => x.Sbyte == 128)).Should().BeOfType<ExpressionTranslationException>();
        Record.Exception(() => One(x => x.Ushort == -1)).Should().BeOfType<ExpressionTranslationException>();
        Record.Exception(() => One(x => x.Short == wide)).Should().BeOfType<ExpressionTranslationException>();
        Record.Exception(() => One(x => x.Int == wide)).Should().BeOfType<ExpressionTranslationException>("an int Format property compared with a long that is out of the int range");
    }

    [Fact]
    public void AThrowingTranslation_LeavesNoCapturedValue()
    {
        var tooBig = 70000;
        var context = Context();
        Record.Exception(() => new ExpressionTranslator().Translate<Item>(x => x.Id == "p" && x.Short == tooBig, context))
            .Should().BeOfType<ExpressionTranslationException>();
        context.AttributeValues.AttributeValues.Should().BeEmpty();
    }

    [Fact]
    public void AnOutOfRangeNullableValue_Throws()
    {
        int? tooBig = 70000;
        Record.Exception(() => One(x => x.ShortN == tooBig)).Should().BeOfType<ExpressionTranslationException>();
    }

    [Fact]
    public void AnIntegralFloatingValue_IsFormatted_AndAFractionOrAnOutOfRangeValueThrows()
    {
        double integral = 7.0;
        double fraction = 7.5;
        decimal decimalIntegral = 7m;
        decimal decimalFraction = 7.5m;
        double huge = 1e30;
        One(x => x.Short == integral).Should().Be("S:00007");
        One(x => x.Short == decimalIntegral).Should().Be("S:00007");
        Record.Exception(() => One(x => x.Short == fraction)).Should().BeOfType<ExpressionTranslationException>();
        Record.Exception(() => One(x => x.Short == decimalFraction)).Should().BeOfType<ExpressionTranslationException>();
        Record.Exception(() => One(x => x.Short == huge)).Should().BeOfType<ExpressionTranslationException>();
        Record.Exception(() => One(x => x.Short == double.NaN)).Should().BeOfType<ExpressionTranslationException>();
    }

    // ---- int, uint, long and float: a wider value widens the property ----

    [Fact]
    public void IntProperty_AgainstALongValue_IsTheFormattedText()
    {
        long wide = 7;
        long? wideMaybe = 7;
        One(x => x.Int == wide).Should().Be("S:00007");
        One(x => x.Int == wideMaybe).Should().Be("S:00007");
        One(x => x.Int != wide).Should().Be("S:00007");
        One(x => x.Int < wide).Should().Be("S:00007");
        One(x => wide == x.Int).Should().Be("S:00007");
    }

    [Fact]
    public void UintProperty_AgainstAnIntOrLongValue_IsTheFormattedText()
    {
        var number = 7;
        long wide = 4_294_967_295;
        One(x => x.Uint == number).Should().Be("S:7");
        One(x => x.Uint == wide).Should().Be("S:4,294,967,295");
        One(x => x.Uint == 7).Should().Be("S:7");
        Record.Exception(() => One(x => x.Uint == -1)).Should().BeOfType<ExpressionTranslationException>();
    }

    [Fact]
    public void FloatProperty_AgainstADouble_IsTheFormattedText()
    {
        double wide = 1.5;
        double? wideMaybe = 1.5;
        One(x => x.Float == 1.5).Should().Be("S:1.500");
        One(x => x.Float == wide).Should().Be("S:1.500");
        One(x => x.Float >= wide).Should().Be("S:1.500");
        One(x => x.Float == wideMaybe).Should().Be("S:1.500");
        One(x => x.FloatN == wide).Should().Be("S:1.500");
        One(x => x.FloatN == wideMaybe).Should().Be("S:1.500");
    }

    // ---- shapes that were right and stay as they are ----

    [Fact]
    public void ShapesWithoutAWidening_AreTheFormattedText_AsBefore()
    {
        int number = 7;
        uint unsigned = 4_294_967_295;
        uint? unsignedMaybe = 4_294_967_295;
        ulong huge = ulong.MaxValue;
        long big = 42;
        short small = 3;
        One(x => x.Int == number).Should().Be("S:00007");
        One(x => x.Int == 7).Should().Be("S:00007");
        One(x => x.Int == small).Should().Be("S:00003");
        One(x => x.Uint == unsigned).Should().Be("S:4,294,967,295");
        One(x => x.Uint == unsignedMaybe).Should().Be("S:4,294,967,295");
        One(x => x.Ulong == huge).Should().Be("S:18446744073709551615");
        One(x => x.Long == big).Should().Be("S:00000042");
        One(x => x.Long == number).Should().Be("S:00000007");
        One(x => x.Long == 7).Should().Be("S:00000007");
        One(x => x.Double == number).Should().Be("S:7.0");
    }

    [Fact]
    public void Between_WithTypedBounds_IsTheFormattedText_AsBefore()
    {
        Values(x => x.Short.Between((short)1, (short)5)).Should().Equal("S:00001", "S:00005");
        Values(x => x.Sbyte.Between((sbyte)-1, (sbyte)5)).Should().Equal("S:-001", "S:005");
        Values(x => x.Ushort.Between((ushort)1, (ushort)65535)).Should().Equal("S:1", "S:65,535");
        Values(x => x.Int.Between(1, 5)).Should().Equal("S:00001", "S:00005");
    }

    [Fact]
    public void PropertyAgainstProperty_CapturesNoValue()
    {
        var context = Context();
        var text = new ExpressionTranslator().Translate<Item>(x => x.Short == x.Int && x.Short == x.ShortN, context);
        text.Should().Be("(#attr0 = #attr1) AND (#attr2 = #attr3)");
        context.AttributeValues.AttributeValues.Should().BeEmpty();
    }

    [Fact]
    public void Combinators_FormatEachOperand()
    {
        var number = 7;
        short? maybe = 8;
        Values(x => x.Short == number && x.Byte == 9).Should().Equal("S:00007", "S:00009");
        Values(x => x.Short == number || x.ShortN == maybe).Should().Equal("S:00007", "S:00008");
        Values(x => !(x.Ushort == number)).Should().Equal("S:7");
    }

    // ---- properties without a Format, and enums: the request is the one of before ----

    [Fact]
    public void PlainSmallProperties_AreTheNumber_AsBefore()
    {
        short small = 7;
        short? smallMaybe = 7;
        var number = 7;
        long wide = 7;
        var tooBig = 70000;
        One(x => x.PlainShort == small).Should().Be("N:7");
        One(x => x.PlainShort == 7).Should().Be("N:7");
        One(x => x.PlainShort == number).Should().Be("N:7");
        One(x => x.PlainShort == smallMaybe).Should().Be("N:7");
        One(x => x.PlainShort >= small).Should().Be("N:7");
        One(x => x.PlainInt == wide).Should().Be("N:7");
        One(x => x.PlainInt == 7).Should().Be("N:7");
        One(x => x.PlainShort == tooBig).Should().Be("N:70000", "no Format: a value outside the type is sent as before and does not throw");
        Text(x => x.PlainShort == number).Should().Be("#attr0 = :p0");
        Text(x => x.PlainInt == wide).Should().Be("#attr0 = :p0");
    }

    [Fact]
    public void EnumWithFormat_IsNotChanged()
    {
        var shipped = Status.Shipped;
        Status? shippedMaybe = Status.Shipped;
        One(x => x.StateN == shipped).Should().Be("S:1");
        One(x => x.StateN == shippedMaybe).Should().Be("S:1");
        One(x => x.State == shippedMaybe).Should().Be("S:1");
        // The non-nullable enum is compared as its integer type: Convert(x.State, int) == 1 (not part of #436)
        One(x => x.State == Status.Shipped).Should().Be("N:1");
    }

    [Fact]
    public void CharProperty_IsStillAOneCharacterString()
    {
        One(x => x.Letter == 'z').Should().Be("S:z");
    }

    // ---- key conditions ----

    [Fact]
    public void KeyCondition_OnAFormattedSmallPartitionAndSortKey_IsTheFormattedText()
    {
        var metadata = new EntityMetadata
        {
            TableName = "Items",
            PartitionKeyAttributeName = "pk",
            SortKeyAttributeName = "sk",
            Properties = new[]
            {
                new PropertyMetadata { PropertyName = "Ushort", AttributeName = "pk", PropertyType = typeof(ushort), Format = "D5", IsPartitionKey = true, SupportedOperations = null! },
                new PropertyMetadata { PropertyName = "Sbyte", AttributeName = "sk", PropertyType = typeof(sbyte), Format = "D3", IsSortKey = true, SupportedOperations = null! },
            }
        };
        ushort us = 7;
        sbyte sb = 5;
        var context = new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.KeysOnly);
        new ExpressionTranslator().Translate<Item>(x => x.Ushort == us && x.Sbyte >= sb, context);
        context.AttributeValues.AttributeValues.Values.Select(Show).Should().Equal("S:00007", "S:005");
        var literalContext = new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.KeysOnly);
        new ExpressionTranslator().Translate<Item>(x => x.Ushort == 7 && x.Sbyte >= 5, literalContext);
        literalContext.AttributeValues.AttributeValues.Values.Select(Show).Should().Equal("S:00007", "S:005");
    }

    // ---- culture: the text is the text of the invariant culture ----

    [Fact]
    public void UnderGermanCulture_TheGroupSeparatorIsTheInvariantOne()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            ushort us = 65535;
            One(x => x.Ushort == us).Should().Be("S:65,535");
            One(x => x.Ushort == 65535).Should().Be("S:65,535");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    // ---- a conversion that is not a number to number widening: never the number ----

    [Fact]
    public void AFormattedNumberProperty_UnderAConversionThatIsNotANumberWidening_Throws_AndNamesThePropertyAndTheFormat()
    {
        var parameter = Expression.Parameter(typeof(Item), "x");
        var property = Expression.Property(parameter, nameof(Item.Short));
        var comparison = Expression.Equal(Expression.Convert(property, typeof(object)), Expression.Constant(7, typeof(object)));
        var lambda = Expression.Lambda<Func<Item, bool>>(comparison, parameter);
        var failure = Record.Exception(() => new ExpressionTranslator().Translate(lambda, Context()));
        failure.Should().BeOfType<UnsupportedExpressionException>();
        failure!.Message.Should().Contain("'Short'").And.Contain("D5");
    }

    // ---- conversions that are not the compiler's lossless widening: never silently another comparison ----
    private static void ShouldThrowUnsupported(Expression<Func<Item, bool>> lambda, string property, string format)
    {
        var failure = Record.Exception(() => new ExpressionTranslator().Translate(lambda, Context()));
        failure.Should().BeOfType<UnsupportedExpressionException>(lambda.ToString());
        failure!.Message.Should().Contain($"'{property}'").And.Contain($"'{format}'");
    }
    [Fact]
    public void AnExplicitNarrowingOrALossyCast_OfAFormattedProperty_Throws_AndNamesThePropertyAndTheFormat()
    {
        short s = 1;
        byte b = 1;
        float f = 1;
        double d = 1.5;
        // (byte)x.Short is 1 for a stored 257, so comparing the stored text with the text of 1 would be another comparison
        ShouldThrowUnsupported(x => (byte)x.Short == (byte)1, "Short", "D5");
        ShouldThrowUnsupported(x => (byte)x.Short == b, "Short", "D5");
        ShouldThrowUnsupported(x => (short)x.Int == s, "Int", "D5");
        ShouldThrowUnsupported(x => (short)x.ShortN == s, "ShortN", "D5");
        // int to float and long to double lose digits above 2^24 and 2^53
        ShouldThrowUnsupported(x => (float)x.Int == f, "Int", "D5");
        ShouldThrowUnsupported(x => x.Int == f, "Int", "D5");
        ShouldThrowUnsupported(x => x.Uint == f, "Uint", "N0");
        ShouldThrowUnsupported(x => x.Long == d, "Long", "D8");
        ShouldThrowUnsupported(x => x.Ulong == d, "Ulong", "0");
    }
    [Fact]
    public void ALosslessExplicitCast_OfAFormattedProperty_IsTheFormattedText()
    {
        var number = 7;
        long big = 7;
        One(x => (int)x.Short == number).Should().Be("S:00007");
        One(x => (long)x.Int == big).Should().Be("S:00007");
        One(x => (double)x.Int == 7.0).Should().Be("S:00007");
    }
    [Fact]
    public void FloatProperty_AgainstADoubleOrIntegerThatIsNotAFloat_Throws_AndAFloatValueIsFormatted()
    {
        var exact = 16_777_216d;
        var inexact = 16_777_217d;
        var inexactInt = 16_777_217;
        var tenth = 1.1d;
        One(x => x.Float == exact).Should().Be("S:16777216.000");
        One(x => x.Float > exact).Should().Be("S:16777216.000");
        One(x => x.Float == 1.5).Should().Be("S:1.500");
        foreach (var lambda in new Expression<Func<Item, bool>>[]
                 {
                     x => x.Float == inexact, x => x.Float != inexact, x => x.Float < inexact, x => x.Float >= inexact,
                     x => x.Float == tenth, x => x.FloatN == inexact, x => x.Float == inexactInt
                 })
        {
            var failure = Record.Exception(() => new ExpressionTranslator().Translate(lambda, Context()));
            failure.Should().BeOfType<ExpressionTranslationException>(lambda.ToString());
            failure!.Message.Should().Contain("not exactly representable").And.Contain("F3");
        }
    }
    [Fact]
    public void CompareToOnAFormattedNumberProperty_Throws_AndNamesThePropertyAndTheFormat()
    {
        short s = 7;
        int number = 7;
        ShouldThrowUnsupported(x => x.Short.CompareTo(s) >= 0, "Short", "D5");
        ShouldThrowUnsupported(x => x.Short.CompareTo(s) == 0, "Short", "D5");
        ShouldThrowUnsupported(x => x.Int.CompareTo(number) < 0, "Int", "D5");
        ShouldThrowUnsupported(x => x.Ushort.CompareTo((ushort)7) > 0, "Ushort", "N0");
    }
    [Fact]
    public void TheValueMemberOfANullableFormattedProperty_Throws_AndNamesThePropertyAndTheFormat()
    {
        short s = 7;
        short? sMaybe = 7;
        int number = 7;
        ShouldThrowUnsupported(x => x.ShortN.Value == 7, "ShortN", "D5");
        ShouldThrowUnsupported(x => x.ShortN.Value == s, "ShortN", "D5");
        ShouldThrowUnsupported(x => x.ShortN.Value != number, "ShortN", "D5");
        ShouldThrowUnsupported(x => x.ShortN.Value >= sMaybe, "ShortN", "D5");
        ShouldThrowUnsupported(x => 7 < x.ShortN.Value, "ShortN", "D5");
        ShouldThrowUnsupported(x => x.ShortN.Value.CompareTo(s) >= 0, "ShortN", "D5");
        ShouldThrowUnsupported(x => x.ShortN.Value.Between((short)1, (short)9), "ShortN", "D5");
        ShouldThrowUnsupported(x => x.ShortN == 7 && x.ShortN.Value == 7, "ShortN", "D5");
    }
}
