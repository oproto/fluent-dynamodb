using System.Globalization;
using System.Linq.Expressions;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Requests;
using EntityMetadata = Oproto.FluentDynamoDb.Metadata.EntityMetadata;
using PropertyMetadata = Oproto.FluentDynamoDb.Metadata.PropertyMetadata;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

/// <summary>
/// A whole <c>List&lt;DateTime&gt;</c> or <c>Dictionary&lt;string, DateTime&gt;</c> in a condition (review of PR #390): a collection with
/// elements is the native list or map that a Put writes, an empty one is the absent attribute or NULL, and a property whose stored
/// shape is not a native list or map ([JsonBlob]) keeps the translation it had before. The expected text is computed in the test with
/// the same framework calls, so the tests hold in every machine time zone.
/// </summary>
public class ExpressionTranslatorDateTimeCollectionTests
{
    private class Item
    {
        public string Id { get; set; } = string.Empty;
        public List<DateTime> Slots { get; set; } = new();
        public IReadOnlyList<DateTime> ReadOnlySlots { get; set; } = new List<DateTime>();
        public Dictionary<string, DateTime> Moments { get; set; } = new();

        [DynamoDbMap]
        public Dictionary<string, DateTime> MappedMoments { get; set; } = new();

        [JsonBlob]
        public List<DateTime> JsonSlots { get; set; } = new();

        [JsonBlob]
        public Dictionary<string, DateTime> JsonMoments { get; set; } = new();

        public List<DateTime> SecretSlots { get; set; } = new();
        public List<string> Names { get; set; } = new();
        public DateTime Stamp { get; set; }
    }

    /// <summary>Like a generated projection of <see cref="Item"/>: its properties carry no [JsonBlob] (the source decides).</summary>
    private class View
    {
        public string Id { get; set; } = string.Empty;
        public List<DateTime> Slots { get; set; } = new();
        public List<DateTime> JsonSlots { get; set; } = new();
        public Dictionary<string, DateTime> JsonMoments { get; set; } = new();
        public List<DateTime> SecretSlots { get; set; } = new();
        public List<DateTime> TtlSlots { get; set; } = new();
        public HashSet<DateTime> SetSlots { get; set; } = new();
    }
    private static EntityMetadata ViewMetadata() => new()
    {
        TableName = "Items",
        TtlAttributeName = "ttl",
        Properties = new[]
        {
            new PropertyMetadata { PropertyName = "Id", AttributeName = "pk", PropertyType = typeof(string), IsPartitionKey = true, SupportedOperations = new[] { DynamoDbOperation.Equals } },
            new PropertyMetadata { PropertyName = "Slots", AttributeName = "slots", PropertyType = typeof(List<DateTime>), IsCollection = true, DateTimeKind = DateTimeKind.Utc, SupportedOperations = new[] { DynamoDbOperation.Equals } },
            new PropertyMetadata { PropertyName = "JsonSlots", AttributeName = "jslots", PropertyType = typeof(List<DateTime>), IsCollection = true, DateTimeKind = DateTimeKind.Utc, IsBlobStored = true, SupportedOperations = new[] { DynamoDbOperation.Equals } },
            new PropertyMetadata { PropertyName = "JsonMoments", AttributeName = "jmoments", PropertyType = typeof(Dictionary<string, DateTime>), IsCollection = true, DateTimeKind = DateTimeKind.Utc, IsBlobStored = true, SupportedOperations = new[] { DynamoDbOperation.Equals } },
            new PropertyMetadata { PropertyName = "SecretSlots", AttributeName = "secret", PropertyType = typeof(List<DateTime>), IsCollection = true, IsEncrypted = true, SupportedOperations = new[] { DynamoDbOperation.Equals } },
            new PropertyMetadata { PropertyName = "TtlSlots", AttributeName = "ttl", PropertyType = typeof(List<DateTime>), IsCollection = true, DateTimeKind = DateTimeKind.Utc, SupportedOperations = new[] { DynamoDbOperation.Equals } },
            new PropertyMetadata { PropertyName = "SetSlots", AttributeName = "set", PropertyType = typeof(HashSet<DateTime>), IsCollection = true, DateTimeKind = DateTimeKind.Utc, SupportedOperations = new[] { DynamoDbOperation.Equals } },
        }
    };
    private static ExpressionContext ViewContext() =>
        new(new AttributeValueInternal(), new AttributeNameInternal(), ViewMetadata(), ExpressionValidationMode.None);
    private static string TranslateView(Expression<Func<View, bool>> expression, ExpressionContext context) =>
        new ExpressionTranslator().Translate(expression, context);
    private static EntityMetadata Metadata()
    {
        var metadata = Properties();
        foreach (var property in metadata.Properties)
        {
            property.SupportedOperations = new[] { DynamoDbOperation.Equals };
        }

        return metadata;
    }

