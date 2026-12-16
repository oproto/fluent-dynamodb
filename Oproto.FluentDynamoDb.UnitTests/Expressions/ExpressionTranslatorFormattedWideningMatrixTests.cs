using System.Linq.Expressions;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests;
using EntityMetadata = Oproto.FluentDynamoDb.Metadata.EntityMetadata;
using PropertyMetadata = Oproto.FluentDynamoDb.Metadata.PropertyMetadata;
// The matrix compares properties with constants of other types on purpose.
#pragma warning disable CS0652
namespace Oproto.FluentDynamoDb.UnitTests.Expressions;
/// <summary>
/// GitHub issue #436: every one of <c>short</c>, <c>byte</c>, <c>sbyte</c> and <c>ushort</c>, not nullable and nullable, with the Formats
/// <c>D5</c>, <c>N0</c> and <c>0</c>, against every comparison operator and value shape: the request value is the formatted text in <c>S</c>.
/// The test class is generated from one table of properties; each Fact covers one number type.
/// </summary>
public class ExpressionTranslatorFormattedWideningMatrixTests
{
    private class Item
    {
        public string Id { get; set; } = string.Empty;
        public short Short_D5 { get; set; }
        public short? Short_D5_Null { get; set; }
        public short Short_N0 { get; set; }
        public short? Short_N0_Null { get; set; }
        public short Short_Zero { get; set; }
        public short? Short_Zero_Null { get; set; }
        public byte Byte_D5 { get; set; }
        public byte? Byte_D5_Null { get; set; }
        public byte Byte_N0 { get; set; }
        public byte? Byte_N0_Null { get; set; }
        public byte Byte_Zero { get; set; }
        public byte? Byte_Zero_Null { get; set; }
        public sbyte Sbyte_D5 { get; set; }
        public sbyte? Sbyte_D5_Null { get; set; }
        public sbyte Sbyte_N0 { get; set; }
        public sbyte? Sbyte_N0_Null { get; set; }
        public sbyte Sbyte_Zero { get; set; }
        public sbyte? Sbyte_Zero_Null { get; set; }
        public ushort Ushort_D5 { get; set; }
        public ushort? Ushort_D5_Null { get; set; }
        public ushort Ushort_N0 { get; set; }
        public ushort? Ushort_N0_Null { get; set; }
        public ushort Ushort_Zero { get; set; }
        public ushort? Ushort_Zero_Null { get; set; }
    }
    private static EntityMetadata Metadata() => new()
    {
        TableName = "Items",
        Properties = new[]
        {
            new PropertyMetadata { PropertyName = "Id", AttributeName = "pk", PropertyType = typeof(string), SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Short_D5", AttributeName = "short_d5", PropertyType = typeof(short), Format = "D5", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Short_D5_Null", AttributeName = "short_d5_null", PropertyType = typeof(short?), Format = "D5", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Short_N0", AttributeName = "short_n0", PropertyType = typeof(short), Format = "N0", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Short_N0_Null", AttributeName = "short_n0_null", PropertyType = typeof(short?), Format = "N0", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Short_Zero", AttributeName = "short_zero", PropertyType = typeof(short), Format = "0", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Short_Zero_Null", AttributeName = "short_zero_null", PropertyType = typeof(short?), Format = "0", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Byte_D5", AttributeName = "byte_d5", PropertyType = typeof(byte), Format = "D5", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Byte_D5_Null", AttributeName = "byte_d5_null", PropertyType = typeof(byte?), Format = "D5", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Byte_N0", AttributeName = "byte_n0", PropertyType = typeof(byte), Format = "N0", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Byte_N0_Null", AttributeName = "byte_n0_null", PropertyType = typeof(byte?), Format = "N0", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Byte_Zero", AttributeName = "byte_zero", PropertyType = typeof(byte), Format = "0", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Byte_Zero_Null", AttributeName = "byte_zero_null", PropertyType = typeof(byte?), Format = "0", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Sbyte_D5", AttributeName = "sbyte_d5", PropertyType = typeof(sbyte), Format = "D5", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Sbyte_D5_Null", AttributeName = "sbyte_d5_null", PropertyType = typeof(sbyte?), Format = "D5", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Sbyte_N0", AttributeName = "sbyte_n0", PropertyType = typeof(sbyte), Format = "N0", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Sbyte_N0_Null", AttributeName = "sbyte_n0_null", PropertyType = typeof(sbyte?), Format = "N0", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Sbyte_Zero", AttributeName = "sbyte_zero", PropertyType = typeof(sbyte), Format = "0", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Sbyte_Zero_Null", AttributeName = "sbyte_zero_null", PropertyType = typeof(sbyte?), Format = "0", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Ushort_D5", AttributeName = "ushort_d5", PropertyType = typeof(ushort), Format = "D5", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Ushort_D5_Null", AttributeName = "ushort_d5_null", PropertyType = typeof(ushort?), Format = "D5", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Ushort_N0", AttributeName = "ushort_n0", PropertyType = typeof(ushort), Format = "N0", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Ushort_N0_Null", AttributeName = "ushort_n0_null", PropertyType = typeof(ushort?), Format = "N0", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Ushort_Zero", AttributeName = "ushort_zero", PropertyType = typeof(ushort), Format = "0", SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Ushort_Zero_Null", AttributeName = "ushort_zero_null", PropertyType = typeof(ushort?), Format = "0", SupportedOperations = null! },
        }
    };
    private static string Show(Amazon.DynamoDBv2.Model.AttributeValue value) =>
        value.S != null ? "S:" + value.S
        : value.N != null ? "N:" + value.N
        : value.NULL == true ? "NULL"
        : "?";
    private static void Check(List<string> failures, Expression<Func<Item, bool>> lambda, string expectedOperator, params string[] expected)
    {
        try
        {
            var context = new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), Metadata(), ExpressionValidationMode.None);
            var text = new ExpressionTranslator().Translate(lambda, context);
            var values = context.AttributeValues.AttributeValues.Values.Select(Show).ToArray();
            if (!values.SequenceEqual(expected) || !text.Contains(" " + expectedOperator + " "))
            {
                failures.Add($"{lambda}: sent [{string.Join(", ", values)}] as '{text}', expected [{string.Join(", ", expected)}] with {expectedOperator}");
            }
        }
        catch (Exception exception)
        {
            failures.Add($"{lambda}: {exception.GetType().Name}: {exception.Message}");
        }
    }
    private static void CheckThrows(List<string> failures, Expression<Func<Item, bool>> lambda, string property, string format)
    {
        var failure = Record.Exception(() => new ExpressionTranslator().Translate(lambda, new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), Metadata(), ExpressionValidationMode.None)));
        if (failure is not UnsupportedExpressionException || !failure.Message.Contains($"'{property}'") || !failure.Message.Contains($"'{format}'"))
        {
            failures.Add($"{lambda}: expected UnsupportedExpressionException naming '{property}' and '{format}', got {failure?.GetType().Name ?? "no exception"}: {failure?.Message}");
        }
    }

    private static short GetShort() => 7;
    private static byte GetByte() => 7;
    private static sbyte GetSbyte() => 7;
    private static ushort GetUshort() => 7;
    private static int GetInt() => 7;
    /// <summary>The supported <c>Between</c> overload of a nullable property (<c>T? value, T low, T high</c>), with bounds of the property type.</summary>
    [Fact]
    public void NullableProperties_EveryFormat_Between_IsTheFormattedText()
    {
        var failures = new List<string>();
        short lowShort = 1, highShort = 9;
        byte lowByte = 1, highByte = 9;
        sbyte lowSbyte = 1, highSbyte = 9;
        ushort lowUshort = 1, highUshort = 9;
        Check(failures, x => x.Short_D5_Null.Between((short)1, (short)9), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => x.Short_D5_Null.Between(lowShort, highShort), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => x.Short_N0_Null.Between((short)1, (short)9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => x.Short_N0_Null.Between(lowShort, highShort), "BETWEEN", "S:1", "S:9");
        Check(failures, x => x.Short_Zero_Null.Between((short)1, (short)9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => x.Short_Zero_Null.Between(lowShort, highShort), "BETWEEN", "S:1", "S:9");
        Check(failures, x => x.Byte_D5_Null.Between((byte)1, (byte)9), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => x.Byte_D5_Null.Between(lowByte, highByte), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => x.Byte_N0_Null.Between((byte)1, (byte)9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => x.Byte_N0_Null.Between(lowByte, highByte), "BETWEEN", "S:1", "S:9");
        Check(failures, x => x.Byte_Zero_Null.Between((byte)1, (byte)9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => x.Byte_Zero_Null.Between(lowByte, highByte), "BETWEEN", "S:1", "S:9");
        Check(failures, x => x.Sbyte_D5_Null.Between((sbyte)1, (sbyte)9), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => x.Sbyte_D5_Null.Between(lowSbyte, highSbyte), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => x.Sbyte_N0_Null.Between((sbyte)1, (sbyte)9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => x.Sbyte_N0_Null.Between(lowSbyte, highSbyte), "BETWEEN", "S:1", "S:9");
        Check(failures, x => x.Sbyte_Zero_Null.Between((sbyte)1, (sbyte)9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => x.Sbyte_Zero_Null.Between(lowSbyte, highSbyte), "BETWEEN", "S:1", "S:9");
        Check(failures, x => x.Ushort_D5_Null.Between((ushort)1, (ushort)9), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => x.Ushort_D5_Null.Between(lowUshort, highUshort), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => x.Ushort_N0_Null.Between((ushort)1, (ushort)9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => x.Ushort_N0_Null.Between(lowUshort, highUshort), "BETWEEN", "S:1", "S:9");
        Check(failures, x => x.Ushort_Zero_Null.Between((ushort)1, (ushort)9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => x.Ushort_Zero_Null.Between(lowUshort, highUshort), "BETWEEN", "S:1", "S:9");
        failures.Should().BeEmpty(string.Join(Environment.NewLine, failures));
    }
    [Fact]
    public void ShortProperties_EveryFormat_NullableAndNot_EveryOperatorAndValueShape_AreTheFormattedText()
    {
        var failures = new List<string>();
        short v = 7;
        short? vMaybe = 7;
        short? vNone = null;
        int n = 7;
        int? nMaybe = 7;
        var flag = n > 0;
        Check(failures, x => x.Short_D5 == v, "=", "S:00007");
        Check(failures, x => x.Short_D5 != v, "<>", "S:00007");
        Check(failures, x => x.Short_D5 < v, "<", "S:00007");
        Check(failures, x => x.Short_D5 <= v, "<=", "S:00007");
        Check(failures, x => x.Short_D5 > v, ">", "S:00007");
        Check(failures, x => x.Short_D5 >= v, ">=", "S:00007");
        Check(failures, x => v == x.Short_D5, "=", "S:00007");
        Check(failures, x => x.Short_D5 == 7, "=", "S:00007");
        Check(failures, x => 7 < x.Short_D5, "<", "S:00007");
        Check(failures, x => x.Short_D5 == (short)7, "=", "S:00007");
        Check(failures, x => x.Short_D5 >= n, ">=", "S:00007");
        Check(failures, x => x.Short_D5 == nMaybe, "=", "S:00007");
        Check(failures, x => x.Short_D5 == GetShort(), "=", "S:00007");
        Check(failures, x => x.Short_D5 != GetInt(), "<>", "S:00007");
        Check(failures, x => x.Short_D5 == (flag ? n : 0), "=", "S:00007");
        Check(failures, x => x.Short_D5 == vMaybe, "=", "S:00007");
        Check(failures, x => vMaybe == x.Short_D5, "=", "S:00007");
        Check(failures, x => x.Short_D5 == vNone, "=", "NULL");
        Check(failures, x => x.Short_D5.Between((short)1, (short)9), "BETWEEN", "S:00001", "S:00009");
        CheckThrows(failures, x => x.Short_D5.CompareTo(v) >= 0, "Short_D5", "D5");
        Check(failures, x => x.Short_D5_Null == v, "=", "S:00007");
        Check(failures, x => x.Short_D5_Null != v, "<>", "S:00007");
        Check(failures, x => x.Short_D5_Null < v, "<", "S:00007");
        Check(failures, x => x.Short_D5_Null <= v, "<=", "S:00007");
        Check(failures, x => x.Short_D5_Null > v, ">", "S:00007");
        Check(failures, x => x.Short_D5_Null >= v, ">=", "S:00007");
        Check(failures, x => v == x.Short_D5_Null, "=", "S:00007");
        Check(failures, x => x.Short_D5_Null == 7, "=", "S:00007");
        Check(failures, x => 7 < x.Short_D5_Null, "<", "S:00007");
        Check(failures, x => x.Short_D5_Null == (short)7, "=", "S:00007");
        Check(failures, x => x.Short_D5_Null >= n, ">=", "S:00007");
        Check(failures, x => x.Short_D5_Null == nMaybe, "=", "S:00007");
        Check(failures, x => x.Short_D5_Null == GetShort(), "=", "S:00007");
        Check(failures, x => x.Short_D5_Null != GetInt(), "<>", "S:00007");
        Check(failures, x => x.Short_D5_Null == (flag ? n : 0), "=", "S:00007");
        Check(failures, x => x.Short_D5_Null == vMaybe, "=", "S:00007");
        Check(failures, x => vMaybe == x.Short_D5_Null, "=", "S:00007");
        Check(failures, x => x.Short_D5_Null == vNone, "=", "NULL");
        Check(failures, x => x.Short_N0 == v, "=", "S:7");
        Check(failures, x => x.Short_N0 != v, "<>", "S:7");
        Check(failures, x => x.Short_N0 < v, "<", "S:7");
        Check(failures, x => x.Short_N0 <= v, "<=", "S:7");
        Check(failures, x => x.Short_N0 > v, ">", "S:7");
        Check(failures, x => x.Short_N0 >= v, ">=", "S:7");
        Check(failures, x => v == x.Short_N0, "=", "S:7");
        Check(failures, x => x.Short_N0 == 7, "=", "S:7");
        Check(failures, x => 7 < x.Short_N0, "<", "S:7");
        Check(failures, x => x.Short_N0 == (short)7, "=", "S:7");
        Check(failures, x => x.Short_N0 >= n, ">=", "S:7");
        Check(failures, x => x.Short_N0 == nMaybe, "=", "S:7");
        Check(failures, x => x.Short_N0 == GetShort(), "=", "S:7");
        Check(failures, x => x.Short_N0 != GetInt(), "<>", "S:7");
        Check(failures, x => x.Short_N0 == (flag ? n : 0), "=", "S:7");
        Check(failures, x => x.Short_N0 == vMaybe, "=", "S:7");
        Check(failures, x => vMaybe == x.Short_N0, "=", "S:7");
        Check(failures, x => x.Short_N0 == vNone, "=", "NULL");
        Check(failures, x => x.Short_N0.Between((short)1, (short)9), "BETWEEN", "S:1", "S:9");
        CheckThrows(failures, x => x.Short_N0.CompareTo(v) >= 0, "Short_N0", "N0");
        Check(failures, x => x.Short_N0_Null == v, "=", "S:7");
        Check(failures, x => x.Short_N0_Null != v, "<>", "S:7");
        Check(failures, x => x.Short_N0_Null < v, "<", "S:7");
        Check(failures, x => x.Short_N0_Null <= v, "<=", "S:7");
        Check(failures, x => x.Short_N0_Null > v, ">", "S:7");
        Check(failures, x => x.Short_N0_Null >= v, ">=", "S:7");
        Check(failures, x => v == x.Short_N0_Null, "=", "S:7");
        Check(failures, x => x.Short_N0_Null == 7, "=", "S:7");
        Check(failures, x => 7 < x.Short_N0_Null, "<", "S:7");
        Check(failures, x => x.Short_N0_Null == (short)7, "=", "S:7");
        Check(failures, x => x.Short_N0_Null >= n, ">=", "S:7");
        Check(failures, x => x.Short_N0_Null == nMaybe, "=", "S:7");
        Check(failures, x => x.Short_N0_Null == GetShort(), "=", "S:7");
        Check(failures, x => x.Short_N0_Null != GetInt(), "<>", "S:7");
        Check(failures, x => x.Short_N0_Null == (flag ? n : 0), "=", "S:7");
        Check(failures, x => x.Short_N0_Null == vMaybe, "=", "S:7");
        Check(failures, x => vMaybe == x.Short_N0_Null, "=", "S:7");
        Check(failures, x => x.Short_N0_Null == vNone, "=", "NULL");
        Check(failures, x => x.Short_Zero == v, "=", "S:7");
        Check(failures, x => x.Short_Zero != v, "<>", "S:7");
        Check(failures, x => x.Short_Zero < v, "<", "S:7");
        Check(failures, x => x.Short_Zero <= v, "<=", "S:7");
        Check(failures, x => x.Short_Zero > v, ">", "S:7");
        Check(failures, x => x.Short_Zero >= v, ">=", "S:7");
        Check(failures, x => v == x.Short_Zero, "=", "S:7");
        Check(failures, x => x.Short_Zero == 7, "=", "S:7");
        Check(failures, x => 7 < x.Short_Zero, "<", "S:7");
        Check(failures, x => x.Short_Zero == (short)7, "=", "S:7");
        Check(failures, x => x.Short_Zero >= n, ">=", "S:7");
        Check(failures, x => x.Short_Zero == nMaybe, "=", "S:7");
        Check(failures, x => x.Short_Zero == GetShort(), "=", "S:7");
        Check(failures, x => x.Short_Zero != GetInt(), "<>", "S:7");
        Check(failures, x => x.Short_Zero == (flag ? n : 0), "=", "S:7");
        Check(failures, x => x.Short_Zero == vMaybe, "=", "S:7");
        Check(failures, x => vMaybe == x.Short_Zero, "=", "S:7");
        Check(failures, x => x.Short_Zero == vNone, "=", "NULL");
        Check(failures, x => x.Short_Zero.Between((short)1, (short)9), "BETWEEN", "S:1", "S:9");
        CheckThrows(failures, x => x.Short_Zero.CompareTo(v) >= 0, "Short_Zero", "0");
        Check(failures, x => x.Short_Zero_Null == v, "=", "S:7");
        Check(failures, x => x.Short_Zero_Null != v, "<>", "S:7");
        Check(failures, x => x.Short_Zero_Null < v, "<", "S:7");
        Check(failures, x => x.Short_Zero_Null <= v, "<=", "S:7");
        Check(failures, x => x.Short_Zero_Null > v, ">", "S:7");
        Check(failures, x => x.Short_Zero_Null >= v, ">=", "S:7");
        Check(failures, x => v == x.Short_Zero_Null, "=", "S:7");
        Check(failures, x => x.Short_Zero_Null == 7, "=", "S:7");
        Check(failures, x => 7 < x.Short_Zero_Null, "<", "S:7");
        Check(failures, x => x.Short_Zero_Null == (short)7, "=", "S:7");
        Check(failures, x => x.Short_Zero_Null >= n, ">=", "S:7");
        Check(failures, x => x.Short_Zero_Null == nMaybe, "=", "S:7");
        Check(failures, x => x.Short_Zero_Null == GetShort(), "=", "S:7");
        Check(failures, x => x.Short_Zero_Null != GetInt(), "<>", "S:7");
        Check(failures, x => x.Short_Zero_Null == (flag ? n : 0), "=", "S:7");
        Check(failures, x => x.Short_Zero_Null == vMaybe, "=", "S:7");
        Check(failures, x => vMaybe == x.Short_Zero_Null, "=", "S:7");
        Check(failures, x => x.Short_Zero_Null == vNone, "=", "NULL");
        failures.Should().BeEmpty();
    }
    [Fact]
    public void ByteProperties_EveryFormat_NullableAndNot_EveryOperatorAndValueShape_AreTheFormattedText()
    {
        var failures = new List<string>();
        byte v = 7;
        byte? vMaybe = 7;
        byte? vNone = null;
        int n = 7;
        int? nMaybe = 7;
        var flag = n > 0;
        Check(failures, x => x.Byte_D5 == v, "=", "S:00007");
        Check(failures, x => x.Byte_D5 != v, "<>", "S:00007");
        Check(failures, x => x.Byte_D5 < v, "<", "S:00007");
        Check(failures, x => x.Byte_D5 <= v, "<=", "S:00007");
        Check(failures, x => x.Byte_D5 > v, ">", "S:00007");
        Check(failures, x => x.Byte_D5 >= v, ">=", "S:00007");
        Check(failures, x => v == x.Byte_D5, "=", "S:00007");
        Check(failures, x => x.Byte_D5 == 7, "=", "S:00007");
        Check(failures, x => 7 < x.Byte_D5, "<", "S:00007");
        Check(failures, x => x.Byte_D5 == (byte)7, "=", "S:00007");
        Check(failures, x => x.Byte_D5 >= n, ">=", "S:00007");
        Check(failures, x => x.Byte_D5 == nMaybe, "=", "S:00007");
        Check(failures, x => x.Byte_D5 == GetByte(), "=", "S:00007");
        Check(failures, x => x.Byte_D5 != GetInt(), "<>", "S:00007");
        Check(failures, x => x.Byte_D5 == (flag ? n : 0), "=", "S:00007");
        Check(failures, x => x.Byte_D5 == vMaybe, "=", "S:00007");
        Check(failures, x => vMaybe == x.Byte_D5, "=", "S:00007");
        Check(failures, x => x.Byte_D5 == vNone, "=", "NULL");
        Check(failures, x => x.Byte_D5.Between((byte)1, (byte)9), "BETWEEN", "S:00001", "S:00009");
        CheckThrows(failures, x => x.Byte_D5.CompareTo(v) >= 0, "Byte_D5", "D5");
        Check(failures, x => x.Byte_D5_Null == v, "=", "S:00007");
        Check(failures, x => x.Byte_D5_Null != v, "<>", "S:00007");
        Check(failures, x => x.Byte_D5_Null < v, "<", "S:00007");
        Check(failures, x => x.Byte_D5_Null <= v, "<=", "S:00007");
        Check(failures, x => x.Byte_D5_Null > v, ">", "S:00007");
        Check(failures, x => x.Byte_D5_Null >= v, ">=", "S:00007");
        Check(failures, x => v == x.Byte_D5_Null, "=", "S:00007");
        Check(failures, x => x.Byte_D5_Null == 7, "=", "S:00007");
        Check(failures, x => 7 < x.Byte_D5_Null, "<", "S:00007");
        Check(failures, x => x.Byte_D5_Null == (byte)7, "=", "S:00007");
        Check(failures, x => x.Byte_D5_Null >= n, ">=", "S:00007");
        Check(failures, x => x.Byte_D5_Null == nMaybe, "=", "S:00007");
        Check(failures, x => x.Byte_D5_Null == GetByte(), "=", "S:00007");
        Check(failures, x => x.Byte_D5_Null != GetInt(), "<>", "S:00007");
        Check(failures, x => x.Byte_D5_Null == (flag ? n : 0), "=", "S:00007");
        Check(failures, x => x.Byte_D5_Null == vMaybe, "=", "S:00007");
        Check(failures, x => vMaybe == x.Byte_D5_Null, "=", "S:00007");
        Check(failures, x => x.Byte_D5_Null == vNone, "=", "NULL");
        Check(failures, x => x.Byte_N0 == v, "=", "S:7");
        Check(failures, x => x.Byte_N0 != v, "<>", "S:7");
        Check(failures, x => x.Byte_N0 < v, "<", "S:7");
        Check(failures, x => x.Byte_N0 <= v, "<=", "S:7");
        Check(failures, x => x.Byte_N0 > v, ">", "S:7");
        Check(failures, x => x.Byte_N0 >= v, ">=", "S:7");
        Check(failures, x => v == x.Byte_N0, "=", "S:7");
        Check(failures, x => x.Byte_N0 == 7, "=", "S:7");
        Check(failures, x => 7 < x.Byte_N0, "<", "S:7");
        Check(failures, x => x.Byte_N0 == (byte)7, "=", "S:7");
        Check(failures, x => x.Byte_N0 >= n, ">=", "S:7");
        Check(failures, x => x.Byte_N0 == nMaybe, "=", "S:7");
        Check(failures, x => x.Byte_N0 == GetByte(), "=", "S:7");
        Check(failures, x => x.Byte_N0 != GetInt(), "<>", "S:7");
        Check(failures, x => x.Byte_N0 == (flag ? n : 0), "=", "S:7");
        Check(failures, x => x.Byte_N0 == vMaybe, "=", "S:7");
        Check(failures, x => vMaybe == x.Byte_N0, "=", "S:7");
        Check(failures, x => x.Byte_N0 == vNone, "=", "NULL");
        Check(failures, x => x.Byte_N0.Between((byte)1, (byte)9), "BETWEEN", "S:1", "S:9");
        CheckThrows(failures, x => x.Byte_N0.CompareTo(v) >= 0, "Byte_N0", "N0");
        Check(failures, x => x.Byte_N0_Null == v, "=", "S:7");
        Check(failures, x => x.Byte_N0_Null != v, "<>", "S:7");
        Check(failures, x => x.Byte_N0_Null < v, "<", "S:7");
        Check(failures, x => x.Byte_N0_Null <= v, "<=", "S:7");
        Check(failures, x => x.Byte_N0_Null > v, ">", "S:7");
        Check(failures, x => x.Byte_N0_Null >= v, ">=", "S:7");
        Check(failures, x => v == x.Byte_N0_Null, "=", "S:7");
        Check(failures, x => x.Byte_N0_Null == 7, "=", "S:7");
        Check(failures, x => 7 < x.Byte_N0_Null, "<", "S:7");
        Check(failures, x => x.Byte_N0_Null == (byte)7, "=", "S:7");
        Check(failures, x => x.Byte_N0_Null >= n, ">=", "S:7");
        Check(failures, x => x.Byte_N0_Null == nMaybe, "=", "S:7");
        Check(failures, x => x.Byte_N0_Null == GetByte(), "=", "S:7");
        Check(failures, x => x.Byte_N0_Null != GetInt(), "<>", "S:7");
        Check(failures, x => x.Byte_N0_Null == (flag ? n : 0), "=", "S:7");
        Check(failures, x => x.Byte_N0_Null == vMaybe, "=", "S:7");
        Check(failures, x => vMaybe == x.Byte_N0_Null, "=", "S:7");
        Check(failures, x => x.Byte_N0_Null == vNone, "=", "NULL");
        Check(failures, x => x.Byte_Zero == v, "=", "S:7");
        Check(failures, x => x.Byte_Zero != v, "<>", "S:7");
        Check(failures, x => x.Byte_Zero < v, "<", "S:7");
        Check(failures, x => x.Byte_Zero <= v, "<=", "S:7");
        Check(failures, x => x.Byte_Zero > v, ">", "S:7");
        Check(failures, x => x.Byte_Zero >= v, ">=", "S:7");
        Check(failures, x => v == x.Byte_Zero, "=", "S:7");
        Check(failures, x => x.Byte_Zero == 7, "=", "S:7");
        Check(failures, x => 7 < x.Byte_Zero, "<", "S:7");
        Check(failures, x => x.Byte_Zero == (byte)7, "=", "S:7");
        Check(failures, x => x.Byte_Zero >= n, ">=", "S:7");
        Check(failures, x => x.Byte_Zero == nMaybe, "=", "S:7");
        Check(failures, x => x.Byte_Zero == GetByte(), "=", "S:7");
        Check(failures, x => x.Byte_Zero != GetInt(), "<>", "S:7");
        Check(failures, x => x.Byte_Zero == (flag ? n : 0), "=", "S:7");
        Check(failures, x => x.Byte_Zero == vMaybe, "=", "S:7");
        Check(failures, x => vMaybe == x.Byte_Zero, "=", "S:7");
        Check(failures, x => x.Byte_Zero == vNone, "=", "NULL");
        Check(failures, x => x.Byte_Zero.Between((byte)1, (byte)9), "BETWEEN", "S:1", "S:9");
        CheckThrows(failures, x => x.Byte_Zero.CompareTo(v) >= 0, "Byte_Zero", "0");
        Check(failures, x => x.Byte_Zero_Null == v, "=", "S:7");
        Check(failures, x => x.Byte_Zero_Null != v, "<>", "S:7");
        Check(failures, x => x.Byte_Zero_Null < v, "<", "S:7");
        Check(failures, x => x.Byte_Zero_Null <= v, "<=", "S:7");
        Check(failures, x => x.Byte_Zero_Null > v, ">", "S:7");
        Check(failures, x => x.Byte_Zero_Null >= v, ">=", "S:7");
        Check(failures, x => v == x.Byte_Zero_Null, "=", "S:7");
        Check(failures, x => x.Byte_Zero_Null == 7, "=", "S:7");
        Check(failures, x => 7 < x.Byte_Zero_Null, "<", "S:7");
        Check(failures, x => x.Byte_Zero_Null == (byte)7, "=", "S:7");
        Check(failures, x => x.Byte_Zero_Null >= n, ">=", "S:7");
        Check(failures, x => x.Byte_Zero_Null == nMaybe, "=", "S:7");
        Check(failures, x => x.Byte_Zero_Null == GetByte(), "=", "S:7");
        Check(failures, x => x.Byte_Zero_Null != GetInt(), "<>", "S:7");
        Check(failures, x => x.Byte_Zero_Null == (flag ? n : 0), "=", "S:7");
        Check(failures, x => x.Byte_Zero_Null == vMaybe, "=", "S:7");
        Check(failures, x => vMaybe == x.Byte_Zero_Null, "=", "S:7");
        Check(failures, x => x.Byte_Zero_Null == vNone, "=", "NULL");
        failures.Should().BeEmpty();
    }
    [Fact]
    public void SbyteProperties_EveryFormat_NullableAndNot_EveryOperatorAndValueShape_AreTheFormattedText()
    {
        var failures = new List<string>();
        sbyte v = 7;
        sbyte? vMaybe = 7;
        sbyte? vNone = null;
        int n = 7;
        int? nMaybe = 7;
        var flag = n > 0;
        Check(failures, x => x.Sbyte_D5 == v, "=", "S:00007");
        Check(failures, x => x.Sbyte_D5 != v, "<>", "S:00007");
        Check(failures, x => x.Sbyte_D5 < v, "<", "S:00007");
        Check(failures, x => x.Sbyte_D5 <= v, "<=", "S:00007");
        Check(failures, x => x.Sbyte_D5 > v, ">", "S:00007");
        Check(failures, x => x.Sbyte_D5 >= v, ">=", "S:00007");
        Check(failures, x => v == x.Sbyte_D5, "=", "S:00007");
        Check(failures, x => x.Sbyte_D5 == 7, "=", "S:00007");
        Check(failures, x => 7 < x.Sbyte_D5, "<", "S:00007");
        Check(failures, x => x.Sbyte_D5 == (sbyte)7, "=", "S:00007");
        Check(failures, x => x.Sbyte_D5 >= n, ">=", "S:00007");
        Check(failures, x => x.Sbyte_D5 == nMaybe, "=", "S:00007");
        Check(failures, x => x.Sbyte_D5 == GetSbyte(), "=", "S:00007");
        Check(failures, x => x.Sbyte_D5 != GetInt(), "<>", "S:00007");
        Check(failures, x => x.Sbyte_D5 == (flag ? n : 0), "=", "S:00007");
        Check(failures, x => x.Sbyte_D5 == vMaybe, "=", "S:00007");
        Check(failures, x => vMaybe == x.Sbyte_D5, "=", "S:00007");
        Check(failures, x => x.Sbyte_D5 == vNone, "=", "NULL");
        Check(failures, x => x.Sbyte_D5.Between((sbyte)1, (sbyte)9), "BETWEEN", "S:00001", "S:00009");
        CheckThrows(failures, x => x.Sbyte_D5.CompareTo(v) >= 0, "Sbyte_D5", "D5");
        Check(failures, x => x.Sbyte_D5_Null == v, "=", "S:00007");
        Check(failures, x => x.Sbyte_D5_Null != v, "<>", "S:00007");
        Check(failures, x => x.Sbyte_D5_Null < v, "<", "S:00007");
        Check(failures, x => x.Sbyte_D5_Null <= v, "<=", "S:00007");
        Check(failures, x => x.Sbyte_D5_Null > v, ">", "S:00007");
        Check(failures, x => x.Sbyte_D5_Null >= v, ">=", "S:00007");
        Check(failures, x => v == x.Sbyte_D5_Null, "=", "S:00007");
        Check(failures, x => x.Sbyte_D5_Null == 7, "=", "S:00007");
        Check(failures, x => 7 < x.Sbyte_D5_Null, "<", "S:00007");
        Check(failures, x => x.Sbyte_D5_Null == (sbyte)7, "=", "S:00007");
        Check(failures, x => x.Sbyte_D5_Null >= n, ">=", "S:00007");
        Check(failures, x => x.Sbyte_D5_Null == nMaybe, "=", "S:00007");
        Check(failures, x => x.Sbyte_D5_Null == GetSbyte(), "=", "S:00007");
        Check(failures, x => x.Sbyte_D5_Null != GetInt(), "<>", "S:00007");
        Check(failures, x => x.Sbyte_D5_Null == (flag ? n : 0), "=", "S:00007");
        Check(failures, x => x.Sbyte_D5_Null == vMaybe, "=", "S:00007");
        Check(failures, x => vMaybe == x.Sbyte_D5_Null, "=", "S:00007");
        Check(failures, x => x.Sbyte_D5_Null == vNone, "=", "NULL");
        Check(failures, x => x.Sbyte_N0 == v, "=", "S:7");
        Check(failures, x => x.Sbyte_N0 != v, "<>", "S:7");
        Check(failures, x => x.Sbyte_N0 < v, "<", "S:7");
        Check(failures, x => x.Sbyte_N0 <= v, "<=", "S:7");
        Check(failures, x => x.Sbyte_N0 > v, ">", "S:7");
        Check(failures, x => x.Sbyte_N0 >= v, ">=", "S:7");
        Check(failures, x => v == x.Sbyte_N0, "=", "S:7");
        Check(failures, x => x.Sbyte_N0 == 7, "=", "S:7");
        Check(failures, x => 7 < x.Sbyte_N0, "<", "S:7");
        Check(failures, x => x.Sbyte_N0 == (sbyte)7, "=", "S:7");
        Check(failures, x => x.Sbyte_N0 >= n, ">=", "S:7");
        Check(failures, x => x.Sbyte_N0 == nMaybe, "=", "S:7");
        Check(failures, x => x.Sbyte_N0 == GetSbyte(), "=", "S:7");
        Check(failures, x => x.Sbyte_N0 != GetInt(), "<>", "S:7");
        Check(failures, x => x.Sbyte_N0 == (flag ? n : 0), "=", "S:7");
        Check(failures, x => x.Sbyte_N0 == vMaybe, "=", "S:7");
        Check(failures, x => vMaybe == x.Sbyte_N0, "=", "S:7");
        Check(failures, x => x.Sbyte_N0 == vNone, "=", "NULL");
        Check(failures, x => x.Sbyte_N0.Between((sbyte)1, (sbyte)9), "BETWEEN", "S:1", "S:9");
        CheckThrows(failures, x => x.Sbyte_N0.CompareTo(v) >= 0, "Sbyte_N0", "N0");
        Check(failures, x => x.Sbyte_N0_Null == v, "=", "S:7");
        Check(failures, x => x.Sbyte_N0_Null != v, "<>", "S:7");
        Check(failures, x => x.Sbyte_N0_Null < v, "<", "S:7");
        Check(failures, x => x.Sbyte_N0_Null <= v, "<=", "S:7");
        Check(failures, x => x.Sbyte_N0_Null > v, ">", "S:7");
        Check(failures, x => x.Sbyte_N0_Null >= v, ">=", "S:7");
        Check(failures, x => v == x.Sbyte_N0_Null, "=", "S:7");
        Check(failures, x => x.Sbyte_N0_Null == 7, "=", "S:7");
        Check(failures, x => 7 < x.Sbyte_N0_Null, "<", "S:7");
        Check(failures, x => x.Sbyte_N0_Null == (sbyte)7, "=", "S:7");
        Check(failures, x => x.Sbyte_N0_Null >= n, ">=", "S:7");
        Check(failures, x => x.Sbyte_N0_Null == nMaybe, "=", "S:7");
        Check(failures, x => x.Sbyte_N0_Null == GetSbyte(), "=", "S:7");
        Check(failures, x => x.Sbyte_N0_Null != GetInt(), "<>", "S:7");
        Check(failures, x => x.Sbyte_N0_Null == (flag ? n : 0), "=", "S:7");
        Check(failures, x => x.Sbyte_N0_Null == vMaybe, "=", "S:7");
        Check(failures, x => vMaybe == x.Sbyte_N0_Null, "=", "S:7");
        Check(failures, x => x.Sbyte_N0_Null == vNone, "=", "NULL");
        Check(failures, x => x.Sbyte_Zero == v, "=", "S:7");
        Check(failures, x => x.Sbyte_Zero != v, "<>", "S:7");
        Check(failures, x => x.Sbyte_Zero < v, "<", "S:7");
        Check(failures, x => x.Sbyte_Zero <= v, "<=", "S:7");
        Check(failures, x => x.Sbyte_Zero > v, ">", "S:7");
        Check(failures, x => x.Sbyte_Zero >= v, ">=", "S:7");
        Check(failures, x => v == x.Sbyte_Zero, "=", "S:7");
        Check(failures, x => x.Sbyte_Zero == 7, "=", "S:7");
        Check(failures, x => 7 < x.Sbyte_Zero, "<", "S:7");
        Check(failures, x => x.Sbyte_Zero == (sbyte)7, "=", "S:7");
        Check(failures, x => x.Sbyte_Zero >= n, ">=", "S:7");
        Check(failures, x => x.Sbyte_Zero == nMaybe, "=", "S:7");
        Check(failures, x => x.Sbyte_Zero == GetSbyte(), "=", "S:7");
        Check(failures, x => x.Sbyte_Zero != GetInt(), "<>", "S:7");
        Check(failures, x => x.Sbyte_Zero == (flag ? n : 0), "=", "S:7");
        Check(failures, x => x.Sbyte_Zero == vMaybe, "=", "S:7");
        Check(failures, x => vMaybe == x.Sbyte_Zero, "=", "S:7");
        Check(failures, x => x.Sbyte_Zero == vNone, "=", "NULL");
        Check(failures, x => x.Sbyte_Zero.Between((sbyte)1, (sbyte)9), "BETWEEN", "S:1", "S:9");
        CheckThrows(failures, x => x.Sbyte_Zero.CompareTo(v) >= 0, "Sbyte_Zero", "0");
        Check(failures, x => x.Sbyte_Zero_Null == v, "=", "S:7");
        Check(failures, x => x.Sbyte_Zero_Null != v, "<>", "S:7");
        Check(failures, x => x.Sbyte_Zero_Null < v, "<", "S:7");
        Check(failures, x => x.Sbyte_Zero_Null <= v, "<=", "S:7");
        Check(failures, x => x.Sbyte_Zero_Null > v, ">", "S:7");
        Check(failures, x => x.Sbyte_Zero_Null >= v, ">=", "S:7");
        Check(failures, x => v == x.Sbyte_Zero_Null, "=", "S:7");
        Check(failures, x => x.Sbyte_Zero_Null == 7, "=", "S:7");
        Check(failures, x => 7 < x.Sbyte_Zero_Null, "<", "S:7");
        Check(failures, x => x.Sbyte_Zero_Null == (sbyte)7, "=", "S:7");
        Check(failures, x => x.Sbyte_Zero_Null >= n, ">=", "S:7");
        Check(failures, x => x.Sbyte_Zero_Null == nMaybe, "=", "S:7");
        Check(failures, x => x.Sbyte_Zero_Null == GetSbyte(), "=", "S:7");
        Check(failures, x => x.Sbyte_Zero_Null != GetInt(), "<>", "S:7");
        Check(failures, x => x.Sbyte_Zero_Null == (flag ? n : 0), "=", "S:7");
        Check(failures, x => x.Sbyte_Zero_Null == vMaybe, "=", "S:7");
        Check(failures, x => vMaybe == x.Sbyte_Zero_Null, "=", "S:7");
        Check(failures, x => x.Sbyte_Zero_Null == vNone, "=", "NULL");
        failures.Should().BeEmpty();
    }
    [Fact]
    public void UshortProperties_EveryFormat_NullableAndNot_EveryOperatorAndValueShape_AreTheFormattedText()
    {
        var failures = new List<string>();
        ushort v = 7;
        ushort? vMaybe = 7;
        ushort? vNone = null;
        int n = 7;
        int? nMaybe = 7;
        var flag = n > 0;
        Check(failures, x => x.Ushort_D5 == v, "=", "S:00007");
        Check(failures, x => x.Ushort_D5 != v, "<>", "S:00007");
        Check(failures, x => x.Ushort_D5 < v, "<", "S:00007");
        Check(failures, x => x.Ushort_D5 <= v, "<=", "S:00007");
        Check(failures, x => x.Ushort_D5 > v, ">", "S:00007");
        Check(failures, x => x.Ushort_D5 >= v, ">=", "S:00007");
        Check(failures, x => v == x.Ushort_D5, "=", "S:00007");
        Check(failures, x => x.Ushort_D5 == 7, "=", "S:00007");
        Check(failures, x => 7 < x.Ushort_D5, "<", "S:00007");
        Check(failures, x => x.Ushort_D5 == (ushort)7, "=", "S:00007");
        Check(failures, x => x.Ushort_D5 >= n, ">=", "S:00007");
        Check(failures, x => x.Ushort_D5 == nMaybe, "=", "S:00007");
        Check(failures, x => x.Ushort_D5 == GetUshort(), "=", "S:00007");
        Check(failures, x => x.Ushort_D5 != GetInt(), "<>", "S:00007");
        Check(failures, x => x.Ushort_D5 == (flag ? n : 0), "=", "S:00007");
        Check(failures, x => x.Ushort_D5 == vMaybe, "=", "S:00007");
        Check(failures, x => vMaybe == x.Ushort_D5, "=", "S:00007");
        Check(failures, x => x.Ushort_D5 == vNone, "=", "NULL");
        Check(failures, x => x.Ushort_D5.Between((ushort)1, (ushort)9), "BETWEEN", "S:00001", "S:00009");
        CheckThrows(failures, x => x.Ushort_D5.CompareTo(v) >= 0, "Ushort_D5", "D5");
        Check(failures, x => x.Ushort_D5_Null == v, "=", "S:00007");
        Check(failures, x => x.Ushort_D5_Null != v, "<>", "S:00007");
        Check(failures, x => x.Ushort_D5_Null < v, "<", "S:00007");
        Check(failures, x => x.Ushort_D5_Null <= v, "<=", "S:00007");
        Check(failures, x => x.Ushort_D5_Null > v, ">", "S:00007");
        Check(failures, x => x.Ushort_D5_Null >= v, ">=", "S:00007");
        Check(failures, x => v == x.Ushort_D5_Null, "=", "S:00007");
        Check(failures, x => x.Ushort_D5_Null == 7, "=", "S:00007");
        Check(failures, x => 7 < x.Ushort_D5_Null, "<", "S:00007");
        Check(failures, x => x.Ushort_D5_Null == (ushort)7, "=", "S:00007");
        Check(failures, x => x.Ushort_D5_Null >= n, ">=", "S:00007");
        Check(failures, x => x.Ushort_D5_Null == nMaybe, "=", "S:00007");
        Check(failures, x => x.Ushort_D5_Null == GetUshort(), "=", "S:00007");
        Check(failures, x => x.Ushort_D5_Null != GetInt(), "<>", "S:00007");
        Check(failures, x => x.Ushort_D5_Null == (flag ? n : 0), "=", "S:00007");
        Check(failures, x => x.Ushort_D5_Null == vMaybe, "=", "S:00007");
        Check(failures, x => vMaybe == x.Ushort_D5_Null, "=", "S:00007");
        Check(failures, x => x.Ushort_D5_Null == vNone, "=", "NULL");
        Check(failures, x => x.Ushort_N0 == v, "=", "S:7");
        Check(failures, x => x.Ushort_N0 != v, "<>", "S:7");
        Check(failures, x => x.Ushort_N0 < v, "<", "S:7");
        Check(failures, x => x.Ushort_N0 <= v, "<=", "S:7");
        Check(failures, x => x.Ushort_N0 > v, ">", "S:7");
        Check(failures, x => x.Ushort_N0 >= v, ">=", "S:7");
        Check(failures, x => v == x.Ushort_N0, "=", "S:7");
        Check(failures, x => x.Ushort_N0 == 7, "=", "S:7");
        Check(failures, x => 7 < x.Ushort_N0, "<", "S:7");
        Check(failures, x => x.Ushort_N0 == (ushort)7, "=", "S:7");
        Check(failures, x => x.Ushort_N0 >= n, ">=", "S:7");
        Check(failures, x => x.Ushort_N0 == nMaybe, "=", "S:7");
        Check(failures, x => x.Ushort_N0 == GetUshort(), "=", "S:7");
        Check(failures, x => x.Ushort_N0 != GetInt(), "<>", "S:7");
        Check(failures, x => x.Ushort_N0 == (flag ? n : 0), "=", "S:7");
        Check(failures, x => x.Ushort_N0 == vMaybe, "=", "S:7");
        Check(failures, x => vMaybe == x.Ushort_N0, "=", "S:7");
        Check(failures, x => x.Ushort_N0 == vNone, "=", "NULL");
        Check(failures, x => x.Ushort_N0.Between((ushort)1, (ushort)9), "BETWEEN", "S:1", "S:9");
        CheckThrows(failures, x => x.Ushort_N0.CompareTo(v) >= 0, "Ushort_N0", "N0");
        Check(failures, x => x.Ushort_N0_Null == v, "=", "S:7");
        Check(failures, x => x.Ushort_N0_Null != v, "<>", "S:7");
        Check(failures, x => x.Ushort_N0_Null < v, "<", "S:7");
        Check(failures, x => x.Ushort_N0_Null <= v, "<=", "S:7");
        Check(failures, x => x.Ushort_N0_Null > v, ">", "S:7");
        Check(failures, x => x.Ushort_N0_Null >= v, ">=", "S:7");
        Check(failures, x => v == x.Ushort_N0_Null, "=", "S:7");
        Check(failures, x => x.Ushort_N0_Null == 7, "=", "S:7");
        Check(failures, x => 7 < x.Ushort_N0_Null, "<", "S:7");
        Check(failures, x => x.Ushort_N0_Null == (ushort)7, "=", "S:7");
        Check(failures, x => x.Ushort_N0_Null >= n, ">=", "S:7");
        Check(failures, x => x.Ushort_N0_Null == nMaybe, "=", "S:7");
        Check(failures, x => x.Ushort_N0_Null == GetUshort(), "=", "S:7");
        Check(failures, x => x.Ushort_N0_Null != GetInt(), "<>", "S:7");
        Check(failures, x => x.Ushort_N0_Null == (flag ? n : 0), "=", "S:7");
        Check(failures, x => x.Ushort_N0_Null == vMaybe, "=", "S:7");
        Check(failures, x => vMaybe == x.Ushort_N0_Null, "=", "S:7");
        Check(failures, x => x.Ushort_N0_Null == vNone, "=", "NULL");
        Check(failures, x => x.Ushort_Zero == v, "=", "S:7");
        Check(failures, x => x.Ushort_Zero != v, "<>", "S:7");
        Check(failures, x => x.Ushort_Zero < v, "<", "S:7");
        Check(failures, x => x.Ushort_Zero <= v, "<=", "S:7");
        Check(failures, x => x.Ushort_Zero > v, ">", "S:7");
        Check(failures, x => x.Ushort_Zero >= v, ">=", "S:7");
        Check(failures, x => v == x.Ushort_Zero, "=", "S:7");
        Check(failures, x => x.Ushort_Zero == 7, "=", "S:7");
        Check(failures, x => 7 < x.Ushort_Zero, "<", "S:7");
        Check(failures, x => x.Ushort_Zero == (ushort)7, "=", "S:7");
        Check(failures, x => x.Ushort_Zero >= n, ">=", "S:7");
        Check(failures, x => x.Ushort_Zero == nMaybe, "=", "S:7");
        Check(failures, x => x.Ushort_Zero == GetUshort(), "=", "S:7");
        Check(failures, x => x.Ushort_Zero != GetInt(), "<>", "S:7");
        Check(failures, x => x.Ushort_Zero == (flag ? n : 0), "=", "S:7");
        Check(failures, x => x.Ushort_Zero == vMaybe, "=", "S:7");
        Check(failures, x => vMaybe == x.Ushort_Zero, "=", "S:7");
        Check(failures, x => x.Ushort_Zero == vNone, "=", "NULL");
        Check(failures, x => x.Ushort_Zero.Between((ushort)1, (ushort)9), "BETWEEN", "S:1", "S:9");
        CheckThrows(failures, x => x.Ushort_Zero.CompareTo(v) >= 0, "Ushort_Zero", "0");
        Check(failures, x => x.Ushort_Zero_Null == v, "=", "S:7");
        Check(failures, x => x.Ushort_Zero_Null != v, "<>", "S:7");
        Check(failures, x => x.Ushort_Zero_Null < v, "<", "S:7");
        Check(failures, x => x.Ushort_Zero_Null <= v, "<=", "S:7");
        Check(failures, x => x.Ushort_Zero_Null > v, ">", "S:7");
        Check(failures, x => x.Ushort_Zero_Null >= v, ">=", "S:7");
        Check(failures, x => v == x.Ushort_Zero_Null, "=", "S:7");
        Check(failures, x => x.Ushort_Zero_Null == 7, "=", "S:7");
        Check(failures, x => 7 < x.Ushort_Zero_Null, "<", "S:7");
        Check(failures, x => x.Ushort_Zero_Null == (ushort)7, "=", "S:7");
        Check(failures, x => x.Ushort_Zero_Null >= n, ">=", "S:7");
        Check(failures, x => x.Ushort_Zero_Null == nMaybe, "=", "S:7");
        Check(failures, x => x.Ushort_Zero_Null == GetUshort(), "=", "S:7");
        Check(failures, x => x.Ushort_Zero_Null != GetInt(), "<>", "S:7");
        Check(failures, x => x.Ushort_Zero_Null == (flag ? n : 0), "=", "S:7");
        Check(failures, x => x.Ushort_Zero_Null == vMaybe, "=", "S:7");
        Check(failures, x => vMaybe == x.Ushort_Zero_Null, "=", "S:7");
        Check(failures, x => x.Ushort_Zero_Null == vNone, "=", "NULL");
        failures.Should().BeEmpty();
    }
}
