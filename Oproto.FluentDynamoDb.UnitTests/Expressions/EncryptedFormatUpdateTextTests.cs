using System.Globalization;
using System.Linq.Expressions;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Requests;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// GitHub issue #425: an update of an <c>[Encrypted]</c> property that declares a <c>Format</c> encrypts the same text as a
/// Put (the invariant text that the generated mapper writes and the generated reader parses), not the text of the
/// <c>Format</c>. The plaintext that reaches the encryptor is what these tests check, for every type that accepts a
/// <c>Format</c>, for a constant, a captured and a computed value, for <c>IfNotExists</c>, and under en-US and de-DE. A property
/// that is not encrypted keeps writing the <c>Format</c> text, as a Put does (control).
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
    public void LambdaWithCapturedValues_StagesTheInvariantTextOfAPut(string culture)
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
            var context = Translate(x => new FormatUpdateModel
            {
                DateTimeDate = dateTime, DateTimeMinuteN = dateTime, Offset = offset, DateOnlyCompact = date, TimeOnlyMinute = time,
                IntGrouped = grouped, IntPadded = grouped, LongHex = hex, DecimalGrouped = decimalValue, DecimalRounded = decimalValue,
                DecimalGroupedN = decimalValue, DoubleExp = doubleValue, FloatRounded = floatValue, LevelNumber = level, GuidN = guid,
            });

            // The text of a Put: "O" for a date or a time, the invariant digits of a number, the name of an enum
            Staged(context, ":p0").Should().Be("2025-03-04T09:30:15.1234567Z");
            Staged(context, ":p1").Should().Be("2025-03-04T09:30:15.1234567Z");
            Staged(context, ":p2").Should().Be("2025-03-04T09:30:15.1230000+05:30");
            Staged(context, ":p3").Should().Be("2025-03-04");
            Staged(context, ":p4").Should().Be("14:30:45.1234567");
            Staged(context, ":p5").Should().Be("1234567");
            Staged(context, ":p6").Should().Be("1234567");
            Staged(context, ":p7").Should().Be("255");
            Staged(context, ":p8").Should().Be("1234567.891");
            Staged(context, ":p9").Should().Be("1234567.891");
            Staged(context, ":p10").Should().Be("1234567.891");
            Staged(context, ":p11").Should().Be("12345.6789");
            Staged(context, ":p12").Should().Be("1.25");
            Staged(context, ":p13").Should().Be("High");
            Staged(context, ":p14").Should().Be("6f9619ff-8b86-d011-b42d-00c04fc964ff");   // Guid.ToString(), with hyphens, not the "N" digits
            context.ParameterMetadata.Should().HaveCount(15).And.OnlyContain(p => p.RequiresEncryption);
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void LambdaWithConstantsAndComputedValues_StagesTheInvariantTextOfAPut(string culture)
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

            Staged(context, ":p0").Should().Be("2025-03-04");
            Staged(context, ":p1").Should().Be("2025-03-04T09:30:00.0000000Z");
            Staged(context, ":p2").Should().Be("1234567");
            Staged(context, ":p3").Should().Be("12345.6789");
            Staged(context, ":p4").Should().Be("14:30:00.0000000");
            Staged(context, ":p5").Should().Be("1234567");
            Staged(context, ":p6").Should().Be("6f9619ff-8b86-d011-b42d-00c04fc964ff");
            context.ParameterMetadata.Should().HaveCount(7).And.OnlyContain(p => p.RequiresEncryption);
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void IfNotExists_StagesTheInvariantTextOfAPut(string culture)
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

            Staged(context, ":p0").Should().Be("2025-03-04");
            Staged(context, ":p1").Should().Be("1234567");
            context.ParameterMetadata.Should().HaveCount(2).And.OnlyContain(p => p.RequiresEncryption);
        });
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
    // writes the column on its own. Proves: an [Encrypted] DateTime source with a Format stages the text of a Put for the column,
    // and the recomputed key keeps the key text of the clock.
    [Theory]
    [MemberData(nameof(Cultures))]
    public void ComputedFieldSource_EncryptedDateTimeWithAFormat_StagesTheInvariantTextOfAPut(string culture)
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
            texts.Should().Contain("2025-03-04T09:30:15.1234567Z", "the encrypted column holds the invariant text of a Put");
            texts.Should().NotContain("2025-03-04", "the Format text is not written to an encrypted column");
            context.ParameterMetadata.Should().ContainSingle(p => p.PropertyName == "Stamp" && p.RequiresEncryption);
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
