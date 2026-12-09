using System.Globalization;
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
/// GitHub issue #378: the translators apply the declared <c>DateTimeKind</c> of the property metadata before the
/// <c>Format</c>, the same conversion the generated mapper applies. The expected text is computed with the same
/// framework calls in the test, so the tests hold in every machine time zone; run the project with the TZ environment
/// variable set (UTC, America/Chicago, Asia/Tokyo) to check the zones.
/// </summary>
public class DeclaredDateTimeKindTests
{
    private class Item
    {
        public string Id { get; set; } = string.Empty;
        public DateTime Stamp { get; set; }
        public DateTime GsiAt { get; set; }
        public DateTime LsiAt { get; set; }
    }

    private class ItemUpdateExpressions
    {
        public UpdateExpressionProperty<string> Id { get; } = new();
        public UpdateExpressionProperty<DateTime> Stamp { get; } = new();
        public UpdateExpressionProperty<DateTime?> Maybe { get; } = new();
        public UpdateExpressionProperty<List<DateTime>> Many { get; } = new();
        public UpdateExpressionProperty<DateTime> Secret { get; } = new();
        public UpdateExpressionProperty<DateTime> Plain { get; } = new();
    }

    private class ItemUpdateModel
    {
        public DateTime? Stamp { get; set; }
        public DateTime? Maybe { get; set; }
        public List<DateTime>? Many { get; set; }
        public DateTime? Secret { get; set; }
        public DateTime? Plain { get; set; }
    }

    private static EntityMetadata Metadata(DateTimeKind? kind, string? format = null) => new()
    {
        TableName = "Items",
        Properties = new[]
        {
            new PropertyMetadata { PropertyName = "Id", AttributeName = "pk", PropertyType = typeof(string), IsPartitionKey = true },
            new PropertyMetadata { PropertyName = "Stamp", AttributeName = "stamp", PropertyType = typeof(DateTime), DateTimeKind = kind, Format = format, SupportedOperations = null! },
            new PropertyMetadata { PropertyName = "Maybe", AttributeName = "maybe", PropertyType = typeof(DateTime?), DateTimeKind = kind, Format = format },
            new PropertyMetadata { PropertyName = "Many", AttributeName = "many", PropertyType = typeof(List<DateTime>), IsCollection = true, DateTimeKind = kind },
            new PropertyMetadata { PropertyName = "Secret", AttributeName = "secret", PropertyType = typeof(DateTime), DateTimeKind = kind, IsEncrypted = true },
            new PropertyMetadata { PropertyName = "Plain", AttributeName = "plain", PropertyType = typeof(DateTime) },
        }
    };

    private static ExpressionContext Context(EntityMetadata metadata) =>
        new(new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.None);

    private static DateTime Value(DateTimeKind kind) => new(2025, 3, 4, 9, 30, 0, 123, kind);

    public static IEnumerable<object[]> KindsAndValues() =>
        new[] { DateTimeKind.Utc, DateTimeKind.Local, DateTimeKind.Unspecified }.SelectMany(declared =>
            new[] { DateTimeKind.Utc, DateTimeKind.Local, DateTimeKind.Unspecified }.Select(value => new object[] { declared, value }));

    /// <summary>What the generated mapper writes for the value: the declared kind converts, then <c>O</c> (or the format).</summary>
    private static string MapperText(DateTime value, DateTimeKind declared, string format = "O")
    {
        var converted = declared switch
        {
            DateTimeKind.Utc => value.ToUniversalTime(),
            DateTimeKind.Local => value.ToLocalTime(),
            _ => value
        };
        return converted.ToString(format, CultureInfo.InvariantCulture);
    }

    [Theory]
    [MemberData(nameof(KindsAndValues))]
    public void Condition_UsesTheMapperText(DateTimeKind declared, DateTimeKind valueKind)
    {
        var value = Value(valueKind);
        var context = Context(Metadata(declared));
        new ExpressionTranslator().Translate<Item>(x => x.Stamp == value, context);
        context.AttributeValues.AttributeValues.Values.Single().S.Should().Be(MapperText(value, declared));
    }

