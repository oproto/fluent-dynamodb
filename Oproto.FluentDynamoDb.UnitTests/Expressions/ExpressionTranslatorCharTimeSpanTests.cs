using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Requests;
using System.Globalization;
using System.Linq.Expressions;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// Tests for char and TimeSpan values in ExpressionTranslator (issue #285).
/// A char is compared as a one-character string (the compiler widens it to int in the tree),
/// a TimeSpan is compared as its tick count, a sortable DynamoDB number.
/// </summary>
public class ExpressionTranslatorCharTimeSpanTests
{
    private class TestEntity
    {
        public string Id { get; set; } = string.Empty;
        public char C { get; set; }
        public char? CN { get; set; }
        public TimeSpan Ts { get; set; }
        public TimeSpan? TsN { get; set; }
        public Nested Inner { get; set; } = new();
    }

    private class Nested
    {
        public char Initial { get; set; }
    }

    private class Holder
    {
        public char Letter { get; set; } = 'q';
        public TimeSpan Span { get; set; } = TimeSpan.FromHours(3);
    }

    private ExpressionTranslator CreateTranslator() => new();

    private ExpressionContext CreateContext(EntityMetadata? metadata = null, ExpressionValidationMode mode = ExpressionValidationMode.None)
        => new(new AttributeValueInternal(), new AttributeNameInternal(), metadata, mode);

    private static string Ticks(TimeSpan ts) => ts.Ticks.ToString(CultureInfo.InvariantCulture);

    #region char

    [Fact]
    public void Translate_CharEqualsConstant_ComparesAgainstOneCharacterString()
    {
        var context = CreateContext();
        Expression<Func<TestEntity, bool>> expression = x => x.C == 'z';

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("#attr0 = :p0");
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("z");
        context.AttributeValues.AttributeValues[":p0"].N.Should().BeNull();
    }

    [Fact]
    public void Translate_CharNotEqualsConstant_UsesNotEqualOperator()
    {
        var context = CreateContext();
        Expression<Func<TestEntity, bool>> expression = x => x.C != 'z';

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("#attr0 <> :p0");
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("z");
    }

    [Fact]
    public void Translate_ConstantOnTheLeft_ComparesAgainstOneCharacterString()
    {
        var context = CreateContext();
        Expression<Func<TestEntity, bool>> expression = x => 'z' == x.C;

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be(":p0 = #attr0");
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("z");
    }

    [Fact]
    public void Translate_CharEqualsCapturedVariable_ComparesAgainstOneCharacterString()
    {
        var context = CreateContext();
        var letter = 'k';
        Expression<Func<TestEntity, bool>> expression = x => x.C == letter;

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("#attr0 = :p0");
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("k");
    }

    [Fact]
    public void Translate_CharEqualsClosureMember_ComparesAgainstOneCharacterString()
    {
        var context = CreateContext();
        var holder = new Holder();
        Expression<Func<TestEntity, bool>> expression = x => x.C == holder.Letter;

        CreateTranslator().Translate(expression, context);

        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("q");
    }

    [Fact]
    public void Translate_CharEqualsMethodResult_ComparesAgainstOneCharacterString()
    {
        var context = CreateContext();
        var text = "xyz";
        Expression<Func<TestEntity, bool>> expression = x => x.C == text[1];

        CreateTranslator().Translate(expression, context);

        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("y");
    }

    [Theory]
    [InlineData('\0')]
    [InlineData(' ')]
    [InlineData('#')]
    [InlineData('ä')]
    [InlineData('\uFFFF')]
    public void Translate_CharEdgeValues_AreSentAsOneCharacterStrings(char value)
    {
        var context = CreateContext();
        Expression<Func<TestEntity, bool>> expression = x => x.C == value;

        CreateTranslator().Translate(expression, context);

        context.AttributeValues.AttributeValues[":p0"].S.Should().Be(value.ToString());
    }

    [Fact]
    public void Translate_CharEdgeConstants_AreSentAsOneCharacterStrings()
    {
        var context = CreateContext();
        Expression<Func<TestEntity, bool>> expression = x => x.C == '\0' || x.C == '\uFFFF';

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("(#attr0 = :p0) OR (#attr1 = :p1)");
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("\0");
        context.AttributeValues.AttributeValues[":p1"].S.Should().Be("\uFFFF");
    }

