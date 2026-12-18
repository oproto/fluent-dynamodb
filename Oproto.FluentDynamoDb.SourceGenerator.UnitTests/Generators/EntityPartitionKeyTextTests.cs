using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issue #356: the static <c>GetPartitionKey(item)</c> of an entity returned an empty string for a key stored as
/// N (and the stored text for a key stored as S), so <c>ToCompositeEntityListAsync</c>, which groups the items by it,
/// put every item of a Scan or an index query into one group. It now reads the key with the attribute value form of
/// the entity mapper and returns the canonical key text of the value, the text of <c>Keys.Pk</c> and of the
/// <c>GetPartitionKey()</c> of a keys-only record. A key that is a <c>string</c> (bare, with a <c>Prefix</c> or
/// <c>[Computed]</c>) is the stored text, as before.
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class EntityPartitionKeyTextTests
{
    // name, C# type, attribute arguments, stored AttributeValue as "N:..." or "S:...", expected canonical text
    public static TheoryData<string, string, string, string, string> Keys => new()
    {
        { "IntKey", "int", "", "N:42", "42" },
        { "NegativeIntKey", "int", "", "N:-12", "-12" },
        { "LongKey", "long", "", "N:9000000000", "9000000000" },
        { "ShortKey", "short", "", "N:7", "7" },
        { "ByteKey", "byte", "", "N:255", "255" },
        { "SbyteKey", "sbyte", "", "N:-5", "-5" },
        { "UIntKey", "uint", "", "N:4000000000", "4000000000" },
        { "ULongKey", "ulong", "", "N:18000000000000000000", "18000000000000000000" },
        { "DecimalKey", "decimal", "", "N:1234.5", "1234.5" },
        { "DoubleKey", "double", "", "N:2.5", "2.5" },
        { "FloatKey", "float", "", "N:1.5", "1.5" },
        { "TimeSpanKey", "TimeSpan", "", "N:54001234567", "54001234567" },
        { "GuidKey", "Guid", "", "S:0f8fad5b-d9cb-469f-a165-70867728950e", "0f8fad5b-d9cb-469f-a165-70867728950e" },
        { "DateTimeKey", "DateTime", "", "S:2024-12-25T14:30:45.1230000Z", "2024-12-25T14:30:45.123Z" },
        { "DateTimeOffsetKey", "DateTimeOffset", "", "S:2024-12-25T14:30:45.0000000+02:00", "2024-12-25T12:30:45.000Z" },
        { "DateOnlyKey", "DateOnly", "", "S:2024-12-25", "2024-12-25" },
        { "TimeOnlyKey", "TimeOnly", "", "S:14:30:45.1234567", "14:30:45.1234567" },
        { "EnumKey", "Color", "", "S:Green", "Green" },
        { "CharKey", "char", "", "S:x", "x" },
        // A number with a Format is stored as text and read with the format; the key text is the number
        { "FormattedIntKey", "int", ", Format = \"D5\"", "S:00042", "42" },
        { "FormattedDecimalKey", "decimal", ", Format = \"F2\"", "S:1.50", "1.50" },
        // A string key is the stored text: bare, with a prefix and computed
        { "StringKey", "string", "", "S:plain", "plain" },
    };
    private static string Source(string ns)
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("using System;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Attributes;");
        sb.AppendLine($"namespace {ns}");
        sb.AppendLine("{");
        sb.AppendLine("    public enum Color { Red = 1, Green = 2 }");
        foreach (var row in Keys)
        {
            var name = (string)row[0];
            var type = (string)row[1];
            var args = (string)row[2];
            sb.AppendLine($"    [DynamoDbTable(\"{name.ToLowerInvariant()}\")]");
            sb.AppendLine($"    public partial class {name} {{ [PartitionKey] [DynamoDbAttribute(\"pk\"{args})] public {type} Pk {{ get; set; }} }}");
        }
        sb.AppendLine("    [DynamoDbTable(\"prefixedkey\")]");
        sb.AppendLine("    public partial class PrefixedKey { [PartitionKey(Prefix = \"ORDER\")] [DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = \"\"; }");
        sb.AppendLine("    [DynamoDbTable(\"computedkey\")]");
        sb.AppendLine("    public partial class ComputedKey");
        sb.AppendLine("    {");
        sb.AppendLine("        [PartitionKey] [DynamoDbAttribute(\"pk\")] [Computed(\"TENANT#{TenantId}#USER#{UserId}\")] public string Pk { get; set; } = \"\";");
        sb.AppendLine("        [Extracted(\"Pk\", 0)] public string TenantId { get; set; } = \"\";");
        sb.AppendLine("        [Extracted(\"Pk\", 1)] public int UserId { get; set; }");
        sb.AppendLine("    }");
        sb.AppendLine("}");
        return sb.ToString();
    }
    private static readonly Lazy<(Assembly Assembly, string Ns)> Built = new(() =>
    {
        var ns = NextNamespace("PkText");
        var result = DynamicCompilationHelper.CompileAndLoad(Source(ns), DynamicCompilationHelper.GetFluentDynamoDbReferences(), new DynamoDbSourceGenerator());
        return (result.Assembly, ns);
    });
    private static string GetPartitionKey(string entity, Dictionary<string, AttributeValue> item)
    {
        var type = Built.Value.Assembly.GetType($"{Built.Value.Ns}.{entity}", throwOnError: true)!;
        var method = type.GetMethod("GetPartitionKey", BindingFlags.Public | BindingFlags.Static, new[] { typeof(Dictionary<string, AttributeValue>) })!;
        return (string)method.Invoke(null, new object[] { item })!;
    }
    private static AttributeValue Stored(string stored) =>
        stored.StartsWith("N:", StringComparison.Ordinal) ? new AttributeValue { N = stored.Substring(2) } : new AttributeValue { S = stored.Substring(2) };
    [Theory]
    [MemberData(nameof(Keys))]
    public void GetPartitionKey_ReturnsTheCanonicalKeyText_OfTheStoredKey(string entity, string type, string args, string stored, string expected)
    {
        _ = type;
        _ = args;
        GetPartitionKey(entity, new Dictionary<string, AttributeValue> { ["pk"] = Stored(stored) }).Should().Be(expected);
    }
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void GetPartitionKey_DoesNotDependOnTheCurrentCulture(string culture)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            foreach (var row in Keys)
            {
                GetPartitionKey((string)row[0], new Dictionary<string, AttributeValue> { ["pk"] = Stored((string)row[3]) })
                    .Should().Be((string)row[4], $"{row[0]} under {culture}");
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
    [Fact]
    public void DifferentKeys_GiveDifferentText_SoTheyFormDifferentGroups()
    {
        var one = GetPartitionKey("IntKey", new() { ["pk"] = new() { N = "1" } });
        var two = GetPartitionKey("IntKey", new() { ["pk"] = new() { N = "2" } });
        one.Should().NotBe(two).And.NotBeEmpty();
    }
    [Fact]
    public void StringKeys_KeepTheStoredText_WithPrefixAndComputed()
    {
        GetPartitionKey("PrefixedKey", new() { ["pk"] = new() { S = "ORDER#123" } }).Should().Be("ORDER#123");
        GetPartitionKey("ComputedKey", new() { ["pk"] = new() { S = "TENANT#acme#USER#7" } }).Should().Be("TENANT#acme#USER#7");
    }
    [Fact]
    public void MissingKeyAttribute_ReturnsAnEmptyString()
    {
        GetPartitionKey("IntKey", new Dictionary<string, AttributeValue>()).Should().BeEmpty();
        GetPartitionKey("StringKey", new Dictionary<string, AttributeValue>()).Should().BeEmpty();
    }
    [Fact]
    public void Projection_DelegatesToTheEntity()
    {
        // The projection classes call the entity method, so a projection of an int-keyed entity has the same result
        var ns = NextNamespace("PkTextProj");
        var source = $@"
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    [DynamoDbTable(""items"")]
    public partial class Item
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public int Pk {{ get; set; }}
        [DynamoDbAttribute(""name"")] public string Name {{ get; set; }} = """";
    }}
    [DynamoDbProjection(typeof(Item))]
    public partial class ItemView {{ public int Pk {{ get; set; }} public string Name {{ get; set; }} = """"; }}
}}";
        var result = DynamicCompilationHelper.CompileAndLoad(source, DynamicCompilationHelper.GetFluentDynamoDbReferences(), new DynamoDbSourceGenerator());
        var view = result.Assembly.GetType($"{ns}.ItemView", throwOnError: true)!;
        var method = view.GetMethod("GetPartitionKey", BindingFlags.Public | BindingFlags.Static, new[] { typeof(Dictionary<string, AttributeValue>) })!;
        method.Invoke(null, new object[] { new Dictionary<string, AttributeValue> { ["pk"] = new() { N = "42" } } }).Should().Be("42");
    }
}