    [Theory]
    [MemberData(nameof(KindsAndValues))]
    public void ConditionWithFormat_ConvertsBeforeTheFormat(DateTimeKind declared, DateTimeKind valueKind)
    {
        var value = Value(valueKind);
        var context = Context(Metadata(declared, "yyyy-MM-ddTHH:mm:ss"));
        new ExpressionTranslator().Translate<Item>(x => x.Stamp >= value, context);
        context.AttributeValues.AttributeValues.Values.Single().S.Should().Be(MapperText(value, declared, "yyyy-MM-ddTHH:mm:ss"));
    }

    [Theory]
    [MemberData(nameof(KindsAndValues))]
    public void Update_UsesTheMapperText(DateTimeKind declared, DateTimeKind valueKind)
    {
        var value = Value(valueKind);
        var context = Context(Metadata(declared));
        new UpdateExpressionTranslator(null, null, null, null)
            .TranslateUpdateExpression<ItemUpdateExpressions, ItemUpdateModel>(x => new ItemUpdateModel { Stamp = value, Maybe = value }, context);
        var expected = MapperText(value, declared);
        context.AttributeValues.AttributeValues.Values.Select(v => v.S).Should().OnlyContain(text => text == expected);
    }

    [Theory]
    [MemberData(nameof(KindsAndValues))]
    public void UpdateIfNotExists_UsesTheMapperText(DateTimeKind declared, DateTimeKind valueKind)
    {
        var value = Value(valueKind);
        var context = Context(Metadata(declared, "yyyy-MM-dd"));
        new UpdateExpressionTranslator(null, null, null, null)
            .TranslateUpdateExpression<ItemUpdateExpressions, ItemUpdateModel>(x => new ItemUpdateModel { Stamp = x.Stamp.IfNotExists(value) }, context);
        context.AttributeValues.AttributeValues.Values.Single().S.Should().Be(MapperText(value, declared, "yyyy-MM-dd"));
    }

