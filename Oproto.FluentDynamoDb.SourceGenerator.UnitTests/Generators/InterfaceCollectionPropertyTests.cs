using System.Diagnostics.CodeAnalysis;
using Amazon.DynamoDBv2.Model;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
using StreamRunner = Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.StreamTestRunner;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issue #339: <c>IList&lt;T&gt;</c>, <c>ICollection&lt;T&gt;</c>, <c>IEnumerable&lt;T&gt;</c>,
/// <c>IReadOnlyList&lt;T&gt;</c>, <c>IReadOnlyCollection&lt;T&gt;</c>, <c>ISet&lt;T&gt;</c> and <c>IReadOnlySet&lt;T&gt;</c>
/// properties compile and round trip through the entity mapper and the projection mapper, like <c>List&lt;T&gt;</c>
/// and <c>HashSet&lt;T&gt;</c>. The analyzer stores the property type with the <c>System.Collections.Generic.</c>
/// prefix, which the type name matching did not handle.
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class InterfaceCollectionPropertyTests
{
    // element type, a C# expression for one element
    private static readonly (string Type, string Value)[] ListElements =
    {
        ("string", "\"a\""),
        ("int", "7"),
        ("long", "9000000000L"),
        ("decimal", "1.25m"),
        ("double", "2.5"),
        ("float", "3.5f"),
        ("bool", "true"),
        ("short", "(short)-7"),
        ("byte", "(byte)200"),
        ("sbyte", "(sbyte)-5"),
        ("ushort", "(ushort)65000"),
        ("uint", "4000000000u"),
        ("ulong", "18000000000000000000ul"),
        ("char", "'x'"),
        ("TimeSpan", "TimeSpan.FromTicks(54001234567L)"),
        ("Ulid", "Ulid.Parse(\"01ARZ3NDEKTSV4RRFFQ69G5FAV\")"),
        ("Guid", "Guid.Parse(\"11111111-2222-3333-4444-555555555555\")"),
        ("DateTime", "new DateTime(2024, 12, 25, 14, 30, 45, DateTimeKind.Utc)"),
        ("DateTimeOffset", "new DateTimeOffset(2024, 12, 25, 14, 30, 45, TimeSpan.Zero)"),
        ("DateOnly", "new DateOnly(2024, 12, 25)"),
        ("TimeOnly", "new TimeOnly(14, 30, 45)"),
        ("byte[]", "new byte[] { 1, 2, 3 }"),
        ("Color", "Color.Green"),
    };
    // The set element types that the mapper converts: string (SS), numbers (NS) and byte[] (BS)
    private static readonly (string Type, string Value)[] SetElements =
    {
        ("string", "\"a\""),
        ("int", "7"),
        ("long", "9000000000L"),
        ("decimal", "1.25m"),
        ("double", "2.5"),
        ("float", "3.5f"),
        ("byte[]", "new byte[] { 1, 2, 3 }"),
    };
    // A stand-in for the Ulid type of the consuming project (System.Ulid of the Ulid package): the generated code
    // calls Ulid.Parse(text) and ToString(), and the analyzer accepts the type by its name System.Ulid.
    private const string UlidStub = @"
namespace System
{
    public readonly struct Ulid : IEquatable<Ulid>
    {
        private readonly string _text;
        private Ulid(string text) { _text = text; }
        public static Ulid Parse(string text) => new Ulid(text);
        public override string ToString() => _text;
        public bool Equals(Ulid other) => _text == other._text;
        public override bool Equals(object? obj) => obj is Ulid other && Equals(other);
        public override int GetHashCode() => _text?.GetHashCode() ?? 0;
    }
}";
    private static MatrixProperty[] Properties(string collection, string concrete, (string Type, string Value)[] elements)
    {
        var properties = new List<MatrixProperty>();
        foreach (var (type, value) in elements)
        {
            var name = "V" + char.ToUpperInvariant(type[0]) + type.Substring(1).Replace("[]", "Array");
            properties.Add(new($"{collection}<{type}>", name, $"new {concrete}<{type}> {{ {value} }}"));
        }
        properties.Add(new($"{collection}<string>?", "VNullable", $"new {concrete}<string> {{ \"n\" }}"));
        return properties.ToArray();
    }
    public static TheoryData<string, string> ListInterfaces => new()
    {
        { "IList", "List" },
        { "ICollection", "List" },
        { "IEnumerable", "List" },
        { "IReadOnlyList", "List" },
        { "IReadOnlyCollection", "List" },
        { "System.Collections.Generic.IList", "List" },
    };
    public static TheoryData<string, string> SetInterfaces => new()
    {
        { "ISet", "HashSet" },
        { "IReadOnlySet", "HashSet" },
        { "System.Collections.Generic.ISet", "HashSet" },
    };
    [Theory]
    [MemberData(nameof(ListInterfaces))]
    public void ListInterface_Compiles_AndRoundTrips_ByEntityAndProjection(string collection, string concrete)
    {
        RoundTrip(collection, concrete, ListElements, "L");
    }
    [Theory]
    [MemberData(nameof(SetInterfaces))]
    public void SetInterface_Compiles_AndRoundTrips_ByEntityAndProjection(string collection, string concrete)
    {
        RoundTrip(collection, concrete, SetElements, null);
    }
    private static void RoundTrip(string collection, string concrete, (string Type, string Value)[] elements, string? listKind)
    {
        var ns = NextNamespace("IfaceCol");
        var properties = Properties(collection, concrete, elements);
        var sample = Compile(BuildMatrixSource(ns, properties, globalTypes: UlidStub), ns);
        var entity = sample.CreateEntity();
        var item = sample.ToItem(entity);
        if (listKind == "L")
        {
            item["m_vstring"].L.Should().ContainSingle().Which.S.Should().Be("a");
            item["m_vint"].L.Should().ContainSingle().Which.N.Should().Be("7");
            item["m_vsbyte"].L.Should().ContainSingle().Which.N.Should().Be("-5");
            item["m_vulong"].L.Should().ContainSingle().Which.N.Should().Be("18000000000000000000");
            item["m_vchar"].L.Should().ContainSingle().Which.S.Should().Be("x");
            item["m_vtimespan"].L.Should().ContainSingle().Which.N.Should().Be("54001234567");
            item["m_vulid"].L.Should().ContainSingle().Which.S.Should().Be("01ARZ3NDEKTSV4RRFFQ69G5FAV");
        }
        else
        {
            item["m_vstring"].SS.Should().Equal("a");
            item["m_vint"].NS.Should().Equal("7");
            item["m_vbytearray"].BS.Should().ContainSingle();
        }
        var read = sample.ReadEntity(item);
        var viaProjection = sample.ReadProjection(item);
        foreach (var property in properties)
        {
            Describe(Get(read, property.Name)).Should().Be(Describe(Get(entity, property.Name)), $"{property.Type} {property.Name} round trips");
            Describe(Get(viaProjection, property.Name)).Should().Be(Describe(Get(entity, property.Name)), $"{property.Type} {property.Name} round trips through the projection");
        }
        // A null property is not written and reads back as null
        var sparse = sample.ToItem(sample.CreateEntity("CreateSparse"));
        sparse.Should().NotContainKey("m_vnullable");
        Get(sample.ReadEntity(sparse), "VNullable").Should().BeNull();
    }
    /// <summary>
    /// An <c>IEnumerable&lt;T&gt;</c> property can hold a sequence that can be enumerated once (a stream, a database
    /// reader). The write must enumerate it once: counting it first would leave nothing for the stored list.
    /// </summary>
    [Fact]
    public void IEnumerable_ThatCanBeEnumeratedOnce_IsStoredWithAllItsElements()
    {
        var ns = NextNamespace("IfaceOnce");
        var source = BuildMatrixSource(ns, new MatrixProperty[]
        {
            new("IEnumerable<string>", "Names", "OneShot.Of(\"a\", \"b\")"),
            new("IEnumerable<Addr>", "Addresses", "OneShot.Of(new Addr { Street = \"Main\" }, new Addr { Street = \"Side\" })", "[DynamoDbMap]"),
            new("IEnumerable<int>", "Empty", "OneShot.Of<int>()"),
        }, sharedTypes: @"
    public static class OneShot
    {
        public static IEnumerable<T> Of<T>(params T[] items) => new Once<T>(items);
        private sealed class Once<T> : IEnumerable<T>
        {
            private readonly T[] _items;
            private bool _used;
            public Once(T[] items) { _items = items; }
            public IEnumerator<T> GetEnumerator()
            {
                if (_used) return ((IEnumerable<T>)Array.Empty<T>()).GetEnumerator();
                _used = true;
                return ((IEnumerable<T>)_items).GetEnumerator();
            }
            System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }", entityTypes: @"
    [DynamoDbEntity]
    public partial class Addr
    {
        [DynamoDbAttribute(""street"")] public string Street { get; set; } = string.Empty;
    }");
        var sample = Compile(source, ns);
        var item = sample.ToItem(sample.CreateEntity());
        item["m_names"].L.Select(v => v.S).Should().Equal("a", "b");
        item["m_addresses"].L.Select(v => v.M["street"].S).Should().Equal("Main", "Side");
        // Issue #471: an empty sequence is an empty list, written from the single enumeration of the snapshot
        item["m_empty"].L.Should().NotBeNull().And.BeEmpty();
        item["m_empty"].IsLSet.Should().BeTrue();
    }
    [Fact]
    public void IssueReproduction_IListOfString_AndICollectionOfInt_CompileWithoutDiagnostics()
    {
        var ns = NextNamespace("IfaceCol339");
        var source = $@"
#nullable enable
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    [DynamoDbTable(""holders"")]
    public partial class Holder
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""v"")] public IList<string> V {{ get; set; }} = new List<string>();
        [DynamoDbAttribute(""w"")] public ICollection<int> W {{ get; set; }} = new List<int>();
    }}
}}";
        var (generated, diagnostics) = Generate(source);
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty();
        generated.Should().Contain(g => g.Contains("class Holder"));
    }
    [Theory]
    [InlineData("IList")]
    [InlineData("ICollection")]
    [InlineData("IEnumerable")]
    [InlineData("IReadOnlyList")]
    [InlineData("IReadOnlyCollection")]
    public void InterfaceListOfNestedEntities_WithDynamoDbMap_CompilesAndRoundTrips(string collection)
    {
        var ns = NextNamespace("IfaceMaps");
        var source = BuildMatrixSource(ns, new MatrixProperty[]
        {
            new($"{collection}<Addr>", "Addresses", "new List<Addr> { new Addr { Street = \"Main\" } }", "[DynamoDbMap]"),
        }, entityTypes: @"
    [DynamoDbEntity]
    public partial class Addr
    {
        [DynamoDbAttribute(""street"")] public string Street { get; set; } = string.Empty;
    }");
        var sample = Compile(source, ns);
        var entity = sample.CreateEntity();
        var item = sample.ToItem(entity);
        item["m_addresses"].L.Should().ContainSingle().Which.M["street"].S.Should().Be("Main");
        Describe(Get(sample.ReadEntity(item), "Addresses")).Should().Be(Describe(Get(entity, "Addresses")));
        Describe(Get(sample.ReadProjection(item), "Addresses")).Should().Be(Describe(Get(entity, "Addresses")));
    }
    [Fact]
    public void InterfaceCollectionsOfEnums_AndUpdateModels_Compile()
    {
        // The update model and the expression helpers of the entity are generated from the same property types
        var ns = NextNamespace("IfaceUpd");
        var source = BuildMatrixSource(ns, new MatrixProperty[]
        {
            new("IList<string>", "Tags", "new List<string> { \"a\" }"),
            new("ISet<int>", "Numbers", "new HashSet<int> { 1 }"),
            new("IEnumerable<Color>", "Colors", "new List<Color> { Color.Red }"),
        });
        var sample = Compile(source, ns);
        var entity = sample.CreateEntity();
        Describe(Get(sample.ReadEntity(sample.ToItem(entity)), "Colors")).Should().Be(Describe(Get(entity, "Colors")));
    }

    [Fact]
    public void StreamMapper_ReadsInterfaceCollections_LikeTheEntityMapper()
    {
        var cases = new[]
        {
            new StreamCase("IList<string>", "IList<string>", "new List<string> { \"a\", \"b\" }"),
            new StreamCase("ICollection<int>", "ICollection<int>", "new List<int> { 1, 2 }"),
            new StreamCase("IEnumerable<Guid>", "IEnumerable<Guid>", "new List<Guid> { Guid.Parse(\"11111111-2222-3333-4444-555555555555\") }"),
            new StreamCase("IReadOnlyList<string>", "IReadOnlyList<string>", "new List<string> { \"a\" }"),
            new StreamCase("IReadOnlyCollection<long>", "IReadOnlyCollection<long>", "new List<long> { 5L }"),
            new StreamCase("ISet<string>", "ISet<string>", "new HashSet<string> { \"x\", \"y\" }"),
            new StreamCase("IReadOnlySet<int>", "IReadOnlySet<int>", "new HashSet<int> { 3, 4 }"),
        };
        var ns = NextNamespace("IfaceStream");
        var compilation = StreamCompilation.Compile(StreamCompilation.BuildSource(ns, cases));
        compilation.CompileErrors.Select(d => d.ToString()).Should().BeEmpty();
        compilation.GeneratorDiagnostics.Should().NotContain(d => d.Id == "DYNDB131", "the stream mapper reads every interface collection");
        var assembly = compilation.RequireAssembly();
        for (var i = 0; i < cases.Length; i++)
        {
            var type = StreamRunner.TypeOf(assembly, ns, StreamCompilation.ClassName(i));
            var entity = StreamRunner.Create(type);
            var image = StreamRunner.ToLambdaImage(StreamRunner.ToItem(type, entity));
            var read = StreamRunner.ReadStream(type, image)!;
            StreamRunner.Describe(StreamRunner.Get(read, "V")).Should().Be(StreamRunner.Describe(StreamRunner.Get(entity, "V")), cases[i].Name);
        }
    }
}
