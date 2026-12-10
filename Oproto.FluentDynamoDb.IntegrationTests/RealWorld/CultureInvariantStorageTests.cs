using System.Globalization;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Geospatial;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// Issue #395: the generated mappers write and read decimal list elements, number sets and geospatial coordinates with the
/// invariant culture, and the stored geohash, S2 token and H3 index text does not depend on the current culture.
/// These tests need no DynamoDB: they check the <c>AttributeValue</c> text that the mapper produces and reads.
/// sv-SE is in the list because its negative sign is U+2212, not the hyphen-minus.
/// </summary>
[Trait("Category", "Culture")]
public class CultureInvariantStorageTests
{
    public static IEnumerable<object[]> Cultures() =>
        new[] { "en-US", "de-DE", "sv-SE", "fr-FR" }.Select(c => new object[] { c });

    private static T WithCulture<T>(string name, Func<T> action)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            return action();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void DecimalListAndIntSet_AreInvariantTextAndRoundTrip(string culture)
    {
        WithCulture(culture, () =>
        {
            var entity = new ComplexEntity
            {
                Id = "c1",
                Type = "product",
                Prices = new List<decimal> { 9.99m, -1234567.891m },
                CategoryIds = new HashSet<int> { -5, 1234567 }
            };

            var item = ComplexEntity.ToDynamoDb(entity);

            item["prices"].L.Select(v => v.N).Should().Equal("9.99", "-1234567.891");
            item["category_ids"].NS.Should().BeEquivalentTo(new[] { "-5", "1234567" });

            var loaded = ComplexEntity.FromDynamoDb<ComplexEntity>(item);
            loaded.Prices.Should().Equal(9.99m, -1234567.891m);
            loaded.CategoryIds.Should().BeEquivalentTo(new[] { -5, 1234567 });
            return 0;
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void DecimalList_ReadsInvariantTextWrittenByAnotherProcess(string culture)
    {
        WithCulture(culture, () =>
        {
            var item = new Dictionary<string, AttributeValue>
            {
                ["pk"] = new() { S = "c2" },
                ["sk"] = new() { S = "product" },
                ["prices"] = new() { L = new List<AttributeValue> { new() { N = "10.5" }, new() { N = "-20.75" } } }
            };

            var loaded = ComplexEntity.FromDynamoDb<ComplexEntity>(item);

            loaded.Prices.Should().Equal(10.5m, -20.75m);
            return 0;
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void S2Coordinates_AreInvariantTextAndRoundTrip(string culture)
    {
        var baseline = WithCulture("en-US", () => S2StoreWithCoordsEntity.ToDynamoDb(CreateS2Store()));

        WithCulture(culture, () =>
        {
            var item = S2StoreWithCoordsEntity.ToDynamoDb(CreateS2Store());

            item["location_lat"].N.Should().Be("-33.8688123456");
            item["location_lon"].N.Should().Be("151.2093987654");
            item["location"].S.Should().Be(baseline["location"].S, "the S2 token is hex text");

            var loaded = S2StoreWithCoordsEntity.FromDynamoDb<S2StoreWithCoordsEntity>(item);
            loaded.Location.Latitude.Should().Be(-33.8688123456);
            loaded.Location.Longitude.Should().Be(151.2093987654);
            return 0;
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void H3Coordinates_AreInvariantTextAndRoundTrip(string culture)
    {
        var baseline = WithCulture("en-US", () => H3StoreWithCoordsEntity.ToDynamoDb(CreateH3Store()));

        WithCulture(culture, () =>
        {
            var item = H3StoreWithCoordsEntity.ToDynamoDb(CreateH3Store());

            item["location_lat"].N.Should().Be("-33.8688123456");
            item["location_lon"].N.Should().Be("151.2093987654");
            item["location"].S.Should().Be(baseline["location"].S, "the H3 index is hex text");

            var loaded = H3StoreWithCoordsEntity.FromDynamoDb<H3StoreWithCoordsEntity>(item);
            loaded.Location.Latitude.Should().Be(-33.8688123456);
            loaded.Location.Longitude.Should().Be(151.2093987654);
            return 0;
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void GeoHashSortKey_IsTheSameTextUnderEveryCulture(string culture)
    {
        var baseline = WithCulture("en-US", () => GeoHashStoreEntity.ToDynamoDb(CreateGeoHashStore()));

        WithCulture(culture, () =>
        {
            var item = GeoHashStoreEntity.ToDynamoDb(CreateGeoHashStore());

            item["sk"].S.Should().Be(baseline["sk"].S);
            item["sk"].S.Should().MatchRegex("^[0-9b-hjkmnp-z]{7}$", "a geohash is base 32 text");
            return 0;
        });
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public void GeoLocationCoordinatesRead_ReadsInvariantTextWrittenByAnotherProcess(string culture)
    {
        WithCulture(culture, () =>
        {
            var item = S2StoreWithCoordsEntity.ToDynamoDb(CreateS2Store());
            item["location_lat"] = new AttributeValue { N = "37.7749123456" };
            item["location_lon"] = new AttributeValue { N = "-122.4194987654" };

            var loaded = S2StoreWithCoordsEntity.FromDynamoDb<S2StoreWithCoordsEntity>(item);

            loaded.Location.Latitude.Should().Be(37.7749123456);
            loaded.Location.Longitude.Should().Be(-122.4194987654);
            return 0;
        });
    }

    private static S2StoreWithCoordsEntity CreateS2Store() => new()
    {
        StoreId = "s1",
        Region = "apac",
        Name = "Sydney",
        Location = new GeoLocation(-33.8688123456, 151.2093987654)
    };

    private static H3StoreWithCoordsEntity CreateH3Store() => new()
    {
        StoreId = "h1",
        Region = "apac",
        Name = "Sydney",
        Location = new GeoLocation(-33.8688123456, 151.2093987654)
    };

    private static GeoHashStoreEntity CreateGeoHashStore() => new()
    {
        Region = "apac",
        StoreId = "g1",
        Name = "Sydney",
        Location = new GeoLocation(-33.8688123456, 151.2093987654)
    };
}
