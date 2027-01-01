using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.Requests;
using System.Linq.Expressions;
namespace Oproto.FluentDynamoDb.UnitTests.Expressions;
/// <summary>
/// GitHub issue #471: a whole-value assignment of an empty <c>Dictionary&lt;string, T&gt;</c> or an empty list in an update is
/// stored as an empty map (<c>M</c>) or an empty list (<c>L</c>), as a Put writes it. It used to be <c>NULL</c>, and
/// <c>ADD #map.#key :n</c> fails on a <c>NULL</c> attribute. A set stays <c>NULL</c> (DynamoDB rejects an empty set), and
/// <c>null</c>, <c>NoUpdate()</c> and <c>Remove()</c> keep their meaning. Every other use of a value (<c>Append</c>, <c>SetAt</c>,
/// <c>Add</c>, <c>IfNotExists</c>) is not a whole-value assignment and is unchanged.
/// </summary>
public class UpdateEmptyCollectionAssignmentTests
{
    private enum Shade { Red, Green }
    private sealed class Entry
    {
        public string Name { get; set; } = string.Empty;
    }
    private sealed class IntKeyedDictionary : Dictionary<int, string> { }
    private class Expressions
    {
        public UpdateExpressionProperty<Dictionary<string, int>> Counts { get; } = new();
        public UpdateExpressionProperty<List<string>> Names { get; } = new();
        public UpdateExpressionProperty<HashSet<string>> Tags { get; } = new();
        public UpdateExpressionProperty<Nested> Inner { get; } = new();
    }
    private class Model
    {
        public Dictionary<string, int>? Counts { get; set; }
        public Dictionary<string, int>? JsonCounts { get; set; }
        public Dictionary<string, string>? Strings { get; set; }
        public Dictionary<string, object>? Objects { get; set; }
        public Dictionary<string, AttributeValue>? Raw { get; set; }
        public Dictionary<string, Shade>? Shades { get; set; }
        public Dictionary<string, int?>? NullableCounts { get; set; }
        public Dictionary<int, string>? IntKeys { get; set; }
        public IntKeyedDictionary? DerivedIntKeys { get; set; }
        public Dictionary<string, List<int>>? Lists { get; set; }
        public Dictionary<string, Entry>? Entries { get; set; }
        public List<string>? Names { get; set; }
        public List<int>? Numbers { get; set; }
        public IReadOnlyList<string>? ReadOnlyNames { get; set; }
        public IEnumerable<string>? Sequence { get; set; }
        public string[]? NameArray { get; set; }
        public List<Entry>? Entries2 { get; set; }
        public List<DateTime>? Slots { get; set; }
        public HashSet<string>? Tags { get; set; }
        public HashSet<int>? Numbers2 { get; set; }
        public SortedSet<string>? SortedTags { get; set; }
        public NestedModel? Inner { get; set; }
        public NestedModel? InnerNn { get; set; }
    }
    private class Nested
    {
        public Dictionary<string, int>? Counts { get; set; }
        public List<string>? Tags { get; set; }
    }
    private class NestedModel
    {
        public Dictionary<string, int>? Counts { get; set; }
        public List<string>? Tags { get; set; }
        public int? Total { get; set; }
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
                Property("Counts", typeof(Dictionary<string, int>)),
                new PropertyMetadata { PropertyName = "JsonCounts", AttributeName = "jsoncounts", PropertyType = typeof(Dictionary<string, int>), IsBlobStored = true },
                Property("Strings", typeof(Dictionary<string, string>)),
                Property("Objects", typeof(Dictionary<string, object>)),
                Property("Raw", typeof(Dictionary<string, AttributeValue>)),
                Property("Shades", typeof(Dictionary<string, Shade>)),
                Property("NullableCounts", typeof(Dictionary<string, int?>)),
                Property("IntKeys", typeof(Dictionary<int, string>)),
                Property("DerivedIntKeys", typeof(IntKeyedDictionary)),
                Property("Lists", typeof(Dictionary<string, List<int>>)),
                Property("Entries", typeof(Dictionary<string, Entry>)),
                Property("Names", typeof(List<string>)),
                Property("Numbers", typeof(List<int>)),
                Property("ReadOnlyNames", typeof(IReadOnlyList<string>)),
                Property("Sequence", typeof(IEnumerable<string>)),
                Property("NameArray", typeof(string[])),
                Property("Entries2", typeof(List<Entry>)),
                Property("Slots", typeof(List<DateTime>), DateTimeKind.Utc),
                Property("Tags", typeof(HashSet<string>)),
                Property("Numbers2", typeof(HashSet<int>)),
                Property("SortedTags", typeof(SortedSet<string>)),
                Property("Inner", typeof(Nested)),
                Property("InnerNn", typeof(Nested)),
            }
        },
        ExpressionValidationMode.None);
    private static UpdateExpressionTranslator CreateTranslator()
        => new(logger: null, isSensitiveField: null, fieldEncryptor: null, encryptionContextId: null);
    private static (string Expression, ExpressionContext Context) Translate(Expression<Func<Expressions, Model>> expression)
    {
        var context = CreateContext();
        var text = CreateTranslator().TranslateUpdateExpression(expression, context);
        return (text, context);
    }
    private static AttributeValue Single(Expression<Func<Expressions, Model>> expression)
    {
        var (_, context) = Translate(expression);
        return context.AttributeValues.AttributeValues.Single().Value;
    }
    private static void ShouldBeEmptyMap(AttributeValue value)
    {
        value.M.Should().NotBeNull().And.BeEmpty();
        value.IsMSet.Should().BeTrue("AWSSDK 4.0.0 does not mark an empty map as set from its setter, and DynamoDB rejects it then");
        value.NULL.Should().NotBe(true);
    }
    private static void ShouldBeEmptyList(AttributeValue value)
    {
        value.L.Should().NotBeNull().And.BeEmpty();
        value.IsLSet.Should().BeTrue("AWSSDK 4.0.0 does not mark an empty list as set from its setter, and DynamoDB rejects it then");
        value.NULL.Should().NotBe(true);
    }
    private static void ShouldBeNull(AttributeValue value) => value.NULL.Should().BeTrue();
    [Fact]
    public void EmptyDictionaries_OfEverySupportedValueKind_AreEmptyMaps()
    {
        ShouldBeEmptyMap(Single(x => new Model { Counts = new Dictionary<string, int>() }));
        ShouldBeEmptyMap(Single(x => new Model { Strings = new Dictionary<string, string>() }));
        ShouldBeEmptyMap(Single(x => new Model { Objects = new Dictionary<string, object>() }));
        ShouldBeEmptyMap(Single(x => new Model { Raw = new Dictionary<string, AttributeValue>() }));
        ShouldBeEmptyMap(Single(x => new Model { Shades = new Dictionary<string, Shade>() }));
        ShouldBeEmptyMap(Single(x => new Model { NullableCounts = new Dictionary<string, int?>() }));
    }
    [Fact]
    public void ACapturedEmptyDictionary_IsAnEmptyMap()
    {
        var empty = new Dictionary<string, int>();
        var (text, context) = Translate(x => new Model { Counts = empty });
        text.Should().Be("SET #attr0 = :p0");
        ShouldBeEmptyMap(context.AttributeValues.AttributeValues[":p0"]);
    }
    [Fact]
    public void ADictionaryWithAnEntry_IsAMapWithTheEntry()
    {
        var counts = new Dictionary<string, int> { ["a"] = 1 };
        var value = Single(x => new Model { Counts = counts });
        value.M.Should().ContainKey("a").WhoseValue.N.Should().Be("1");
    }
    [Fact]
    public void EmptyLists_OfEveryKind_AreEmptyLists()
    {
        ShouldBeEmptyList(Single(x => new Model { Names = new List<string>() }));
        ShouldBeEmptyList(Single(x => new Model { Numbers = new List<int>() }));
        ShouldBeEmptyList(Single(x => new Model { ReadOnlyNames = Array.Empty<string>() }));
        ShouldBeEmptyList(Single(x => new Model { Sequence = new List<string>() }));
        ShouldBeEmptyList(Single(x => new Model { NameArray = Array.Empty<string>() }));
        ShouldBeEmptyList(Single(x => new Model { Entries2 = new List<Entry>() }));
        ShouldBeEmptyList(Single(x => new Model { Slots = new List<DateTime>() }));
    }
    [Fact]
    public void AListWithAnElement_IsAListWithTheElement()
    {
        var names = new List<string> { "a" };
        Single(x => new Model { Names = names }).L.Should().ContainSingle().Which.S.Should().Be("a");
    }
    [Fact]
    public void AOneShotEmptySequence_IsAnEmptyList_AndIsEnumeratedOnce()
    {
        var sequence = new OneShot<string>();
        ShouldBeEmptyList(Single(x => new Model { Sequence = sequence }));
        sequence.Enumerations.Should().Be(1);
    }
    [Fact]
    public void AOneShotSequenceWithElements_IsStoredWithEveryElement()
    {
        var sequence = new OneShot<string>("a", "b");
        Single(x => new Model { Sequence = sequence }).L.Select(v => v.S).Should().Equal("a", "b");
    }
    [Fact]
    public void EmptySets_StayNull_BecauseDynamoDbRejectsAnEmptySet()
    {
        ShouldBeNull(Single(x => new Model { Tags = new HashSet<string>() }));
        ShouldBeNull(Single(x => new Model { Numbers2 = new HashSet<int>() }));
        ShouldBeNull(Single(x => new Model { SortedTags = new SortedSet<string>() }));
    }
    [Fact]
    public void ABlobStoredProperty_KeepsNull_BecauseItIsNotANativeMap()
    {
        ShouldBeNull(Single(x => new Model { JsonCounts = new Dictionary<string, int>() }));
    }
    [Fact]
    public void NullStaysNull()
    {
        ShouldBeNull(Single(x => new Model { Counts = null }));
        ShouldBeNull(Single(x => new Model { Names = null }));
        ShouldBeNull(Single(x => new Model { Inner = null }));
    }
    [Fact]
    public void NoUpdateAndRemove_KeepTheirMeaning()
    {
        var (noUpdate, noUpdateContext) = Translate(x => new Model { Counts = x.Counts.NoUpdate(), Names = new List<string> { "a" } });
        noUpdate.Should().Be("SET #attr0 = :p0");
        noUpdateContext.AttributeValues.AttributeValues.Should().ContainSingle();
        var (remove, removeContext) = Translate(x => new Model { Counts = x.Counts.Remove() });
        remove.Should().Be("REMOVE #attr0");
        removeContext.AttributeValues.AttributeValues.Should().BeEmpty();
    }
    [Fact]
    public void NestedEmptyDictionaryAndList_AreAnEmptyMapAndAnEmptyList()
    {
        var (text, context) = Translate(x => new Model { Inner = new NestedModel { Counts = new Dictionary<string, int>() } });
        text.Should().Be("SET #attr0.#attr1 = :p0");
        ShouldBeEmptyMap(context.AttributeValues.AttributeValues[":p0"]);
        var (tagsText, tagsContext) = Translate(x => new Model { Inner = new NestedModel { Tags = new List<string>() } });
        tagsText.Should().Be("SET #attr0.#attr1 = :p0");
        ShouldBeEmptyList(tagsContext.AttributeValues.AttributeValues[":p0"]);
    }
    [Fact]
    public void NestedMembersAssignedTogether_AreWrittenInOneExpression()
    {
        var (text, context) = Translate(x => new Model
        {
            InnerNn = new NestedModel { Tags = new List<string>(), Counts = new Dictionary<string, int>(), Total = 0 }
        });
        text.Should().Be("SET #attr0.#attr1 = :p0, #attr0.#attr2 = :p1, #attr0.#attr3 = :p2");
        var values = context.AttributeValues.AttributeValues;
        ShouldBeEmptyList(values[":p0"]);
        ShouldBeEmptyMap(values[":p1"]);
        values[":p2"].N.Should().Be("0");
    }
    [Fact]
    public void ANestedNull_StaysNull()
    {
        var (_, context) = Translate(x => new Model { Inner = new NestedModel { Counts = null } });
        ShouldBeNull(context.AttributeValues.AttributeValues.Single().Value);
    }
    [Fact]
    public void AnEmptyDictionaryWithNonStringKeys_IsRejectedAndNamesTheProperty()
    {
        var act = () => Translate(x => new Model { IntKeys = new Dictionary<int, string>() });
        act.Should().Throw<UnsupportedExpressionException>().WithMessage("*'IntKeys'*string keys*Int32*");
        var derived = () => Translate(x => new Model { DerivedIntKeys = new IntKeyedDictionary() });
        derived.Should().Throw<UnsupportedExpressionException>().WithMessage("*'DerivedIntKeys'*");
    }
    [Fact]
    public void AnEmptyDictionaryOfAnUnsupportedValueType_IsRejectedAndNamesThePropertyAndTheType()
    {
        var lists = () => Translate(x => new Model { Lists = new Dictionary<string, List<int>>() });
        lists.Should().Throw<UnsupportedExpressionException>().WithMessage("*List<Int32>*'Lists'*");
        var entries = () => Translate(x => new Model { Entries = new Dictionary<string, Entry>() });
        entries.Should().Throw<UnsupportedExpressionException>().WithMessage("*Entry*'Entries'*");
    }
    [Fact]
    public void ListOperationsAndSetOperations_WithNoElements_AreNotWholeAssignments_AndKeepTheirText()
    {
        // Not a whole-value assignment: the operand of AppendRange and of a set Add stays NULL as before issue #471
        var (appendText, appendContext) = Translate(x => new Model { Names = x.Names.AppendRange(Array.Empty<string>()) });
        appendText.Should().Contain("list_append");
        ShouldBeNull(appendContext.AttributeValues.AttributeValues.Single().Value);
        var (addText, addContext) = Translate(x => new Model { Tags = x.Tags.Add() });
        addText.Should().StartWith("ADD ");
        ShouldBeNull(addContext.AttributeValues.AttributeValues.Single().Value);
    }
    private sealed class OneShot<T> : IEnumerable<T>
    {
        private readonly T[] _items;
        public int Enumerations { get; private set; }
        public OneShot(params T[] items) { _items = items; }
        public IEnumerator<T> GetEnumerator()
        {
            Enumerations++;
            return Enumerations == 1 ? ((IEnumerable<T>)_items).GetEnumerator() : ((IEnumerable<T>)Array.Empty<T>()).GetEnumerator();
        }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
