using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Requests;
using System.Globalization;
using System.Linq.Expressions;
namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// GitHub issue #385: assigning a whole <c>Dictionary&lt;string, T&gt;</c> in an update (<c>Set(x =&gt; new M { Map = dict })</c>)
/// was converted like any enumerable, so each entry became the string <c>[key, value.ToString()]</c> in an <c>L</c> (the text of
/// a <see cref="DateTime"/> depended on the culture), where a Put writes an <c>M</c> and the entity mapper reads a map property
/// from <c>M</c> only. The update now writes an <c>M</c> with the values converted as a Put converts them, with the declared
/// <c>DateTimeKind</c> and <c>Format</c> of the property.
/// </summary>
public class UpdateWholeDictionaryTests
{
    public static IEnumerable<object[]> Cultures() =>
        new[] { "en-US", "de-DE", "fr-FR", "ar-SA" }.Select(c => new object[] { c });

    private enum Shade { Red = 1, Green = 2 }

    private sealed class Nested
    {
        public string Name { get; set; } = string.Empty;
    }

    private class TestUpdateExpressions
    {
        public UpdateExpressionProperty<Dictionary<string, string>> Names { get; } = new();
        public UpdateExpressionProperty<Dictionary<string, int>> Counts { get; } = new();
        public UpdateExpressionProperty<Dictionary<string, decimal>> Prices { get; } = new();
        public UpdateExpressionProperty<Dictionary<string, bool>> Flags { get; } = new();
        public UpdateExpressionProperty<Dictionary<string, Guid>> Ids { get; } = new();
        public UpdateExpressionProperty<Dictionary<string, Shade>> Shades { get; } = new();
        public UpdateExpressionProperty<Dictionary<string, DateTime>> Moments { get; } = new();
        public UpdateExpressionProperty<Dictionary<string, DateTime>> MomentsUtc { get; } = new();
        public UpdateExpressionProperty<Dictionary<string, DateTime>> MomentsLocal { get; } = new();
        public UpdateExpressionProperty<Dictionary<string, DateTime>> MomentsFormat { get; } = new();
        public UpdateExpressionProperty<Dictionary<string, DateTimeOffset>> Offsets { get; } = new();
        public UpdateExpressionProperty<Dictionary<string, byte[]>> Blobs { get; } = new();
        public UpdateExpressionProperty<Dictionary<string, AttributeValue>> Raw { get; } = new();
        public UpdateExpressionProperty<Dictionary<string, object>> Loose { get; } = new();
        public UpdateExpressionProperty<Dictionary<string, List<int>>> Lists { get; } = new();
        public UpdateExpressionProperty<Dictionary<string, Nested>> Nesteds { get; } = new();
        public UpdateExpressionProperty<List<DateTime>> SlotsUtc { get; } = new();
        public UpdateExpressionProperty<List<DateTime>> SlotsFormat { get; } = new();
        public UpdateExpressionProperty<List<DateTime>> Slots { get; } = new();
    }

    private class TestUpdateModel
    {
        public Dictionary<string, string>? Names { get; set; }
        public Dictionary<string, int>? Counts { get; set; }
        public Dictionary<string, decimal>? Prices { get; set; }
        public Dictionary<string, bool>? Flags { get; set; }
        public Dictionary<string, Guid>? Ids { get; set; }
        public Dictionary<string, Shade>? Shades { get; set; }
        public Dictionary<string, DateTime>? Moments { get; set; }
        public Dictionary<string, DateTime>? MomentsUtc { get; set; }
        public Dictionary<string, DateTime>? MomentsLocal { get; set; }
        public Dictionary<string, DateTime>? MomentsFormat { get; set; }
        public Dictionary<string, DateTimeOffset>? Offsets { get; set; }
        public Dictionary<string, byte[]>? Blobs { get; set; }
        public Dictionary<string, AttributeValue>? Raw { get; set; }
        public Dictionary<string, object>? Loose { get; set; }
        public Dictionary<string, List<int>>? Lists { get; set; }
        public Dictionary<string, Nested>? Nesteds { get; set; }
        public List<DateTime>? SlotsUtc { get; set; }
        public List<DateTime>? SlotsFormat { get; set; }
        public List<DateTime>? Slots { get; set; }
    }

    private static PropertyMetadata Property(string name, Type type, DateTimeKind? kind = null, string? format = null) => new()
    {
        PropertyName = name,
        AttributeName = name.ToLowerInvariant(),
        PropertyType = type,
        DateTimeKind = kind,
        Format = format
    };

