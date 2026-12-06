// The tests load the generated assembly and call it through reflection.
#pragma warning disable IL2077, IL2080
using System.Globalization;
using System.Reflection;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Integration;
/// <summary>
/// GitHub issue #293: the generated keys-only record compiles and works when the base table partition key or sort
/// key (or an index key) is not a string. Before the fix the record emitted
/// <c>public string GetPartitionKey() => Pk;</c> for a property of another type (CS0029), and its static
/// <c>GetPartitionKey(Dictionary&lt;string, AttributeValue&gt;)</c> read the key as <c>pkAttr.S ?? pkAttr.N</c>.
///
/// Decided behavior: the instance <c>GetPartitionKey()</c> and <c>GetSortKey()</c> return the canonical key text of
/// the value (the text of <c>ScalarConversionEmitter.KeyTextWrite</c>, the text of <c>Keys.Pk</c> and
/// <c>Keys.Sk</c> for a component of that type: ISO invariant forms, a <c>DateTimeOffset</c> as its UTC instant), and
/// the static <c>GetPartitionKey(item)</c> reads the attribute with the attribute value form of the entity mapper and
/// returns the same text.
///
/// Each test compiles a table, loads the generated assembly and runs the record under en-US, de-DE and sv-SE
/// (sv-SE writes a minus sign that is not a hyphen), so a key text that depends on the current culture fails.
/// </summary>
[Trait("Category", "Unit")]
public class KeysOnlyBaseTableKeyTypeTests
{
    private const string Attributes = "global::Oproto.FluentDynamoDb.Attributes";
    private const string KeysOnly = "global::Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly";
    private static readonly string[] Cultures = { "en-US", "de-DE", "sv-SE" };
    // A stand-in for the Ulid type of the consuming project (System.Ulid of the Ulid package).
    private const string UlidStub = @"
namespace System
{
    public readonly struct Ulid
    {
        private readonly string _text;
        private Ulid(string text) { _text = text; }
        public static Ulid Parse(string text) => new Ulid(text);
        public override string ToString() => _text;
    }
}";
    private const string ColorEnum = @"
    public enum Color { Red = 1, Green = 2 }";
    /// <summary>Every non-nullable type that a key can have. A nullable key part is error DYNDB132 (issue #329).</summary>
    public static TheoryData<string> KeyTypes() => new()
    {
        "Guid", "DateTime", "DateTimeOffset", "DateOnly", "TimeOnly", "TimeSpan", "char", "Color", "Ulid",
        "int", "long", "decimal", "double", "float", "short", "byte", "sbyte", "ushort", "uint", "ulong",
        "bool"
    };
    /// <summary>The types a computed key (the <c>Keys.Pk</c> builder) takes as a component and reads back.</summary>
    public static TheoryData<string> KeysBuilderTypes() => new()
    {
        "Guid", "DateTime", "DateTimeOffset", "DateOnly", "TimeOnly", "TimeSpan", "char", "Color",
        "int", "long", "decimal", "double", "float", "bool"
    };
    // ---- Partition key, sort key ----------------------------------------------------------------------------------
    [Theory]
    [MemberData(nameof(KeyTypes))]
    public void BaseTablePartitionKey_OfAnyType_CompilesAndReturnsTheKeyText(string type)
    {
        var table = Build(BuildSource(pkType: type, skType: "string"), "OrdersTable+KeyIndexKeysProjection");
        AssertKeyTexts(table, type, KeySlot.Partition);
    }
    [Theory]
    [MemberData(nameof(KeyTypes))]
    public void BaseTableSortKey_OfAnyType_CompilesAndReturnsTheKeyText(string type)
    {
        var table = Build(BuildSource(pkType: "string", skType: type), "OrdersTable+KeyIndexKeysProjection");
        AssertKeyTexts(table, type, KeySlot.Sort);
    }
    [Theory]
    [MemberData(nameof(KeyTypes))]
    public void BaseTableKeysOfTheSameNonStringType_AreReadAndReturnedAsText(string type)
    {
        var table = Build(BuildSource(pkType: type, skType: type), "OrdersTable+KeyIndexKeysProjection");
        AssertKeyTexts(table, type, KeySlot.Both);
    }
    // ---- Index keys with base table keys of other types -----------------------------------------------------------
    [Fact]
    public void GsiWithTypedKeys_OnATableWithTypedKeys_CompilesAndReturnsTheKeyTexts()
    {
        var table = Build(
            BuildSource(pkType: "Guid", skType: "DateOnly", gsiPkType: "int", gsiSkType: "TimeSpan"),
            "OrdersTable+KeyIndexKeysProjection");
        var pk = new Guid("0f8fad5b-d9cb-469f-a165-70867728950e");
        var sk = new DateOnly(2024, 12, 25);
        var entity = table.NewEntity();
        table.Set(entity, "Pk", pk);
        table.Set(entity, "Sk", sk);
        table.Set(entity, "Group", -7);
        table.Set(entity, "Seq", TimeSpan.FromTicks(-123456789012));
        foreach (var culture in Cultures)
        {
            using var _ = new CultureScope(culture);
            var item = table.ToDynamoDb(entity);
            var record = table.FromDynamoDb(item);
            table.Get(record, "Group").Should().Be(-7);
            table.Get(record, "Seq").Should().Be(TimeSpan.FromTicks(-123456789012));
            table.InstancePartitionKey(record).Should().Be("0f8fad5b-d9cb-469f-a165-70867728950e", culture);
            table.InstanceSortKey(record).Should().Be("2024-12-25", culture);
            table.StaticPartitionKey(item).Should().Be("0f8fad5b-d9cb-469f-a165-70867728950e", culture);
        }
    }
    [Fact]
    public void LsiWithATypedSortKey_OnATableWithTypedKeys_CompilesAndReturnsTheKeyTexts()
    {
        var table = Build(BuildLsiSource(), "OrdersTable+KeyIndexKeysProjection");
        var entity = table.NewEntity();
        table.Set(entity, "Pk", 4242L);
        table.Set(entity, "Sk", new DateTime(2024, 12, 25, 14, 30, 45, 123));
        table.Set(entity, "Created", new DateOnly(2021, 7, 28));
        foreach (var culture in Cultures)
        {
            using var _ = new CultureScope(culture);
            var item = table.ToDynamoDb(entity);
            var record = table.FromDynamoDb(item);
            table.Get(record, "Created").Should().Be(new DateOnly(2021, 7, 28));
            table.InstancePartitionKey(record).Should().Be("4242", culture);
            table.InstanceSortKey(record).Should().Be("2024-12-25T14:30:45.123Z", culture);
            table.StaticPartitionKey(item).Should().Be("4242", culture);
        }
    }
    // ---- The text is the text of Keys.Pk ---------------------------------------------------------------------------
    [Theory]
    [MemberData(nameof(KeysBuilderTypes))]
    public void KeyText_IsTheTextThatKeysPkBuildsForAComponentOfThatType(string type)
    {
        // Entity "Ref" has a computed key Val#Marker: Keys.Pk(val, "m") is "<key text of val>#m". The record of an
        // entity whose bare partition key has the same type must return the key text of val.
        var source = BuildSource(pkType: type, skType: "string") + $@"
namespace MyApp
{{
    [{Attributes}.DynamoDbTable(""refs"")]
    public partial class Ref
    {{
        [{Attributes}.PartitionKey]
        [{Attributes}.DynamoDbAttribute(""pk"")]
        [{Attributes}.Computed(""Val"", ""Marker"", Separator = ""#"")]
        public string Pk {{ get; set; }} = """";
        [{Attributes}.Extracted(""Pk"", 0)]
        public {type} Val {{ get; set; }}
        [{Attributes}.Extracted(""Pk"", 1)]
        public string Marker {{ get; set; }} = """";
    }}
}}";
        var table = Build(source, "OrdersTable+KeyIndexKeysProjection");
        var sample = Sample(type, table.Assembly);
        var keys = table.Assembly.GetTypes().Single(t => t.FullName == "MyApp.Ref+Keys");
        var entity = table.NewEntity();
        table.Set(entity, "Pk", sample.Value);
        foreach (var culture in Cultures)
        {
            using var _ = new CultureScope(culture);
            var viaKeys = (string)keys.GetMethod("Pk")!.Invoke(null, new[] { sample.Value, "m" })!;
            viaKeys.Should().Be(sample.Text + "#m", culture);
            var record = table.FromDynamoDb(table.ToDynamoDb(entity));
            table.InstancePartitionKey(record).Should().Be(sample.Text, culture);
            viaKeys.Should().Be(table.InstancePartitionKey(record) + "#m", culture);
        }
    }
    // ---- Unchanged output for a string key -------------------------------------------------------------------------
    [Fact]
    public void StringKeys_KeepTheirOutput()
    {
        var generated = Generate(BuildSource(pkType: "string", skType: "string"), out var errors);
        errors.Should().BeEmpty();
        var table = generated["OrdersTable.g.cs"];
        table.Should().Contain("public string GetPartitionKey() => Pk;");
        table.Should().Contain("public string? GetSortKey() => Sk;");
        // The static read and the comments of a string key are as before this change (the output is byte-identical)
        var lines = table.Split('\n').Select(l => l.Trim()).ToList();
        lines.Should().Contain("return pkAttr.S ?? pkAttr.N ?? string.Empty;");
        lines.Should().Contain("/// Returns the base table partition key for entity lookup.");
        lines.Should().Contain("/// Gets the base table partition key value for entity lookup.");
        lines.Should().Contain("/// Gets the base table sort key value for entity lookup.");
        table.Should().NotContain("canonical key text");
    }
    [Theory]
    [InlineData("Guid")]
    [InlineData("int")]
    [InlineData("DateTimeOffset")]
    public void TheStaticGetPartitionKey_ReadsTheAttributeWithTheMatchingForm_NotSOrN(string type)
    {
        var generated = Generate(BuildSource(pkType: type, skType: "string"), out var errors);
        errors.Should().BeEmpty();
        generated["OrdersTable.g.cs"].Should().NotContain("pkAttr.S ?? pkAttr.N");
    }
    // ---- Helpers ---------------------------------------------------------------------------------------------------
    private enum KeySlot { Partition, Sort, Both }
    private static void AssertKeyTexts(LoadedTable table, string type, KeySlot slot)
    {
        var sample = Sample(type, table.Assembly);
        var entity = table.NewEntity();
        if (slot != KeySlot.Sort) table.Set(entity, "Pk", sample.Value); else table.Set(entity, "Pk", "p1");
        if (slot != KeySlot.Partition) table.Set(entity, "Sk", sample.Value); else table.Set(entity, "Sk", "s1");
        table.Set(entity, "Group", "g1");
        foreach (var culture in Cultures)
        {
            using var _ = new CultureScope(culture);
            var item = table.ToDynamoDb(entity);
            var record = table.FromDynamoDb(item);
            var expectedPk = slot == KeySlot.Sort ? "p1" : sample.Text;
            var expectedSk = slot == KeySlot.Partition ? "s1" : sample.Text;
            // The record property holds the value that was written
            table.Get(record, "Pk").Should().Be(slot == KeySlot.Sort ? "p1" : sample.Value, culture);
            table.Get(record, "Sk").Should().Be(slot == KeySlot.Partition ? "s1" : sample.Value, culture);
            // The instance methods return the canonical key text
            table.InstancePartitionKey(record).Should().Be(expectedPk, culture);
            table.InstanceSortKey(record).Should().Be(expectedSk, culture);
            // The static method reads the attribute with the matching form and returns the same text
            table.StaticPartitionKey(item).Should().Be(expectedPk, culture);
            // A record made by hand returns the same text
            var byHand = table.NewRecord();
            table.Set(byHand, "Pk", slot == KeySlot.Sort ? "p1" : sample.Value);
            table.Set(byHand, "Sk", slot == KeySlot.Partition ? "s1" : sample.Value);
            table.InstancePartitionKey(byHand).Should().Be(expectedPk, culture);
            table.InstanceSortKey(byHand).Should().Be(expectedSk, culture);
        }
        // The attribute types of the record metadata are the ones of the entity (N for every number type)
        var entityMetadata = table.EntityMetadata();
        var recordMetadata = table.RecordMetadata();
        recordMetadata.PartitionKeyAttributeType.Should().Be(entityMetadata.PartitionKeyAttributeType);
        recordMetadata.SortKeyAttributeType.Should().Be(entityMetadata.SortKeyAttributeType);
    }
    /// <summary>The sample value of a key type and the canonical key text of it.</summary>
    private static (object Value, string Text) Sample(string type, Assembly assembly) => type switch
    {
        "Guid" => (new Guid("0f8fad5b-d9cb-469f-a165-70867728950e"), "0f8fad5b-d9cb-469f-a165-70867728950e"),
        "DateTime" => (new DateTime(2024, 12, 25, 14, 30, 45, 123), "2024-12-25T14:30:45.123Z"),
        // the UTC instant: 23:15:05 at +05:30 is 17:45:05 UTC
        "DateTimeOffset" => (new DateTimeOffset(2024, 12, 25, 23, 15, 5, 123, TimeSpan.FromHours(5.5)), "2024-12-25T17:45:05.123Z"),
        "DateOnly" => (new DateOnly(2024, 12, 25), "2024-12-25"),
        "TimeOnly" => (new TimeOnly(14, 30, 45).Add(TimeSpan.FromTicks(1234567)), "14:30:45.1234567"),
        "TimeSpan" => (TimeSpan.FromTicks(-123456789012), "-123456789012"),
        "char" => ('ä', "ä"),
        "Color" => (Enum.ToObject(assembly.GetTypes().Single(t => t.FullName == "MyApp.Color"), 2), "Green"),
        "Ulid" => (assembly.GetType("System.Ulid")!.GetMethod("Parse")!.Invoke(null, new object[] { "01ARZ3NDEKTSV4RRFFQ69G5FAV" })!, "01ARZ3NDEKTSV4RRFFQ69G5FAV"),
        "int" => (-1234567, "-1234567"),
        "long" => (-1234567890123L, "-1234567890123"),
        "decimal" => (-1234.5m, "-1234.5"),
        "double" => (-1234.75, "-1234.75"),
        "float" => (-3.25f, "-3.25"),
        "short" => ((short)-1234, "-1234"),
        "byte" => ((byte)250, "250"),
        "sbyte" => ((sbyte)-12, "-12"),
        "ushort" => ((ushort)65000, "65000"),
        "uint" => (4000000000u, "4000000000"),
        "ulong" => (18000000000000000000UL, "18000000000000000000"),
        "bool" => (true, "True"),
        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
    };
    private static string BuildSource(string pkType, string skType, string? gsiPkType = null, string? gsiSkType = null)
    {
        var gsiSort = gsiSkType == null ? string.Empty : $@"
        [{Attributes}.GsiSortKey(""key-index"")]
        [{Attributes}.DynamoDbAttribute(""seq"")]
        public {gsiSkType} Seq {{ get; set; }}";
        return $@"using System;
{UlidStub}
namespace MyApp
{{
{ColorEnum}
    [{Attributes}.DynamoDbTable(""orders"")]
    public partial class Order
    {{
        [{Attributes}.PartitionKey]
        [{Attributes}.DynamoDbAttribute(""pk"")]
        public {pkType} Pk {{ get; set; }}{Init(pkType)}
        [{Attributes}.SortKey]
        [{Attributes}.DynamoDbAttribute(""sk"")]
        public {skType} Sk {{ get; set; }}{Init(skType)}
        [{Attributes}.GsiPartitionKey(""key-index"", Name = ""KeyIndex"", ProjectionType = {KeysOnly})]
        [{Attributes}.DynamoDbAttribute(""grp"")]
        public {gsiPkType ?? "string"} Group {{ get; set; }}{Init(gsiPkType ?? "string")}{gsiSort}
    }}
}}";
    }
    private static string BuildLsiSource() => $@"using System;
namespace MyApp
{{
    [{Attributes}.DynamoDbTable(""orders"")]
    public partial class Order
    {{
        [{Attributes}.PartitionKey]
        [{Attributes}.DynamoDbAttribute(""pk"")]
        public long Pk {{ get; set; }}
        [{Attributes}.SortKey]
        [{Attributes}.DynamoDbAttribute(""sk"")]
        public DateTime Sk {{ get; set; }}
        [{Attributes}.LsiSortKey(""key-index"", Name = ""KeyIndex"", ProjectionType = {KeysOnly})]
        [{Attributes}.DynamoDbAttribute(""created"")]
        public DateOnly Created {{ get; set; }}
    }}
}}";
    private static string Init(string type) => type == "string" ? " = \"\";" : string.Empty;
    private static LoadedTable Build(string source, string recordTypeName)
    {
        var compilation = CSharpCompilation.Create(
            $"KeysOnlyBaseKey_{Guid.NewGuid():N}",
            new[] { CSharpSyntaxTree.ParseText(source) },
            DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);
        using var ms = new MemoryStream();
        var emit = output.Emit(ms);
        var errors = generatorDiagnostics.Concat(emit.Diagnostics)
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.ToString())
            .Distinct()
            .ToList();
        errors.Should().BeEmpty("the generated table with a keys-only record must compile and report no error");
        emit.Success.Should().BeTrue();
        var assembly = Assembly.Load(ms.ToArray());
        return new LoadedTable(assembly, recordTypeName);
    }
    private static Dictionary<string, string> Generate(string source, out List<string> errors)
    {
        var compilation = CSharpCompilation.Create(
            $"KeysOnlyBaseKey_{Guid.NewGuid():N}",
            new[] { CSharpSyntaxTree.ParseText(source) },
            DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);
        errors = generatorDiagnostics.Concat(output.GetDiagnostics())
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.ToString())
            .ToList();
        return output.SyntaxTrees.Where(t => !compilation.SyntaxTrees.Contains(t))
            .ToDictionary(t => System.IO.Path.GetFileName(t.FilePath), t => t.ToString());
    }
    /// <summary>The generated assembly with the entity <c>Order</c> and the keys-only record of its index.</summary>
    private sealed class LoadedTable
    {
        private readonly Type _entity;
        private readonly Type _record;
        public Assembly Assembly { get; }
        public LoadedTable(Assembly assembly, string recordTypeName)
        {
            Assembly = assembly;
            _entity = assembly.GetTypes().Single(t => t.FullName == "MyApp.Order");
            _record = assembly.GetTypes().Single(t => t.FullName == "MyApp." + recordTypeName);
        }
        public object NewEntity() => Activator.CreateInstance(_entity)!;
        public object NewRecord() => Activator.CreateInstance(_record)!;
        public void Set(object target, string property, object? value) =>
            target.GetType().GetProperty(property)!.SetValue(target, value);
        public object? Get(object target, string property) => target.GetType().GetProperty(property)!.GetValue(target);
        public Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue> ToDynamoDb(object entity) =>
            (Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue>)_entity.GetMethods()
                .First(m => m.Name == "ToDynamoDb" && m.GetParameters().Length == 2)
                .MakeGenericMethod(_entity)
                .Invoke(null, new[] { entity, null })!;
        public object FromDynamoDb(Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue> item) =>
            _record.GetMethods().Single(m => m.Name == "FromDynamoDb" && !m.IsGenericMethod).Invoke(null, new object?[] { item, null })!;
        public string InstancePartitionKey(object record) => (string)_record.GetMethod("GetPartitionKey", Type.EmptyTypes)!.Invoke(record, null)!;
        public string? InstanceSortKey(object record) => (string?)_record.GetMethod("GetSortKey", Type.EmptyTypes)!.Invoke(record, null);
        public string StaticPartitionKey(Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue> item) =>
            (string)_record.GetMethod("GetPartitionKey", new[] { typeof(Dictionary<string, Amazon.DynamoDBv2.Model.AttributeValue>) })!.Invoke(null, new object[] { item })!;
        public Oproto.FluentDynamoDb.Metadata.EntityMetadata EntityMetadata() =>
            (Oproto.FluentDynamoDb.Metadata.EntityMetadata)_entity.GetMethod("GetEntityMetadata", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;
        public Oproto.FluentDynamoDb.Metadata.EntityMetadata RecordMetadata() =>
            (Oproto.FluentDynamoDb.Metadata.EntityMetadata)_record.GetMethod("GetEntityMetadata", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;
    }
    private sealed class CultureScope : IDisposable
    {
        private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
        private readonly CultureInfo _uiCulture = CultureInfo.CurrentUICulture;
        public CultureScope(string name)
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            CultureInfo.CurrentUICulture = new CultureInfo(name);
        }
        public void Dispose()
        {
            CultureInfo.CurrentCulture = _culture;
            CultureInfo.CurrentUICulture = _uiCulture;
        }
    }
}
