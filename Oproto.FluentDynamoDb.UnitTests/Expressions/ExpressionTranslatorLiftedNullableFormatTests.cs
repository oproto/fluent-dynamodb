using System.Globalization;
using System.Linq.Expressions;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests;
using EntityMetadata = Oproto.FluentDynamoDb.Metadata.EntityMetadata;
using PropertyMetadata = Oproto.FluentDynamoDb.Metadata.PropertyMetadata;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// GitHub issue #394: a property of a value type <c>T</c> compared with a <c>T?</c> value is lifted by the compiler to
/// <c>Convert(x.Prop, T?)</c>. The translator looks through that lifting conversion for every property type, so the <c>Format</c> of the
/// property is applied to the value as it is for a <c>T</c> value (a Put stores the formatted text). The widening conversions
/// (int to long, an enum to its integer type, char to int) are not lifting conversions and keep their handling. The promotion to <c>int</c>
/// of a <c>short</c>, <c>byte</c>, <c>sbyte</c> or <c>ushort</c> property with a <c>Format</c> is looked through (issue #436, see
/// <see cref="ExpressionTranslatorFormattedWideningTests"/>).
/// </summary>
public class ExpressionTranslatorLiftedNullableFormatTests
{
    private enum Status
    {
        Pending = 0,
        Shipped = 1,
        Delivered = 2
    }

    private class Item
    {
        public string Id { get; set; } = string.Empty;
        public int Count { get; set; }
        public long Big { get; set; }
        public short Small { get; set; }
        public decimal Amount { get; set; }
        public double Ratio { get; set; }
        public float Single { get; set; }
        public DateTimeOffset At { get; set; }
        public DateOnly Day { get; set; }
        public TimeOnly Time { get; set; }
        public DateTime Stamp { get; set; }
        public Status State { get; set; }
        public Status NamedState { get; set; }
        public int Plain { get; set; }
        public char Letter { get; set; }
        public Guid Guid { get; set; }
        public bool Flag { get; set; }
        public int? CountMaybe { get; set; }
        public Status? StateMaybe { get; set; }
    }

    /// <summary>A class like a projection of <see cref="Item"/>: it carries no attribute, and the metadata of the source decides (PR #399).</summary>
    private class ItemSummary
    {
        public string Id { get; set; } = string.Empty;
        public int Count { get; set; }
        public Status State { get; set; }
    }

    private static PropertyMetadata Property(string name, string attribute, Type type, string? format = null) =>
        new() { PropertyName = name, AttributeName = attribute, PropertyType = type, Format = format, SupportedOperations = null! };

    private static EntityMetadata Metadata() => new()
    {
        TableName = "Items",
        Properties = new[]
        {
            Property("Id", "pk", typeof(string)),
            Property("Count", "count", typeof(int), "D5"),
            Property("Big", "big", typeof(long), "D8"),
            Property("Small", "small", typeof(short), "D4"),
            Property("Amount", "amount", typeof(decimal), "F2"),
            Property("Ratio", "ratio", typeof(double), "F1"),
            Property("Single", "single", typeof(float), "F3"),
            Property("At", "at", typeof(DateTimeOffset), "yyyy-MM-dd"),
            Property("Day", "day", typeof(DateOnly), "yyyyMMdd"),
            Property("Time", "time", typeof(TimeOnly), "HH-mm"),
            Property("Stamp", "stamp", typeof(DateTime), "yyyy-MM-dd"),
            Property("State", "state", typeof(Status), "D"),
            Property("NamedState", "named_state", typeof(Status), "G"),
            Property("Plain", "plain", typeof(int)),
            Property("Letter", "letter", typeof(char)),
            Property("Guid", "guid", typeof(Guid)),
            Property("Flag", "flag", typeof(bool)),
            Property("CountMaybe", "count_maybe", typeof(int?), "D5"),
            Property("StateMaybe", "state_maybe", typeof(Status?), "D"),
        }
    };

    private static ExpressionContext Context() =>
        new(new AttributeValueInternal(), new AttributeNameInternal(), Metadata(), ExpressionValidationMode.None);

    /// <summary>The value of the one captured parameter after translating <paramref name="lambda"/>.</summary>
    private static Amazon.DynamoDBv2.Model.AttributeValue Captured(Expression<Func<Item, bool>> lambda)
    {
        var context = Context();
        new ExpressionTranslator().Translate(lambda, context);
        return context.AttributeValues.AttributeValues.Values.Single();
    }

