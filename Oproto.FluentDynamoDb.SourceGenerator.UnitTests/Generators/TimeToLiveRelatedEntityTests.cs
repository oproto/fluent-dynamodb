using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issue #348: an entity with a <c>[TimeToLive]</c> property and a <c>[RelatedEntity]</c> collection generated a
/// multi-item mapper that read the TTL attribute from <c>item</c>, a variable that does not exist there (the item of the
/// entity is <c>primaryItem</c>): <c>CS0103</c>. The shared property mapping took the name of the item variable and
/// ignored it for a TTL property and for a GeoLocation property.
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2060:MakeGenericMethod", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class TimeToLiveRelatedEntityTests
{
    private static string Source(string ns, string ttlType, string relatedAttribute, string extras = "") => $@"
#nullable enable
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    [DynamoDbTable(""inv"", IsDefault = true)]
    public partial class Inv
    {{
        [PartitionKey(Prefix = ""C"")] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey(Prefix = ""I"")] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
        [TimeToLive] [DynamoDbAttribute(""ttl"")] public {ttlType} Expires {{ get; set; }}
        {extras}
        {relatedAttribute} public List<Line> Lines {{ get; set; }} = new();
    }}
    [DynamoDbTable(""inv"")]
    public partial class Line
    {{
        [PartitionKey(Prefix = ""C"")] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [SortKey(Prefix = ""L"")] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = """";
    }}
}}";
    public static TheoryData<string, string, string, string> Shapes => new()
    {
        { "bare RelatedEntity, DateTime?", "DateTime?", "[RelatedEntity]", "" },
        { "explicit pattern, DateTime?", "DateTime?", "[RelatedEntity(\"L#*\", EntityType = typeof(Line))]", "" },
        { "bare RelatedEntity, DateTimeOffset?", "DateTimeOffset?", "[RelatedEntity]", "" },
        { "bare RelatedEntity, DateTime", "DateTime", "[RelatedEntity]", "" },
        // [Encrypted] makes the mapper asynchronous: the async multi-item path reads the primary item too
        { "async mapper ([Encrypted])", "DateTime?", "[RelatedEntity]", "[Encrypted] [DynamoDbAttribute(\"secret\")] public string Secret { get; set; } = \"\";" },
    };
    [Theory]
    [MemberData(nameof(Shapes))]
    public void TimeToLiveWithRelatedEntity_GeneratesCompilableCode(string shape, string ttlType, string related, string extras)
    {
        var (generated, diagnostics) = Generate(Source(NextNamespace("Ttl348"), ttlType, related, extras));
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).Should().BeEmpty($"{shape} compiles");
        generated.Should().Contain(g => g.Contains("class Inv"));
    }
    [Fact]
    public void TimeToLiveWithRelatedEntity_ReadsTheTtlFromThePrimaryItem_InTheMultiItemMapper()
    {
        var ns = NextNamespace("Ttl348Run");
        var result = DynamicCompilationHelper.CompileAndLoad(
            Source(ns, "DateTime?", "[RelatedEntity(\"L#*\", EntityType = typeof(Line))]"),
            DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new DynamoDbSourceGenerator());
        var type = result.Assembly.GetType($"{ns}.Inv", throwOnError: true)!;
        var items = new List<Dictionary<string, AttributeValue>>
        {
            new() { ["pk"] = new() { S = "C#1" }, ["sk"] = new() { S = "I#1" }, ["ttl"] = new() { N = "1735689600" } },
            new() { ["pk"] = new() { S = "C#1" }, ["sk"] = new() { S = "L#1" } },
        };
        var method = type.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDb" && m.IsGenericMethod
                && m.GetParameters()[0].ParameterType == typeof(IList<Dictionary<string, AttributeValue>>))
            .MakeGenericMethod(type);
        var entity = method.Invoke(null, new object?[] { items, null })!;
        Get(entity, "Expires").Should().Be(new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        ((System.Collections.ICollection)Get(entity, "Lines")!).Count.Should().Be(1);
        Get(entity, "Sk").Should().Be("I#1");
    }
    [Theory]
    [InlineData("primaryItem")]
    [InlineData("anyOtherItem")]
    public void SharedPropertyMapping_ReadsTtlAndGeoLocationFromTheNamedItemVariable(string itemVariable)
    {
        var ttl = new PropertyModel
        {
            PropertyName = "Expires", AttributeName = "ttl", PropertyType = "System.DateTime?", IsNullable = true,
            ComplexType = new ComplexTypeInfo { PropertyName = "Expires", IsTtl = true }
        };
        var geo = new PropertyModel
        {
            PropertyName = "Location", AttributeName = "loc", PropertyType = "Oproto.FluentDynamoDb.Geospatial.GeoLocation"
        };
        var geoWithCoordinates = new PropertyModel
        {
            PropertyName = "Home", AttributeName = "home", PropertyType = "Oproto.FluentDynamoDb.Geospatial.GeoLocation",
            LatitudeAttributeName = "home_lat", LongitudeAttributeName = "home_lon"
        };
        var target = new MappingTarget("Holder", hasGeospatialPackage: true,
            new[] { ttl, geo, geoWithCoordinates }, Array.Empty<IndexModel>());
        foreach (var property in new[] { ttl, geo, geoWithCoordinates })
        {
            var sb = new System.Text.StringBuilder();
            PropertyMappingEmitter.GeneratePropertyDeserializationShared(sb, property, target, itemVariable, "            ");
            var text = sb.ToString();
            text.Should().Contain($"{itemVariable}.TryGetValue(", property.PropertyName);
            text.Should().NotMatchRegex(@"(?<![\w.])item\.TryGetValue", $"{property.PropertyName} must not read a variable named item");
        }
    }
}
