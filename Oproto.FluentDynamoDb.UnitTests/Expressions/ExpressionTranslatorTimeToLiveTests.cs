using Amazon.DynamoDBv2.Model;
using System.Linq.Expressions;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Utility;
using EntityMetadata = Oproto.FluentDynamoDb.Metadata.EntityMetadata;
using PropertyMetadata = Oproto.FluentDynamoDb.Metadata.PropertyMetadata;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// GitHub issue #391: a lambda condition or update value on the <c>[TimeToLive]</c> property is the Unix seconds of the UTC instant in an
/// <c>N</c>, the value the generated mapper writes. The expected number is computed with <see cref="DateTimeOffset"/> in the test, so the
/// tests hold in every machine time zone; run the project with the TZ environment variable set (UTC, America/Chicago, Asia/Tokyo).
/// </summary>
public class ExpressionTranslatorTimeToLiveTests
{
    private class Item
    {
        public string Id { get; set; } = string.Empty;
        public DateTime Ttl { get; set; }
        public DateTime? TtlMaybe { get; set; }
        public DateTimeOffset TtlOffset { get; set; }
        public DateTimeOffset? TtlOffsetMaybe { get; set; }
        public DateTime Other { get; set; }
        public Inner Nested { get; set; } = new();
    }

    private class Inner
    {
        public DateTime Ttl { get; set; }
    }

    private class ItemUpdateExpressions
    {
        public UpdateExpressionProperty<DateTime> Ttl { get; } = new();
        public UpdateExpressionProperty<DateTime?> TtlMaybe { get; } = new();
        public UpdateExpressionProperty<DateTimeOffset> TtlOffset { get; } = new();
        public UpdateExpressionProperty<DateTimeOffset?> TtlOffsetMaybe { get; } = new();
        public UpdateExpressionProperty<DateTime> Other { get; } = new();
    }

    private class ItemUpdateModel
    {
        public DateTime? Ttl { get; set; }
        public DateTime? TtlMaybe { get; set; }
        public DateTimeOffset? TtlOffset { get; set; }
        public DateTimeOffset? TtlOffsetMaybe { get; set; }
        public DateTime? Other { get; set; }
    }

    /// <summary>A class that has no <c>[TimeToLive]</c> attribute, like a projection of <see cref="Item"/> (the source decides).</summary>
    private class ItemSummary
    {
        public string Id { get; set; } = string.Empty;
        public DateTime Ttl { get; set; }
    }