    // A number with a Format is stored as the formatted text: the lifted comparison has to send that text.
    [Fact]
    public void Number_WithFormat_NullableValue_IsTheFormattedText()
    {
        int? count = 7;
        long? big = 42;
        decimal? amount = 3.5m;
        double? ratio = 2.25;
        float? single = 1.5f;
        Captured(x => x.Count == count).S.Should().Be("00007");
        Captured(x => x.Count >= count).S.Should().Be("00007");
        Captured(x => count < x.Count).S.Should().Be("00007");
        Captured(x => x.Big == big).S.Should().Be("00000042");
        Captured(x => x.Amount == amount).S.Should().Be("3.50");
        Captured(x => x.Ratio <= ratio).S.Should().Be(2.25.ToString("F1", CultureInfo.InvariantCulture));
        Captured(x => x.Single > single).S.Should().Be("1.500");
    }

    [Fact]
    public void Number_WithFormat_NullableValue_IsTheSameAsTheNonNullableValue()
    {
        int plain = 7;
        int? lifted = 7;
        Captured(x => x.Count == plain).S.Should().Be(Captured(x => x.Count == lifted).S);
    }

    [Fact]
    public void DateTimeOffset_WithFormat_NullableValue_IsTheFormattedText()
    {
        DateTimeOffset? at = new DateTimeOffset(2025, 3, 4, 22, 30, 0, TimeSpan.FromHours(-6));
        Captured(x => x.At == at).S.Should().Be(at.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Captured(x => x.At >= at).S.Should().Be("2025-03-04");
    }

    [Fact]
    public void DateOnlyAndTimeOnly_WithFormat_NullableValue_AreTheFormattedText()
    {
        DateOnly? day = new DateOnly(2025, 3, 4);
        TimeOnly? time = new TimeOnly(9, 30);
        Captured(x => x.Day == day).S.Should().Be("20250304");
        Captured(x => x.Time == time).S.Should().Be("09-30");
    }

    [Fact]
    public void Enum_WithFormat_NullableValue_IsTheFormattedText()
    {
        Status? shipped = Status.Shipped;
        Captured(x => x.State == shipped).S.Should().Be("1", "Format D stores the number as text");
        Captured(x => x.State != shipped).S.Should().Be("1");
        Captured(x => x.NamedState == shipped).S.Should().Be("Shipped", "Format G stores the name");
    }

    // The DateTime lifting that PR #389 handled keeps working through the same code.
    [Fact]
    public void DateTime_WithFormat_NullableValue_StillFormatted()
    {
        DateTime? stamp = new DateTime(2025, 3, 4, 22, 30, 0, DateTimeKind.Utc);
        Captured(x => x.Stamp == stamp).S.Should().Be("2025-03-04");
    }

    // A nullable int property is not lifted (the value is already of the property type) and was formatted before this fix.
    [Fact]
    public void NullableNumberProperty_WithFormat_IsFormatted_AsBefore()
    {
        int? count = 7;
        Captured(x => x.CountMaybe == count).S.Should().Be("00007");
    }

    // A nullable enum property with a Format changed (#394). The compiler compares Convert(x.StateMaybe, int?) with Convert(value, int?)
    // for an E? value, an E value and an E constant, and the translator did not look through that conversion, so it sent the member name
    // ("Shipped") where a Put stores the formatted number text ("1"). It now sends "1" in all four shapes, for == and !=.
    [Fact]
    public void NullableEnumProperty_WithFormat_IsFormatted_AgainstNullableValueLocalAndConstant()
    {
        Status? shippedMaybe = Status.Shipped;
        var shipped = Status.Shipped;
        Captured(x => x.StateMaybe == shippedMaybe).S.Should().Be("1", "E? value");
        Captured(x => x.StateMaybe == shipped).S.Should().Be("1", "E local");
        Captured(x => x.StateMaybe == Status.Shipped).S.Should().Be("1", "E constant");
        Captured(x => x.StateMaybe == (Status?)Status.Shipped).S.Should().Be("1", "E? constant");
        Captured(x => x.StateMaybe != shipped).S.Should().Be("1", "!= with an E local");
        Captured(x => x.StateMaybe != Status.Shipped).S.Should().Be("1", "!= with an E constant");
    }

    // A property without a Format is sent as it was before: the unwrap finds the metadata and applies no format.
    [Fact]
    public void PropertyWithoutFormat_NullableValue_IsUnchanged()
    {
        int? plain = 7;
        Guid? guid = Guid.Parse("11111111-2222-3333-4444-555555555555");
        bool? flag = true;
        Captured(x => x.Plain == plain).N.Should().Be("7");
        Captured(x => x.Guid == guid).S.Should().Be("11111111-2222-3333-4444-555555555555");
        Captured(x => x.Flag == flag).BOOL.Should().BeTrue();
    }

    // A null value is the NULL attribute value, as before (the format is not applied to null).
    [Fact]
    public void NullValue_IsNull_AsBefore()
    {
        int? none = null;
        Captured(x => x.Count == none).NULL.Should().BeTrue();
    }

    // Widening conversions are not lifting conversions. They keep their handling: the property is not unwrapped, so no Format is applied
    // to the (already widened) value and the value is sent as the number it is.
    [Fact]
    public void WideningConversions_AreNotUnwrapped()
    {
        long wide = 7;
        long? wideMaybe = 7;
        // int property, long value: Convert(x.Count, long) is a widening conversion, the comparison keeps its translation
        Captured(x => x.Count == wide).N.Should().Be("7");
        // int property, long? value: Convert(x.Count, long?) widens to a nullable type of another underlying type
        Captured(x => x.Count == wideMaybe).N.Should().Be("7");
    }

    // short property, short? value: the compiler promotes both to int?, Convert(Convert(x.Small, int), int?), which is not a lifting
    // conversion. The test pinned the text "N" for this shape (issue #394 did not cover it, the type could not carry a Format then). A Put stores
    // a short with a Format as the formatted text in S, so a request with N matched nothing: the pinned value was the defect (issue #436).
    [Fact]
    public void ShortPromotedToNullableInt_IsFormatted()
    {
        short? small = 3;
        Captured(x => x.Small == small).S.Should().Be("0003");
    }

    // The char property keeps the widening handling: its value is converted back to a char and sent as a one-character string.
    [Fact]
    public void CharProperty_IsStillAOneCharacterString()
    {
        char? letter = 'z';
        Captured(x => x.Letter == 'z').S.Should().Be("z");
        Captured(x => x.Letter == letter).S.Should().Be("z");
    }

    // Both operands are properties of the entity: no value is captured.
    [Fact]
    public void PropertyAgainstNullableProperty_CapturesNoValue()
    {
        var context = Context();
        var translated = new ExpressionTranslator().Translate<Item>(x => x.Count == x.CountMaybe, context);
        translated.Should().Be("#attr0 = #attr1");
        context.AttributeValues.AttributeValues.Should().BeEmpty();
    }

    // The format applies to the value in Put conditions and key conditions as well (one translator).
    [Fact]
    public void KeyCondition_OnAFormattedSortKey_NullableValue_IsTheFormattedText()
    {
        int? count = 7;
        var metadata = new EntityMetadata
        {
            TableName = "Items",
            SortKeyAttributeName = "count",
            Properties = new[]
            {
                new PropertyMetadata { PropertyName = "Id", AttributeName = "pk", PropertyType = typeof(string), IsPartitionKey = true, SupportedOperations = null! },
                new PropertyMetadata { PropertyName = "Count", AttributeName = "count", PropertyType = typeof(int), Format = "D5", IsSortKey = true, SupportedOperations = null! },
            }
        };
        var context = new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.KeysOnly);
        new ExpressionTranslator().Translate<Item>(x => x.Id == "p" && x.Count >= count, context);
        context.AttributeValues.AttributeValues.Values.Select(v => v.S).Should().Equal("p", "00007");
    }

    // A builder typed on a projection: the lifting conversion is looked through there as well, and the metadata of the source decides.
    [Fact]
    public void ProjectionTypedLambda_NullableValue_IsTheFormattedText()
    {
        int? count = 7;
        Status? shipped = Status.Shipped;
        var context = Context();
        new ExpressionTranslator().Translate<ItemSummary>(x => x.Count == count && x.State == shipped, context);
        context.AttributeValues.AttributeValues.Values.Select(v => v.S).Should().Equal("00007", "1");
    }
}