    private static EntityMetadata Properties() => new()
    {
        TableName = "Items",
        Properties = new[]
        {
            new PropertyMetadata { PropertyName = "Id", AttributeName = "pk", PropertyType = typeof(string), IsPartitionKey = true },
            new PropertyMetadata { PropertyName = "Slots", AttributeName = "slots", PropertyType = typeof(List<DateTime>), IsCollection = true, DateTimeKind = DateTimeKind.Utc },
            new PropertyMetadata { PropertyName = "ReadOnlySlots", AttributeName = "ro", PropertyType = typeof(IReadOnlyList<DateTime>), IsCollection = true, DateTimeKind = DateTimeKind.Utc },
            new PropertyMetadata { PropertyName = "Moments", AttributeName = "moments", PropertyType = typeof(Dictionary<string, DateTime>), IsCollection = true, DateTimeKind = DateTimeKind.Local, Format = "yyyy-MM-dd HH:mm:ss" },
            new PropertyMetadata { PropertyName = "MappedMoments", AttributeName = "mapped", PropertyType = typeof(Dictionary<string, DateTime>), IsCollection = true, DateTimeKind = DateTimeKind.Utc },
            new PropertyMetadata { PropertyName = "JsonSlots", AttributeName = "jslots", PropertyType = typeof(List<DateTime>), IsCollection = true, DateTimeKind = DateTimeKind.Utc },
            new PropertyMetadata { PropertyName = "JsonMoments", AttributeName = "jmoments", PropertyType = typeof(Dictionary<string, DateTime>), IsCollection = true, DateTimeKind = DateTimeKind.Utc },
            new PropertyMetadata { PropertyName = "SecretSlots", AttributeName = "secret", PropertyType = typeof(List<DateTime>), IsCollection = true, IsEncrypted = true },
            new PropertyMetadata { PropertyName = "Names", AttributeName = "names", PropertyType = typeof(List<string>), IsCollection = true },
            new PropertyMetadata { PropertyName = "Stamp", AttributeName = "stamp", PropertyType = typeof(DateTime), DateTimeKind = DateTimeKind.Utc },
        }
    };

    private static ExpressionContext Context() =>
        new(new AttributeValueInternal(), new AttributeNameInternal(), Metadata(), ExpressionValidationMode.None);

    private static string Translate(Expression<Func<Item, bool>> expression, ExpressionContext context) =>
        new ExpressionTranslator().Translate(expression, context);

