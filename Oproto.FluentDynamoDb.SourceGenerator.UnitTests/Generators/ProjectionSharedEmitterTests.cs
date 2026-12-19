using System.Diagnostics.CodeAnalysis;
using Amazon.DynamoDBv2.Model;
using NSubstitute;
using Oproto.FluentDynamoDb.Logging;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// The projection mapper is emitted by the same <c>PropertyMappingEmitter</c> as the entity mapper, so a
/// projection must read every property type exactly as the entity does (GitHub issues #246 and #269).
/// The tests compile an entity and a projection of it through the real generator, map one item through both
/// mappers by reflection and compare every property.
/// </summary>
/// <remarks>
/// Entity limitations (the entity mapper has the same defect, so the projection is not worked around):
/// <list type="bullet">
/// <item><c>T[]</c> other than <c>byte[]</c> has no mapping and is DYNDB009 (see
/// <see cref="ArrayProperty_IsReportedAsDyndb009ForTheEntity"/>). A <c>byte[]</c> is stored as Binary (issues #247, #279).</item>
/// <item>A <c>[DynamoDbMap]</c> type in a namespace the entity does not see does not compile for the entity (see
/// <see cref="NestedMapTypeOutsideTheEntityNamespace_DoesNotCompileForTheEntityEither"/>).</item>
/// </list>
/// </remarks>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class ProjectionSharedEmitterTests
{
    /// <summary>A stand-in for the Ulid package type, which the test compilations do not reference.</summary>
    internal const string UlidStub =
        "namespace System { public readonly struct Ulid : IEquatable<Ulid> { private readonly string _v; " +
        "private Ulid(string v) { _v = v; } public static Ulid Parse(string s) => new Ulid(s); " +
        "public override string ToString() => _v; public bool Equals(Ulid o) => _v == o._v; " +
        "public override bool Equals(object? o) => o is Ulid u && Equals(u); " +
        "public override int GetHashCode() => _v?.GetHashCode() ?? 0; } }";

    internal const string AddressType =
        "    [DynamoDbEntity] public partial class Address { " +
        "[DynamoDbAttribute(\"street\")] public string Street { get; set; } = \"\"; " +
        "[DynamoDbAttribute(\"zip\")] public int Zip { get; set; } }";

    /// <summary>One compile unit of the matrix. Compiled once and shared by the tests of the group.</summary>
    internal sealed class MatrixGroup
    {
        public MatrixGroup(string name, string prefix, IReadOnlyList<MatrixProperty> properties, IReadOnlySet<string>? lossy = null)
        {
            Name = name;
            Namespace = NextNamespace(prefix);
            Properties = properties;
            Lossy = lossy ?? new HashSet<string>();
            Source = BuildMatrixSource(Namespace, properties, entityTypes: AddressType, globalTypes: UlidStub);
            _compiled = new Lazy<CompiledSample>(() => Compile(Source, Namespace));
            _projectionText = new Lazy<string>(() => Generate(Source).Generated.Single(t => t.Contains("partial class ItemView")));
        }

        public string Name { get; }
        public string Namespace { get; }
        public IReadOnlyList<MatrixProperty> Properties { get; }

        /// <summary>Properties whose projection value is compared to the entity read only (the stored form is not the input).</summary>
        public IReadOnlySet<string> Lossy { get; }

        public string Source { get; }
        private readonly Lazy<CompiledSample> _compiled;
        private readonly Lazy<string> _projectionText;
        public CompiledSample Compiled => _compiled.Value;
        public string ProjectionText => _projectionText.Value;
        public override string ToString() => Name;
    }

    private static readonly MatrixGroup[] Groups =
    {
        new("scalars", "Mx", new MatrixProperty[]
        {
            new("bool", "Flag", "true"), new("bool?", "FlagN", "true"),
            new("byte", "B", "7"), new("byte?", "BN", "8"),
            new("sbyte", "Sb", "-3"),
            new("short", "Sh", "-300"), new("ushort", "Us", "300"),
            new("int", "I", "-5"), new("int?", "IN", "6"),
            new("uint", "Ui", "5"),
            new("long", "L", "-5000000000"), new("long?", "LN", "5000000001"),
            new("ulong", "Ul", "5000000000"), new("ulong?", "UlN", "5000000002"),
            new("float", "F", "1.5f"), new("float?", "FN", "2.5f"),
            new("double", "D", "2.25"), new("double?", "DN", "3.25"),
            new("decimal", "M", "3.75m"), new("decimal?", "MN", "4.75m"),
            new("Color", "Col", "Color.Green"), new("Color?", "ColN", "Color.Blue"),
            new("string", "S", "\"abc\"", Initializer: " = string.Empty;"),
            new("Guid", "G", "Guid.Parse(\"11111111-2222-3333-4444-555555555555\")"),
            new("Guid?", "GN", "Guid.Parse(\"66666666-7777-8888-9999-000000000000\")"),
            new("Ulid", "U", "Ulid.Parse(\"01ARZ3NDEKTSV4RRFFQ69G5FAV\")"),
            new("Ulid?", "UN", "Ulid.Parse(\"01ARZ3NDEKTSV4RRFFQ69G5FAW\")"),
            new("DateOnly", "Do", "new DateOnly(2024, 6, 1)"),
            new("DateOnly", "DoF", "new DateOnly(2024, 6, 1)", AttributeArgs: ", Format = \"MM/dd/yyyy\""),
            new("DateOnly?", "DoN", "new DateOnly(2024, 7, 2)"),
            new("TimeOnly", "To", "new TimeOnly(10, 30, 15)"),
            new("TimeOnly", "ToF", "new TimeOnly(10, 30)", AttributeArgs: ", Format = \"h:mm tt\""),
            new("TimeOnly?", "ToN", "new TimeOnly(11, 45, 0)"),
            new("DateTimeOffset", "Dto", "new DateTimeOffset(2024, 6, 1, 10, 30, 0, TimeSpan.FromHours(2))"),
            new("DateTimeOffset?", "DtoN", "new DateTimeOffset(2024, 6, 1, 10, 30, 0, TimeSpan.Zero)"),
            new("DateTime", "Dt", "new DateTime(2024, 6, 1, 10, 30, 0)"),
            new("DateTime", "DtUtc", "new DateTime(2024, 6, 1, 10, 30, 0, DateTimeKind.Utc)", AttributeArgs: ", DateTimeKind = DateTimeKind.Utc"),
            new("DateTime?", "DtN", "new DateTime(2024, 6, 2, 8, 0, 0)"),
        }),
        new("collections and maps", "Mc", new MatrixProperty[]
        {
            new("List<string>", "Tags", "new List<string> { \"a\", \"b\" }", Initializer: " = new();"),
            new("List<string>?", "TagsN", "new List<string> { \"c\" }"),
            new("List<int>", "Nums", "new List<int> { 1, 2 }", Initializer: " = new();"),
            new("HashSet<string>", "TagSet", "new HashSet<string> { \"a\", \"b\" }", Initializer: " = new();"),
            new("HashSet<int>", "NumSet", "new HashSet<int> { 1, 2 }", Initializer: " = new();"),
            new("Dictionary<string, string>", "Dict", "new Dictionary<string, string> { [\"k\"] = \"v\" }", "[DynamoDbMap]", Initializer: " = new();"),
            new("Dictionary<string, string>?", "DictN", "new Dictionary<string, string> { [\"x\"] = \"y\" }", "[DynamoDbMap]"),
            new("Dictionary<string, object>", "DictO", "new Dictionary<string, object> { [\"k\"] = \"v\" }", "[DynamoDbMap]", Initializer: " = new();"),
            new("Address", "Addr", "new Address { Street = \"Main\", Zip = 12345 }", "[DynamoDbMap]", Initializer: " = new();"),
            new("Address?", "AddrN", "new Address { Street = \"Side\", Zip = 54321 }", "[DynamoDbMap]"),
            new("List<Address>", "Addrs", "new List<Address> { new Address { Street = \"A\", Zip = 1 }, new Address { Street = \"B\", Zip = 2 } }", "[DynamoDbMap]", Initializer: " = new();"),
            new("DateTime", "Ttl", "new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc)", "[TimeToLive]"),
        }, lossy: new HashSet<string> { "DictO" }),
    };

    public static IEnumerable<object[]> GroupNames() => Groups.Select(g => new object[] { g.Name });

    private static MatrixGroup Group(string name) => Groups.Single(g => g.Name == name);

    [Theory]
    [MemberData(nameof(GroupNames))]
    public void TypeMatrix_ProjectionReadsEveryPropertyLikeTheEntity(string groupName)
    {
        var group = Group(groupName);
        var sample = group.Compiled;
        var original = sample.CreateEntity();
        var item = sample.ToItem(original);

        var entity = sample.ReadEntity(item);
        var projection = sample.ReadProjection(item);

        AssertProjectionMatches(group, original, entity, projection);
    }

    [Theory]
    [MemberData(nameof(GroupNames))]
    public void TypeMatrix_NullableVariantsWithAbsentAttribute_ReadLikeTheEntity(string groupName)
    {
        var group = Group(groupName);
        var sample = group.Compiled;
        var original = sample.CreateEntity("CreateSparse");
        var item = sample.ToItem(original);
        // Whatever the entity writes for a null value, the attribute is not in the item the mappers read.
        foreach (var property in group.Properties.Where(p => p.IsNullable))
            item.Remove(property.AttributeName);

        var entity = sample.ReadEntity(item);
        var projection = sample.ReadProjection(item);

        AssertProjectionMatches(group, original, entity, projection);
        foreach (var property in group.Properties.Where(p => p.IsNullable))
            Get(projection, property.Name).Should().BeNull($"{property.Name} is absent in the item");
    }

    [Theory]
    [MemberData(nameof(GroupNames))]
    public void TypeMatrix_RequestedAttributeNamesEqualTheKeysTheMapperReads(string groupName)
    {
        var group = Group(groupName);

        var read = AttributeNamesReadBy(group.ProjectionText);
        var requested = ExpressionNames(group.Compiled.ProjectedAttributeNames);

        read.Should().BeEquivalentTo(requested, $"group '{groupName}': the projected attribute names must be exactly what the mapper reads");
        requested.Should().Contain(group.Properties.Select(p => p.AttributeName));
    }

    [Theory]
    [MemberData(nameof(GroupNames))]
    public void TypeMatrix_ProjectionAndEntityInDifferentNamespaces_CompileWithoutDuplicateUsings(string groupName)
    {
        var group = Group(groupName);

        var (generated, diagnostics) = Generate(group.Source);

        generated.Should().Contain(t => t.Contains("partial class ItemView"));
        diagnostics.Where(d => d.Id == "CS0105").Should().BeEmpty("a using directive must not be emitted twice");
        diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).Should().BeEmpty();
    }

    [Fact]
    public void ProjectionAndEntityInTheSameNamespace_CompileWithoutDuplicateUsings()
    {
        const string source = @"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace SameNs
{
    [DynamoDbEntity]
    public partial class Address { [DynamoDbAttribute(""street"")] public string Street { get; set; } = """"; }
    [DynamoDbTable(""same"")]
    public partial class Item
    {
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
        [DynamoDbMap][DynamoDbAttribute(""addr"")] public Address Addr { get; set; } = new();
        [DynamoDbAttribute(""n"")] public int N { get; set; }
    }
    [DynamoDbProjection(typeof(Item))]
    public partial class ItemView
    {
        [DynamoDbAttribute(""addr"")] public Address Addr { get; set; } = new();
        [DynamoDbAttribute(""n"")] public int N { get; set; }
    }
}";
        var (generated, diagnostics) = Generate(source);

        generated.Should().Contain(t => t.Contains("partial class ItemView"));
        diagnostics.Where(d => d.Id == "CS0105").Should().BeEmpty();
        diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).Should().BeEmpty();
    }

    [Fact]
    public void NestedMapTypeOutsideTheEntityNamespace_DoesNotCompileForTheEntityEither()
    {
        // Entity limitation: the generated entity file does not import the namespace of a nested map type
        // that is neither the entity's namespace nor one of its parents. The projection is not worked around.
        var ns = NextNamespace("Third");
        var property = new MatrixProperty("Address", "Addr", "new Address()", "[DynamoDbMap]", Initializer: " = new();");
        var source = BuildMatrixSource(ns, new[] { property }, sharedTypes: AddressType);

        var act = () => Compile(source, ns);

        act.Should().Throw<CompilationFailedException>().Which.Message.Should().Contain("Item.g.cs(");
    }

    [Fact]
    public void ArrayProperty_IsReportedAsDyndb009ForTheEntity()
    {
        // string[] and int[] have no mapping (a byte[] is Binary). The entity is rejected with DYNDB009 and generates no code,
        // so the projection, which reads the entity, is rejected with DYNDB160.
        foreach (var (type, value) in new[] { ("string[]", "new[] { \"a\" }"), ("int[]", "new[] { 1 }") })
        {
            var ns = NextNamespace("Arr");
            var source = BuildMatrixSource(ns, new[] { new MatrixProperty(type, "Arr", value, Initializer: " = default!;") });

            var (generated, diagnostics) = Generate(source);

            var errors = diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
            errors.Single(d => d.Id == "DYNDB009").GetMessage().Should().Contain("'Arr'", $"{type} is not supported");
            errors.Where(d => d.Id != "DYNDB009" && d.Id != "DYNDB160").Should().BeEmpty($"{type} gives no compile error in a generated file");
            generated.Should().NotContain(g => g.Contains("partial class Item"));
        }
    }

    [Fact]
    public void CharAndTimeSpan_BehaveLikeTheEntity()
    {
        // char is stored as a one-character string and TimeSpan as its tick count (a number), so it sorts.
        // The entity and the projection read both back through the same shared emitters (#285).
        var ns = NextNamespace("Cts");
        var props = new[]
        {
            new MatrixProperty("char", "C", "'x'"),
            new MatrixProperty("TimeSpan", "Ts", "TimeSpan.FromMinutes(90)"),
        };
        var sample = Compile(BuildMatrixSource(ns, props), ns);
        sample.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)
            .Should().BeEmpty("char and TimeSpan are supported property types (no DYNDB009)");
        var original = sample.CreateEntity();
        var item = sample.ToItem(original);

        item["m_c"].S.Should().Be("x");
        item["m_ts"].N.Should().Be(TimeSpan.FromMinutes(90).Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));

        var entity = sample.ReadEntity(item);
        var projection = sample.ReadProjection(item);

        Get(entity, "C").Should().Be('x');
        Get(entity, "Ts").Should().Be(TimeSpan.FromMinutes(90));
        Get(projection, "C").Should().Be(Get(entity, "C"));
        Get(projection, "Ts").Should().Be(Get(entity, "Ts"));
        Get(projection, "C").Should().Be(Get(original, "C"));
        Get(projection, "Ts").Should().Be(Get(original, "Ts"));
    }

    [Theory]
    [InlineData("bool", "true")]
    [InlineData("byte", "1")]
    [InlineData("sbyte", "1")]
    [InlineData("short", "1")]
    [InlineData("ushort", "1")]
    [InlineData("int", "1")]
    [InlineData("uint", "1")]
    [InlineData("long", "1")]
    [InlineData("ulong", "1")]
    [InlineData("float", "1f")]
    [InlineData("double", "1d")]
    [InlineData("decimal", "1m")]
    [InlineData("DateTime", "new DateTime(2024, 1, 1)")]
    [InlineData("DateTimeOffset", "DateTimeOffset.UnixEpoch")]
    [InlineData("DateOnly", "new DateOnly(2024, 1, 1)")]
    [InlineData("TimeOnly", "new TimeOnly(1, 2)")]
    [InlineData("TimeSpan", "TimeSpan.FromMinutes(1)")]
    [InlineData("Guid", "Guid.NewGuid()")]
    [InlineData("Color", "Color.Red")]
    public void RequiredRule_NonNullableValueTypeAbsent_ThrowsRequiredAttributeMissing(string type, string value)
    {
        var ns = NextNamespace("Req");
        var property = new MatrixProperty(type, "Needed", value);
        var sample = Compile(BuildMatrixSource(ns, new[] { property }), ns);
        var item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p1" } };

        var act = () => sample.ReadProjection(item);

        var error = act.Should().Throw<DynamoDbMappingException>($"{type} is a non-nullable value type").Which;
        error.Message.Should().Contain(property.AttributeName);
    }

    private const string ConstantKeySource = @"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace Rule
{
    [DynamoDbEntity]
    public partial class Address { [DynamoDbAttribute(""street"")] public string Street { get; set; } = """"; [DynamoDbAttribute(""zip"")] public int Zip { get; set; } }
    [DynamoDbTable(""rule"")]
    public partial class Item
    {
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk { get; } = ""APP_CONFIG"";
        [SortKey][DynamoDbAttribute(""sk"")] public string Sk { get; set; } = """";
        [DynamoDbAttribute(""name"")] public string Name { get; set; } = string.Empty;
        [DynamoDbAttribute(""tags"")] public List<string> Tags { get; set; } = new();
        [DynamoDbAttribute(""set"")] public HashSet<int> Numbers { get; set; } = new();
        [DynamoDbMap][DynamoDbAttribute(""dict"")] public Dictionary<string, string> Dict { get; set; } = new();
        [DynamoDbMap][DynamoDbAttribute(""addr"")] public Address Addr { get; set; } = new();
        [DynamoDbAttribute(""maybe"")] public int? Maybe { get; set; }
        [TimeToLive][DynamoDbAttribute(""ttl"")] public DateTime Ttl { get; set; }
    }
    [DynamoDbProjection(typeof(Item))]
    public partial class ItemView
    {
        [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
        [DynamoDbAttribute(""sk"")] public string Sk { get; set; } = """";
        [DynamoDbAttribute(""name"")] public string Name { get; set; } = string.Empty;
        [DynamoDbAttribute(""tags"")] public List<string> Tags { get; set; } = new();
        [DynamoDbAttribute(""set"")] public HashSet<int> Numbers { get; set; } = new();
        [DynamoDbAttribute(""dict"")] public Dictionary<string, string> Dict { get; set; } = new();
        [DynamoDbAttribute(""addr"")] public Address Addr { get; set; } = new();
        [DynamoDbAttribute(""maybe"")] public int? Maybe { get; set; }
        [DynamoDbAttribute(""ttl"")] public DateTime Ttl { get; set; }
    }
}";

    private const string ExtractedSource = @"
using Oproto.FluentDynamoDb.Attributes;
namespace Extracted
{
    [DynamoDbTable(""events"")]
    public partial class Item
    {
        [PartitionKey][DynamoDbAttribute(""pk"")][Computed(""Year"", ""Month"", Separator = ""#"")] public string Pk { get; set; } = """";
        [Extracted(""Pk"", 0)] public int Year { get; set; }
        [Extracted(""Pk"", 1)] public int Month { get; set; }
    }
    [DynamoDbProjection(typeof(Item))]
    public partial class ItemView
    {
        [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
        public int Year { get; set; }
        public int Month { get; set; }
    }
}";

    private static object MapWithPublicOverload(string source, string viewType, Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
    {
        var assembly = DynamicCompilationHelper.CompileAndLoad(
            source, DynamicCompilationHelper.GetFluentDynamoDbReferences(), new DynamoDbSourceGenerator()).Assembly;
        var map = assembly.GetType(viewType)!.GetMethods().Single(m => m.Name == "FromDynamoDb" && !m.IsGenericMethod
            && m.GetParameters().Length == 2);
        try
        {
            return map.Invoke(null, new object?[] { item, options })!;
        }
        catch (System.Reflection.TargetInvocationException ex) when (ex.InnerException != null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    [Fact]
    public void RequiredRule_StringsCollectionsMapsNullableConstantKeyAndTtl_DoNotThrowWhenAbsent()
    {
        object? result = null;
        // The constant partition key is the discriminator of the entity, so the item must carry it.
        var item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "APP_CONFIG" } };

        var act = () => result = MapWithPublicOverload(ConstantKeySource, "Rule.ItemView", item);

        act.Should().NotThrow("none of these properties is a required value-type scalar or enum");
        Get(result!, "Name").Should().Be(string.Empty);
        ((System.Collections.ICollection)Get(result!, "Tags")!).Count.Should().Be(0);
        ((System.Collections.ICollection)Get(result!, "Dict")!).Count.Should().Be(0);
        Get(result!, "Maybe").Should().BeNull();
    }

    [Fact]
    public void ConstantKeyProperty_IsValidatedNotAssigned_ProjectionKeepsItsInitializer()
    {
        // Design 9.2: the shared emitter validates a constant key and never assigns it, on the entity and on the
        // projection. The projection property keeps the value it is declared with (here the empty string).
        var item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "APP_CONFIG" } };
        var result = MapWithPublicOverload(ConstantKeySource, "Rule.ItemView", item);
        Get(result, "Pk").Should().Be(string.Empty);
    }

    [Fact]
    public void ExtractedProperties_ArePopulatedFromTheKeyLikeTheEntity()
    {
        var assembly = DynamicCompilationHelper.CompileAndLoad(
            ExtractedSource, DynamicCompilationHelper.GetFluentDynamoDbReferences(), new DynamoDbSourceGenerator()).Assembly;
        var item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "2024#6" } };
        object Read(string typeName)
        {
            var type = assembly.GetType(typeName)!;
            var method = type.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                .Single(m => m.Name == "FromDynamoDb" && m.IsGenericMethod
                    && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
                .MakeGenericMethod(type);
            return method.Invoke(null, new object?[] { item, null })!;
        }
        var entity = Read("Extracted.Item");
        var projection = Read("Extracted.ItemView");
        Get(entity, "Year").Should().Be(2024);
        Get(entity, "Month").Should().Be(6);
        Get(projection, "Year").Should().Be(Get(entity, "Year"));
        Get(projection, "Month").Should().Be(Get(entity, "Month"));
        Get(projection, "Pk").Should().Be("2024#6");
    }

    [Theory]
    [InlineData("char", "'x'", "")]
    [InlineData("Ulid", "Ulid.Parse(\"01ARZ3NDEKTSV4RRFFQ69G5FAV\")", "Ulid")]
    public void RequiredRule_NonNullableCharAndUlidAbsent_ThrowsRequiredAttributeMissing(string type, string value, string stub)
    {
        var ns = NextNamespace("ReqCu");
        var property = new MatrixProperty(type, "Needed", value);
        var source = stub.Length == 0
            ? BuildMatrixSource(ns, new[] { property })
            : BuildMatrixSource(ns, new[] { property }, globalTypes: UlidStub);
        var sample = Compile(source, ns);
        var item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p1" } };
        var act = () => sample.ReadProjection(item);
        act.Should().Throw<DynamoDbMappingException>().Which.Message.Should().Contain(property.AttributeName);
    }

    [Fact]
    public void RequiredRule_ExtractedProperties_DoNotThrowWhenAbsent()
    {
        object? result = null;

        var act = () => result = MapWithPublicOverload(ExtractedSource, "Extracted.ItemView", new Dictionary<string, AttributeValue>());

        act.Should().NotThrow("[Extracted] properties are filled from the key, never required");
        Get(result!, "Year").Should().Be(0);
    }

    [Fact]
    public void Options_LoggerReachesTheProjectionMapper()
    {
        var logger = Substitute.For<IDynamoDbLogger>();
        logger.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        var options = new FluentDynamoDbOptions().WithLogger(logger);
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "APP_CONFIG" },
            // "zip" is a string, so the nested map cannot be read and the mapper logs through options.Logger
            ["addr"] = new() { M = new Dictionary<string, AttributeValue> { ["zip"] = new() { S = "not a number" } } }
        };

        var act = () => MapWithPublicOverload(ConstantKeySource, "Rule.ItemView", item, options);

        act.Should().Throw<DynamoDbMappingException>();
        logger.Received().LogWarning(
            LogEventIds.DynamoDbMapDeserializationFailed,
            Arg.Any<string>(),
            Arg.Any<object[]>());
    }

    [Fact]
    public void Options_JsonSerializerReachesTheProjectionMapper()
    {
        const string source = @"
using Oproto.FluentDynamoDb.Attributes;
namespace Json
{
    public class Payload { public string Text { get; set; } = """"; }
    [DynamoDbTable(""docs"")]
    public partial class Item
    {
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
        [JsonBlob][DynamoDbAttribute(""payload"")] public Payload Body { get; set; } = new();
    }
    [DynamoDbProjection(typeof(Item))]
    public partial class ItemView
    {
        [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
        [DynamoDbAttribute(""payload"")] public Payload Body { get; set; } = new();
    }
}";
        var assembly = DynamicCompilationHelper.CompileAndLoad(
            source,
            DynamicCompilationHelper.GetFluentDynamoDbReferences().Append(CreateMockAssembly("Oproto.FluentDynamoDb.SystemTextJson")),
            new DynamoDbSourceGenerator()).Assembly;
        var payloadType = assembly.GetType("Json.Payload")!;
        var expected = Activator.CreateInstance(payloadType)!;
        payloadType.GetProperty("Text")!.SetValue(expected, "from serializer");
        var serializer = new FakeJsonSerializer(expected);
        var options = new FluentDynamoDbOptions().WithJsonSerializer(serializer);
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "p1" },
            ["payload"] = new() { S = "{\"Text\":\"raw\"}" }
        };
        var map = assembly.GetType("Json.ItemView")!.GetMethods().Single(m => m.Name == "FromDynamoDb" && !m.IsGenericMethod
            && m.GetParameters().Length == 2);

        var withoutSerializer = () => map.Invoke(null, new object?[] { item, null });
        var result = map.Invoke(null, new object?[] { item, options })!;

        withoutSerializer.Should().Throw<System.Reflection.TargetInvocationException>()
            .Which.InnerException.Should().BeOfType<DynamoDbMappingException>("a JsonBlob needs a serializer");
        serializer.Received.Should().Be("{\"Text\":\"raw\"}");
        Get(result, "Body").Should().BeSameAs(expected);
    }

    private sealed class FakeJsonSerializer : Oproto.FluentDynamoDb.Providers.BlobStorage.IJsonBlobSerializer
    {
        private readonly object _result;
        public FakeJsonSerializer(object result) { _result = result; }
        public string? Received { get; private set; }
        public string Serialize<T>(T value) => string.Empty;
        public T? Deserialize<T>(string json)
        {
            Received = json;
            return (T?)_result;
        }
    }

    private static void AssertProjectionMatches(MatrixGroup group, object original, object entity, object projection)
    {
        var mismatches = new List<string>();
        foreach (var name in group.Compiled.ProjectionPropertyNames())
        {
            var fromEntity = Describe(Get(entity, name));
            var fromProjection = Describe(Get(projection, name));
            if (fromEntity != fromProjection)
                mismatches.Add($"{name}: entity={fromEntity} projection={fromProjection}");
            if (!group.Lossy.Contains(name))
            {
                var fromInput = Describe(Get(original, name));
                if (fromInput != fromProjection)
                    mismatches.Add($"{name}: input={fromInput} projection={fromProjection}");
            }
        }

        mismatches.Should().BeEmpty($"group '{group.Name}': projection values must equal the entity read and the input");
    }
}
