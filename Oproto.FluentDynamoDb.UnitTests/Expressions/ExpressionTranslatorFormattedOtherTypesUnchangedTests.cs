using System.Linq.Expressions;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests;
using EntityMetadata = Oproto.FluentDynamoDb.Metadata.EntityMetadata;
using PropertyMetadata = Oproto.FluentDynamoDb.Metadata.PropertyMetadata;
namespace Oproto.FluentDynamoDb.UnitTests.Expressions;
/// <summary>
/// GitHub issue #436 changes the request for a <c>short</c>, <c>byte</c>, <c>sbyte</c> or <c>ushort</c> property with a <c>Format</c> only.
/// These golden tests pin the translation (the expression text and the captured values) of every other number property that declares a
/// <c>Format</c> (<c>int</c>, <c>uint</c>, <c>long</c>, <c>ulong</c>, <c>float</c>, <c>double</c>, <c>decimal</c>), a plain <c>short</c> and an
/// enum with a <c>Format</c>, with the values that the translator produced before the fix (they are the same on develop).
/// A value that the compiler widens against such a property is sent as the number (<c>N</c>), as before.
/// </summary>
public class ExpressionTranslatorFormattedOtherTypesUnchangedTests
{
    private enum Status
    {
        Pending = 0,
        Shipped = 1
    }
    private class Item
    {
        public string Id { get; set; } = string.Empty;
        public int Int { get; set; }
        public int? IntN { get; set; }
        public uint Uint { get; set; }
        public uint? UintN { get; set; }
        public long Long { get; set; }
        public ulong Ulong { get; set; }
        public float Float { get; set; }
        public float? FloatN { get; set; }
        public double Double { get; set; }
        public decimal Decimal { get; set; }
        public short PlainShort { get; set; }
        public short? PlainShortN { get; set; }
        public int PlainInt { get; set; }
        public Status State { get; set; }
        public Status? StateN { get; set; }
    }
    private static PropertyMetadata Property(string name, string attribute, Type type, string? format = null) =>
        new() { PropertyName = name, AttributeName = attribute, PropertyType = type, Format = format, SupportedOperations = null! };
    private static EntityMetadata Metadata() => new()
    {
        TableName = "Items",
        Properties = new[]
        {
            Property("Id", "pk", typeof(string)),
            Property("Int", "int", typeof(int), "D5"),
            Property("IntN", "int_n", typeof(int?), "D5"),
            Property("Uint", "uint", typeof(uint), "N0"),
            Property("UintN", "uint_n", typeof(uint?), "N0"),
            Property("Long", "long", typeof(long), "D8"),
            Property("Ulong", "ulong", typeof(ulong), "0"),
            Property("Float", "float", typeof(float), "F3"),
            Property("FloatN", "float_n", typeof(float?), "F3"),
            Property("Double", "double", typeof(double), "F1"),
            Property("Decimal", "decimal", typeof(decimal), "F2"),
            Property("PlainShort", "plain_short", typeof(short)),
            Property("PlainShortN", "plain_short_n", typeof(short?)),
            Property("PlainInt", "plain_int", typeof(int)),
            Property("State", "state", typeof(Status), "D"),
            Property("StateN", "state_n", typeof(Status?), "D"),
        }
    };
    private static string Show(Amazon.DynamoDBv2.Model.AttributeValue value) =>
        value.S != null ? "S:" + value.S
        : value.N != null ? "N:" + value.N
        : value.NULL == true ? "NULL"
        : "?";
    private static (string Text, string[] Values) Translated(Expression<Func<Item, bool>> lambda)
    {
        var context = new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), Metadata(), ExpressionValidationMode.None);
        var text = new ExpressionTranslator().Translate(lambda, context);
        return (text, context.AttributeValues.AttributeValues.Values.Select(Show).ToArray());
    }
    private static void Pin(Expression<Func<Item, bool>> lambda, string text, string value)
    {
        var (actualText, values) = Translated(lambda);
        actualText.Should().Be(text, lambda.ToString());
        values.Should().Equal(new[] { value }, lambda.ToString());
    }
    private static void ShouldThrowUnsupported(Expression<Func<Item, bool>> lambda)
    {
        Record.Exception(() => Translated(lambda)).Should().BeOfType<UnsupportedExpressionException>(lambda.ToString());
    }
    [Fact]
    public void IntProperty_AgainstALongValue_IsTheNumber_AsBefore()
    {
        long wide = 7;
        long? wideMaybe = 7;
        long outOfIntRange = 5_000_000_000;
        Pin(x => x.Int == wide, "#attr0 = :p0", "N:7");
        Pin(x => x.Int != wide, "#attr0 <> :p0", "N:7");
        Pin(x => x.Int < wide, "#attr0 < :p0", "N:7");
        Pin(x => wide == x.Int, ":p0 = #attr0", "N:7");
        Pin(x => x.Int == wideMaybe, "#attr0 = :p0", "N:7");
        Pin(x => x.IntN == wide, "#attr0 = :p0", "N:7");
        Pin(x => x.Int == outOfIntRange, "#attr0 = :p0", "N:5000000000");
    }
    [Fact]
    public void UintProperty_AgainstAnIntOrLongValue_IsTheNumber_AsBefore()
    {
        var number = 7;
        long wide = 4_294_967_295;
        Pin(x => x.Uint == number, "#attr0 = :p0", "N:7");
        Pin(x => x.Uint == wide, "#attr0 = :p0", "N:4294967295");
        Pin(x => x.Uint == 7, "#attr0 = :p0", "S:7");
        Pin(x => x.UintN == number, "#attr0 = :p0", "N:7");
    }
    [Fact]
    public void FloatDoubleAndDecimalProperties_AgainstADouble_AreTheNumber_AsBefore()
    {
        double wide = 1.5;
        double? wideMaybe = 1.5;
        float single = 1.5f;
        long big = 7;
        Pin(x => x.Float == 1.5, "#attr0 = :p0", "N:1.5");
        Pin(x => x.Float == wide, "#attr0 = :p0", "N:1.5");
        Pin(x => x.Float >= wide, "#attr0 >= :p0", "N:1.5");
        Pin(x => x.Float == wideMaybe, "#attr0 = :p0", "N:1.5");
        Pin(x => x.FloatN == wide, "#attr0 = :p0", "N:1.5");
        Pin(x => x.Float == big, "#attr0 = :p0", "S:7.000");
        Pin(x => x.Long == wide, "#attr0 = :p0", "N:1.5");
        Pin(x => x.Ulong == wide, "#attr0 = :p0", "N:1.5");
        Pin(x => x.Double == big, "#attr0 = :p0", "S:7.0");
        Pin(x => x.Float == single, "#attr0 = :p0", "S:1.500");
    }
    [Fact]
    public void CastsOfAnIntOrLongProperty_AreTheNumber_AsBefore()
    {
        var number = 7;
        long big = 7;
        float single = 1;
        Pin(x => (long)x.Int == big, "#attr0 = :p0", "N:7");
        Pin(x => (double)x.Int == 7.0, "#attr0 = :p0", "N:7");
        Pin(x => (float)x.Int == single, "#attr0 = :p0", "N:1");
        Pin(x => (short)x.Int == (short)number, "#attr0 = :p0", "N:7");
    }
    [Fact]
    public void ShapesWithoutAWidening_AreTheFormattedText_AsBefore()
    {
        int number = 7;
        uint unsigned = 4_294_967_295;
        ulong huge = ulong.MaxValue;
        long big = 42;
        short small = 3;
        Pin(x => x.Int == number, "#attr0 = :p0", "S:00007");
        Pin(x => x.Int == 7, "#attr0 = :p0", "S:00007");
        Pin(x => x.Int == small, "#attr0 = :p0", "S:00003");
        Pin(x => x.Uint == unsigned, "#attr0 = :p0", "S:4,294,967,295");
        Pin(x => x.Ulong == huge, "#attr0 = :p0", "S:18446744073709551615");
        Pin(x => x.Long == big, "#attr0 = :p0", "S:00000042");
        Pin(x => x.Long == number, "#attr0 = :p0", "S:00000007");
        Pin(x => x.Long == 7, "#attr0 = :p0", "S:00000007");
        Pin(x => x.Decimal == 7.5m, "#attr0 = :p0", "S:7.50");
    }
    [Fact]
    public void IntProperty_AgainstAConditionalValue_IsAsBefore()
    {
        var number = 7;
        var flag = number > 0;
        Pin(x => x.Int == (flag ? number : 0), "#attr0 = :p0", "N:7");
    }
    [Fact]
    public void CompareToOnAnIntProperty_StaysUnsupported()
    {
        var number = 7;
        ShouldThrowUnsupported(x => x.Int.CompareTo(number) < 0);
        ShouldThrowUnsupported(x => x.Uint.CompareTo(7u) > 0);
    }
    [Fact]
    public void PlainSmallAndIntProperties_AreTheNumber_AsBefore()
    {
        short small = 7;
        short? smallMaybe = 7;
        var number = 70000;
        long wide = 7;
        Pin(x => x.PlainShort == small, "#attr0 = :p0", "N:7");
        Pin(x => x.PlainShort == 7, "#attr0 = :p0", "N:7");
        Pin(x => x.PlainShort == smallMaybe, "#attr0 = :p0", "N:7");
        Pin(x => x.PlainShortN == small, "#attr0 = :p0", "N:7");
        Pin(x => x.PlainShort == number, "#attr0 = :p0", "N:70000");
        Pin(x => x.PlainInt == wide, "#attr0 = :p0", "N:7");
        Pin(x => x.PlainInt == 7, "#attr0 = :p0", "N:7");
    }
    [Fact]
    public void EnumWithFormat_IsNotChanged()
    {
        var shipped = Status.Shipped;
        Status? shippedMaybe = Status.Shipped;
        Pin(x => x.State == shipped, "#attr0 = :p0", "S:Shipped");
        Pin(x => x.State == Status.Shipped, "#attr0 = :p0", "N:1");
        Pin(x => x.StateN == shippedMaybe, "#attr0 = :p0", "S:1");
    }
}