    private static List<DateTime> Elements() => new()
    {
        new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc),
        new DateTime(2025, 3, 4, 11, 30, 0, 123, DateTimeKind.Local),
        new DateTime(2025, 3, 4, 13, 30, 0, 123, DateTimeKind.Unspecified),
    };

    private static string Utc(DateTime value) => value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    [Fact]
    public void Equal_ListWithElements_IsTheListThatAPutWrites()
    {
        var context = Context();
        var elements = Elements();

        var result = Translate(x => x.Slots == elements, context);

        result.Should().Be("#attr0 = :p0");
        context.AttributeValues.AttributeValues[":p0"].L.Select(v => v.S).Should().Equal(elements.Select(Utc));
    }

    [Fact]
    public void NotEqual_ListWithElements_IsTheListThatAPutWrites()
    {
        var context = Context();
        var elements = Elements();

        var result = Translate(x => x.Slots != elements, context);

        result.Should().Be("#attr0 <> :p0");
        context.AttributeValues.AttributeValues[":p0"].L.Select(v => v.S).Should().Equal(elements.Select(Utc));
    }

    [Fact]
    public void Equal_ValueOnTheLeft_IsTheSameTranslation()
    {
        var context = Context();
        var elements = Elements();

        var result = Translate(x => elements == x.Slots, context);

        result.Should().Be("#attr0 = :p0");
        context.AttributeValues.AttributeValues[":p0"].L.Should().HaveCount(3);
    }

    [Fact]
    public void Equal_ListOfAnInterfaceTypedProperty_IsTheList()
    {
        var context = Context();
        IReadOnlyList<DateTime> elements = Elements();

        var result = Translate(x => x.ReadOnlySlots == elements, context);

        result.Should().Be("#attr0 = :p0");
        context.AttributeValues.AttributeValues[":p0"].L.Should().HaveCount(3);
    }

    [Fact]
    public void Equal_DictionaryWithEntries_IsTheMapWithTheKindAndFormatOfAPut()
    {
        var context = Context();
        var entries = new Dictionary<string, DateTime> { ["a"] = Elements()[0], ["b"] = Elements()[1] };

        var result = Translate(x => x.Moments == entries, context);

        result.Should().Be("#attr0 = :p0");
        var expected = entries.ToDictionary(e => e.Key, e => e.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        context.AttributeValues.AttributeValues[":p0"].M.ToDictionary(e => e.Key, e => e.Value.S).Should().Equal(expected);
    }

    [Fact]
    public void Equal_DictionaryOfADynamoDbMapProperty_IsTheMap()
    {
        var context = Context();
        var entries = new Dictionary<string, DateTime> { ["a"] = Elements()[0] };

        var result = Translate(x => x.MappedMoments == entries, context);

        result.Should().Be("#attr0 = :p0");
        context.AttributeValues.AttributeValues[":p0"].M["a"].S.Should().Be(Utc(entries["a"]));
    }

    [Fact]
    public void Equal_EmptyList_IsAnAbsentAttributeNullOrEmptyList()
    {
        var context = Context();
        var empty = new List<DateTime>();
        var result = Translate(x => x.Slots == empty, context);
        // Absent (a null collection, an item of an earlier version), NULL (an update that assigned null) and L [] (a Put since issue #471)
        result.Should().Be("(attribute_not_exists(#attr0) OR #attr0 = :p0 OR #attr0 = :p1)");
        context.AttributeValues.AttributeValues[":p0"].NULL.Should().BeTrue();
        context.AttributeValues.AttributeValues[":p1"].L.Should().NotBeNull().And.BeEmpty();
        context.AttributeValues.AttributeValues[":p1"].IsLSet.Should().BeTrue();
    }

    [Fact]
    public void NotEqual_EmptyList_IsAnExistingAttributeThatIsNeitherNullNorAnEmptyList()
    {
        var context = Context();
        var empty = new List<DateTime>();
        var result = Translate(x => x.Slots != empty, context);
        result.Should().Be("(attribute_exists(#attr0) AND #attr0 <> :p0 AND #attr0 <> :p1)");
        context.AttributeValues.AttributeValues[":p0"].NULL.Should().BeTrue();
        context.AttributeValues.AttributeValues[":p1"].L.Should().NotBeNull().And.BeEmpty();
        context.AttributeValues.AttributeValues[":p1"].IsLSet.Should().BeTrue();
    }

    [Fact]
    public void Equal_EmptyDictionary_IsAnAbsentAttributeNullOrEmptyMap_EitherOperandOrder()
    {
        var context = Context();
        var empty = new Dictionary<string, DateTime>();
        Translate(x => x.Moments == empty, context).Should().Be("(attribute_not_exists(#attr0) OR #attr0 = :p0 OR #attr0 = :p1)");
        Translate(x => empty != x.MappedMoments, context).Should().Be("(attribute_exists(#attr1) AND #attr1 <> :p2 AND #attr1 <> :p3)");
        context.AttributeValues.AttributeValues[":p1"].M.Should().NotBeNull().And.BeEmpty();
        context.AttributeValues.AttributeValues[":p1"].IsMSet.Should().BeTrue();
    }

    [Fact]
    public void Equal_EmptyListInAnAndCondition_KeepsTheOtherParts()
    {
        var context = Context();
        var empty = new List<DateTime>();

        var result = Translate(x => x.Id == "a" && x.Slots == empty, context);

        result.Should().Be("(#attr0 = :p0) AND ((attribute_not_exists(#attr1) OR #attr1 = :p1 OR #attr1 = :p2))");
    }

    [Fact]
    public void Equal_JsonBlobList_IsNotConvertedToANativeList()
    {
        var context = Context();
        var elements = Elements();

        var result = Translate(x => x.JsonSlots == elements, context);

        // As before this change (and as for any other [JsonBlob] value): the text of the value, one S, not an L
        result.Should().Be("#attr0 = :p0");
        var value = context.AttributeValues.AttributeValues[":p0"];
        value.IsLSet.Should().BeFalse();
        value.S.Should().Be(elements.ToString());
    }

    [Fact]
    public void Equal_JsonBlobDictionary_IsNotConvertedToANativeMap()
    {
        var context = Context();
        var entries = new Dictionary<string, DateTime> { ["a"] = Elements()[0] };

        var result = Translate(x => x.JsonMoments == entries, context);

        result.Should().Be("#attr0 = :p0");
        var value = context.AttributeValues.AttributeValues[":p0"];
        value.IsMSet.Should().BeFalse();
        value.S.Should().Be(entries.ToString());
    }

    [Fact]
    public void Equal_EmptyJsonBlobList_IsNotTheAbsentAttributeForm()
    {
        var context = Context();
        var empty = new List<DateTime>();

        var result = Translate(x => x.JsonSlots == empty, context);

        result.Should().Be("#attr0 = :p0");
        context.AttributeValues.AttributeValues[":p0"].IsLSet.Should().BeFalse();
    }

    [Fact]
    public void Equal_JsonBlobListOnAProjection_IsNotConvertedToANativeList()
    {
        var context = ViewContext();
        var elements = Elements();
        var result = TranslateView(x => x.JsonSlots == elements, context);
        result.Should().Be("#attr0 = :p0");
        var value = context.AttributeValues.AttributeValues[":p0"];
        value.IsLSet.Should().BeFalse();
        value.S.Should().Be(elements.ToString());
    }
    [Fact]
    public void Equal_JsonBlobDictionaryOnAProjection_IsNotConvertedToANativeMap()
    {
        var context = ViewContext();
        var entries = new Dictionary<string, DateTime> { ["a"] = Elements()[0] };
        var result = TranslateView(x => x.JsonMoments == entries, context);
        result.Should().Be("#attr0 = :p0");
        var value = context.AttributeValues.AttributeValues[":p0"];
        value.IsMSet.Should().BeFalse();
        value.S.Should().Be(entries.ToString());
    }
    [Fact]
    public void EmptyJsonBlobListAndDictionaryOnAProjection_AreNotTheAbsentAttributeForm()
    {
        var emptyList = new List<DateTime>();
        var emptyMap = new Dictionary<string, DateTime>();
        var listContext = ViewContext();
        TranslateView(x => x.JsonSlots == emptyList, listContext).Should().Be("#attr0 = :p0");
        listContext.AttributeValues.AttributeValues[":p0"].NULL.Should().NotBeTrue();
        listContext.AttributeValues.AttributeValues[":p0"].IsLSet.Should().BeFalse();
        var mapContext = ViewContext();
        TranslateView(x => x.JsonMoments != emptyMap, mapContext).Should().Be("#attr0 <> :p0");
        mapContext.AttributeValues.AttributeValues[":p0"].NULL.Should().NotBeTrue();
        mapContext.AttributeValues.AttributeValues[":p0"].IsMSet.Should().BeFalse();
    }
    [Fact]
    public void Equal_EncryptedListOnAProjection_StillThrows()
    {
        var elements = Elements();
        var act = () => TranslateView(x => x.SecretSlots == elements, ViewContext());
        act.Should().Throw<UnsupportedExpressionException>().WithMessage("*SecretSlots*[Encrypted]*");
    }
    [Fact]
    public void Equal_ListOfTheTimeToLiveAttributeOnAProjection_IsNotConvertedToANativeList()
    {
        // The projection property has no [TimeToLive]; the metadata of the source names the attribute
        var context = ViewContext();
        var elements = Elements();
        var result = TranslateView(x => x.TtlSlots == elements, context);
        result.Should().Be("#attr0 = :p0");
        context.AttributeValues.AttributeValues[":p0"].IsLSet.Should().BeFalse();
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be(elements.ToString());
    }
    [Fact]
    public void Equal_SetOfDateTimesOnAProjection_IsNotConvertedToANativeList()
    {
        var context = ViewContext();
        var set = new HashSet<DateTime>(Elements());
        var result = TranslateView(x => x.SetSlots == set, context);
        result.Should().Be("#attr0 = :p0");
        context.AttributeValues.AttributeValues[":p0"].IsLSet.Should().BeFalse();
        context.AttributeValues.AttributeValues[":p0"].IsMSet.Should().BeFalse();
    }
    [Fact]
    public void Equal_NativeListOnAProjection_IsTheListThatAPutWrites()
    {
        var context = ViewContext();
        var elements = Elements();
        TranslateView(x => x.Slots == elements, context).Should().Be("#attr0 = :p0");
        context.AttributeValues.AttributeValues[":p0"].L.Select(v => v.S).Should().Equal(elements.Select(Utc));
    }
    [Fact]
    public void Equal_EncryptedList_StillThrows()
    {
        var elements = Elements();

        var act = () => Translate(x => x.SecretSlots == elements, Context());

        act.Should().Throw<UnsupportedExpressionException>().WithMessage("*SecretSlots*[Encrypted]*");
    }

    [Fact]
    public void Equal_ListOfStrings_KeepsItsTranslation()
    {
        var context = Context();
        var names = new List<string> { "a" };

        var result = Translate(x => x.Names == names, context);

        result.Should().Be("#attr0 = :p0");
        context.AttributeValues.AttributeValues[":p0"].IsLSet.Should().BeFalse();
    }

    [Fact]
    public void Equal_NullList_KeepsItsTranslation()
    {
        var context = Context();
        List<DateTime>? none = null;

        var result = Translate(x => x.Slots == none, context);

        result.Should().Be("#attr0 = :p0");
        context.AttributeValues.AttributeValues[":p0"].NULL.Should().BeTrue();
    }

    [Fact]
    public void Equal_ScalarDateTime_KeepsItsTranslation()
    {
        var context = Context();
        var stamp = Elements()[1];

        var result = Translate(x => x.Stamp == stamp, context);

        result.Should().Be("#attr0 = :p0");
        context.AttributeValues.AttributeValues[":p0"].S.Should().Be(Utc(stamp));
    }

    [Fact]
    public void Equal_ValueOperandThatIsAMethodCall_IsEvaluatedOnce()
    {
        var calls = 0;
        Func<List<DateTime>> next = () =>
        {
            calls++;
            return Elements();
        };

        Translate(x => x.Slots == next(), Context());

        calls.Should().Be(1);
    }

    [Fact]
    public void Equal_NullValueOperandThatIsAMethodCall_IsEvaluatedOnce()
    {
        var calls = 0;
        Func<List<DateTime>?> none = () =>
        {
            calls++;
            return null;
        };

        var result = Translate(x => x.Slots == none(), Context());

        result.Should().Be("#attr0 = :p0");
        calls.Should().Be(1, "the value that the collection translation does not handle is not evaluated a second time");
    }
}
