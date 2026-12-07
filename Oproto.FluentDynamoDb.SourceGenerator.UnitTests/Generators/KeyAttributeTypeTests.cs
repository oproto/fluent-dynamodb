using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issues #354 and #355: the attribute type that table creation and the entity metadata declare for a key
/// (<c>PartitionKeyAttributeType</c>, <c>SortKeyAttributeType</c> of the entity, of its projections, of a keys-only
/// record and of every index) must be the type that the mapper writes. An <c>sbyte</c> is a number (N), and a number
/// with a <c>Format</c> is written as text (S).
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class KeyAttributeTypeTests
{
    public static TheoryData<string> NumberTypes => new()
    {
        "int", "long", "short", "byte", "sbyte", "uint", "ulong", "ushort", "double", "float", "decimal",
        "System.Int32", "System.Int64", "System.Int16", "System.Byte", "System.SByte", "System.UInt32",
        "System.UInt64", "System.UInt16", "System.Double", "System.Single", "System.Decimal",
        "sbyte?", "System.SByte?", "int?",
    };
    [Theory]
    [MemberData(nameof(NumberTypes))]
    public void NumberType_WithoutAFormat_IsN(string type)
    {
        PropertyMappingEmitter.GetDynamoDbAttributeType(type).Should().Be("N");
        PropertyMappingEmitter.GetDynamoDbAttributeType(type, null).Should().Be("N");
        PropertyMappingEmitter.GetDynamoDbAttributeType(type, "").Should().Be("N");
    }
    [Theory]
    [MemberData(nameof(NumberTypes))]
    public void NumberType_WithAFormat_IsS_BecauseTheMapperWritesText(string type)
    {
        PropertyMappingEmitter.GetDynamoDbAttributeType(type, "D5").Should().Be("S");
    }
    [Fact]
    public void EveryTypeThatTheMapperWritesAsNumber_IsN()
    {
        // The list of the number types lives in ScalarConversionEmitter.IsNumber; a type missing here would be S
        foreach (var type in new[] { "int", "System.Int32", "long", "System.Int64", "double", "System.Double", "float", "System.Single",
                     "decimal", "System.Decimal", "ulong", "System.UInt64", "uint", "System.UInt32", "ushort", "System.UInt16",
                     "byte", "System.Byte", "sbyte", "System.SByte", "short", "System.Int16" })
        {
            ScalarConversionEmitter.IsNumber(type).Should().BeTrue(type);
            PropertyMappingEmitter.GetDynamoDbAttributeType(type).Should().Be("N", type);
        }
    }
    [Theory]
    [InlineData("string", null, "S")]
    [InlineData("string", "X", "S")]
    [InlineData("Guid", null, "S")]
    [InlineData("DateTime", null, "S")]
    [InlineData("DateTime", "yyyy-MM-dd", "S")]
    [InlineData("DateOnly", "yyyy", "S")]
    [InlineData("TimeOnly", "HH", "S")]
    [InlineData("DateTimeOffset", "o", "S")]
    [InlineData("char", null, "S")]
    [InlineData("TimeSpan", null, "N")]
    [InlineData("byte[]", null, "B")]
    [InlineData("Color", null, "S")]
    [InlineData("Color", "D", "S")]
    public void OtherTypes_KeepTheirAttributeType(string type, string? format, string expected)
    {
        PropertyMappingEmitter.GetDynamoDbAttributeType(type, format).Should().Be(expected);
    }
    private static string Source(string ns) => $@"
#nullable enable
using System;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Metadata;
namespace {ns}
{{
    [DynamoDbTable(""sbyte_keys"")]
    public partial class SbyteKeys
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public sbyte Pk {{ get; set; }}
        [SortKey] [DynamoDbAttribute(""sk"")] public sbyte Sk {{ get; set; }}
        [GsiPartitionKey(""sbyte-index"", Name = ""SbyteIndex"")] [DynamoDbAttribute(""k"")] public sbyte K {{ get; set; }}
        [GsiSortKey(""sbyte-index"")] [DynamoDbAttribute(""k2"")] public sbyte K2 {{ get; set; }}
    }}
    [DynamoDbTable(""formatted_keys"")]
    public partial class FormattedKeys
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"", Format = ""D5"")] public int Pk {{ get; set; }}
        [SortKey] [DynamoDbAttribute(""sk"", Format = ""D8"")] public long Sk {{ get; set; }}
        [GsiPartitionKey(""fint-index"", Name = ""FintIndex"")] [DynamoDbAttribute(""k"", Format = ""D5"")] public int K {{ get; set; }}
        [GsiSortKey(""fint-index"")] [DynamoDbAttribute(""k2"", Format = ""F2"")] public decimal K2 {{ get; set; }}
        [GsiPartitionKey(""plain-index"", Name = ""PlainIndex"", ProjectionType = ProjectionType.KeysOnly)] [DynamoDbAttribute(""g"")] public int G {{ get; set; }}
    }}
    [DynamoDbProjection(typeof(FormattedKeys))]
    public partial class FormattedKeysView
    {{
        public int Pk {{ get; set; }}
        public long Sk {{ get; set; }}
    }}
}}";
    private static (Assembly Assembly, string Ns) Build()
    {
        var ns = NextNamespace("KeyType");
        var result = DynamicCompilationHelper.CompileAndLoad(Source(ns), DynamicCompilationHelper.GetFluentDynamoDbReferences(), new DynamoDbSourceGenerator());
        return (result.Assembly, ns);
    }
    private static EntityMetadata MetadataOf(Assembly assembly, string typeName)
    {
        var type = assembly.GetType(typeName, throwOnError: true)!;
        var method = type.GetMethod("GetEntityMetadata", BindingFlags.Public | BindingFlags.Static)!;
        return (EntityMetadata)method.Invoke(null, null)!;
    }
    [Fact]
    public void SbyteKeys_AreN_InTheEntityMetadata_AndInTheIndexMetadata()
    {
        var (assembly, ns) = Build();
        var metadata = MetadataOf(assembly, $"{ns}.SbyteKeys");
        metadata.PartitionKeyAttributeType.Should().Be("N");
        metadata.SortKeyAttributeType.Should().Be("N");
        var index = metadata.Indexes.Single(i => i.IndexName == "sbyte-index");
        index.PartitionKeyAttributeType.Should().Be("N");
        index.SortKeyAttributeType.Should().Be("N");
    }
    [Fact]
    public void FormattedNumberKeys_AreS_InTheEntityMetadata_AndInTheIndexMetadata()
    {
        var (assembly, ns) = Build();
        var metadata = MetadataOf(assembly, $"{ns}.FormattedKeys");
        metadata.PartitionKeyAttributeType.Should().Be("S", "the mapper writes the int with Format D5 as text");
        metadata.SortKeyAttributeType.Should().Be("S", "the mapper writes the long with Format D8 as text");
        var formatted = metadata.Indexes.Single(i => i.IndexName == "fint-index");
        formatted.PartitionKeyAttributeType.Should().Be("S");
        formatted.SortKeyAttributeType.Should().Be("S");
        metadata.Indexes.Single(i => i.IndexName == "plain-index").PartitionKeyAttributeType.Should().Be("N", "an index key without a Format stays a number");
    }
    [Fact]
    public void FormattedNumberKeys_AreS_InTheProjectionMetadata_AndTheKeysOnlyRecord()
    {
        var (assembly, ns) = Build();
        MetadataOf(assembly, $"{ns}.FormattedKeysView").PartitionKeyAttributeType.Should().Be("S");
        MetadataOf(assembly, $"{ns}.FormattedKeysView").SortKeyAttributeType.Should().Be("S");
        var record = assembly.GetTypes().Single(t => t.Name == "PlainIndexKeysProjection");
        var recordMetadata = (EntityMetadata)record.GetMethod("GetEntityMetadata", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;
        recordMetadata.PartitionKeyAttributeType.Should().Be("S", "the table keys of the entity have a Format");
        recordMetadata.SortKeyAttributeType.Should().Be("S");
    }
}
