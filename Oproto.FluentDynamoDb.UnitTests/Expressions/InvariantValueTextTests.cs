using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Utility;
using System.Globalization;
using System.Linq.Expressions;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// Issues #277 and #305: a number or a date and time that the runtime library puts into an
/// <see cref="AttributeValue"/> does not depend on the current culture. The text of an encrypted value in an update
/// expression is the text that the generated mapper encrypts on Put (<c>"O"</c> for dates and times, invariant
/// digits for numbers), so Put and Update write the same plaintext.
/// </summary>
public class InvariantValueTextTests
{
    public static IEnumerable<object[]> Cultures() =>
        new[] { "en-US", "de-DE", "en-GB", "fr-FR", "ar-SA" }.Select(c => new object[] { c });

    private class TestUpdateExpressions
    {
        public UpdateExpressionProperty<decimal> Price { get; } = new();
        public UpdateExpressionProperty<double> Rate { get; } = new();
        public UpdateExpressionProperty<float> Ratio { get; } = new();
        public UpdateExpressionProperty<int> Count { get; } = new();
        public UpdateExpressionProperty<DateTime> When { get; } = new();
        public UpdateExpressionProperty<DateTimeOffset> Offset { get; } = new();
        public UpdateExpressionProperty<DateOnly> Day { get; } = new();
        public UpdateExpressionProperty<TimeOnly> At { get; } = new();
    }

    private class TestUpdateModel
    {
        public decimal? Price { get; set; }
        public double? Rate { get; set; }
        public float? Ratio { get; set; }
        public int? Count { get; set; }
        public DateTime? When { get; set; }
        public DateTimeOffset? Offset { get; set; }
        public DateOnly? Day { get; set; }
        public TimeOnly? At { get; set; }
    }

    private static readonly (string Property, Type Type)[] Properties =
    {
        ("Price", typeof(decimal)), ("Rate", typeof(double)), ("Ratio", typeof(float)), ("Count", typeof(int)),
        ("When", typeof(DateTime)), ("Offset", typeof(DateTimeOffset)), ("Day", typeof(DateOnly)), ("At", typeof(TimeOnly)),
    };

    private static ExpressionContext CreateContext(bool encrypted)
    {
        var metadata = new EntityMetadata
        {
            TableName = "TestTable",
            Properties = Properties.Select(p => new PropertyMetadata
            {
                PropertyName = p.Property,
                AttributeName = p.Property.ToLowerInvariant(),
                PropertyType = p.Type,
                IsEncrypted = encrypted
            }).ToArray()
        };
        return new ExpressionContext(new AttributeValueInternal(), new AttributeNameInternal(), metadata, ExpressionValidationMode.None);
    }

    private static UpdateExpressionTranslator CreateTranslator()
        => new(logger: null, isSensitiveField: null, fieldEncryptor: null, encryptionContextId: null);