    [Fact]
    public void Translate_CharRelationalComparison_UsesStringValue()
    {
        var context = CreateContext();
        Expression<Func<TestEntity, bool>> expression = x => x.C >= 'a' && x.C < 'm';

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("(#attr0 >= :p0) AND (#attr1 < :p1)");
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("a");
        context.AttributeValues.AttributeValues[":p1"].S.Should().Be("m");
    }

    [Fact]
    public void Translate_CharCompareTo_UsesStringValue()
    {
        var context = CreateContext();
        Expression<Func<TestEntity, bool>> expression = x => x.C.CompareTo('a') >= 0;

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("#attr0 >= :p0");
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("a");
    }

    [Fact]
    public void Translate_CharBetween_UsesStringValues()
    {
        var context = CreateContext();
        Expression<Func<TestEntity, bool>> expression = x => x.C.Between('a', 'f');

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("#attr0 BETWEEN :p0 AND :p1");
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("a");
        context.AttributeValues.AttributeValues[":p1"].S.Should().Be("f");
    }

    [Fact]
    public void Translate_NullableCharEqualsConstant_ComparesAgainstOneCharacterString()
    {
        var context = CreateContext();
        Expression<Func<TestEntity, bool>> expression = x => x.CN == 'z';

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("#attr0 = :p0");
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("z");
    }

    [Fact]
    public void Translate_NullableCharEqualsNullableVariable_ComparesAgainstOneCharacterString()
    {
        var context = CreateContext();
        char? letter = 'p';
        Expression<Func<TestEntity, bool>> expression = x => x.CN == letter;

        CreateTranslator().Translate(expression, context);

        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("p");
    }

    [Fact]
    public void Translate_NullableCharNotEqualsConstant_ComparesAgainstOneCharacterString()
    {
        var context = CreateContext();
        Expression<Func<TestEntity, bool>> expression = x => x.CN != 'z';

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("#attr0 <> :p0");
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("z");
    }

    [Fact]
    public void Translate_NullableCharEqualsNullVariable_SendsNull()
    {
        var context = CreateContext();
        char? letter = null;
        Expression<Func<TestEntity, bool>> expression = x => x.CN == letter;

        CreateTranslator().Translate(expression, context);

        context.AttributeValues.AttributeValues[":p0"].NULL.Should().BeTrue();
    }

    [Fact]
    public void Translate_NestedCharProperty_ComparesAgainstOneCharacterString()
    {
        var context = CreateContext();
        Expression<Func<TestEntity, bool>> expression = x => x.Inner.Initial == 'j';

        CreateTranslator().Translate(expression, context);

        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("j");
    }

    [Fact]
    public void Translate_IntegerComparisonOnIntProperty_StillSendsNumber()
    {
        var context = CreateContext();
        var other = new { Count = 122 };
        Expression<Func<IntEntity, bool>> expression = x => x.Count == other.Count && x.Count > 5;

        CreateTranslator().Translate(expression, context);

        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("122");
        context.AttributeValues.AttributeValues[":p1"].N.Should().Be("5");
    }

    private class IntEntity
    {
        public int Count { get; set; }
    }

    [Fact]
    public void Translate_CharKeyCondition_ComparesAgainstOneCharacterString()
    {
        var metadata = new EntityMetadata
        {
            TableName = "T",
            Properties = new[]
            {
                new PropertyMetadata { PropertyName = "Id", AttributeName = "pk", PropertyType = typeof(string), IsPartitionKey = true, SupportedOperations = null },
                new PropertyMetadata { PropertyName = "C", AttributeName = "sk", PropertyType = typeof(char), IsSortKey = true, SupportedOperations = null }
            }
        };
        var context = CreateContext(metadata, ExpressionValidationMode.KeysOnly);
        Expression<Func<TestEntity, bool>> expression = x => x.Id == "a" && x.C == 'z';

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("(#attr0 = :p0) AND (#attr1 = :p1)");
        context.AttributeNames.AttributeNames["#attr1"].Should().Be("sk");
        context.AttributeValues.AttributeValues[":p1"].S.Should().Be("z");
    }