    // A key condition on the sort key of a GSI and of an LSI is converted like any other condition (the conversion depends on
    // the property metadata, not on the index).
    [Theory]
    [MemberData(nameof(KindsAndValues))]
    public void IndexSortKeyConditions_UseTheMapperText(DateTimeKind declared, DateTimeKind valueKind)
    {
        var value = Value(valueKind);
        var high = value.AddHours(2);
        var expected = new[] { MapperText(value, declared), MapperText(high, declared) };
        var metadata = new EntityMetadata
        {
            TableName = "Items",
            Properties = new[]
            {
                new PropertyMetadata { PropertyName = "Id", AttributeName = "pk", PropertyType = typeof(string), IsPartitionKey = true, SupportedOperations = null! },
                new PropertyMetadata { PropertyName = "GsiAt", AttributeName = "gsi_at", PropertyType = typeof(DateTime), DateTimeKind = declared, SupportedOperations = null! },
                new PropertyMetadata { PropertyName = "LsiAt", AttributeName = "lsi_at", PropertyType = typeof(DateTime), DateTimeKind = declared, SupportedOperations = null! },
            },
            Indexes = new[]
            {
                new IndexMetadata { IndexName = "gsi", IndexType = IndexType.GlobalSecondaryIndex, PartitionKeyProperty = "Id", SortKeyProperty = "GsiAt" },
                new IndexMetadata { IndexName = "lsi", IndexType = IndexType.LocalSecondaryIndex, PartitionKeyProperty = "Id", SortKeyProperty = "LsiAt" },
            }
        };
        foreach (var (indexName, lambda) in new (string, System.Linq.Expressions.Expression<Func<Item, bool>>)[]
        {
            ("gsi", x => x.Id == "p" && x.GsiAt >= value && x.GsiAt <= high),
            ("lsi", x => x.Id == "p" && x.LsiAt >= value && x.LsiAt <= high),
        })
        {
            var context = new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.KeysOnly, indexName);
            new ExpressionTranslator().Translate(lambda, context);
            context.AttributeValues.AttributeValues.Values.Select(v => v.S).Where(text => text != "p").Should().Equal(expected, indexName);
        }
    }

    [Fact]
    public void PropertyWithoutADeclaredKind_IsNotConverted()
    {
        var value = Value(DateTimeKind.Local);
        var context = Context(Metadata(kind: null));
        new UpdateExpressionTranslator(null, null, null, null)
            .TranslateUpdateExpression<ItemUpdateExpressions, ItemUpdateModel>(x => new ItemUpdateModel { Plain = value }, context);
        context.AttributeValues.AttributeValues.Values.Single().S.Should().Be(value.ToString("O", CultureInfo.InvariantCulture));
    }

    // The mapper converts no element of a list and encrypts the unconverted O text, so the translators leave both as they are.
    [Fact]
    public void ListElementAndEncryptedValue_AreNotConverted()
    {
        var value = Value(DateTimeKind.Local);
        var context = Context(Metadata(DateTimeKind.Utc));
        new UpdateExpressionTranslator(null, null, null, null)
            .TranslateUpdateExpression<ItemUpdateExpressions, ItemUpdateModel>(
                x => new ItemUpdateModel { Many = x.Many.Append(value), Secret = value }, context);
        var expected = value.ToString("O", CultureInfo.InvariantCulture);
        context.AttributeValues.AttributeValues.Values.Select(v => v.S ?? v.L?.Single().S)
            .Should().OnlyContain(text => text == expected);
    }

    [Fact]
    public void Helper_ConvertsOnlyADateTimeOfADateTimeProperty()
    {
        var local = Value(DateTimeKind.Local);
        var utcMetadata = new PropertyMetadata { PropertyType = typeof(DateTime), DateTimeKind = DateTimeKind.Utc };
        DeclaredDateTimeKind.Apply(local, utcMetadata).Should().Be(local.ToUniversalTime());
        DeclaredDateTimeKind.Apply(local, new PropertyMetadata { PropertyType = typeof(DateTime?), DateTimeKind = DateTimeKind.Utc }).Should().Be(local.ToUniversalTime());
        DeclaredDateTimeKind.Apply(null, utcMetadata).Should().BeNull();
        DeclaredDateTimeKind.Apply(new DateTimeOffset(local), utcMetadata).Should().Be(new DateTimeOffset(local));
        DeclaredDateTimeKind.Apply("text", utcMetadata).Should().Be("text");
        DeclaredDateTimeKind.Apply(local, null).Should().Be(local);
        DeclaredDateTimeKind.Apply(local, new PropertyMetadata { PropertyType = typeof(DateTime) }).Should().Be(local);
        DeclaredDateTimeKind.Apply(local, new PropertyMetadata { PropertyType = typeof(DateTimeOffset), DateTimeKind = DateTimeKind.Utc }).Should().Be(local);
    }

    // The column of a source property of a computed key is written like a Put writes it; the key text keeps the unconverted clock.
    [Fact]
    public void RecomputedKey_WritesTheSourceColumnLikeAPutAndTheKeyTextFromTheClock()
    {
        var local = Value(DateTimeKind.Local);
        var metadata = new EntityMetadata
        {
            TableName = "Items",
            Properties = new[]
            {
                new PropertyMetadata { PropertyName = "Id", AttributeName = "pk", PropertyType = typeof(string), IsPartitionKey = true },
                new PropertyMetadata
                {
                    PropertyName = "ComputedKey", AttributeName = "gsi1pk", PropertyType = typeof(string),
                    ComputedField = new ComputedFieldMetadata { SourceProperties = new[] { "Stamp" }, Format = "KEY#{0}" }
                },
                new PropertyMetadata
                {
                    PropertyName = "Stamp", AttributeName = "stamp", PropertyType = typeof(DateTime), DateTimeKind = DateTimeKind.Utc,
                    ComputedFieldTargets = new[] { "ComputedKey" }
                },
            }
        };
        var context = Context(metadata);
        new UpdateExpressionTranslator(null, null, null, null)
            .TranslateUpdateExpression<ItemUpdateExpressions, ItemUpdateModel>(x => new ItemUpdateModel { Stamp = local }, context);
        var texts = context.AttributeValues.AttributeValues.Values.Select(v => v.S).ToArray();
        texts.Should().Contain(local.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture).Insert(0, "KEY#"), "the key text is the unconverted clock with a literal Z");
        texts.Should().Contain(local.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture), "the column is written like a Put writes it");
    }

    // A source column with a Format and no declared kind is formatted like a Put formats it. Before 1.2 an update wrote the O text
    // to that column, which the mapper's ParseExact of the Format cannot read.
    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void RecomputedKey_FormatOnlySourceColumn_IsFormattedLikeAPut(DateTimeKind valueKind)
    {
        var value = Value(valueKind);
        var metadata = new EntityMetadata
        {
            TableName = "Items",
            Properties = new[]
            {
                new PropertyMetadata { PropertyName = "Id", AttributeName = "pk", PropertyType = typeof(string), IsPartitionKey = true },
                new PropertyMetadata
                {
                    PropertyName = "ComputedKey", AttributeName = "gsi1pk", PropertyType = typeof(string),
                    ComputedField = new ComputedFieldMetadata { SourceProperties = new[] { "Stamp" }, Format = "KEY#{0}" }
                },
                new PropertyMetadata
                {
                    PropertyName = "Stamp", AttributeName = "stamp", PropertyType = typeof(DateTime), Format = "yyyy-MM-dd",
                    ComputedFieldTargets = new[] { "ComputedKey" }
                },
            }
        };
        var context = Context(metadata);
        new UpdateExpressionTranslator(null, null, null, null)
            .TranslateUpdateExpression<ItemUpdateExpressions, ItemUpdateModel>(x => new ItemUpdateModel { Stamp = value }, context);
        var texts = context.AttributeValues.AttributeValues.Values.Select(v => v.S).ToArray();
        texts.Should().Contain(value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "the column is the Format text, as a Put writes it");
        texts.Should().NotContain(value.ToString("O", CultureInfo.InvariantCulture));
    }

    // A DateTime? value compared with a DateTime property: the compiler lifts the property operand to Convert(x.Stamp, DateTime?).
    // Proves: the declared kind and the Format apply to the lifted comparison, with the property on either side, as to a DateTime value.
    [Theory]
    [MemberData(nameof(KindsAndValues))]
    public void NullableValue_UsesTheMapperText(DateTimeKind declared, DateTimeKind valueKind)
    {
        DateTime? value = Value(valueKind);
        var plain = Value(valueKind);
        foreach (var (format, lambda) in new (string?, Expression<Func<Item, bool>>)[]
                 {
                     (null, x => x.Stamp == value),
                     (null, x => x.Stamp != value),
                     (null, x => x.Stamp >= value),
                     (null, x => x.Stamp < value),
                     (null, x => value <= x.Stamp),
                     (null, x => value > x.Stamp),
                     ("yyyy-MM-ddTHH:mm:ss", x => x.Stamp >= value),
                     ("yyyy-MM-ddTHH:mm:ss", x => value == x.Stamp),
                 })
        {
            var context = Context(Metadata(declared, format));
            new ExpressionTranslator().Translate(lambda, context);
            context.AttributeValues.AttributeValues.Values.Single().S.Should().Be(MapperText(plain, declared, format ?? "O"), $"{lambda} with format {format}");
        }
    }

    [Theory]
    [MemberData(nameof(KindsAndValues))]
    public void NullableValue_KeyConditionOnIndexSortKeys_UsesTheMapperText(DateTimeKind declared, DateTimeKind valueKind)
    {
        DateTime? value = Value(valueKind);
        var metadata = new EntityMetadata
        {
            TableName = "Items",
            Properties = new[]
            {
                new PropertyMetadata { PropertyName = "Id", AttributeName = "pk", PropertyType = typeof(string), IsPartitionKey = true, SupportedOperations = null! },
                new PropertyMetadata { PropertyName = "GsiAt", AttributeName = "gsi_at", PropertyType = typeof(DateTime), DateTimeKind = declared, SupportedOperations = null! },
            },
            Indexes = new[] { new IndexMetadata { IndexName = "gsi", IndexType = IndexType.GlobalSecondaryIndex, PartitionKeyProperty = "Id", SortKeyProperty = "GsiAt" } }
        };
        var context = new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.KeysOnly, "gsi");
        new ExpressionTranslator().Translate<Item>(x => x.Id == "p" && x.GsiAt >= value, context);
        context.AttributeValues.AttributeValues.Values.Select(v => v.S).Where(text => text != "p").Should().Equal(MapperText(Value(valueKind), declared));
    }
}
