using System.Diagnostics.CodeAnalysis;
using Amazon.DynamoDBv2.Model;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issue #471: an empty (not null) <c>Dictionary&lt;string, T&gt;</c> is written as an empty map (<c>M: {}</c>) and an empty
/// (not null) list as an empty list (<c>L: []</c>), through the entity mapper and the projection mapper. A null collection still
/// drops the attribute, an empty set stays unwritten (DynamoDB rejects an empty SS, NS and BS), and a missing attribute reads
/// as it did before. The generated code is compiled and run, so the written <see cref="AttributeValue"/> is checked, including the
/// set flags that AWSSDK.DynamoDBv2 4.0.0 (the lowest supported SDK) does not set from the setters.
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class EmptyCollectionWriteTests
{
    private const string EntityTypes = @"
    [DynamoDbEntity]
    public partial class Meta
    {
        [DynamoDbAttribute(""counts"")] public Dictionary<string, int>? Counts { get; set; }
        [DynamoDbAttribute(""tags"")] public List<string>? Tags { get; set; }
        [DynamoDbAttribute(""label"")] public string? Label { get; set; }
    }
    [DynamoDbEntity]
    public partial class Line
    {
        [DynamoDbAttribute(""n"")] public int N { get; set; }
    }";
    // The maps and lists of the entity, all empty in Create() and all absent in CreateSparse() (every property is nullable)
    private static readonly MatrixProperty[] Collections =
    {
        new("Dictionary<string, string>?", "StringMap", "new Dictionary<string, string>()"),
        new("Dictionary<string, object>?", "ObjectMap", "new Dictionary<string, object>()"),
        new("Dictionary<string, AttributeValue>?", "RawMap", "new Dictionary<string, AttributeValue>()"),
        new("Dictionary<string, int>?", "IntMap", "new Dictionary<string, int>()"),
        new("Dictionary<string, DateTime>?", "DateMap", "new Dictionary<string, DateTime>()"),
        new("List<string>?", "StringList", "new List<string>()"),
        new("List<int>?", "IntList", "new List<int>()"),
        new("List<DateTime>?", "DateList", "new List<DateTime>()"),
        new("IReadOnlyList<string>?", "ReadOnlyList", "new List<string>()"),
        new("IEnumerable<int>?", "Sequence", "new List<int>()"),
        new("List<Line>?", "Lines", "new List<Line>()", "[DynamoDbMap]"),
        new("HashSet<string>?", "StringSet", "new HashSet<string>()"),
        new("HashSet<int>?", "IntSet", "new HashSet<int>()"),
        new("Meta?", "Nested", "new Meta { Counts = new Dictionary<string, int>(), Tags = new List<string>() }", "[DynamoDbMap]"),
        new("Meta?", "EmptyNested", "new Meta()", "[DynamoDbMap]"),
    };
    private static CompiledSample CompileCollections(string prefix, IReadOnlyList<MatrixProperty>? properties = null)
    {
        var ns = NextNamespace(prefix);
        var source = BuildMatrixSource(ns, properties ?? Collections, entityTypes: EntityTypes)
            .Replace("using System.Collections.Generic;", "using System.Collections.Generic;\nusing Amazon.DynamoDBv2.Model;");
        return Compile(source, ns);
    }
    [Fact]
    public void Put_WritesAnEmptyMapForEveryEmptyDictionary_WithTheSetFlag()
    {
        var sample = CompileCollections("EmptyMaps");
        var item = sample.ToItem(sample.CreateEntity());
        foreach (var attribute in new[] { "m_stringmap", "m_objectmap", "m_rawmap", "m_intmap", "m_datemap" })
        {
            item.Should().ContainKey(attribute);
            item[attribute].M.Should().NotBeNull().And.BeEmpty(attribute);
            item[attribute].IsMSet.Should().BeTrue($"{attribute}: AWSSDK 4.0.0 does not set it from the setter and DynamoDB rejects an unset empty map");
            item[attribute].NULL.Should().NotBe(true);
        }
    }
    [Fact]
    public void Put_WritesAnEmptyListForEveryEmptyList_WithTheSetFlag()
    {
        var sample = CompileCollections("EmptyLists");
        var item = sample.ToItem(sample.CreateEntity());
        foreach (var attribute in new[] { "m_stringlist", "m_intlist", "m_datelist", "m_readonlylist", "m_sequence", "m_lines" })
        {
            item.Should().ContainKey(attribute);
            item[attribute].L.Should().NotBeNull().And.BeEmpty(attribute);
            item[attribute].IsLSet.Should().BeTrue($"{attribute}: AWSSDK 4.0.0 does not set it from the setter and DynamoDB rejects an unset empty list");
            item[attribute].NULL.Should().NotBe(true);
        }
    }
    [Fact]
    public void Put_SkipsAnEmptySet_BecauseDynamoDbRejectsOne()
    {
        var sample = CompileCollections("EmptySets");
        var item = sample.ToItem(sample.CreateEntity());
        item.Should().NotContainKey("m_stringset");
        item.Should().NotContainKey("m_intset");
    }
    [Fact]
    public void Put_SkipsANullCollection()
    {
        var sample = CompileCollections("NullCollections");
        var item = sample.ToItem(sample.CreateEntity("CreateSparse"));
        item.Keys.Should().BeEquivalentTo(new[] { "pk" }, "a null dictionary, list, set and nested object write no attribute");
    }
    [Fact]
    public void Put_WritesTheElementsOfANonEmptyCollection_AsBefore()
    {
        var ns = NextNamespace("FilledCollections");
        var source = BuildMatrixSource(ns, new MatrixProperty[]
        {
            new("Dictionary<string, int>?", "IntMap", "new Dictionary<string, int> { [\"a\"] = 1 }"),
            new("List<string>?", "StringList", "new List<string> { \"x\", \"y\" }"),
            new("HashSet<string>?", "StringSet", "new HashSet<string> { \"s\" }"),
        });
        var sample = Compile(source, ns);
        var item = sample.ToItem(sample.CreateEntity());
        item["m_intmap"].M["a"].N.Should().Be("1");
        item["m_stringlist"].L.Select(v => v.S).Should().Equal("x", "y");
        item["m_stringset"].SS.Should().Equal("s");
    }
    [Fact]
    public void Put_OfANestedEntity_WritesItsEmptyMembers_AndOmitsANestedEntityWithNoWrittenMember()
    {
        var sample = CompileCollections("NestedEmpty");
        var item = sample.ToItem(sample.CreateEntity());
        var nested = item["m_nested"].M;
        nested["counts"].M.Should().BeEmpty();
        nested["counts"].IsMSet.Should().BeTrue();
        nested["tags"].L.Should().BeEmpty();
        nested["tags"].IsLSet.Should().BeTrue();
        nested.Should().NotContainKey("label");
        // The same rule one level down: a nested entity whose members are all null writes nothing and is not written itself
        item.Should().NotContainKey("m_emptynested");
    }
    [Fact]
    public void RoundTrip_PutThenGet_GivesEmptyCollections_ThroughTheEntityAndTheProjection()
    {
        var sample = CompileCollections("RoundTrip");
        var item = sample.ToItem(sample.CreateEntity());
        foreach (var read in new[] { sample.ReadEntity(item), sample.ReadProjection(item) })
        {
            foreach (var name in new[] { "StringMap", "ObjectMap", "RawMap", "IntMap", "DateMap", "StringList", "IntList", "DateList", "ReadOnlyList", "Sequence", "Lines" })
            {
                var value = Get(read, name);
                value.Should().NotBeNull($"{name}: an empty collection is read back as an empty collection, not null");
                ((System.Collections.IEnumerable)value!).Cast<object>().Should().BeEmpty(name);
            }
            // A set is not written, so it reads as the absent attribute does
            Get(read, "StringSet").Should().BeNull();
            Get(read, "IntSet").Should().BeNull();
            var nested = Get(read, "Nested");
            nested.Should().NotBeNull();
            ((System.Collections.IEnumerable)Get(nested!, "Counts")!).Cast<object>().Should().BeEmpty();
            ((System.Collections.IEnumerable)Get(nested!, "Tags")!).Cast<object>().Should().BeEmpty();
            Get(read, "EmptyNested").Should().BeNull();
        }
    }
    [Fact]
    public void Read_OfAnAbsentAttribute_IsAsBefore()
    {
        var sample = CompileCollections("Absent");
        var sparse = sample.ToItem(sample.CreateEntity("CreateSparse"));
        foreach (var read in new[] { sample.ReadEntity(sparse), sample.ReadProjection(sparse) })
        {
            foreach (var name in new[] { "StringMap", "IntMap", "StringList", "IntList", "ReadOnlyList", "Sequence", "Lines", "StringSet", "Nested" })
            {
                Get(read, name).Should().BeNull($"{name}: no attribute leaves a property without an initializer null");
            }
        }
    }
    [Fact]
    public void Read_OfAnEmptyMapAndAnEmptyList_ForAPropertyWithAnInitializer_IsEmpty_AndANullAttributeKeepsTheInitializer()
    {
        var ns = NextNamespace("Initializers");
        var source = BuildMatrixSource(ns, new MatrixProperty[]
        {
            new("Dictionary<string, int>", "Map", "new Dictionary<string, int> { [\"keep\"] = 1 }", Initializer: " = new();"),
            new("List<string>", "Names", "new List<string> { \"keep\" }", Initializer: " = new();"),
        });
        var sample = Compile(source, ns);
        var empty = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "p1" },
            ["m_map"] = new() { M = new Dictionary<string, AttributeValue>(), IsMSet = true },
            ["m_names"] = new() { L = new List<AttributeValue>(), IsLSet = true },
        };
        var read = sample.ReadEntity(empty);
        ((System.Collections.IEnumerable)Get(read, "Map")!).Cast<object>().Should().BeEmpty();
        ((System.Collections.IEnumerable)Get(read, "Names")!).Cast<object>().Should().BeEmpty();
        var nulls = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "p1" },
            ["m_map"] = new() { NULL = true },
            ["m_names"] = new() { NULL = true },
        };
        var readNulls = sample.ReadEntity(nulls);
        ((System.Collections.IEnumerable)Get(readNulls, "Map")!).Cast<object>().Should().BeEmpty("a NULL attribute leaves the initializer");
        ((System.Collections.IEnumerable)Get(readNulls, "Names")!).Cast<object>().Should().BeEmpty();
    }
    [Fact]
    public void Read_OfAnEmptyListThatTheSdkInitializedForANullValue_IsNotAnEmptyList()
    {
        // With AWSConfigs.InitializeCollections the SDK gives every AttributeValue that is not a list an empty L, with IsLSet false.
        // A value read from the wire as L: [] has IsLSet true. The two states are built here without touching the global switch.
        var ns = NextNamespace("InitializedCollections");
        var source = BuildMatrixSource(ns, new MatrixProperty[]
        {
            new("List<string>", "Names", "new List<string> { \"keep\" }", Initializer: " = new() { \"keep\" };"),
            new("List<string>?", "OptionalNames", "new List<string>()"),
            new("List<int>?", "OptionalNumbers", "new List<int>()"),
        });
        var sample = Compile(source, ns);
        static AttributeValue Initialized(Action<AttributeValue> configure)
        {
            var value = new AttributeValue();
            configure(value);
            value.L = new List<AttributeValue>();
            value.IsLSet = false;
            value.L.Should().NotBeNull();
            value.IsLSet.Should().BeFalse("this is the state AWSConfigs.InitializeCollections gives a value that is not a list");
            return value;
        }
        var notLists = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "p1" },
            ["m_names"] = Initialized(v => v.NULL = true),
            ["m_optionalnames"] = Initialized(v => v.NULL = true),
            ["m_optionalnumbers"] = Initialized(v => v.S = "text"),
        };
        var readNotLists = sample.ReadEntity(notLists);
        ((System.Collections.IEnumerable)Get(readNotLists, "Names")!).Cast<object>().Should().Equal("keep");
        Get(readNotLists, "OptionalNames").Should().BeNull("a NULL value is not a list, whatever the SDK put in L");
        Get(readNotLists, "OptionalNumbers").Should().BeNull();
        var empty = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "p1" },
            ["m_names"] = new() { L = new List<AttributeValue>(), IsLSet = true },
            ["m_optionalnames"] = new() { L = new List<AttributeValue>(), IsLSet = true },
            ["m_optionalnumbers"] = new() { L = new List<AttributeValue>(), IsLSet = true },
        };
        var readEmpty = sample.ReadEntity(empty);
        ((System.Collections.IEnumerable)Get(readEmpty, "Names")!).Cast<object>().Should().BeEmpty();
        ((System.Collections.IEnumerable)Get(readEmpty, "OptionalNames")!).Cast<object>().Should().BeEmpty();
        ((System.Collections.IEnumerable)Get(readEmpty, "OptionalNumbers")!).Cast<object>().Should().BeEmpty();
    }
}
