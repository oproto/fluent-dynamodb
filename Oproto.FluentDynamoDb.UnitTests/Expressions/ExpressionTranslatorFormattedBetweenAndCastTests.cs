using System.Linq.Expressions;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests;
using EntityMetadata = Oproto.FluentDynamoDb.Metadata.EntityMetadata;
using PropertyMetadata = Oproto.FluentDynamoDb.Metadata.PropertyMetadata;

// The tests compare a property with values outside its type on purpose.
#pragma warning disable CS0652
namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// GitHub issue #436, review follow-up. (1) <c>((int)x.Short).Between(1, 9)</c> arrives as <c>Convert(x.Short, int)</c> (an extension method receiver
/// takes no implicit number conversion, so <c>x.Short.Between(1, 9)</c> does not compile): the property is looked through and both bounds are
/// converted to the property type and formatted, like a comparison operator. (2) A cast on the value side keeps its C# meaning:
/// <c>x.Short == (byte)raw</c> with <c>raw = 257</c> compares with 1, not 257.
/// </summary>
public class ExpressionTranslatorFormattedBetweenAndCastTests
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

    private static int GetInt() => 9;

    // ---- Between with the property cast to int ----

    [Fact]
    public void Between_WithIntBounds_OfEveryFormattedProperty_IsTheFormattedText()
    {
        var failures = new List<string>();
        int low = 1, high = 9;
        Check(failures, x => ((int)x.Short_D5).Between(1, 9), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int)x.Short_D5).Between(low, high), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int)x.Short_D5).Between(1, GetInt()), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int?)x.Short_D5_Null).Between(1, 9), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int?)x.Short_D5_Null).Between(low, high), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int?)x.Short_D5_Null).Between(1, GetInt()), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int)x.Short_N0).Between(1, 9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Short_N0).Between(low, high), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Short_N0).Between(1, GetInt()), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Short_N0_Null).Between(1, 9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Short_N0_Null).Between(low, high), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Short_N0_Null).Between(1, GetInt()), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Short_Zero).Between(1, 9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Short_Zero).Between(low, high), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Short_Zero).Between(1, GetInt()), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Short_Zero_Null).Between(1, 9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Short_Zero_Null).Between(low, high), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Short_Zero_Null).Between(1, GetInt()), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Byte_D5).Between(1, 9), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int)x.Byte_D5).Between(low, high), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int)x.Byte_D5).Between(1, GetInt()), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int?)x.Byte_D5_Null).Between(1, 9), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int?)x.Byte_D5_Null).Between(low, high), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int?)x.Byte_D5_Null).Between(1, GetInt()), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int)x.Byte_N0).Between(1, 9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Byte_N0).Between(low, high), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Byte_N0).Between(1, GetInt()), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Byte_N0_Null).Between(1, 9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Byte_N0_Null).Between(low, high), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Byte_N0_Null).Between(1, GetInt()), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Byte_Zero).Between(1, 9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Byte_Zero).Between(low, high), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Byte_Zero).Between(1, GetInt()), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Byte_Zero_Null).Between(1, 9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Byte_Zero_Null).Between(low, high), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Byte_Zero_Null).Between(1, GetInt()), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Sbyte_D5).Between(1, 9), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int)x.Sbyte_D5).Between(low, high), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int)x.Sbyte_D5).Between(1, GetInt()), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int?)x.Sbyte_D5_Null).Between(1, 9), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int?)x.Sbyte_D5_Null).Between(low, high), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int?)x.Sbyte_D5_Null).Between(1, GetInt()), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int)x.Sbyte_N0).Between(1, 9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Sbyte_N0).Between(low, high), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Sbyte_N0).Between(1, GetInt()), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Sbyte_N0_Null).Between(1, 9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Sbyte_N0_Null).Between(low, high), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Sbyte_N0_Null).Between(1, GetInt()), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Sbyte_Zero).Between(1, 9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Sbyte_Zero).Between(low, high), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Sbyte_Zero).Between(1, GetInt()), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Sbyte_Zero_Null).Between(1, 9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Sbyte_Zero_Null).Between(low, high), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Sbyte_Zero_Null).Between(1, GetInt()), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Ushort_D5).Between(1, 9), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int)x.Ushort_D5).Between(low, high), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int)x.Ushort_D5).Between(1, GetInt()), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int?)x.Ushort_D5_Null).Between(1, 9), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int?)x.Ushort_D5_Null).Between(low, high), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int?)x.Ushort_D5_Null).Between(1, GetInt()), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int)x.Ushort_N0).Between(1, 9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Ushort_N0).Between(low, high), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Ushort_N0).Between(1, GetInt()), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Ushort_N0_Null).Between(1, 9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Ushort_N0_Null).Between(low, high), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Ushort_N0_Null).Between(1, GetInt()), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Ushort_Zero).Between(1, 9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Ushort_Zero).Between(low, high), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int)x.Ushort_Zero).Between(1, GetInt()), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Ushort_Zero_Null).Between(1, 9), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Ushort_Zero_Null).Between(low, high), "BETWEEN", "S:1", "S:9");
        Check(failures, x => ((int?)x.Ushort_Zero_Null).Between(1, GetInt()), "BETWEEN", "S:1", "S:9");
        failures.Should().BeEmpty();
    }

    [Fact]
    public void Between_WithIntBounds_ThatDoNotFitThePropertyType_Throws_AndNamesThePropertyAndTheFormat()
    {
        int tooBig = 70000;
        var cases = new (Expression<Func<Item, bool>> Lambda, string Property, string Format)[]
        {
            (x => ((int)x.Short_D5).Between(1, 70000), "Short_D5", "D5"),
            (x => ((int?)x.Short_N0_Null).Between(tooBig, 80000), "Short_N0_Null", "N0"),
            (x => ((int)x.Byte_D5).Between(1, 256), "Byte_D5", "D5"),
            (x => ((int)x.Byte_Zero).Between(-1, 9), "Byte_Zero", "0"),
            (x => ((int)x.Sbyte_D5).Between(-129, 9), "Sbyte_D5", "D5"),
            (x => ((int?)x.Ushort_N0_Null).Between(1, 65536), "Ushort_N0_Null", "N0"),
        };
        foreach (var (lambda, property, format) in cases)
        {
            var failure = Record.Exception(() => new ExpressionTranslator().Translate(lambda, new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), Metadata(), ExpressionValidationMode.None)));
            failure.Should().BeOfType<ExpressionTranslationException>(lambda.ToString());
            failure!.Message.Should().Contain($"'{property}'").And.Contain($"'{format}'").And.NotContain("70000");
        }
    }

    [Fact]
    public void Between_WithALossyCastOnTheProperty_Throws_AndNamesThePropertyAndTheFormat()
    {
        var failure = Record.Exception(() => new ExpressionTranslator().Translate(
            (Expression<Func<Item, bool>>)(x => ((byte)x.Short_D5).Between((byte)1, (byte)9)),
            new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), Metadata(), ExpressionValidationMode.None)));
        failure.Should().BeOfType<UnsupportedExpressionException>();
        failure!.Message.Should().Contain("'Short_D5'").And.Contain("'D5'");
    }

    // ---- a cast on the value side keeps its C# meaning ----

    [Fact]
    public void ACastOnTheValueSide_IsEvaluatedAsWritten_BeforeTheValueIsConvertedToThePropertyType()
    {
        var failures = new List<string>();
        short raw = 257;       // (byte)raw is 1
        int big = 70000;       // (short)big is 4464, (ushort)big is 4464, (byte)big is 112
        int negative = 200;    // (sbyte)negative is -56
        short? rawMaybe = 257; // (byte?)rawMaybe is 1
        Check(failures, x => x.Short_D5 == (byte)raw, "=", "S:00001");
        Check(failures, x => (byte)raw == x.Short_D5, "=", "S:00001");
        Check(failures, x => x.Short_D5 != (byte)raw, "<>", "S:00001");
        Check(failures, x => x.Short_D5 >= (byte)raw, ">=", "S:00001");
        Check(failures, x => x.Short_N0_Null == (byte)raw, "=", "S:1");
        Check(failures, x => x.Short_N0_Null == (byte?)rawMaybe, "=", "S:1");
        Check(failures, x => x.Byte_D5 == (byte)raw, "=", "S:00001");
        Check(failures, x => x.Byte_D5 == (byte)big, "=", "S:00112");
        Check(failures, x => x.Byte_Zero_Null == (byte)raw, "=", "S:1");
        Check(failures, x => x.Sbyte_D5 == (sbyte)negative, "=", "S:-00056");
        Check(failures, x => x.Sbyte_N0 == (sbyte)negative, "=", "S:-56");
        Check(failures, x => x.Sbyte_Zero_Null == (sbyte)negative, "=", "S:-56");
        Check(failures, x => x.Ushort_D5 == (ushort)big, "=", "S:04464");
        Check(failures, x => x.Ushort_N0_Null == (ushort)big, "=", "S:4,464");
        Check(failures, x => ((int)x.Short_D5).Between((byte)raw, 9), "BETWEEN", "S:00001", "S:00009");
        Check(failures, x => ((int?)x.Short_Zero_Null).Between((byte)raw, (byte)9), "BETWEEN", "S:1", "S:9");
        failures.Should().BeEmpty();
    }
}
