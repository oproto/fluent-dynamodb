using AwesomeAssertions;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.Models;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// <c>PropertyMappingEmitter.ReadAttributeNames</c> names every stored attribute the read emitters touch.
/// </summary>
[Trait("Category", "Unit")]
public class PropertyMappingEmitterReadAttributeNamesTests
{
    [Fact]
    public void StoredProperty_ReadsItsAttributeName()
    {
        var property = new PropertyModel { PropertyName = "Status", PropertyType = "string", AttributeName = "status" };

        PropertyMappingEmitter.ReadAttributeNames(property).Should().Equal("status");
    }

    [Fact]
    public void ExtractedProperty_ReadsNothing()
    {
        var property = new PropertyModel
        {
            PropertyName = "Year",
            PropertyType = "int",
            ExtractedKey = new ExtractedKeyModel { SourceProperty = "Pk", Index = 0 }
        };

        PropertyMappingEmitter.ReadAttributeNames(property).Should().BeEmpty();
    }

    [Theory]
    [InlineData("GeoLocation")]
    [InlineData("GeoLocation?")]
    [InlineData("Oproto.FluentDynamoDb.Geospatial.GeoLocation")]
    public void GeoLocationWithCoordinateStorage_ReadsTheCoordinateAttributesToo(string propertyType)
    {
        var property = new PropertyModel
        {
            PropertyName = "Location",
            PropertyType = propertyType,
            AttributeName = "geohash",
            LatitudeAttributeName = "lat",
            LongitudeAttributeName = "lon"
        };

        PropertyMappingEmitter.ReadAttributeNames(property).Should().Equal("geohash", "lat", "lon");
    }

    [Fact]
    public void GeoLocationWithoutCoordinateStorage_ReadsOnlyTheSpatialIndexAttribute()
    {
        var property = new PropertyModel { PropertyName = "Location", PropertyType = "GeoLocation", AttributeName = "geohash" };

        PropertyMappingEmitter.ReadAttributeNames(property).Should().Equal("geohash");
    }

    [Fact]
    public void NestedMap_ReadsTheWholeMapAttributeOnly()
    {
        var property = new PropertyModel { PropertyName = "Address", PropertyType = "Address", AttributeName = "address" };

        PropertyMappingEmitter.ReadAttributeNames(property).Should().Equal("address");
    }
}
