using System.Globalization;
using System.Linq.Expressions;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Requests;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// GitHub issue #425: a <c>Format</c> on an <c>[Encrypted]</c> property is applied before the value is encrypted, on every path.
/// An update encrypts the text of the <c>Format</c>, the same text that the generated mapper of a Put encrypts and that a property
/// that is not encrypted stores. The plaintext that reaches the encryptor is what these tests check, for every type that applies a
/// <c>Format</c> (a type that a plain property cannot declare a <c>Format</c> on ignores it: <c>Guid</c>, <c>TimeSpan</c>, <c>string</c>,
/// an enum with a format other than D, G or F), for a constant, a captured and a computed value, for <c>IfNotExists</c>, and under
/// en-US and de-DE. A property that is not encrypted keeps writing the <c>Format</c> text (control).
/// </summary>
public class EncryptedFormatUpdateTextTests
{
    public static IEnumerable<object[]> Cultures() =>
        new[] { "en-US", "de-DE" }.Select(c => new object[] { c });

    public enum Level { Low, High }

    private class FormatUpdateExpressions
    {
        public UpdateExpressionProperty<DateTime> DateTimeDate { get; } = new();
        public UpdateExpressionProperty<DateTime?> DateTimeMinuteN { get; } = new();
        public UpdateExpressionProperty<DateTimeOffset> Offset { get; } = new();
        public UpdateExpressionProperty<DateOnly> DateOnlyCompact { get; } = new();
        public UpdateExpressionProperty<TimeOnly> TimeOnlyMinute { get; } = new();
        public UpdateExpressionProperty<int> IntGrouped { get; } = new();
        public UpdateExpressionProperty<int> IntPadded { get; } = new();
        public UpdateExpressionProperty<long> LongHex { get; } = new();
        public UpdateExpressionProperty<decimal> DecimalGrouped { get; } = new();
        public UpdateExpressionProperty<decimal> DecimalRounded { get; } = new();
        public UpdateExpressionProperty<decimal?> DecimalGroupedN { get; } = new();
        public UpdateExpressionProperty<double> DoubleExp { get; } = new();
        public UpdateExpressionProperty<float> FloatRounded { get; } = new();
        public UpdateExpressionProperty<Level> LevelNumber { get; } = new();
        public UpdateExpressionProperty<Guid> GuidN { get; } = new();
        public UpdateExpressionProperty<TimeSpan> SpanC { get; } = new();
        public UpdateExpressionProperty<string> TextX { get; } = new();
        public UpdateExpressionProperty<Level> LevelX { get; } = new();
        public UpdateExpressionProperty<DateTime> PlainDate { get; } = new();
        public UpdateExpressionProperty<int> PlainPadded { get; } = new();
    }

    private class FormatUpdateModel
    {
        public DateTime? DateTimeDate { get; set; }
        public DateTime? DateTimeMinuteN { get; set; }
        public DateTimeOffset? Offset { get; set; }
        public DateOnly? DateOnlyCompact { get; set; }
        public TimeOnly? TimeOnlyMinute { get; set; }
        public int? IntGrouped { get; set; }
        public int? IntPadded { get; set; }
        public long? LongHex { get; set; }
        public decimal? DecimalGrouped { get; set; }
        public decimal? DecimalRounded { get; set; }
        public decimal? DecimalGroupedN { get; set; }
        public double? DoubleExp { get; set; }
        public float? FloatRounded { get; set; }
        public Level? LevelNumber { get; set; }
        public Guid? GuidN { get; set; }
        public TimeSpan? SpanC { get; set; }
        public string? TextX { get; set; }
        public Level? LevelX { get; set; }
        public DateTime? PlainDate { get; set; }
        public int? PlainPadded { get; set; }
    }

