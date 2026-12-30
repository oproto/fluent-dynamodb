using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Runtime.ExceptionServices;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using Oproto.FluentDynamoDb.SystemTextJson;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issue #477: an entity with a <c>[RelatedEntity]</c> property is read through the multi-item
/// <c>FromDynamoDb(IList&lt;Dictionary&lt;string, AttributeValue&gt;&gt;)</c>. An attribute-mapped collection property is read from the
/// primary item exactly as the single-item read reads it (one <c>L</c>, <c>M</c>, <c>SS</c> or <c>NS</c> attribute), and only
/// the <c>[RelatedEntity]</c> properties are built from the other items. For every collection kind the generated code is compiled
/// and run: a stored value, an empty value written by Put, a hand-built <c>L: []</c> or <c>M: {}</c>, an absent attribute and a
/// <c>NULL</c> attribute are read through the single-item read and through the multi-item read (alone, with two children, children
/// first, and the async twin), and the results must be equal. The entity is then written again, which failed for string lists.
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2067:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class MultiItemCollectionReadTests
{
    // name, C# type, attributes, initializer, a value with elements, an empty value, the empty AttributeValue kind ("L", "M" or "" for a set or a non-collection)
    private sealed record Kind(string Name, string Type, string Attributes, string Initializer, string Value, string Empty, string EmptyKind);
    private static readonly Kind[] Kinds =
    {
        new("ListString", "List<string>", "", "new()", "new List<string> { \"x\", \"y\" }", "new List<string>()", "L"),
        new("ListStringOne", "List<string>", "", "new()", "new List<string> { \"x\" }", "new List<string>()", "L"),
        new("ListInt", "List<int>", "", "new()", "new List<int> { 1, 2 }", "new List<int>()", "L"),
        new("ListLong", "List<long>", "", "new()", "new List<long> { 10000000000L, 2L }", "new List<long>()", "L"),
        new("ListDecimal", "List<decimal>", "", "new()", "new List<decimal> { 1.5m, 2m }", "new List<decimal>()", "L"),
        new("ListDouble", "List<double>", "", "new()", "new List<double> { 1.5, 2.25 }", "new List<double>()", "L"),
        new("ListBool", "List<bool>", "", "new()", "new List<bool> { true, false }", "new List<bool>()", "L"),
        new("ListGuid", "List<Guid>", "", "new()", "new List<Guid> { new Guid(\"11111111-1111-1111-1111-111111111111\") }", "new List<Guid>()", "L"),
        new("ListDateTime", "List<DateTime>", "", "new()", "new List<DateTime> { new DateTime(2024, 12, 25, 1, 2, 3, DateTimeKind.Utc) }", "new List<DateTime>()", "L"),
        new("ListDateTimeOffset", "List<DateTimeOffset>", "", "new()", "new List<DateTimeOffset> { new DateTimeOffset(2024, 12, 25, 1, 2, 3, TimeSpan.Zero) }", "new List<DateTimeOffset>()", "L"),
        new("ListDateOnly", "List<DateOnly>", "", "new()", "new List<DateOnly> { new DateOnly(2024, 12, 25) }", "new List<DateOnly>()", "L"),
        new("ListTimeOnly", "List<TimeOnly>", "", "new()", "new List<TimeOnly> { new TimeOnly(1, 2, 3) }", "new List<TimeOnly>()", "L"),
        new("ListEnum", "List<Color>", "", "new()", "new List<Color> { Color.Green, Color.Red }", "new List<Color>()", "L"),
        new("ListChar", "List<char>", "", "new()", "new List<char> { 'a', 'b' }", "new List<char>()", "L"),
        new("ListTimeSpan", "List<TimeSpan>", "", "new()", "new List<TimeSpan> { TimeSpan.FromSeconds(5) }", "new List<TimeSpan>()", "L"),
        new("ListFloat", "List<float>", "", "new()", "new List<float> { 1.5f, 2.25f }", "new List<float>()", "L"),
        new("ListShort", "List<short>", "", "new()", "new List<short> { 1, -2 }", "new List<short>()", "L"),
        new("ListByte", "List<byte>", "", "new()", "new List<byte> { 1, 200 }", "new List<byte>()", "L"),
        new("ListSByte", "List<sbyte>", "", "new()", "new List<sbyte> { 1, -2 }", "new List<sbyte>()", "L"),
        new("ListUInt", "List<uint>", "", "new()", "new List<uint> { 1u, 4000000000u }", "new List<uint>()", "L"),
        new("ListULong", "List<ulong>", "", "new()", "new List<ulong> { 1ul, 18000000000000000000ul }", "new List<ulong>()", "L"),
        new("ListUShort", "List<ushort>", "", "new()", "new List<ushort> { 1, 60000 }", "new List<ushort>()", "L"),
        new("ListUlid", "List<Ulid>", "", "new()", "new List<Ulid> { Ulid.Parse(\"01ARZ3NDEKTSV4RRFFQ69G5FAV\") }", "new List<Ulid>()", "L"),
        new("ListByteArray", "List<byte[]>", "", "new()", "new List<byte[]> { new byte[] { 1, 2 } }", "new List<byte[]>()", "L"),
        new("ListMapEntities", "List<Addr>", "[DynamoDbMap]", "new()", "new List<Addr> { new Addr { Street = \"s1\" }, new Addr { Street = \"s2\" } }", "new List<Addr>()", "L"),
        new("IListString", "IList<string>", "", "new List<string>()", "new List<string> { \"x\", \"y\" }", "new List<string>()", "L"),
        new("IReadOnlyListString", "IReadOnlyList<string>", "", "new List<string>()", "new List<string> { \"x\", \"y\" }", "new List<string>()", "L"),
        new("IEnumerableString", "IEnumerable<string>", "", "new List<string>()", "new List<string> { \"x\", \"y\" }", "new List<string>()", "L"),
        new("ICollectionString", "ICollection<string>", "", "new List<string>()", "new List<string> { \"x\", \"y\" }", "new List<string>()", "L"),
        new("IReadOnlyCollectionString", "IReadOnlyCollection<string>", "", "new List<string>()", "new List<string> { \"x\", \"y\" }", "new List<string>()", "L"),
        new("NullableListString", "List<string>?", "", "null", "new List<string> { \"x\", \"y\" }", "new List<string>()", "L"),
        new("NullableListInt", "List<int>?", "", "null", "new List<int> { 1, 2 }", "new List<int>()", "L"),
        new("HashSetString", "HashSet<string>", "", "new()", "new HashSet<string> { \"x\", \"y\" }", "new HashSet<string>()", ""),
        new("HashSetInt", "HashSet<int>", "", "new()", "new HashSet<int> { 1, 2 }", "new HashSet<int>()", ""),
        new("ISetString", "ISet<string>", "", "new HashSet<string>()", "new HashSet<string> { \"x\", \"y\" }", "new HashSet<string>()", ""),
        new("HashSetLong", "HashSet<long>", "", "new()", "new HashSet<long> { 10000000000L, 2L }", "new HashSet<long>()", ""),
        new("HashSetDecimal", "HashSet<decimal>", "", "new()", "new HashSet<decimal> { 1.5m, 2m }", "new HashSet<decimal>()", ""),
        new("HashSetDouble", "HashSet<double>", "", "new()", "new HashSet<double> { 1.5, 2.25 }", "new HashSet<double>()", ""),
        new("HashSetFloat", "HashSet<float>", "", "new()", "new HashSet<float> { 1.5f }", "new HashSet<float>()", ""),
        new("IReadOnlySetString", "IReadOnlySet<string>", "", "new HashSet<string>()", "new HashSet<string> { \"x\", \"y\" }", "new HashSet<string>()", ""),
        new("IReadOnlySetDecimal", "IReadOnlySet<decimal>", "", "new HashSet<decimal>()", "new HashSet<decimal> { 1.5m, 2.25m }", "new HashSet<decimal>()", ""),
        new("HashSetByteArray", "HashSet<byte[]>", "", "new()", "new HashSet<byte[]> { new byte[] { 1, 2 } }", "new HashSet<byte[]>()", ""),
        new("DictStringString", "Dictionary<string, string>", "", "new()", "new Dictionary<string, string> { [\"a\"] = \"1\", [\"b\"] = \"2\" }", "new Dictionary<string, string>()", "M"),
        new("DictStringInt", "Dictionary<string, int>", "", "new()", "new Dictionary<string, int> { [\"a\"] = 1, [\"b\"] = 2 }", "new Dictionary<string, int>()", "M"),
        new("DictStringDecimal", "Dictionary<string, decimal>", "", "new()", "new Dictionary<string, decimal> { [\"a\"] = 1.5m }", "new Dictionary<string, decimal>()", "M"),
        new("JsonBlobListEntity", "List<JAddr>", "[JsonBlob]", "new()", "new List<JAddr> { new JAddr { Street = \"s1\" }, new JAddr { Street = \"s2\" } }", "new List<JAddr>()", ""),
        new("JsonBlobListString", "List<string>", "[JsonBlob]", "new()", "new List<string> { \"x\", \"y\" }", "new List<string>()", ""),
        new("JsonBlobDict", "Dictionary<string, JAddr>", "[JsonBlob]", "new()", "new Dictionary<string, JAddr> { [\"a\"] = new JAddr { Street = \"s1\" } }", "new Dictionary<string, JAddr>()", ""),
        // Not collections: the multi-item read of these was already the single-item read
        new("ScalarString", "string", "", "\"\"", "\"hello\"", "\"\"", ""),
        new("NestedMapSingle", "Addr?", "[DynamoDbMap]", "null", "new Addr { Street = \"s1\" }", "new Addr()", ""),
    };
    public static IEnumerable<object[]> Cases() =>
        Kinds.SelectMany(k => new[] { "en-US", "de-DE" }.Select(c => new object[] { k.Name, c }));
    private static string Source(string ns)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("#nullable enable");
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Attributes;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Providers.Encryption;");
        sb.AppendLine($"namespace {ns}");
        sb.AppendLine("{");
        sb.AppendLine("    public enum Color { Red = 1, Green = 2 }");
        sb.AppendLine("    [DynamoDbEntity] public partial class Addr { [DynamoDbAttribute(\"street\")] public string Street { get; set; } = \"\"; }");
        sb.AppendLine("    public class JAddr { public string Street { get; set; } = \"\"; }");
        foreach (var k in Kinds)
        {
            sb.AppendLine($@"
    [DynamoDbTable(""t_{k.Name.ToLowerInvariant()}"", IsDefault = true)]
    public partial class K_{k.Name}
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        {k.Attributes} [DynamoDbAttribute(""val"")] public {k.Type} Val {{ get; set; }} = {k.Initializer};
        [RelatedEntity(""VEHICLE#*#REMINDER#*"", EntityType = typeof(R_{k.Name}))] public List<R_{k.Name}> Reminders {{ get; set; }} = new();
    }}
    [DynamoDbTable(""t_{k.Name.ToLowerInvariant()}"")]
    public partial class R_{k.Name}
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [DynamoDbAttribute(""note"")] public string Note {{ get; set; }} = """";
    }}");
        }
        // The async multi-item read has its own body for an entity with an [Encrypted] property
        sb.AppendLine(@"
    [DynamoDbTable(""t_encrypted"", IsDefault = true)]
    public partial class K_Encrypted
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk { get; set; } = """";
        [Encrypted] [DynamoDbAttribute(""secret"")] public string? Secret { get; set; }
        [DynamoDbAttribute(""val"")] public List<string> Val { get; set; } = new();
        [DynamoDbAttribute(""counts"")] public Dictionary<string, int> Counts { get; set; } = new();
        [RelatedEntity(""VEHICLE#*#REMINDER#*"", EntityType = typeof(R_Encrypted))] public List<R_Encrypted> Reminders { get; set; } = new();
    }
    [DynamoDbTable(""t_encrypted"")]
    public partial class R_Encrypted
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk { get; set; } = """";
        [DynamoDbAttribute(""note"")] public string Note { get; set; } = """";
    }");
        // Values that the properties get, as the entity is built by name
        sb.AppendLine("    public static class Values");
        sb.AppendLine("    {");
        foreach (var k in Kinds)
        {
            sb.AppendLine($"        public static K_{k.Name} Full_{k.Name}() => new K_{k.Name} {{ Pk = \"c1\", Sk = \"VEHICLE#1\", Val = {k.Value} }};");
            sb.AppendLine($"        public static K_{k.Name} Empty_{k.Name}() => new K_{k.Name} {{ Pk = \"c1\", Sk = \"VEHICLE#1\", Val = {k.Empty} }};");
        }
        sb.AppendLine("    }");
        sb.AppendLine("}");
        // A stand-in for the Ulid type of the consuming project (the test compilation does not reference the Ulid package)
        sb.AppendLine(ProjectionSharedEmitterTests.UlidStub);
        return sb.ToString();
    }
    private static readonly Lazy<(Assembly Assembly, string Ns)> Shared = new(() =>
    {
        var ns = NextNamespace("MultiItemCollections");
        var references = DynamicCompilationHelper.GetFluentDynamoDbReferences().ToList();
        references.Add(DynamicCompilationHelper.CreateReferenceFromType(typeof(SystemTextJsonOptionsExtensions)));
        var result = DynamicCompilationHelper.CompileAndLoad(Source(ns), references, new DynamoDbSourceGenerator());
        return (result.Assembly, ns);
    });
    private static Type TypeOf(string name) => Shared.Value.Assembly.GetType($"{Shared.Value.Ns}.{name}", throwOnError: true)!;
    private static FluentDynamoDbOptions Options() => new FluentDynamoDbOptions().WithSystemTextJson();
    // ---- the matrix ---------------------------------------------------------------------------------------------------------

    // Proves: for every collection kind, and for the control kinds that were never affected, the composite read gives the property
    // exactly what the single-item read gives, for a stored value, an empty value written by Put, a hand-built empty list or
    // map, an absent attribute and a NULL attribute, in en-US and de-DE, alone, with two related items, with the children first
    // and through the async twin. Where the value is stored, the read gives back the written value.
    [Theory]
    [MemberData(nameof(Cases))]
    public async Task TheCompositeReadOfTheCollectionEqualsTheSingleItemRead(string kind, string culture)
    {
        using var _ = new CultureScope(culture);
        var type = TypeOf($"K_{kind}");
        var child = TypeOf($"R_{kind}");
        var options = Options();
        var info = Kinds.Single(k => k.Name == kind);
        var full = Make("Full", kind);
        var empty = Make("Empty", kind);
        var primaryFull = ToItem(type, full, options);
        var variants = new List<(string Name, Dictionary<string, AttributeValue> Item)> { ("stored", primaryFull), ("put-empty", ToItem(type, empty, options)) };
        if (info.EmptyKind == "L")
        {
            var v = new Dictionary<string, AttributeValue>(primaryFull) { ["val"] = new AttributeValue { L = new List<AttributeValue>(), IsLSet = true } };
            variants.Add(("L: []", v));
        }
        else if (info.EmptyKind == "M")
        {
            var v = new Dictionary<string, AttributeValue>(primaryFull) { ["val"] = new AttributeValue { M = new Dictionary<string, AttributeValue>(), IsMSet = true } };
            variants.Add(("M: {}", v));
        }
        variants.Add(("absent", new Dictionary<string, AttributeValue>(primaryFull).Without("val")));
        variants.Add(("NULL", new Dictionary<string, AttributeValue>(primaryFull) { ["val"] = new AttributeValue { NULL = true } }));
        var children = new[] { "a", "b" }.Select(id => ToItem(child, NewChild(child, id), options)).ToList();
        foreach (var (name, primary) in variants)
        {
            var expected = Describe(Val(Read(type, primary, options)));
            var label = $"{kind}, {name}, {culture}";
            var shapes = new Dictionary<string, List<Dictionary<string, AttributeValue>>>
            {
                ["primary alone"] = new() { primary },
                ["primary and two children"] = new() { primary, children[0], children[1] },
                ["children first"] = new() { children[0], children[1], primary },
            };
            foreach (var (shape, items) in shapes)
            {
                var composite = ReadMany(type, items, options);
                Describe(Val(composite)).Should().Be(expected, $"{label}, {shape}: the composite read equals the single-item read");
                var composited = await ReadManyAsync(type, items, options);
                Describe(Val(composited)).Should().Be(expected, $"{label}, {shape}, async");
                if (items.Count > 1)
                {
                    ((System.Collections.IList)type.GetProperty("Reminders")!.GetValue(composite)!).Count.Should().Be(2, $"{label}, {shape}: the children come from the other items");
                }
                // The entity is written again: no AttributeValue without a type (DynamoDB rejects it)
                // (the control kinds are scalars: their write of a value that is NULL on the wire is not part of this issue)
                if (!kind.StartsWith("Scalar", StringComparison.Ordinal) && !kind.StartsWith("Nested", StringComparison.Ordinal))
                {
                    AssertWritable(ToItem(type, composite, options), $"{label}, {shape}");
                }
            }
            if (name == "stored")
            {
                expected.Should().Be(Describe(Val(full)), $"{kind}: the stored value is read back");
            }
        }
    }

    // Proves: an element of a [DynamoDbMap] list that fails to map fails the composite read as it fails the single-item read; it
    // is not dropped (a write-back would lose it).
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void AMapElementThatFailsToMap_FailsTheCompositeRead_AsTheSingleItemReadFails(string culture)
    {
        using var _ = new CultureScope(culture);
        var type = TypeOf("K_ListMapEntities");
        var primary = ToItem(type, Make("Full", "ListMapEntities"), Options());
        var good = primary["val"].L[0];
        var bad = new AttributeValue { M = new Dictionary<string, AttributeValue> { ["street"] = new AttributeValue { N = "1" }, ["bogus"] = new AttributeValue { S = "x" } } };
        // An element whose "street" is an N: the single-item read decides what that is, the composite read must do the same
        primary["val"] = new AttributeValue { L = new List<AttributeValue> { good, bad }, IsLSet = true };
        string Outcome(Func<object> read)
        {
            try { return Describe(Val(read())); }
            catch (Exception ex) { return "throws " + ex.GetType().Name; }
        }
        var single = Outcome(() => Read(type, primary, Options()));
        var multi = Outcome(() => ReadMany(type, new List<Dictionary<string, AttributeValue>> { primary }, Options()));
        multi.Should().Be(single);
    }

    // Proves: the [RelatedEntity] list is still built from the other items and a collection attribute on a child item does not
    // reach the parent's property (the layout that the old per-item read was written for is not read as a spread collection).
    [Fact]
    public void ACollectionAttributeOnAChildItem_DoesNotChangeTheParentCollection()
    {
        var type = TypeOf("K_ListString");
        var child = TypeOf("R_ListString");
        var options = Options();
        var primary = ToItem(type, Make("Full", "ListString"), options);
        var items = new List<Dictionary<string, AttributeValue>> { primary };
        foreach (var id in new[] { "a", "b" })
        {
            var item = ToItem(child, NewChild(child, id), options);
            item["val"] = new AttributeValue { S = "spread-" + id };
            items.Add(item);
        }
        var composite = ReadMany(type, items, options);
        ((IEnumerable<string>)Val(composite)!).Should().Equal("x", "y");
        ((System.Collections.IList)type.GetProperty("Reminders")!.GetValue(composite)!).Count.Should().Be(2);
    }

    // Proves: the async composite read of an entity with an [Encrypted] property (its own generated body) reads the list and the map
    // from the primary item, whether it holds one item or several.
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public async Task TheAsyncCompositeReadOfAnEntityWithAnEncryptedProperty_ReadsTheCollectionsFromThePrimaryItem(string culture)
    {
        using var _ = new CultureScope(culture);
        var type = TypeOf("K_Encrypted");
        var child = TypeOf("R_Encrypted");
        var options = Options();
        var primary = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "c1" },
            ["sk"] = new AttributeValue { S = "VEHICLE#1" },
            ["val"] = new AttributeValue { L = new List<AttributeValue> { new() { S = "x" }, new() { S = "y" } } },
            ["counts"] = new AttributeValue { M = new Dictionary<string, AttributeValue> { ["a"] = new() { N = "1" } } },
        };
        var children = new[] { "a", "b" }.Select(id => ToItem(child, NewChild(child, id), options)).ToList();
        foreach (var items in new[] { new List<Dictionary<string, AttributeValue>> { primary }, new() { primary, children[0], children[1] }, new() { children[0], primary, children[1] } })
        {
            var read = await ReadManyAsync(type, items, options);
            ((IEnumerable<string>)type.GetProperty("Val")!.GetValue(read)!).Should().Equal("x", "y");
            ((IDictionary<string, int>)type.GetProperty("Counts")!.GetValue(read)!).Should().BeEquivalentTo(new Dictionary<string, int> { ["a"] = 1 });
            ((System.Collections.IList)type.GetProperty("Reminders")!.GetValue(read)!).Count.Should().Be(items.Count == 1 ? 0 : 2);
        }
    }

    // ---- generated text pins ------------------------------------------------------------------------------------------------

    private const string PinSource = @"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace PinNs
{
    [DynamoDbTable(""vehicles"", IsDefault = true)]
    public partial class Vehicle
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk { get; set; } = """";
        [DynamoDbAttribute(""shared"")] public List<string> SharedCompanyIds { get; set; } = new();
        [DynamoDbAttribute(""name"")] public string Name { get; set; } = """";
        [RelatedEntity(""VEHICLE#*#REMINDER#*"", EntityType = typeof(Reminder))] public List<Reminder> Reminders { get; set; } = new();
    }
    [DynamoDbTable(""vehicles"")]
    public partial class Reminder
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk { get; set; } = """";
    }
}";

    // Proves: the generated multi-item read, sync and async, reads the list attribute from primaryItem with the code of the
    // single-item read and has no per-item loop over the collection attribute.
    [Fact]
    public void TheGeneratedMultiItemReadReadsTheListFromThePrimaryItem()
    {
        var (generated, _) = Generate(PinSource);
        var vehicle = generated.Single(g => g.Contains("class Vehicle") && g.Contains("FromDynamoDb"));
        vehicle.Should().NotContain("sharedcompanyidsList", "the list is no longer built one element per item");
        vehicle.Should().NotContain("Populate SharedCompanyIds collection from items");
        var multi = vehicle.Substring(vehicle.IndexOf("IList<Dictionary<string, AttributeValue>> items", StringComparison.Ordinal));
        multi.Should().Contain("primaryItem.TryGetValue(\"shared\"");
        multi.Should().Contain("primaryItem.TryGetValue(\"name\"");
        // The single-item read and the multi-item read emit the same text for the property (only the item variable differs)
        var single = vehicle.Substring(0, vehicle.IndexOf("IList<Dictionary<string, AttributeValue>> items", StringComparison.Ordinal));
        single.Should().Contain("item.TryGetValue(\"shared\"");
        multi.Should().NotContain("item.TryGetValue(\"shared\"");
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------

    private static object Make(string which, string kind) => TypeOf("Values").GetMethod($"{which}_{kind}")!.Invoke(null, null)!;
    private static object NewChild(Type child, string id)
    {
        var entity = Activator.CreateInstance(child)!;
        child.GetProperty("Pk")!.SetValue(entity, "c1");
        child.GetProperty("Sk")!.SetValue(entity, "VEHICLE#1#REMINDER#" + id);
        child.GetProperty("Note")!.SetValue(entity, id);
        return entity;
    }
    private static object? Val(object entity) => entity.GetType().GetProperty("Val")!.GetValue(entity);
    private static Dictionary<string, AttributeValue> ToItem(Type type, object entity, FluentDynamoDbOptions options)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "ToDynamoDb" && m.IsGenericMethod && m.GetParameters().Length == 2)
            .MakeGenericMethod(type);
        return (Dictionary<string, AttributeValue>)Invoke(method, entity, options)!;
    }
    private static object Read(Type type, Dictionary<string, AttributeValue> item, FluentDynamoDbOptions options)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDb" && m.IsGenericMethod && m.GetParameters().Length == 2
                && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
            .MakeGenericMethod(type);
        return Invoke(method, item, options)!;
    }
    private static object ReadMany(Type type, IList<Dictionary<string, AttributeValue>> items, FluentDynamoDbOptions options)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDb" && m.IsGenericMethod && m.GetParameters()[0].ParameterType == typeof(IList<Dictionary<string, AttributeValue>>))
            .MakeGenericMethod(type);
        return Invoke(method, items, options)!;
    }
    private static async Task<object> ReadManyAsync(Type type, IList<Dictionary<string, AttributeValue>> items, FluentDynamoDbOptions options)
    {
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDbAsync" && m.IsGenericMethod && m.GetParameters()[0].ParameterType == typeof(IList<Dictionary<string, AttributeValue>>))
            .MakeGenericMethod(type);
        var task = (Task)Invoke(method, items, options.BlobStorageProvider, options.FieldEncryptor, options, CancellationToken.None)!;
        await task.ConfigureAwait(false);
        return task.GetType().GetProperty("Result")!.GetValue(task)!;
    }
    private static object? Invoke(MethodInfo method, params object?[] arguments)
    {
        try
        {
            return method.Invoke(null, arguments);
        }
        catch (TargetInvocationException ex) when (ex.InnerException != null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }
    // DynamoDB rejects an AttributeValue with no type set: no attribute, no list element and no map value may be empty
    private static void AssertWritable(Dictionary<string, AttributeValue> item, string label)
    {
        foreach (var (name, value) in item)
        {
            IsTyped(value).Should().BeTrue($"{label}: attribute '{name}' of the written item must hold a value");
        }
    }
    private static bool IsTyped(AttributeValue av)
    {
        if (av.IsLSet) return av.L.All(IsTyped);
        if (av.IsMSet) return av.M.Values.All(IsTyped);
        return av.S != null || av.N != null || av.B != null || av.IsBOOLSet || av.NULL == true || av.IsSSSet || av.IsNSSet || av.IsBSSet;
    }
    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
        private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;
        public CultureScope(string name)
        {
            var culture = CultureInfo.GetCultureInfo(name);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }
        public void Dispose()
        {
            CultureInfo.CurrentCulture = _culture;
            CultureInfo.CurrentUICulture = _uiCulture;
        }
    }
}
internal static class MultiItemCollectionReadTestExtensions
{
    public static Dictionary<string, AttributeValue> Without(this Dictionary<string, AttributeValue> item, string key)
    {
        item.Remove(key);
        return item;
    }
}