    private static void Translate(bool encrypted, Expression<Func<TestUpdateExpressions, TestUpdateModel>> expression, out ExpressionContext context)
    {
        context = CreateContext(encrypted);
        CreateTranslator().TranslateUpdateExpression(expression, context);
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void EncryptedUpdate_StagesTheSamePlaintextAsAPut(string culture)
    {
        WithCulture(culture, () =>
        {
            var price = 1234567.891m;
            var rate = 0.1d;
            var ratio = 1.25f;
            var count = -5;
            var when = new DateTime(2024, 12, 28, 14, 30, 45, 123, DateTimeKind.Utc).AddTicks(4567);
            var offset = new DateTimeOffset(2024, 12, 28, 14, 30, 45, 123, TimeSpan.FromHours(2));
            var day = new DateOnly(2024, 12, 28);
            var at = new TimeOnly(14, 30, 45, 123, 456);

            Translate(true, x => new TestUpdateModel
            {
                Price = price, Rate = rate, Ratio = ratio, Count = count, When = when, Offset = offset, Day = day, At = at
            }, out var context);

            // The same plaintext as the generated Put mapper (InvariantValueTextTests in the source generator tests)
            var staged = context.AttributeValues.AttributeValues;
            staged[":p0"].S.Should().Be("1234567.891");
            staged[":p1"].S.Should().Be("0.1");
            staged[":p2"].S.Should().Be("1.25");
            staged[":p3"].S.Should().Be("-5");
            staged[":p4"].S.Should().Be("2024-12-28T14:30:45.1234567Z");
            staged[":p5"].S.Should().Be("2024-12-28T14:30:45.1230000+02:00");
            staged[":p6"].S.Should().Be("2024-12-28");
            staged[":p7"].S.Should().Be("14:30:45.1234560");
            context.ParameterMetadata.Should().HaveCount(8).And.OnlyContain(p => p.RequiresEncryption);
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void PlainUpdate_StoresNumbersWithTheInvariantCulture(string culture)
    {
        WithCulture(culture, () =>
        {
            var price = 1234567.891m;
            var rate = 0.1d;
            var count = -5;

            Translate(false, x => new TestUpdateModel { Price = price, Rate = rate, Count = count }, out var context);

            var staged = context.AttributeValues.AttributeValues;
            staged[":p0"].N.Should().Be("1234567.891");
            staged[":p1"].N.Should().Be("0.1");
            staged[":p2"].N.Should().Be("-5");
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void WithValueAndTheNumberCollections_UseTheInvariantCulture(string culture)
    {
        WithCulture(culture, () =>
        {
            var values = new AttributeValueInternal();
            values.WithValue(":d", 3.5m);
            values.WithValue(":ints", new List<int> { -1, 2 });
            values.WithValue(":decs", new List<decimal> { 1.5m, 2.25m });
            values.WithValue(":longs", new List<long> { -7L });
            var formatted = values.AddFormattedValue(new List<decimal> { 0.5m });

            values.AttributeValues[":d"].N.Should().Be("3.5");
            values.AttributeValues[":ints"].L.Select(v => v.N).Should().Equal("-1", "2");
            values.AttributeValues[":decs"].L.Select(v => v.N).Should().Equal("1.5", "2.25");
            values.AttributeValues[":longs"].L.Single().N.Should().Be("-7");
            values.AttributeValues[formatted].L.Single().N.Should().Be("0.5");
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void NumberSetsAndTtl_UseTheInvariantCulture(string culture)
    {
        WithCulture(culture, () =>
        {
            AttributeValueConverter.ToNumberSet(new HashSet<decimal> { 1.5m }).NS.Should().Equal("1.5");
            AttributeValueConverter.ToNumberSet(new HashSet<int> { -3 }).NS.Should().Equal("-3");
            AttributeValueConverter.ToNumberSet(new HashSet<long> { -3L }).NS.Should().Equal("-3");

            var ttl = AttributeValueConverter.ToTtl(new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc))!;
            ttl.N.Should().Be("1893553445");
            AttributeValueConverter.FromTtl(ttl).Should().Be(new DateTime(2030, 1, 2, 3, 4, 5, DateTimeKind.Utc));
            AttributeValueConverter.FromTtlOffset(ttl).Should().Be(new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero));
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void PartiQLParameters_UseTheInvariantCulture(string culture)
    {
        WithCulture(culture, () =>
        {
            var builder = new PartiQLRequestBuilder<Row>(Substitute.For<Amazon.DynamoDBv2.IAmazonDynamoDB>());
            builder.WithStatement("SELECT * FROM T WHERE a = {0} AND b = {1} AND c = {2} AND d = {3}", 3.5m, 0.1d, 1.25f, -5);
            var parameters = builder.ToRequest().Parameters;

            parameters.Select(p => p.N).Should().Equal("3.5", "0.1", "1.25", "-5");
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void AddFormattedValue_DateOnlyAndTimeOnly_UseTheInvariantRoundTripText(string culture)
    {
        WithCulture(culture, () =>
        {
            var values = new AttributeValueInternal();
            var day = values.AddFormattedValue(new DateOnly(2024, 12, 28));
            var time = values.AddFormattedValue(new TimeOnly(14, 30, 45, 123));
            var dayFormat = values.AddFormattedValue(new DateOnly(2024, 12, 28), "dd/MM/yyyy");
            var timeFormat = values.AddFormattedValue(new TimeOnly(14, 30, 45), "HH:mm");
            var number = values.AddFormattedValue(1234.5m, "F2");
            values.AttributeValues[day].S.Should().Be("2024-12-28");
            values.AttributeValues[time].S.Should().Be("14:30:45.1230000");
            values.AttributeValues[dayFormat].S.Should().Be("28/12/2024");
            values.AttributeValues[timeFormat].S.Should().Be("14:30");
            values.AttributeValues[number].N.Should().Be("1234.50");
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void PartiQLParameters_DatesTimesAndFormattedValues_UseTheInvariantCulture(string culture)
    {
        WithCulture(culture, () =>
        {
            var builder = new PartiQLRequestBuilder<Row>(Substitute.For<Amazon.DynamoDBv2.IAmazonDynamoDB>());
            builder.WithStatement(
                "SELECT * FROM T WHERE a = {0} AND b = {1} AND c = {2:F2} AND d = {3:yyyy-MM-dd} AND e = {4:yyyy-MM-dd} AND f = {5} AND g = {6} AND h = {7:F1} AND i = {8:yyyy-MM-dd}",
                new DateOnly(2024, 12, 28), new TimeOnly(14, 30, 45), 3.5m,
                new DateTime(2024, 12, 28, 14, 30, 45, DateTimeKind.Utc),
                new DateTimeOffset(2024, 12, 28, 14, 30, 45, TimeSpan.Zero),
                new DateTime(2024, 12, 28, 14, 30, 45, DateTimeKind.Utc),
                new DateTimeOffset(2024, 12, 28, 14, 30, 45, TimeSpan.Zero),
                1234.5d,
                new DateOnly(2024, 12, 28));
            var p = builder.ToRequest().Parameters;
            p[0].S.Should().Be("2024-12-28");
            p[1].S.Should().Be("14:30:45.0000000");
            p[2].N.Should().Be("3.50");
            p[3].S.Should().Be("2024-12-28");
            p[4].S.Should().Be("2024-12-28");
            p[5].S.Should().Be("2024-12-28T14:30:45.0000000Z");
            p[6].S.Should().Be("2024-12-28T14:30:45.0000000+00:00");
            p[7].N.Should().Be("1234.5");
            p[8].S.Should().Be("2024-12-28");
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

    private class Row : IDynamoDbEntity
    {
        public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity, FluentDynamoDbOptions? options = null)
            where TSelf : IDynamoDbEntity => new();
        public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity, FluentDynamoDbOptions? options, KeyInputMode keyInputMode)
            where TSelf : IDynamoDbEntity => new();
        public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
            where TSelf : IReadOnlyEntity => (TSelf)(object)new Row();
        public static TSelf FromDynamoDb<TSelf>(IList<Dictionary<string, AttributeValue>> items, FluentDynamoDbOptions? options = null)
            where TSelf : IDynamoDbEntity => (TSelf)(object)new Row();
        public static Task<TSelf> FromDynamoDbAsync<TSelf>(IList<Dictionary<string, AttributeValue>> items, IBlobStorageProvider? blobProvider, IFieldEncryptor? fieldEncryptor, FluentDynamoDbOptions? options, CancellationToken cancellationToken)
            where TSelf : IDynamoDbEntity => Task.FromResult((TSelf)(object)new Row());
        public static string GetPartitionKey(Dictionary<string, AttributeValue> item) => string.Empty;
        public static bool MatchesEntity(Dictionary<string, AttributeValue> item) => true;
        public static bool RequiresWriteTransaction => false;
        public static EntityMetadata GetEntityMetadata() => new()
        {
            TableName = "Test",
            Properties = Array.Empty<PropertyMetadata>(),
            Indexes = Array.Empty<IndexMetadata>(),
            Relationships = Array.Empty<RelationshipMetadata>()
        };
    }
}