    // property name, attribute name, type, Format, encrypted
    private static readonly (string Name, Type Type, string? Format, bool Encrypted)[] Properties =
    {
        ("DateTimeDate", typeof(DateTime), "yyyy-MM-dd", true),
        ("DateTimeMinuteN", typeof(DateTime?), "yyyy-MM-dd HH:mm", true),
        ("Offset", typeof(DateTimeOffset), "yyyy-MM-dd HH:mm zzz", true),
        ("DateOnlyCompact", typeof(DateOnly), "yyyyMMdd", true),
        ("TimeOnlyMinute", typeof(TimeOnly), "HH:mm", true),
        ("IntGrouped", typeof(int), "N0", true),
        ("IntPadded", typeof(int), "D5", true),
        ("LongHex", typeof(long), "X", true),
        ("DecimalGrouped", typeof(decimal), "N2", true),
        ("DecimalRounded", typeof(decimal), "F2", true),
        ("DecimalGroupedN", typeof(decimal?), "N2", true),
        ("DoubleExp", typeof(double), "E3", true),
        ("FloatRounded", typeof(float), "F1", true),
        ("LevelNumber", typeof(Level), "D", true),
        ("GuidN", typeof(Guid), "N", true),
        ("SpanC", typeof(TimeSpan), "c", true),
        ("TextX", typeof(string), "X", true),
        ("LevelX", typeof(Level), "X", true),
        ("PlainDate", typeof(DateTime), "yyyy-MM-dd", false),
        ("PlainPadded", typeof(int), "D5", false),
    };

    // The plaintext of a Put, which is what the generated mapper encrypts (ScalarConversionEmitter.EncryptedTextWrite)
    private static readonly DateTime SampleDateTime = new DateTime(2025, 3, 4, 9, 30, 15, 123, DateTimeKind.Utc).AddTicks(4567);
    private static readonly DateTimeOffset SampleOffset = new(2025, 3, 4, 9, 30, 15, 123, TimeSpan.FromMinutes(330));
    private static readonly DateOnly SampleDate = new(2025, 3, 4);
    private static readonly TimeOnly SampleTime = new TimeOnly(14, 30, 45, 123).Add(TimeSpan.FromTicks(4567));
    private const int SampleInt = 1234567;
    private const long SampleLong = 255L;
    private const decimal SampleDecimal = 1234567.891m;
    private const double SampleDouble = 12345.6789d;
    private const float SampleFloat = 1.25f;
    private const Level SampleLevel = Level.High;
    private static readonly Guid SampleGuid = new("6f9619ff-8b86-d011-b42d-00c04fc964ff");