    private static EntityMetadata Metadata(string? ttlAttribute = "ttl", string? format = null, DateTimeKind? kind = null) => new()
    {
        TableName = "Items",
        TtlAttributeName = ttlAttribute,
        Properties = new[]
        {
            new PropertyMetadata { PropertyName = "Id", AttributeName = "pk", PropertyType = typeof(string), IsPartitionKey = true },
            new PropertyMetadata { PropertyName = "Ttl", AttributeName = "ttl", PropertyType = typeof(DateTime), Format = format, DateTimeKind = kind, SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "TtlMaybe", AttributeName = "ttl_maybe", PropertyType = typeof(DateTime?), Format = format, DateTimeKind = kind, SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "TtlOffset", AttributeName = "ttl_offset", PropertyType = typeof(DateTimeOffset), Format = format, SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "TtlOffsetMaybe", AttributeName = "ttl_offset_maybe", PropertyType = typeof(DateTimeOffset?), Format = format, SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Other", AttributeName = "other", PropertyType = typeof(DateTime), SupportedOperations = null! },
            new PropertyMetadata
            {
                PropertyName = "Nested", AttributeName = "nested", PropertyType = typeof(Inner), SupportedOperations = null!,
                NestedMetadata = () => new EntityMetadata
                {
                    TableName = "inner",
                    Properties = new[] { new PropertyMetadata { PropertyName = "Ttl", AttributeName = "ttl", PropertyType = typeof(DateTime), SupportedOperations = null! } }
                }
            },
        }
    };

    private static ExpressionContext Context(EntityMetadata metadata) =>
        new(new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.None);

    private static DateTime Value(DateTimeKind kind) => new(2025, 3, 4, 9, 30, 0, 123, kind);

    /// <summary>The number that the generated mapper writes: Unix seconds of the UTC instant (a local or unspecified value is local time).</summary>
    private static string Seconds(DateTime value) => new DateTimeOffset(value).ToUnixTimeSeconds().ToString();

    public static IEnumerable<object[]> Kinds() =>
        new[] { DateTimeKind.Utc, DateTimeKind.Local, DateTimeKind.Unspecified }.Select(kind => new object[] { kind });

    private static IEnumerable<AttributeValue> Values(ExpressionContext context) => context.AttributeValues.AttributeValues.Values;

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Condition_IsTheNumberAPutWrites(DateTimeKind kind)
    {
        var value = Value(kind);
        foreach (Expression<Func<Item, bool>> lambda in new Expression<Func<Item, bool>>[]
                 { x => x.Ttl == value, x => x.Ttl != value, x => x.Ttl < value, x => x.Ttl >= value, x => value > x.Ttl })
        {
            var context = Context(Metadata());
            new ExpressionTranslator().Translate(lambda, context);
            var attributeValue = Values(context).Single();
            attributeValue.S.Should().BeNull(lambda.ToString());
            attributeValue.N.Should().Be(Seconds(value), lambda.ToString());
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Between_BothBoundsAreTheNumberAPutWrites(DateTimeKind kind)
    {
        var low = Value(kind);
        var high = low.AddHours(2);
        var context = Context(Metadata());
        var translated = new ExpressionTranslator().Translate<Item>(x => x.Ttl.Between(low, high), context);
        translated.Should().Be("#attr0 BETWEEN :p0 AND :p1");
        Values(context).Select(v => v.N).Should().Equal(Seconds(low), Seconds(high));
        Values(context).Select(v => v.S).Should().OnlyContain(text => text == null);
    }

    // A DateTime? value against the TTL DateTime property is lifted by the compiler to Convert(x.Ttl, DateTime?).
    [Theory]
    [MemberData(nameof(Kinds))]
    public void NullableValue_AgainstTheTtlProperty_IsTheNumberAPutWrites(DateTimeKind kind)
    {
        DateTime? maybe = Value(kind);
        foreach (var lambda in new Expression<Func<Item, bool>>[] { x => x.Ttl == maybe, x => x.Ttl >= maybe, x => maybe < x.Ttl })
        {
            var context = Context(Metadata());
            new ExpressionTranslator().Translate(lambda, context);
            Values(context).Single().N.Should().Be(Seconds(maybe.Value), lambda.ToString());
        }
    }

    // The TTL property can be nullable itself.
    [Theory]
    [MemberData(nameof(Kinds))]
    public void NullableTtlProperty_IsTheNumberAPutWrites(DateTimeKind kind)
    {
        DateTime value = Value(kind);
        DateTime? maybe = value;
        foreach (var lambda in new Expression<Func<Item, bool>>[] { x => x.TtlMaybe == value, x => x.TtlMaybe == maybe, x => x.TtlMaybe < maybe })
        {
            var context = Context(Metadata("ttl_maybe"));
            new ExpressionTranslator().Translate(lambda, context);
            Values(context).Single().N.Should().Be(Seconds(value), lambda.ToString());
        }

        var between = Context(Metadata("ttl_maybe"));
        new ExpressionTranslator().Translate<Item>(x => x.TtlMaybe.Between(value, value.AddHours(1)), between);
        Values(between).Select(v => v.N).Should().Equal(Seconds(value), Seconds(value.AddHours(1)));
    }

    [Fact]
    public void DateTimeOffset_IsTheUnixSecondsOfTheInstant()
    {
        var value = new DateTimeOffset(2025, 3, 4, 9, 30, 0, 123, TimeSpan.FromHours(5.5));
        DateTimeOffset? maybe = value;
        var expected = value.ToUnixTimeSeconds().ToString();

        var plain = Context(Metadata("ttl_offset"));
        new ExpressionTranslator().Translate<Item>(x => x.TtlOffset == value, plain);
        Values(plain).Single().N.Should().Be(expected);

        var lifted = Context(Metadata("ttl_offset"));
        new ExpressionTranslator().Translate<Item>(x => x.TtlOffset >= maybe, lifted);
        Values(lifted).Single().N.Should().Be(expected, "the lifted DateTimeOffset? comparison is the same number");

        var nullable = Context(Metadata("ttl_offset_maybe"));
        new ExpressionTranslator().Translate<Item>(x => x.TtlOffsetMaybe == maybe, nullable);
        Values(nullable).Single().N.Should().Be(expected);

        var between = Context(Metadata("ttl_offset"));
        new ExpressionTranslator().Translate<Item>(x => x.TtlOffset.Between(value, value.AddHours(1)), between);
        Values(between).Select(v => v.N).Should().Equal(expected, value.AddHours(1).ToUnixTimeSeconds().ToString());
    }

    // The mapper writes a [TimeToLive] property as seconds whatever Format and DateTimeKind it declares.
    [Theory]
    [MemberData(nameof(Kinds))]
    public void FormatAndDeclaredKind_AreIgnored_LikeThePut(DateTimeKind kind)
    {
        var value = Value(kind);
        var context = Context(Metadata(format: "yyyy-MM-dd", kind: DateTimeKind.Utc));
        new ExpressionTranslator().Translate<Item>(x => x.Ttl >= value, context);
        Values(context).Single().N.Should().Be(Seconds(value));

        var update = Context(Metadata(format: "yyyy-MM-dd", kind: DateTimeKind.Local));
        new UpdateExpressionTranslator(null, null, null, null)
            .TranslateUpdateExpression<ItemUpdateExpressions, ItemUpdateModel>(x => new ItemUpdateModel { Ttl = value }, update);
        Values(update).Single().N.Should().Be(Seconds(value));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Update_Set_IsTheNumberAPutWrites(DateTimeKind kind)
    {
        var value = Value(kind);
        DateTime? maybe = value;
        var context = Context(Metadata());
        var translated = new UpdateExpressionTranslator(null, null, null, null)
            .TranslateUpdateExpression<ItemUpdateExpressions, ItemUpdateModel>(x => new ItemUpdateModel { Ttl = value }, context);
        translated.Should().Be("SET #attr0 = :p0");
        Values(context).Single().N.Should().Be(Seconds(value));
        Values(context).Single().S.Should().BeNull();

        var viaNullable = Context(Metadata());
        new UpdateExpressionTranslator(null, null, null, null)
            .TranslateUpdateExpression<ItemUpdateExpressions, ItemUpdateModel>(x => new ItemUpdateModel { Ttl = maybe }, viaNullable);
        Values(viaNullable).Single().N.Should().Be(Seconds(value), "a DateTime? value is written like a DateTime");

        var nullableProperty = Context(Metadata("ttl_maybe"));
        new UpdateExpressionTranslator(null, null, null, null)
            .TranslateUpdateExpression<ItemUpdateExpressions, ItemUpdateModel>(x => new ItemUpdateModel { TtlMaybe = value }, nullableProperty);
        Values(nullableProperty).Single().N.Should().Be(Seconds(value));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Update_IfNotExists_IsTheNumberAPutWrites(DateTimeKind kind)
    {
        var value = Value(kind);
        var context = Context(Metadata());
        new UpdateExpressionTranslator(null, null, null, null)
            .TranslateUpdateExpression<ItemUpdateExpressions, ItemUpdateModel>(x => new ItemUpdateModel { Ttl = x.Ttl.IfNotExists(value) }, context);
        Values(context).Single().N.Should().Be(Seconds(value));
    }

    [Fact]
    public void Update_DateTimeOffset_IsTheNumberAPutWrites()
    {
        var value = new DateTimeOffset(2025, 3, 4, 9, 30, 0, 123, TimeSpan.FromHours(-6));
        var context = Context(Metadata("ttl_offset"));
        new UpdateExpressionTranslator(null, null, null, null)
            .TranslateUpdateExpression<ItemUpdateExpressions, ItemUpdateModel>(x => new ItemUpdateModel { TtlOffset = value }, context);
        Values(context).Single().N.Should().Be(value.ToUnixTimeSeconds().ToString());
    }

    // Only the TTL attribute of the entity is a number: every other DateTime column keeps its text.
    [Fact]
    public void OtherDateTimeProperty_KeepsTheText()
    {
        var value = Value(DateTimeKind.Utc);
        var context = Context(Metadata());
        new ExpressionTranslator().Translate<Item>(x => x.Other >= value, context);
        Values(context).Single().S.Should().Be(value.ToString("O", System.Globalization.CultureInfo.InvariantCulture));

        var update = Context(Metadata());
        new UpdateExpressionTranslator(null, null, null, null)
            .TranslateUpdateExpression<ItemUpdateExpressions, ItemUpdateModel>(x => new ItemUpdateModel { Other = value }, update);
        Values(update).Single().S.Should().Be(value.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
    }

    // An entity without a TTL attribute: a DateTime property keeps its text.
    [Fact]
    public void EntityWithoutTtl_KeepsTheText()
    {
        var value = Value(DateTimeKind.Utc);
        var context = Context(Metadata(ttlAttribute: null));
        new ExpressionTranslator().Translate<Item>(x => x.Ttl >= value, context);
        Values(context).Single().S.Should().Be(value.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
    }

    // A nested property may have the attribute name of the TTL attribute: it is not the TTL attribute of the entity.
    [Fact]
    public void NestedPropertyWithTheTtlAttributeName_KeepsTheText()
    {
        var value = Value(DateTimeKind.Utc);
        var context = Context(Metadata());
        new ExpressionTranslator().Translate<Item>(x => x.Nested.Ttl >= value, context);
        Values(context).Single().S.Should().Be(value.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
    }

    // A builder typed on a projection compares the property of the projection class, which has no [TimeToLive]; the metadata that the
    // generator emits for the projection carries the TTL attribute name (PR #399).
    [Fact]
    public void ProjectionTypedBuilder_ConvertsByTheMetadata()
    {
        var value = Value(DateTimeKind.Utc);
        var context = Context(Metadata());
        new ExpressionTranslator().Translate<ItemSummary>(x => x.Ttl < value, context);
        Values(context).Single().N.Should().Be(Seconds(value));
    }

    [Fact]
    public void IsTimeToLive_ComparesTheMetadataObjectOfTheEntity()
    {
        var entity = Metadata();
        var ttl = entity.Properties.Single(p => p.PropertyName == "Ttl");
        TimeToLiveValue.IsTimeToLive(ttl, entity).Should().BeTrue();
        TimeToLiveValue.IsTimeToLive(entity.Properties.Single(p => p.PropertyName == "Other"), entity).Should().BeFalse();
        // the same attribute name on a property that is not a property of the entity (a nested one)
        TimeToLiveValue.IsTimeToLive(new PropertyMetadata { PropertyName = "Ttl", AttributeName = "ttl" }, entity).Should().BeFalse();
        TimeToLiveValue.IsTimeToLive(ttl, Metadata(ttlAttribute: null)).Should().BeFalse();
        TimeToLiveValue.IsTimeToLive(null, entity).Should().BeFalse();
        TimeToLiveValue.IsTimeToLive(ttl, null).Should().BeFalse();
    }

    [Fact]
    public void TryConvert_ConvertsOnlyADateTimeOrDateTimeOffset()
    {
        var entity = Metadata();
        var ttl = entity.Properties.Single(p => p.PropertyName == "Ttl");
        TimeToLiveValue.TryConvert(new DateTime(2025, 3, 4, 0, 0, 0, DateTimeKind.Utc), ttl, entity, out var seconds).Should().BeTrue();
        seconds.Should().Be(1741046400);
        TimeToLiveValue.TryConvert(new DateTimeOffset(2025, 3, 4, 5, 30, 0, TimeSpan.FromHours(5.5)), ttl, entity, out seconds).Should().BeTrue();
        seconds.Should().Be(1741046400);
        TimeToLiveValue.TryConvert(1741046400L, ttl, entity, out _).Should().BeFalse();
        TimeToLiveValue.TryConvert("text", ttl, entity, out _).Should().BeFalse();
        TimeToLiveValue.TryConvert(null, ttl, entity, out _).Should().BeFalse();
        TimeToLiveValue.TryConvert(DateTime.UtcNow, entity.Properties.Single(p => p.PropertyName == "Other"), entity, out _).Should().BeFalse();
        // a bound that no Put could write is still a number: DateTime.MaxValue and MinValue do not throw
        TimeToLiveValue.TryConvert(DateTime.MaxValue, ttl, entity, out _).Should().BeTrue();
        TimeToLiveValue.TryConvert(DateTime.MinValue, ttl, entity, out _).Should().BeTrue();
    }
}
