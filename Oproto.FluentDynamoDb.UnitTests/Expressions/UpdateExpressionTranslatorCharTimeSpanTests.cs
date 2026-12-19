using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Requests;
using System.Globalization;
using System.Linq.Expressions;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// Tests for char and TimeSpan values in UpdateExpressionTranslator (issue #285).
/// A char is stored as a one-character string, a TimeSpan as its tick count.
/// </summary>
public class UpdateExpressionTranslatorCharTimeSpanTests
{
    private class TestUpdateExpressions
    {
        public UpdateExpressionProperty<char> C { get; } = new();
        public UpdateExpressionProperty<char?> CN { get; } = new();
        public UpdateExpressionProperty<TimeSpan> Ts { get; } = new();
        public UpdateExpressionProperty<TimeSpan?> TsN { get; } = new();
        public UpdateExpressionProperty<List<char>> Chars { get; } = new();
        public UpdateExpressionProperty<List<TimeSpan>> Spans { get; } = new();
        public UpdateExpressionProperty<int> Count { get; } = new();
    }

    private class TestUpdateModel
    {
        public char? C { get; set; }
        public char? CN { get; set; }
        public TimeSpan? Ts { get; set; }
        public TimeSpan? TsN { get; set; }
        public List<char>? Chars { get; set; }
        public List<TimeSpan>? Spans { get; set; }
        public int? Count { get; set; }
    }

    private class Holder
    {
        public char Letter { get; set; } = 'q';
        public TimeSpan Span { get; set; } = TimeSpan.FromHours(3);
    }

    private static UpdateExpressionTranslator CreateTranslator()
        => new(logger: null, isSensitiveField: null, fieldEncryptor: null, encryptionContextId: null);