    private static ExpressionContext CreateContext() => new(
        new AttributeValueInternal(),
        new AttributeNameInternal(),
        new EntityMetadata
        {
            TableName = "TestTable",
            Properties = new[]
            {
                Property("Names", typeof(Dictionary<string, string>)),
                Property("Counts", typeof(Dictionary<string, int>)),
                Property("Prices", typeof(Dictionary<string, decimal>)),
                Property("Flags", typeof(Dictionary<string, bool>)),
                Property("Ids", typeof(Dictionary<string, Guid>)),
                Property("Shades", typeof(Dictionary<string, Shade>)),
                Property("Moments", typeof(Dictionary<string, DateTime>)),
                Property("MomentsUtc", typeof(Dictionary<string, DateTime>), DateTimeKind.Utc),
                Property("MomentsLocal", typeof(Dictionary<string, DateTime>), DateTimeKind.Local),
                Property("MomentsFormat", typeof(Dictionary<string, DateTime>), DateTimeKind.Utc, "yyyy-MM-dd HH:mm:ss"),
                Property("Offsets", typeof(Dictionary<string, DateTimeOffset>)),
                Property("Blobs", typeof(Dictionary<string, byte[]>)),
                Property("Raw", typeof(Dictionary<string, AttributeValue>)),
                Property("Loose", typeof(Dictionary<string, object>)),
                Property("Lists", typeof(Dictionary<string, List<int>>)),
                Property("Nesteds", typeof(Dictionary<string, Nested>)),
                Property("SlotsUtc", typeof(List<DateTime>), DateTimeKind.Utc),
                Property("SlotsFormat", typeof(List<DateTime>), DateTimeKind.Utc, "yyyy-MM-dd"),
                Property("Slots", typeof(List<DateTime>)),
            }
        },
        ExpressionValidationMode.None);

    private static UpdateExpressionTranslator CreateTranslator()
        => new(logger: null, isSensitiveField: null, fieldEncryptor: null, encryptionContextId: null);

