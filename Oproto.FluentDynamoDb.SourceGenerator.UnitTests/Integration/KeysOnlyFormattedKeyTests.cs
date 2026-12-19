// The tests load the generated assembly and call it through reflection.
#pragma warning disable IL2077, IL2080
using System.Globalization;
using System.Reflection;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Integration;

/// <summary>
/// Review finding on issues #319 and #293: a key property with <c>DynamoDbAttribute.Format</c> is stored by the entity
/// mapper as formatted text in <c>S</c> (a number as <c>"00042"</c>, a date as <c>"20241225"</c>) and read back by
/// the formatted parse of the entity mapper. The keys-only record must read the same attribute with the same
/// contract, for an index key (record property) and for the base table partition key (static
/// <c>GetPartitionKey(item)</c>). Before the fix the record ignored <c>Format</c>: a formatted number was read from
/// <c>N</c> and a custom date format was parsed without <c>ParseExact</c>.
///
/// Each test compiles a table, stores an item with the entity mapper, reads it with the record under en-US, de-DE and
/// sv-SE and compares with what the entity mapper reads from the same item. The formatted base table partition key is
/// in a separate test class (the fix for #293).
/// </summary>
[Trait("Category", "Unit")]
public class KeysOnlyFormattedKeyTests
{
    internal const string Attributes = "global::Oproto.FluentDynamoDb.Attributes";
    internal const string KeysOnly = "global::Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly";
    internal static readonly string[] Cultures = { "en-US", "de-DE", "sv-SE" };

    internal sealed record FormatCase(string Type, string Format, object Value, string StoredText, string KeyText);

    internal static readonly Dictionary<string, FormatCase> Cases = new()
    {
        ["int"] = new("int", "D5", 42, "00042", "42"),
        ["long"] = new("long", "D12", 42L, "000000000042", "42"),
        // a decimal keeps the scale of the text it was parsed from, so its key text has two decimals
        ["decimal"] = new("decimal", "F2", 1234.5m, "1234.50", "1234.50"),
        ["double"] = new("double", "F3", 1234.5, "1234.500", "1234.5"),
        ["float"] = new("float", "F2", 3.25f, "3.25", "3.25"),
        ["DateTime"] = new("DateTime", "yyyyMMdd", new DateTime(2024, 12, 25), "20241225", "2024-12-25T00:00:00.000Z"),
        ["DateTimeOffset"] = new("DateTimeOffset", "yyyy-MM-dd HH:mm:ss zzz",
            new DateTimeOffset(2024, 12, 25, 23, 15, 5, TimeSpan.FromHours(5.5)), "2024-12-25 23:15:05 +05:30", "2024-12-25T17:45:05.000Z"),
        ["DateOnly"] = new("DateOnly", "MM/dd/yyyy", new DateOnly(2024, 12, 25), "12/25/2024", "2024-12-25"),
        ["TimeOnly"] = new("TimeOnly", "HHmmss", new TimeOnly(14, 30, 45), "143045", "14:30:45.0000000"),
        ["int?"] = new("int?", "D5", 42, "00042", "42"),
        ["DateOnly?"] = new("DateOnly?", "MM/dd/yyyy", new DateOnly(2024, 12, 25), "12/25/2024", "2024-12-25"),
    };

    public static TheoryData<string> FormattedTypes() => new(Cases.Keys);

    [Theory]
    [MemberData(nameof(FormattedTypes))]
    public void FormattedGsiPartitionKey_IsReadLikeTheEntityMapperReadsIt(string type)
    {
        var c = Cases[type];
        var table = Build(IndexSource(c, role: "GsiPartitionKey"));
        AssertIndexKeyRoundTrip(table, c);
    }

    [Theory]
    [MemberData(nameof(FormattedTypes))]
    public void FormattedGsiSortKey_IsReadLikeTheEntityMapperReadsIt(string type)
    {
        var c = Cases[type];
        var table = Build(IndexSource(c, role: "GsiSortKey"));
        AssertIndexKeyRoundTrip(table, c);
    }

    [Theory]
    [MemberData(nameof(FormattedTypes))]
    public void FormattedLsiSortKey_IsReadLikeTheEntityMapperReadsIt(string type)
    {
        var c = Cases[type];
        var table = Build(IndexSource(c, role: "LsiSortKey"));
        AssertIndexKeyRoundTrip(table, c);
    }

    // ---- Helpers ---------------------------------------------------------------------------------------------------

