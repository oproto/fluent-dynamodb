using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Oproto.FluentDynamoDb.Metadata;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issue #354: the attribute type that table creation and the entity metadata declare for a key
/// (<c>PartitionKeyAttributeType</c>, <c>SortKeyAttributeType</c> of the entity and of every index) must be the type
/// that the mapper writes. An <c>sbyte</c> is a number (N).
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
    [InlineData("string", "S")]
    [InlineData("Guid", "S")]
    [InlineData("DateTime", "S")]
    [InlineData("DateOnly", "S")]
    [InlineData("TimeOnly", "S")]
    [InlineData("DateTimeOffset", "S")]
    [InlineData("char", "S")]
    [InlineData("TimeSpan", "N")]
    [InlineData("byte[]", "B")]
    [InlineData("Color", "S")]
    public void OtherTypes_KeepTheirAttributeType(string type, string expected)
    {
        PropertyMappingEmitter.GetDynamoDbAttributeType(type).Should().Be(expected);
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
}
