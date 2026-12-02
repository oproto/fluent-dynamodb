using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Projection mapper behavior that does not depend on a property type: the sync stub of an I/O projection,
/// the order of the discriminator and required-attribute checks, and invariant I1 (the attribute names a
/// projection requests are the keys its mapper reads).
/// </summary>
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class ProjectionSharedEmitterIoAndDiscriminatorTests
{
    private const string PayloadType = "    public class Payload { public string Text { get; set; } = \"\"; }";

    private static string IoSource(string ns, string ioProperty, string extraProjectionProperty)
    {
        return $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
namespace {ns}
{{
{PayloadType}
    [DynamoDbTable(""io"")]
    public partial class Item
    {{
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [DynamoDbAttribute(""name"")] public string Name {{ get; set; }} = """";
{ioProperty}
    }}
    [DynamoDbProjection(typeof(Item))]
    public partial class ItemView
    {{
        [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = """";
        [DynamoDbAttribute(""name"")] public string Name {{ get; set; }} = """";
{extraProjectionProperty}
    }}
}}";
    }

    public static IEnumerable<object[]> IoProperties()
    {
        yield return new object[]
        {
            "blob storage",
            "        [BlobStorage][DynamoDbAttribute(\"thumb\")] public BlobData<byte[]>? Thumb { get; set; }",
            "        [DynamoDbAttribute(\"thumb\")] public BlobData<byte[]>? Thumb { get; set; }",
            true, false
        };
        yield return new object[]
        {
            "json blob stored as a blob",
            "        [BlobStorage][JsonBlob][DynamoDbAttribute(\"body\")] public BlobData<Payload>? Body { get; set; }",
            "        [DynamoDbAttribute(\"body\")] public BlobData<Payload>? Body { get; set; }",
            true, true
        };
        yield return new object[]
        {
            "encrypted",
            "        [Encrypted][DynamoDbAttribute(\"secret\")] public string? Secret { get; set; }",
            "        [DynamoDbAttribute(\"secret\")] public string? Secret { get; set; }",
            false, false
        };
    }

    [Theory]
    [MemberData(nameof(IoProperties))]
    public void IoProjection_CompilesAndTheSyncMapperThrowsNotSupportedExceptionNamingTheAsyncMapper(
        string kind, string entityProperty, string projectionProperty, bool needsS3, bool needsJson)
    {
        var ns = NextNamespace("Io");
        var source = IoSource(ns, entityProperty, projectionProperty);
        var sample = CompileIo(source, ns, needsS3, needsJson);
        var item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p1" } };

        var act = () => sample.ReadProjection(item);

        var message = act.Should().Throw<NotSupportedException>($"{kind} needs the async mapper").Which.Message;
        message.Should().Contain("FromDynamoDbAsync").And.Contain("ItemView");
    }

    [Theory]
    [MemberData(nameof(IoProperties))]
    public void IoProjection_ThePublicNonGenericMapperThrowsTheSameException(
        string kind, string entityProperty, string projectionProperty, bool needsS3, bool needsJson)
    {
        var ns = NextNamespace("Io");
        var sample = CompileIo(IoSource(ns, entityProperty, projectionProperty), ns, needsS3, needsJson);
        var map = sample.ProjectionType.GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m => m.Name == "FromDynamoDb" && !m.IsGenericMethod && m.GetParameters().Length == 2);

        var act = () => map.Invoke(null, new object?[] { new Dictionary<string, AttributeValue>(), null });

        act.Should().Throw<TargetInvocationException>($"{kind}").Which.InnerException.Should().BeOfType<NotSupportedException>();
    }

    [Theory]
    [MemberData(nameof(IoProperties))]
    public void Projection_WithoutTheIoProperty_MapsNormally(
        string kind, string entityProperty, string projectionProperty, bool needsS3, bool needsJson)
    {
        _ = projectionProperty;
        var ns = NextNamespace("Io");
        var sample = CompileIo(IoSource(ns, entityProperty, extraProjectionProperty: string.Empty), ns, needsS3, needsJson);
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "p1" },
            ["name"] = new() { S = "plain" }
        };

        var projection = sample.ReadProjection(item);

        Get(projection, "Name").Should().Be("plain", $"a projection that leaves out the {kind} property needs no async mapper");
    }

    private static CompiledSample CompileIo(string source, string ns, bool needsS3, bool needsJson) =>
        CompileTypes(source, $"{ns}.Item", $"{ns}.ItemView", withSystemTextJson: needsJson, withS3: needsS3);

    private const string DiscriminatedSource = @"
using Oproto.FluentDynamoDb.Attributes;
namespace Shop
{
    [DynamoDbTable(""shop"", DiscriminatorProperty = ""entity_type"", DiscriminatorValue = ""ORDER"")]
    public partial class Item
    {
        [PartitionKey][DynamoDbAttribute(""pk"")] public string Pk { get; set; } = """";
        [DynamoDbAttribute(""total"")] public int Total { get; set; }
    }
    [DynamoDbProjection(typeof(Item))]
    public partial class ItemView
    {
        [DynamoDbAttribute(""total"")] public int Total { get; set; }
    }
}";

    [Fact]
    public void DiscriminatedProjection_MismatchingItem_ReportsTheDiscriminatorBeforeAMissingRequiredAttribute()
    {
        var sample = CompileTypes(DiscriminatedSource.Replace("Shop", "ShopA"), "ShopA.Item", "ShopA.ItemView");
        // "total" (a non-nullable int) is absent too, but the item is a CUSTOMER and not an ORDER.
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "p1" },
            ["entity_type"] = new() { S = "CUSTOMER" }
        };

        var act = () => sample.ReadProjection(item);

        var error = act.Should().Throw<DynamoDbMappingException>().Which;
        Chain(error).Should().Contain(e => e is DiscriminatorMismatchException);
        Chain(error).Should().NotContain(e => e.Message.Contains("'total'"), "the required-attribute check runs after the discriminator check");
    }

    [Fact]
    public void DiscriminatedProjection_MatchingItemWithoutRequiredValue_ReportsTheMissingAttribute()
    {
        var sample = CompileTypes(DiscriminatedSource.Replace("Shop", "ShopB"), "ShopB.Item", "ShopB.ItemView");
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "p1" },
            ["entity_type"] = new() { S = "ORDER" }
        };

        var act = () => sample.ReadProjection(item);

        act.Should().Throw<DynamoDbMappingException>().Which.Message.Should().Contain("total");
    }

    [Fact]
    public void GeoLocationWithCoordinateStorage_RequestedNamesEqualTheKeysTheMapperReads()
    {
        var location = new ProjectionPropertyModel
        {
            PropertyName = "Location",
            AttributeName = "loc_hash",
            PropertyType = "GeoLocation",
            SourceProperty = new PropertyModel
            {
                PropertyName = "Location",
                AttributeName = "loc_hash",
                PropertyType = "GeoLocation",
                SpatialIndexType = "GeoHash",
                GeoHashPrecision = 7,
                LatitudeAttributeName = "loc_lat",
                LongitudeAttributeName = "loc_lon"
            }
        };
        var projection = ProjectionModelFactory.Create(
            "PlaceView",
            "Place",
            new[] { ProjectionModelFactory.Property("Name", "name"), location },
            sourceHasGeospatialPackage: true);

        var generated = ProjectionExpressionGenerator.GenerateFromDynamoDbMethod(projection);
        var requested = ExpressionNames(ProjectionExpressionGenerator.GenerateProjectionExpression(projection));
        var read = AttributeNamesReadBy(generated);

        requested.Should().BeEquivalentTo(new[] { "name", "loc_hash", "loc_lat", "loc_lon" });
        read.Should().BeEquivalentTo(requested, "invariant I1: the request asks for exactly the keys the mapper reads");
    }

    private static IEnumerable<Exception> Chain(Exception exception)
    {
        for (var e = exception; e != null; e = e.InnerException)
            yield return e;
    }
}