    private static ExpressionContext CreateContext()
    {
        var metadata = new EntityMetadata
        {
            TableName = "TestTable",
            Properties = Properties.Select(p => new PropertyMetadata
            {
                PropertyName = p.Name,
                AttributeName = p.Name.ToLowerInvariant(),
                PropertyType = p.Type,
                Format = p.Format,
                IsEncrypted = p.Encrypted
            }).ToArray()
        };
        return new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.None);
    }

    private static ExpressionContext Translate(Expression<Func<FormatUpdateExpressions, FormatUpdateModel>> expression)
    {
        var context = CreateContext();
        new UpdateExpressionTranslator(logger: null, isSensitiveField: null, fieldEncryptor: null, encryptionContextId: null)
            .TranslateUpdateExpression(expression, context);
        return context;
    }

    private static string Staged(ExpressionContext context, string placeholder) => context.AttributeValues.AttributeValues[placeholder].S;

    [Theory]
    [MemberData(nameof(Cultures))]
    public void LambdaWithCapturedValues_StagesTheTextOfTheFormat(string culture)
    {
        WithCulture(culture, () =>
        {
            var dateTime = SampleDateTime;
            var offset = SampleOffset;
            var date = SampleDate;
            var time = SampleTime;
            var grouped = SampleInt;
            var hex = SampleLong;
            var decimalValue = SampleDecimal;
            var doubleValue = SampleDouble;
            var floatValue = SampleFloat;
            var level = SampleLevel;
            var guid = SampleGuid;
            var span = TimeSpan.FromMinutes(90);
            var text = "abc";
            var context = Translate(x => new FormatUpdateModel
            {
                DateTimeDate = dateTime, DateTimeMinuteN = dateTime, Offset = offset, DateOnlyCompact = date, TimeOnlyMinute = time,
                IntGrouped = grouped, IntPadded = grouped, LongHex = hex, DecimalGrouped = decimalValue, DecimalRounded = decimalValue,
                DecimalGroupedN = decimalValue, DoubleExp = doubleValue, FloatRounded = floatValue, LevelNumber = level, GuidN = guid,
                SpanC = span, TextX = text, LevelX = level,
            });
            // The text of the Format, as a Put encrypts it and a plain property stores it
            Staged(context, ":p0").Should().Be("2025-03-04");
            Staged(context, ":p1").Should().Be("2025-03-04 09:30");
            Staged(context, ":p2").Should().Be("2025-03-04 09:30 +05:30");
            Staged(context, ":p3").Should().Be("20250304");
            Staged(context, ":p4").Should().Be("14:30");
            Staged(context, ":p5").Should().Be("1,234,567");
            Staged(context, ":p6").Should().Be("1234567");
            Staged(context, ":p7").Should().Be("FF");
            Staged(context, ":p8").Should().Be("1,234,567.89");
            Staged(context, ":p9").Should().Be("1234567.89");
            Staged(context, ":p10").Should().Be("1,234,567.89");
            Staged(context, ":p11").Should().Be("1.235E+004");
            Staged(context, ":p12").Should().Be(SampleFloat.ToString("F1", CultureInfo.InvariantCulture));
            Staged(context, ":p13").Should().Be("1");
            // A type for which a plain property has no Format ignores it, as a Put does
            Staged(context, ":p14").Should().Be("6f9619ff-8b86-d011-b42d-00c04fc964ff");   // Guid.ToString(), with hyphens, not the "N" digits
            Staged(context, ":p15").Should().Be(TimeSpan.FromMinutes(90).Ticks.ToString(CultureInfo.InvariantCulture));
            Staged(context, ":p16").Should().Be("abc");
            Staged(context, ":p17").Should().Be("High");
            context.ParameterMetadata.Should().HaveCount(18).And.OnlyContain(p => p.RequiresEncryption);
        });
    }
    [Theory]
    [MemberData(nameof(Cultures))]
    public void LambdaWithConstantsAndComputedValues_StagesTheTextOfTheFormat(string culture)
    {
        WithCulture(culture, () =>
        {
            var baseDate = new DateOnly(2025, 3, 3);
            var baseTime = new TimeOnly(14, 0);
            var baseInt = 1234566;
            var context = Translate(x => new FormatUpdateModel
            {
                DateOnlyCompact = baseDate.AddDays(1),
                DateTimeDate = new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc),
                IntGrouped = 1234567,
                DecimalRounded = 12345.6789m,
                // Computed in the expression (method calls): evaluated before the value is captured
                TimeOnlyMinute = baseTime.AddMinutes(30),
                IntPadded = Math.Max(baseInt, 1234567),
                GuidN = Guid.Parse("6f9619ff-8b86-d011-b42d-00c04fc964ff"),
            });
            Staged(context, ":p0").Should().Be("20250304");
            Staged(context, ":p1").Should().Be("2025-03-04");
            Staged(context, ":p2").Should().Be("1,234,567");
            Staged(context, ":p3").Should().Be("12345.68");
            Staged(context, ":p4").Should().Be("14:30");
            Staged(context, ":p5").Should().Be("1234567");
            Staged(context, ":p6").Should().Be("6f9619ff-8b86-d011-b42d-00c04fc964ff");
            context.ParameterMetadata.Should().HaveCount(7).And.OnlyContain(p => p.RequiresEncryption);
        });
    }
    [Theory]
    [MemberData(nameof(Cultures))]
    public void IfNotExists_StagesTheTextOfTheFormat(string culture)
    {
        WithCulture(culture, () =>
        {
            var date = SampleDate;
            var number = SampleInt;
            var context = Translate(x => new FormatUpdateModel
            {
                DateOnlyCompact = x.DateOnlyCompact.IfNotExists(date),
                IntGrouped = x.IntGrouped.IfNotExists(number),
            });
            Staged(context, ":p0").Should().Be("20250304");
            Staged(context, ":p1").Should().Be("1,234,567");
            context.ParameterMetadata.Should().HaveCount(2).And.OnlyContain(p => p.RequiresEncryption);
        });
    }
    // A property without a Format keeps the invariant text of earlier 1.2 builds (no Format is no change)
    [Fact]
    public void AnEncryptedPropertyWithoutAFormat_StagesTheInvariantText()
    {
        var metadata = new EntityMetadata
        {
            TableName = "TestTable",
            Properties = new[]
            {
                new PropertyMetadata { PropertyName = "DateTimeDate", AttributeName = "d", PropertyType = typeof(DateTime), IsEncrypted = true },
                new PropertyMetadata { PropertyName = "IntGrouped", AttributeName = "i", PropertyType = typeof(int), IsEncrypted = true },
                new PropertyMetadata { PropertyName = "LevelNumber", AttributeName = "l", PropertyType = typeof(Level), IsEncrypted = true },
            }
        };
        var dateTime = SampleDateTime;
        var context = new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.None);
        new UpdateExpressionTranslator(logger: null, isSensitiveField: null, fieldEncryptor: null, encryptionContextId: null)
            .TranslateUpdateExpression<FormatUpdateExpressions, FormatUpdateModel>(
                x => new FormatUpdateModel { DateTimeDate = dateTime, IntGrouped = 1234567, LevelNumber = Level.High }, context);
        Staged(context, ":p0").Should().Be("2025-03-04T09:30:15.1234567Z");
        Staged(context, ":p1").Should().Be("1234567");
        Staged(context, ":p2").Should().Be("High");
    }
    [Theory]
    [MemberData(nameof(Cultures))]
    public void ANullValue_OfAnEncryptedPropertyWithAFormat_IsStillAttributeNull(string culture)
    {
        WithCulture(culture, () =>
        {
            var context = Translate(x => new FormatUpdateModel { DateTimeMinuteN = null, DecimalGroupedN = null });

            context.AttributeValues.AttributeValues[":p0"].NULL.Should().BeTrue();
            context.AttributeValues.AttributeValues[":p1"].NULL.Should().BeTrue();
        });
    }

    // Control: a property that is not encrypted keeps writing the text of its Format, as a Put does
    [Theory]
    [MemberData(nameof(Cultures))]
    public void PropertyThatIsNotEncrypted_StillStagesTheTextOfItsFormat(string culture)
    {
        WithCulture(culture, () =>
        {
            var dateTime = SampleDateTime;
            var number = 42;

            var context = Translate(x => new FormatUpdateModel { PlainDate = dateTime, PlainPadded = number });

            Staged(context, ":p0").Should().Be("2025-03-04");
            Staged(context, ":p1").Should().Be("00042");
            context.ParameterMetadata.Should().BeEmpty();
        });
    }

    private class StampUpdateExpressions
    {
        public UpdateExpressionProperty<DateTime> Stamp { get; } = new();
        public UpdateExpressionProperty<string> Marker { get; } = new();
    }

    private class StampUpdateModel
    {
        public DateTime? Stamp { get; set; }
        public string? Marker { get; set; }
    }

    // The source of a computed non-key field that is also a mapped column goes through the translator's computed-field path, which
    // writes the column on its own. Proves: an [Encrypted] DateTime source with a Format stages the text of the Format for the column,
    // and the recomputed key keeps the key text of the clock.
    [Theory]
    [MemberData(nameof(Cultures))]
    public void ComputedFieldSource_EncryptedDateTimeWithAFormat_StagesTheTextOfTheFormat(string culture)
    {
        WithCulture(culture, () =>
        {
            var stamp = SampleDateTime;
            var marker = "m";
            var metadata = new EntityMetadata
            {
                TableName = "TestTable",
                Properties = new[]
                {
                    new PropertyMetadata { PropertyName = "Id", AttributeName = "pk", PropertyType = typeof(string), IsPartitionKey = true },
                    new PropertyMetadata
                    {
                        PropertyName = "ComputedKey", AttributeName = "gsi1pk", PropertyType = typeof(string),
                        ComputedField = new ComputedFieldMetadata { SourceProperties = new[] { "Stamp", "Marker" }, Format = "KEY#{0:yyyy-MM-dd}#{1}" }
                    },
                    new PropertyMetadata
                    {
                        PropertyName = "Stamp", AttributeName = "stamp", PropertyType = typeof(DateTime), Format = "yyyy-MM-dd", IsEncrypted = true,
                        ComputedFieldTargets = new[] { "ComputedKey" }
                    },
                    new PropertyMetadata
                    {
                        PropertyName = "Marker", AttributeName = "marker", PropertyType = typeof(string),
                        ComputedFieldTargets = new[] { "ComputedKey" }
                    },
                }
            };
            var context = new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.None);
            new UpdateExpressionTranslator(logger: null, isSensitiveField: null, fieldEncryptor: null, encryptionContextId: null)
                .TranslateUpdateExpression<StampUpdateExpressions, StampUpdateModel>(x => new StampUpdateModel { Stamp = stamp, Marker = marker }, context);
            var texts = context.AttributeValues.AttributeValues.Values.Select(v => v.S).ToArray();
            texts.Should().Contain("KEY#2025-03-04#m", "the key text is built from the clock with the specifier of the key");
            texts.Should().Contain("2025-03-04", "the encrypted column holds the text of its Format, as a Put encrypts it");
            texts.Should().NotContain("2025-03-04T09:30:15.1234567Z", "the invariant text is not written when the property declares a Format");
            context.ParameterMetadata.Should().ContainSingle(p => p.PropertyName == "Stamp" && p.RequiresEncryption);
        });
    }

    private enum SourceLevel { Low, High }
    private class MixedSourceUpdateExpressions
    {
        public UpdateExpressionProperty<int> Count { get; } = new();
        public UpdateExpressionProperty<DateOnly> Day { get; } = new();
        public UpdateExpressionProperty<SourceLevel> Level { get; } = new();
        public UpdateExpressionProperty<decimal> Amount { get; } = new();
        public UpdateExpressionProperty<int> PlainCount { get; } = new();
    }
    private class MixedSourceUpdateModel
    {
        public int? Count { get; set; }
        public DateOnly? Day { get; set; }
        public SourceLevel? Level { get; set; }
        public decimal? Amount { get; set; }
        public int? PlainCount { get; set; }
    }
    // Proves: the column of an [Encrypted] computed-field source of every type that applies a Format is the text of the Format
    // (number, DateOnly, enum D, decimal), as a Put encrypts it, and the column of a source that is not encrypted keeps its value.
    [Theory]
    [MemberData(nameof(Cultures))]
    public void ComputedFieldSource_EncryptedNonDateTimeTypesWithAFormat_StageTheTextOfTheFormat(string culture)
    {
        WithCulture(culture, () =>
        {
            var metadata = new EntityMetadata
            {
                TableName = "TestTable",
                Properties = new[]
                {
                    new PropertyMetadata { PropertyName = "Id", AttributeName = "pk", PropertyType = typeof(string), IsPartitionKey = true },
                    new PropertyMetadata
                    {
                        PropertyName = "ComputedKey", AttributeName = "gsi1pk", PropertyType = typeof(string),
                        ComputedField = new ComputedFieldMetadata
                        {
                            SourceProperties = new[] { "Count", "Day", "Level", "Amount", "PlainCount" },
                            Format = "K#{0}#{1}#{2}#{3}#{4}"
                        }
                    },
                    new PropertyMetadata { PropertyName = "Count", AttributeName = "count", PropertyType = typeof(int), Format = "D5", IsEncrypted = true, ComputedFieldTargets = new[] { "ComputedKey" } },
                    new PropertyMetadata { PropertyName = "Day", AttributeName = "day", PropertyType = typeof(DateOnly), Format = "dd.MM.yyyy", IsEncrypted = true, ComputedFieldTargets = new[] { "ComputedKey" } },
                    new PropertyMetadata { PropertyName = "Level", AttributeName = "level", PropertyType = typeof(SourceLevel), Format = "D", IsEncrypted = true, ComputedFieldTargets = new[] { "ComputedKey" } },
                    new PropertyMetadata { PropertyName = "Amount", AttributeName = "amount", PropertyType = typeof(decimal), Format = "F2", IsEncrypted = true, ComputedFieldTargets = new[] { "ComputedKey" } },
                    new PropertyMetadata { PropertyName = "PlainCount", AttributeName = "plain", PropertyType = typeof(int), Format = "D5", ComputedFieldTargets = new[] { "ComputedKey" } },
                }
            };
            var context = new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.None);
            new UpdateExpressionTranslator(logger: null, isSensitiveField: null, fieldEncryptor: null, encryptionContextId: null)
                .TranslateUpdateExpression<MixedSourceUpdateExpressions, MixedSourceUpdateModel>(
                    x => new MixedSourceUpdateModel { Count = 42, Day = new DateOnly(2025, 3, 4), Level = SourceLevel.High, Amount = 3.5m, PlainCount = 42 }, context);
            var texts = context.AttributeValues.AttributeValues.Values.Select(v => v.S).Where(t => t != null).ToArray();
            texts.Should().Contain(new[] { "00042", "04.03.2025", "1", "3.50" }, "each encrypted column is the text of its Format, as a Put encrypts it");
            context.AttributeValues.AttributeValues.Values.Count(v => v.N == "42").Should().Be(1, "the column that is not encrypted keeps its number");
            context.ParameterMetadata.Count(p => p.RequiresEncryption).Should().Be(4);
        });
    }
    private static void WithCulture(string name, Action action)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