    private static (string Expression, AttributeValue Value) Translate(Expression<Func<TestUpdateExpressions, TestUpdateModel>> expression)
    {
        var context = CreateContext();
        var text = CreateTranslator().TranslateUpdateExpression(expression, context);
        return (text, context.AttributeValues.AttributeValues.Single().Value);
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void StringDictionary_IsAMapOfStrings(string culture)
    {
        WithCulture(culture, () =>
        {
            var names = new Dictionary<string, string> { ["k"] = "s", ["j"] = "t" };
            var (text, value) = Translate(x => new TestUpdateModel { Names = names });

            text.Should().Be("SET #attr0 = :p0");
            value.IsLSet.Should().BeFalse("a dictionary is stored as a map, as a Put stores it");
            value.M.Should().HaveCount(2);
            value.M["k"].S.Should().Be("s");
            value.M["j"].S.Should().Be("t");
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void NumberDictionaries_UseTheInvariantCulture(string culture)
    {
        WithCulture(culture, () =>
        {
            var counts = new Dictionary<string, int> { ["a"] = 1, ["b"] = -20 };
            var prices = new Dictionary<string, decimal> { ["a"] = 1234567.891m };
            var counts1 = Translate(x => new TestUpdateModel { Counts = counts }).Value;
            var prices1 = Translate(x => new TestUpdateModel { Prices = prices }).Value;

            counts1.M["a"].N.Should().Be("1");
            counts1.M["b"].N.Should().Be("-20");
            prices1.M["a"].N.Should().Be("1234567.891");
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void DateTimeDictionary_WithNoDeclaredKind_StoresTheRoundTripTextInEveryCulture(string culture)
    {
        WithCulture(culture, () =>
        {
            var moments = new Dictionary<string, DateTime>
            {
                ["utc"] = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc),
                ["unspecified"] = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Unspecified),
            };
            var value = Translate(x => new TestUpdateModel { Moments = moments }).Value;

            value.M["utc"].S.Should().Be("2025-03-04T09:30:00.1230000Z");
            value.M["unspecified"].S.Should().Be("2025-03-04T09:30:00.1230000");
        });
    }

    [Fact]
    public void DateTimeDictionary_DeclaredUtc_ConvertsTheValueLikeAPut()
    {
        var local = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Local);
        var moments = new Dictionary<string, DateTime> { ["k"] = local };
        var value = Translate(x => new TestUpdateModel { MomentsUtc = moments }).Value;

        value.M["k"].S.Should().Be(local.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        value.M["k"].S.Should().EndWith("Z");
    }

    [Fact]
    public void DateTimeDictionary_DeclaredLocal_ConvertsTheValueLikeAPut()
    {
        var utc = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc);
        var moments = new Dictionary<string, DateTime> { ["k"] = utc };
        var value = Translate(x => new TestUpdateModel { MomentsLocal = moments }).Value;

        value.M["k"].S.Should().Be(utc.ToLocalTime().ToString("O", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void DateTimeDictionary_WithAFormat_AppliesTheFormatAfterTheKind()
    {
        var local = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Local);
        var moments = new Dictionary<string, DateTime> { ["k"] = local };
        var value = Translate(x => new TestUpdateModel { MomentsFormat = moments }).Value;

        value.M["k"].S.Should().Be(local.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void OtherScalarValues_AreConvertedLikeAPut(string culture)
    {
        WithCulture(culture, () =>
        {
            var id = Guid.Parse("11111111-2222-3333-4444-555555555555");
            var offset = new DateTimeOffset(2025, 3, 4, 9, 30, 0, 123, TimeSpan.FromHours(2));
            var flags = new Dictionary<string, bool> { ["t"] = true, ["f"] = false };
            var ids = new Dictionary<string, Guid> { ["g"] = id };
            var shades = new Dictionary<string, Shade> { ["s"] = Shade.Green };
            var offsets = new Dictionary<string, DateTimeOffset> { ["o"] = offset };
            var blobs = new Dictionary<string, byte[]> { ["b"] = new byte[] { 1, 2, 3 } };

            var flagValue = Translate(x => new TestUpdateModel { Flags = flags }).Value;
            flagValue.M["t"].BOOL.Should().BeTrue();
            flagValue.M["f"].BOOL.Should().BeFalse();
            Translate(x => new TestUpdateModel { Ids = ids }).Value.M["g"].S.Should().Be(id.ToString());
            Translate(x => new TestUpdateModel { Shades = shades }).Value.M["s"].S.Should().Be("Green");
            Translate(x => new TestUpdateModel { Offsets = offsets }).Value.M["o"].S.Should().Be("2025-03-04T09:30:00.1230000+02:00");
            Translate(x => new TestUpdateModel { Blobs = blobs }).Value.M["b"].B.ToArray().Should().Equal(1, 2, 3);
        });
    }

    [Fact]
    public void AttributeValueDictionary_IsTheMapItself()
    {
        var raw = new Dictionary<string, AttributeValue> { ["a"] = new() { S = "x" }, ["n"] = new() { N = "5" } };
        var value = Translate(x => new TestUpdateModel { Raw = raw }).Value;

        value.M["a"].S.Should().Be("x");
        value.M["n"].N.Should().Be("5");
    }

    [Fact]
    public void ObjectDictionary_IsWrittenAsAPutWritesIt()
    {
        // The generated Put writes a non-AttributeValue value of a Dictionary<string, object> as S, Convert.ToString(value, InvariantCulture)
        var loose = new Dictionary<string, object> { ["i"] = 12, ["s"] = "t", ["av"] = new AttributeValue { N = "7" } };
        var value = Translate(x => new TestUpdateModel { Loose = loose }).Value;

        value.M["i"].S.Should().Be("12");
        value.M["s"].S.Should().Be("t");
        value.M["av"].N.Should().Be("7");
    }

    [Fact]
    public void EmptyDictionary_IsAnEmptyMap()
    {
        // Issue #471: an empty dictionary is an empty map, as a Put writes it (it used to be NULL, which ADD #map.#key rejects)
        var empty = new Dictionary<string, string>();
        var value = Translate(x => new TestUpdateModel { Names = empty }).Value;
        value.M.Should().NotBeNull().And.BeEmpty();
        value.IsMSet.Should().BeTrue("the SDK 4.0.0 setter does not mark an empty map as set, and DynamoDB rejects it then");
        value.NULL.Should().NotBe(true);
    }

    [Fact]
    public void NullValueInADictionary_IsANullAttribute()
    {
        var names = new Dictionary<string, string> { ["k"] = null! };
        var value = Translate(x => new TestUpdateModel { Names = names }).Value;

        value.M["k"].NULL.Should().BeTrue();
    }

    [Fact]
    public void ADictionaryOfAnUnsupportedValueType_ThrowsAndNamesTheType()
    {
        var lists = new Dictionary<string, List<int>> { ["k"] = new() { 1 } };
        var nesteds = new Dictionary<string, Nested> { ["k"] = new Nested { Name = "n" } };

        var listAct = () => Translate(x => new TestUpdateModel { Lists = lists });
        var nestedAct = () => Translate(x => new TestUpdateModel { Nesteds = nesteds });

        listAct.Should().Throw<UnsupportedExpressionException>().WithMessage("*List<Int32>*");
        nestedAct.Should().Throw<UnsupportedExpressionException>().WithMessage("*Nested*");
    }

    /// <summary>The whole list of dates that an update assigns takes the declared kind and format, as the elements of a Put do (issue #380).</summary>
    [Fact]
    public void ListOfDates_TakesTheDeclaredKindAndFormat()
    {
        var local = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Local);
        var slots = new List<DateTime> { local };

        Translate(x => new TestUpdateModel { SlotsUtc = slots }).Value.L.Single().S
            .Should().Be(local.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        Translate(x => new TestUpdateModel { SlotsFormat = slots }).Value.L.Single().S
            .Should().Be(local.ToUniversalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Translate(x => new TestUpdateModel { Slots = slots }).Value.L.Single().S
            .Should().Be(local.ToString("O", CultureInfo.InvariantCulture), "with no declaration the text is the value as it is");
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