    #endregion

    #region TimeSpan

    [Fact]
    public void Translate_TimeSpanEquals_SendsTicksAsNumber()
    {
        var context = CreateContext();
        var span = TimeSpan.FromMinutes(5);
        Expression<Func<TestEntity, bool>> expression = x => x.Ts == span;

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("#attr0 = :p0");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("3000000000");
        context.AttributeValues.AttributeValues[":p0"].S.Should().BeNull();
    }

    [Fact]
    public void Translate_TimeSpanFactoryCall_SendsTicksAsNumber()
    {
        var context = CreateContext();
        Expression<Func<TestEntity, bool>> expression = x => x.Ts == TimeSpan.FromMinutes(5);

        CreateTranslator().Translate(expression, context);

        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("3000000000");
    }

    [Fact]
    public void Translate_TimeSpanZeroConstant_SendsZero()
    {
        var context = CreateContext();
        Expression<Func<TestEntity, bool>> expression = x => x.Ts == TimeSpan.Zero;

        CreateTranslator().Translate(expression, context);

        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("0");
    }

    [Fact]
    public void Translate_TimeSpanNotEquals_UsesNotEqualOperator()
    {
        var context = CreateContext();
        var span = TimeSpan.FromSeconds(1);
        Expression<Func<TestEntity, bool>> expression = x => x.Ts != span;

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("#attr0 <> :p0");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("10000000");
    }

    [Fact]
    public void Translate_TimeSpanGreaterThan_ComparesNumbers()
    {
        var context = CreateContext();
        var span = TimeSpan.FromHours(1);
        Expression<Func<TestEntity, bool>> expression = x => x.Ts > span;

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("#attr0 > :p0");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be(Ticks(span));
    }

    [Fact]
    public void Translate_TimeSpanLessThan_ComparesNumbers()
    {
        var context = CreateContext();
        var span = TimeSpan.FromDays(25);
        Expression<Func<TestEntity, bool>> expression = x => x.Ts < span;

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("#attr0 < :p0");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("21600000000000");
    }

    [Fact]
    public void Translate_TimeSpanGreaterThanOrEqualAndLessThanOrEqual_CompareNumbers()
    {
        var context = CreateContext();
        var low = TimeSpan.FromMinutes(1);
        var high = TimeSpan.FromMinutes(2);
        Expression<Func<TestEntity, bool>> expression = x => x.Ts >= low && x.Ts <= high;

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("(#attr0 >= :p0) AND (#attr1 <= :p1)");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be(Ticks(low));
        context.AttributeValues.AttributeValues[":p1"].N.Should().Be(Ticks(high));
    }

    [Fact]
    public void Translate_TimeSpanBetween_SendsTickNumbers()
    {
        var context = CreateContext();
        var low = TimeSpan.FromDays(-2);
        var high = TimeSpan.FromDays(3);
        Expression<Func<TestEntity, bool>> expression = x => x.Ts.Between(low, high);

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("#attr0 BETWEEN :p0 AND :p1");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("-1728000000000");
        context.AttributeValues.AttributeValues[":p1"].N.Should().Be("2592000000000");
    }

    [Fact]
    public void Translate_TimeSpanCompareTo_ComparesNumbers()
    {
        var context = CreateContext();
        var span = TimeSpan.FromHours(2);
        Expression<Func<TestEntity, bool>> expression = x => x.Ts.CompareTo(span) > 0;

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("#attr0 > :p0");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be(Ticks(span));
    }

    [Fact]
    public void Translate_TimeSpanClosureMember_SendsTicksAsNumber()
    {
        var context = CreateContext();
        var holder = new Holder();
        Expression<Func<TestEntity, bool>> expression = x => x.Ts > holder.Span;

        CreateTranslator().Translate(expression, context);

        context.AttributeValues.AttributeValues[":p0"].N.Should().Be(Ticks(TimeSpan.FromHours(3)));
    }

