using System.Globalization;

namespace Oproto.FluentDynamoDb.Geospatial.UnitTests;

/// <summary>
/// Issue #395: <see cref="GeoLocation.ToString"/> and <see cref="GeoBoundingBox.ToString"/> write the coordinates with the
/// invariant culture, so "latitude,longitude" can be split at the comma under every culture.
/// </summary>
public class GeoLocationCultureTests
{
    public static IEnumerable<object[]> Cultures() =>
        new[] { "en-US", "de-DE", "sv-SE", "fr-FR" }.Select(c => new object[] { c });

    private static void WithCulture(string name, Action action)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void GeoLocationToString_IsInvariantUnderEveryCulture(string culture)
    {
        WithCulture(culture, () =>
        {
            new GeoLocation(37.7749, -122.4194).ToString().Should().Be("37.7749,-122.4194");
            new GeoLocation(-33.8688, 151.2093).ToString().Should().Be("-33.8688,151.2093");
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void GeoBoundingBoxToString_IsInvariantUnderEveryCulture(string culture)
    {
        WithCulture(culture, () =>
        {
            var box = new GeoBoundingBox(new GeoLocation(37.7, -122.5), new GeoLocation(37.9, -122.3));

            box.ToString().Should().Be("SW: 37.7,-122.5, NE: 37.9,-122.3");
        });
    }
}