    private static ExpressionContext CreateContext(params string[] encrypted)
    {
        var metadata = new EntityMetadata
        {
            TableName = "TestTable",
            Properties = new[]
            {
                Prop("C", "c", typeof(char)),
                Prop("CN", "cn", typeof(char?)),
                Prop("Ts", "ts", typeof(TimeSpan)),
                Prop("TsN", "tsn", typeof(TimeSpan?)),
                Prop("Chars", "chars", typeof(List<char>)),
                Prop("Spans", "spans", typeof(List<TimeSpan>)),
                Prop("Count", "count", typeof(int))
            }
        };
        foreach (var property in metadata.Properties.Where(p => encrypted.Contains(p.PropertyName)))
            property.IsEncrypted = true;
        return new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.None);
    }

    private static PropertyMetadata Prop(string name, string attribute, Type type) => new()
    {
        PropertyName = name,
        AttributeName = attribute,
        PropertyType = type,
        IsPartitionKey = false,
        IsSortKey = false
    };

    private static string Ticks(TimeSpan ts) => ts.Ticks.ToString(CultureInfo.InvariantCulture);

    [Fact]
    public void Set_CharConstant_StoresOneCharacterString()
    {
        var context = CreateContext();
        Expression<Func<TestUpdateExpressions, TestUpdateModel>> expression = x => new TestUpdateModel { C = 'z' };

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("SET #attr0 = :p0");
        context.AttributeNames.AttributeNames["#attr0"].Should().Be("c");
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("z");
    }

    [Theory]
    [InlineData('\0')]
    [InlineData(' ')]
    [InlineData('ä')]
    [InlineData('\uFFFF')]
    public void Set_CharVariable_StoresOneCharacterString(char value)
    {
        var context = CreateContext();
        Expression<Func<TestUpdateExpressions, TestUpdateModel>> expression = x => new TestUpdateModel { C = value };

        CreateTranslator().TranslateUpdateExpression(expression, context);

        context.AttributeValues.AttributeValues[":p0"].S.Should().Be(value.ToString());
    }

    [Fact]
    public void Set_NullableCharValueAndNull_StoreStringAndNull()
    {
        var context = CreateContext();
        char? letter = 'n';
        Expression<Func<TestUpdateExpressions, TestUpdateModel>> expression = x => new TestUpdateModel { C = letter, CN = null };

        CreateTranslator().TranslateUpdateExpression(expression, context);

        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("n");
        context.AttributeValues.AttributeValues[":p1"].NULL.Should().BeTrue();
    }

    [Fact]
    public void Set_CharFromClosureMember_StoresOneCharacterString()
    {
        var context = CreateContext();
        var holder = new Holder();
        Expression<Func<TestUpdateExpressions, TestUpdateModel>> expression = x => new TestUpdateModel { C = holder.Letter };

        CreateTranslator().TranslateUpdateExpression(expression, context);

        context.AttributeValues.AttributeValues[":p0"].S.Should().Be("q");
    }

    [Fact]
    public void Set_TimeSpan_StoresTicksAsNumber()
    {
        var context = CreateContext();
        var span = TimeSpan.FromMinutes(5);
        Expression<Func<TestUpdateExpressions, TestUpdateModel>> expression = x => new TestUpdateModel { Ts = span };

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Be("SET #attr0 = :p0");
        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("3000000000");
        context.AttributeValues.AttributeValues[":p0"].S.Should().BeNull();
    }

    [Fact]
    public void Set_TimeSpanFactoryCallAndClosureMember_StoreTicksAsNumber()
    {
        var context = CreateContext();
        var holder = new Holder();
        Expression<Func<TestUpdateExpressions, TestUpdateModel>> expression =
            x => new TestUpdateModel { Ts = TimeSpan.FromDays(25), TsN = holder.Span };

        CreateTranslator().TranslateUpdateExpression(expression, context);

        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("21600000000000");
        context.AttributeValues.AttributeValues[":p1"].N.Should().Be(Ticks(TimeSpan.FromHours(3)));
    }

    [Fact]
    public void Set_TimeSpanEdgeValues_StoreExactTicks()
    {
        var context = CreateContext();
        var negative = new TimeSpan(-3, -4, -5, -6, 0).Add(TimeSpan.FromTicks(-1234567));
        Expression<Func<TestUpdateExpressions, TestUpdateModel>> expression =
            x => new TestUpdateModel { Ts = TimeSpan.MinValue, TsN = TimeSpan.MaxValue };
        Expression<Func<TestUpdateExpressions, TestUpdateModel>> second =
            x => new TestUpdateModel { Ts = negative };
        var secondContext = CreateContext();

        CreateTranslator().TranslateUpdateExpression(expression, context);
        CreateTranslator().TranslateUpdateExpression(second, secondContext);

        context.AttributeValues.AttributeValues[":p0"].N.Should().Be("-9223372036854775808");
        context.AttributeValues.AttributeValues[":p1"].N.Should().Be("9223372036854775807");
        secondContext.AttributeValues.AttributeValues[":p0"].N.Should().Be(Ticks(negative));
    }

    [Fact]
    public void Set_NullableTimeSpanNull_StoresNull()
    {
        var context = CreateContext();
        Expression<Func<TestUpdateExpressions, TestUpdateModel>> expression = x => new TestUpdateModel { TsN = null };

        CreateTranslator().TranslateUpdateExpression(expression, context);

        context.AttributeValues.AttributeValues[":p0"].NULL.Should().BeTrue();
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void Set_TimeSpanUnderNonInvariantCulture_StoresInvariantDigits(string culture)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var context = CreateContext();
            var span = TimeSpan.FromTicks(-12345678901);
            Expression<Func<TestUpdateExpressions, TestUpdateModel>> expression = x => new TestUpdateModel { Ts = span };

            CreateTranslator().TranslateUpdateExpression(expression, context);

            context.AttributeValues.AttributeValues[":p0"].N.Should().Be("-12345678901");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Set_CharArithmetic_IsRejected()
    {
        var context = CreateContext();
        Expression<Func<TestUpdateExpressions, TestUpdateModel>> expression = x => new TestUpdateModel { C = x.C + 'a' };

        var act = () => CreateTranslator().TranslateUpdateExpression(expression, context);

        act.Should().Throw<UnsupportedExpressionException>();
    }

    [Fact]
    public void Set_ListOfCharAndTimeSpan_StoreListsOfStringsAndNumbers()
    {
        var context = CreateContext();
        var chars = new List<char> { 'a', ' ', 'ä' };
        var spans = new List<TimeSpan> { TimeSpan.FromDays(-1), TimeSpan.Zero, TimeSpan.FromDays(25) };
        Expression<Func<TestUpdateExpressions, TestUpdateModel>> expression =
            x => new TestUpdateModel { Chars = chars, Spans = spans };

        CreateTranslator().TranslateUpdateExpression(expression, context);

        context.AttributeValues.AttributeValues[":p0"].L.Select(v => v.S).Should().Equal("a", " ", "ä");
        context.AttributeValues.AttributeValues[":p1"].L.Select(v => v.N).Should()
            .Equal("-864000000000", "0", "21600000000000");
    }

    [Fact]
    public void Append_CharAndTimeSpanElements_StoreStringAndNumber()
    {
        var context = CreateContext();
        var span = TimeSpan.FromSeconds(3);
        Expression<Func<TestUpdateExpressions, TestUpdateModel>> expression =
            x => new TestUpdateModel { Chars = x.Chars.Append('z'), Spans = x.Spans.Append(span) };

        var result = CreateTranslator().TranslateUpdateExpression(expression, context);

        result.Should().Contain("list_append");
        context.AttributeValues.AttributeValues[":p0"].L.Single().S.Should().Be("z");
        context.AttributeValues.AttributeValues[":p1"].L.Single().N.Should().Be("30000000");
    }

    // An encrypted value must reach the request builder as a string (it only encrypts S): the tick count for a
    // TimeSpan, the text a Put encrypts for a number or a boolean. Ordinary updates keep their N form (tests above).
    [Fact]
    public void Set_EncryptedTimeSpan_IsTheTickCountAsString()
    {
        var context = CreateContext("Ts", "TsN", "Count");
        var span = -(TimeSpan.FromDays(2) + TimeSpan.FromTicks(7));
        TimeSpan? nullableSpan = span;
        Expression<Func<TestUpdateExpressions, TestUpdateModel>> expression =
            x => new TestUpdateModel { Ts = span, TsN = nullableSpan, Count = 42 };

        CreateTranslator().TranslateUpdateExpression(expression, context);

        foreach (var name in new[] { ":p0", ":p1", ":p2" })
        {
            var value = context.AttributeValues.AttributeValues[name];
            value.N.Should().BeNull();
            value.BOOL.Should().BeNull();
        }
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be(Ticks(span));
        context.AttributeValues.AttributeValues[":p1"].S.Should().Be(Ticks(span));
        context.AttributeValues.AttributeValues[":p2"].S.Should().Be(42.ToString());
        context.ParameterMetadata.Should().HaveCount(3).And.OnlyContain(p => p.RequiresEncryption);
    }

    [Fact]
    public void Set_EncryptedNullTimeSpan_StaysNull()
    {
        var context = CreateContext("TsN");
        Expression<Func<TestUpdateExpressions, TestUpdateModel>> expression = x => new TestUpdateModel { TsN = null };

        CreateTranslator().TranslateUpdateExpression(expression, context);

        context.AttributeValues.AttributeValues[":p0"].NULL.Should().BeTrue();
    }
}