    [Fact]
    public void Translate_NullableTimeSpanComparisons_SendTicksAsNumber()
    {
        var context = CreateContext();
        var span = TimeSpan.FromMinutes(10);
        TimeSpan? nullableSpan = TimeSpan.FromMinutes(20);
        Expression<Func<TestEntity, bool>> expression = x => x.TsN > span && x.TsN < nullableSpan;

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("(#attr0 > :p0) AND (#attr1 < :p1)");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be(Ticks(span));
        context.AttributeValues.AttributeValues[":p1"].N.Should().Be(Ticks(nullableSpan.Value));
    }

    [Fact]
    public void Translate_TimeSpanEdgeValues_SendExactTicks()
    {
        var context = CreateContext();
        var min = TimeSpan.MinValue;
        var max = TimeSpan.MaxValue;
        var oneTick = TimeSpan.FromTicks(1);
        var negativeWithDaysAndTicks = new TimeSpan(-3, -4, -5, -6, 0).Add(TimeSpan.FromTicks(-1234567));
        Expression<Func<TestEntity, bool>> expression =
            x => x.Ts == min || x.Ts == max || x.Ts == oneTick || x.Ts == negativeWithDaysAndTicks;

        CreateTranslator().Translate(expression, context);

        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("-9223372036854775808");
        context.AttributeValues.AttributeValues[":p1"].N.Should().Be("9223372036854775807");
        context.AttributeValues.AttributeValues[":p2"].N.Should().Be("1");
        context.AttributeValues.AttributeValues[":p3"].N.Should().Be(Ticks(negativeWithDaysAndTicks));
        context.AttributeValues.AttributeValues[":p3"].N.Should().StartWith("-");
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    [InlineData("ar-SA")]
    public void Translate_TimeSpanUnderNonInvariantCulture_SendsInvariantDigits(string culture)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var context = CreateContext();
            var span = TimeSpan.FromTicks(-12345678901);
            Expression<Func<TestEntity, bool>> expression = x => x.Ts == span;

            CreateTranslator().Translate(expression, context);

            context.AttributeValues.AttributeValues[":p0"].N.Should().Be("-12345678901");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Translate_TimeSpanSortKeyCondition_SendsTicksAsNumber()
    {
        var metadata = new EntityMetadata
        {
            TableName = "T",
            Properties = new[]
            {
                new PropertyMetadata { PropertyName = "Id", AttributeName = "pk", PropertyType = typeof(string), IsPartitionKey = true, SupportedOperations = null },
                new PropertyMetadata { PropertyName = "Ts", AttributeName = "sk", PropertyType = typeof(TimeSpan), IsSortKey = true, SupportedOperations = null }
            }
        };
        var context = CreateContext(metadata, ExpressionValidationMode.KeysOnly);
        var low = TimeSpan.FromDays(-1);
        var high = TimeSpan.FromDays(10);
        Expression<Func<TestEntity, bool>> expression = x => x.Id == "a" && x.Ts.Between(low, high);

        var result = CreateTranslator().Translate(expression, context);

        result.Should().Be("(#attr0 = :p0) AND (#attr1 BETWEEN :p1 AND :p2)");
        context.AttributeValues.AttributeValues[":p1"].N.Should().Be(Ticks(low));
        context.AttributeValues.AttributeValues[":p2"].N.Should().Be(Ticks(high));
    }

    #endregion

    #region format string API

    [Fact]
    public void AddFormattedValue_TimeSpanWithoutFormat_IsTicksAsNumber()
    {
        var values = new AttributeValueInternal();

        var name = values.AddFormattedValue(TimeSpan.FromDays(-2));

        values.AttributeValues[name].N.Should().Be("-1728000000000");
    }

    [Fact]
    public void AddFormattedValue_TimeSpanWithExplicitFormat_KeepsTheCallersText()
    {
        var values = new AttributeValueInternal();

        var name = values.AddFormattedValue(TimeSpan.FromMinutes(90), "c");

        values.AttributeValues[name].S.Should().Be("01:30:00");
    }

    [Fact]
    public void AddFormattedValue_Char_IsOneCharacterString()
    {
        var values = new AttributeValueInternal();

        var name = values.AddFormattedValue('z');

        values.AttributeValues[name].S.Should().Be("z");
    }

    #endregion
}