    private static void AssertIndexKeyRoundTrip(LoadedTable table, FormatCase c)
    {
        var entity = table.NewEntity();
        table.Set(entity, "Pk", "p1");
        table.Set(entity, "Sk", "s1");
        table.Set(entity, "IndexPk", "ip1");
        table.Set(entity, "GoldenProp", c.Value);
        foreach (var culture in Cultures)
        {
            using var _ = new CultureScope(culture);
            var item = table.ToDynamoDb(entity);
            item["golden_attr"].S.Should().Be(c.StoredText, $"the entity mapper stores the formatted text ({culture})");
            var entityRead = table.EntityFromDynamoDb(item);
            table.Get(entityRead, "GoldenProp").Should().Be(c.Value, $"the entity mapper reads its own text ({culture})");
            var record = table.FromDynamoDb(item);
            table.Get(record, "GoldenProp").Should().Be(c.Value, $"the record reads the formatted key like the entity ({culture})");
        }
    }

    private static string IndexSource(FormatCase c, string role)
    {
        var keyAttribute = $"[{Attributes}.{role}(\"key-index\", Name = \"KeyIndex\", ProjectionType = {KeysOnly})]";
        var extra = role == "GsiSortKey"
            ? $@"
        [{Attributes}.GsiPartitionKey(""key-index"")]
        [{Attributes}.DynamoDbAttribute(""index_pk"")]
        public string IndexPk {{ get; set; }} = """";"
            : $@"
        [{Attributes}.GsiPartitionKey(""other-index"")]
        [{Attributes}.DynamoDbAttribute(""index_pk"")]
        public string IndexPk {{ get; set; }} = """";";
        return $@"using System;
namespace MyApp
{{
    [{Attributes}.DynamoDbTable(""orders"")]
    public partial class Order
    {{
        [{Attributes}.PartitionKey]
        [{Attributes}.DynamoDbAttribute(""pk"")]
        public string Pk {{ get; set; }} = """";
        [{Attributes}.SortKey]
        [{Attributes}.DynamoDbAttribute(""sk"")]
        public string Sk {{ get; set; }} = """";{extra}
        {keyAttribute}
        [{Attributes}.DynamoDbAttribute(""golden_attr"", Format = ""{c.Format}"")]
        public {c.Type} GoldenProp {{ get; set; }}
    }}
}}";
    }

    internal static LoadedTable Build(string source)
    {
        var compilation = CSharpCompilation.Create(
            $"KeysOnlyFormattedKey_{Guid.NewGuid():N}",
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
        return new LoadedTable(Assembly.Load(ms.ToArray()));
    }

    internal sealed class LoadedTable
    {
        private readonly Type _entity;
        private readonly Type _record;

        public LoadedTable(Assembly assembly)
        {
            _entity = assembly.GetTypes().Single(t => t.FullName == "MyApp.Order");
            _record = assembly.GetTypes().Single(t => t.FullName == "MyApp.OrdersTable+KeyIndexKeysProjection");
        }

        public object NewEntity() => Activator.CreateInstance(_entity)!;

        public void Set(object target, string property, object? value) =>
            target.GetType().GetProperty(property)!.SetValue(target, value);

        public object? Get(object target, string property) => target.GetType().GetProperty(property)!.GetValue(target);

        public Dictionary<string, AttributeValue> ToDynamoDb(object entity) =>
            (Dictionary<string, AttributeValue>)_entity.GetMethods()
                .First(m => m.Name == "ToDynamoDb" && m.GetParameters().Length == 2)
                .MakeGenericMethod(_entity)
                .Invoke(null, new[] { entity, null })!;

        public object EntityFromDynamoDb(Dictionary<string, AttributeValue> item) =>
            _entity.GetMethods()
                .First(m => m.Name == "FromDynamoDb" && m.IsGenericMethod
                    && m.GetParameters().Length == 2
                    && m.GetParameters()[0].ParameterType == typeof(Dictionary<string, AttributeValue>))
                .MakeGenericMethod(_entity)
                .Invoke(null, new object?[] { item, null })!;

        public object FromDynamoDb(Dictionary<string, AttributeValue> item) =>
            _record.GetMethods().Single(m => m.Name == "FromDynamoDb" && !m.IsGenericMethod).Invoke(null, new object?[] { item, null })!;

        public string InstancePartitionKey(object record) => (string)_record.GetMethod("GetPartitionKey", Type.EmptyTypes)!.Invoke(record, null)!;

        public string StaticPartitionKey(Dictionary<string, AttributeValue> item) =>
            (string)_record.GetMethod("GetPartitionKey", new[] { typeof(Dictionary<string, AttributeValue>) })!.Invoke(null, new object[] { item })!;
    }

    internal sealed class CultureScope : IDisposable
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
