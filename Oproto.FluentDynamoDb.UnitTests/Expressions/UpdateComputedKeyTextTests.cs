using System.Globalization;
using System.Linq.Expressions;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Requests;
using EntityMetadata = Oproto.FluentDynamoDb.Metadata.EntityMetadata;
using PropertyMetadata = Oproto.FluentDynamoDb.Metadata.PropertyMetadata;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// An update that recomputes a computed key (a computed GSI key) writes the same key text as <c>Put</c> and
/// <c>Keys.Pk/Sk</c>: the canonical, invariant text of issues #295 and #304, in every culture.
/// </summary>
public class UpdateComputedKeyTextTests
{
    private class KeyEntity
    {
        public string Id { get; set; } = string.Empty;
        public string? ComputedKey { get; set; }
    }

    private class KeyUpdateExpressions
    {
        public UpdateExpressionProperty<string> Id { get; } = new();
        public UpdateExpressionProperty<string?> ComputedKey { get; } = new();
    }

    private class KeyUpdateModel
    {
        public DateOnly? Day { get; set; }
        public TimeOnly? Clock { get; set; }
        public decimal? Amount { get; set; }
        public double? Ratio { get; set; }
        public int? Count { get; set; }
        public DateTimeOffset? Moment { get; set; }
        public DateTime? Stamp { get; set; }
        public TimeSpan? Span { get; set; }
        public int? Seq { get; set; }
    }

    private static EntityMetadata Metadata(string format, params (string Name, Type Type)[] sources)
    {
        var properties = new List<PropertyMetadata>
        {
            new() { PropertyName = "Id", AttributeName = "pk", PropertyType = typeof(string), IsPartitionKey = true },
            new()
            {
                PropertyName = "ComputedKey",
                AttributeName = "gsi1pk",
                PropertyType = typeof(string),
                ComputedField = new ComputedFieldMetadata
                {
                    SourceProperties = sources.Select(s => s.Name).ToArray(),
                    Format = format
                }
            }
        };
        foreach (var (name, type) in sources)
        {
            properties.Add(new PropertyMetadata
            {
                PropertyName = name,
                AttributeName = name.ToLowerInvariant(),
                PropertyType = type,
                ComputedFieldTargets = new[] { "ComputedKey" }
            });
        }
        return new EntityMetadata { TableName = "KeyTextTable", Properties = properties.ToArray() };
    }

    private static string Update(EntityMetadata metadata, Expression<Func<KeyUpdateExpressions, KeyUpdateModel>> expression)
    {
        var translator = new UpdateExpressionTranslator(null, null, null, null);
        var context = new ExpressionContext(
            new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.None);
        var result = translator.TranslateUpdateExpression(expression, context);
        // The computed attribute is assigned in the SET clause as "#attr = :pN"
        var setClause = result;
        var attrName = context.AttributeNames.AttributeNames.First(kv => kv.Value == "gsi1pk").Key;
        var after = setClause.Substring(setClause.IndexOf(attrName + " = ", StringComparison.Ordinal) + attrName.Length + 3);
        var valueName = new string(after.TakeWhile(c => c != ',' && c != ' ').ToArray());
        return context.AttributeValues.AttributeValues[valueName].S;
    }

    public static IEnumerable<object[]> Cultures() =>
        new[] { "en-US", "de-DE", "sv-SE", "th-TH", "fi-FI" }.Select(c => new object[] { c });

    [Theory]
    [MemberData(nameof(Cultures))]
    public void NoSpecifier_DateOnlyAndNegativeDecimal_WriteCanonicalText(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var metadata = Metadata("{0}#{1}", ("Day", typeof(DateOnly)), ("Amount", typeof(decimal)));
            var day = new DateOnly(2024, 12, 25);
            var amount = -3.5m;
            Update(metadata, x => new KeyUpdateModel { Day = day, Amount = amount }).Should().Be("2024-12-25#-3.5");
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void NoSpecifier_TimeAndNumbers_WriteCanonicalText(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var metadata = Metadata("{0}#{1}#{2}#{3}",
                ("Clock", typeof(TimeOnly)), ("Ratio", typeof(double)), ("Count", typeof(int)), ("Span", typeof(TimeSpan)));
            var clock = new TimeOnly(14, 30, 45, 123);
            var ratio = -0.25d;
            var count = -7;
            var span = TimeSpan.FromSeconds(90);
            Update(metadata, x => new KeyUpdateModel { Clock = clock, Ratio = ratio, Count = count, Span = span })
                .Should().Be("14:30:45.1230000#-0.25#-7#900000000");
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void NoSpecifier_DateTimeOffsetAndDateTime_WriteCanonicalText(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var metadata = Metadata("{0}#{1}", ("Moment", typeof(DateTimeOffset)), ("Stamp", typeof(DateTime)));
            var moment = new DateTimeOffset(2024, 12, 25, 14, 30, 0, TimeSpan.FromHours(2));
            var stamp = new DateTime(2024, 12, 25, 14, 30, 0, DateTimeKind.Unspecified);
            Update(metadata, x => new KeyUpdateModel { Moment = moment, Stamp = stamp })
                .Should().Be("2024-12-25T12:30:00.000Z#2024-12-25T14:30:00.000Z");
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void MixedFormat_UnspecifiedComponentIsCanonicalAndSpecifiedComponentKeepsItsSpecifier(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var metadata = Metadata("AT#{0}#SEQ#{1:D4}", ("Moment", typeof(DateTimeOffset)), ("Seq", typeof(int)));
            var moment = new DateTimeOffset(2024, 12, 25, 14, 30, 0, TimeSpan.FromHours(2));
            var seq = 7;
            Update(metadata, x => new KeyUpdateModel { Moment = moment, Seq = seq })
                .Should().Be("AT#2024-12-25T12:30:00.000Z#SEQ#0007");
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void MixedFormat_DateOnlyAndDecimalWithoutSpecifier_AreCanonical(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            var metadata = Metadata("{0}#{1}#{2:D4}", ("Day", typeof(DateOnly)), ("Amount", typeof(decimal)), ("Seq", typeof(int)));
            var day = new DateOnly(2024, 12, 25);
            var amount = -3.5m;
            var seq = 12;
            Update(metadata, x => new KeyUpdateModel { Day = day, Amount = amount, Seq = seq })
                .Should().Be("2024-12-25#-3.5#0012");
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }
}
