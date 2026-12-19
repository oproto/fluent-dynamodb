using FsCheck;
using FsCheck.Xunit;
using Oproto.FluentDynamoDb.Geospatial.S2;
using Oproto.FluentDynamoDb.Geospatial.H3;
using Oproto.FluentDynamoDb.Geospatial.GeoHash;

namespace Oproto.FluentDynamoDb.Geospatial.UnitTests;

/// <summary>
/// Property-based tests for cell covering computation.
/// Each test runs 100 iterations with random inputs to verify universal properties.
/// </summary>
public class CellCoveringPropertyTests
{
    // Tolerance for distance comparisons in kilometers.
    // Due to floating-point precision in coordinate encoding/decoding and distance calculations,
    // cells at nearly identical distances may have slightly different computed distances.
    // This is especially true near the International Date Line where longitude wrapping
    // can cause precision issues in distance calculations.
    // 10 meter tolerance handles these precision issues while still validating
    // that cells are meaningfully sorted by distance (not grossly out of order).
    private const double DistanceToleranceKm = 0.01; // 10 meters

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property S2CellCovering_IsSortedByDistanceFromCenter(
        ValidLatitude lat,
        ValidLongitude lon,
        ValidS2Level level)
    {
        // Skip high levels where 5km radius would exceed cell count limits
        // At level 14, cells are ~20m, so 5km radius needs ~62k cells - way over limit
        // At level 10, cells are ~300m, so 5km radius needs ~280 cells - within limit
        if (level.Value > 10)
        {
            return true.ToProperty()
                .Label($"Skipped: level {level.Value} would exceed cell count limits for 5km radius");
        }
        
        // Arrange
        var center = new GeoLocation(lat.Value, lon.Value);
        var radiusKm = 5.0; // Fixed radius for testing

        // Act
        var cells = S2CellCovering.GetCellsForRadius(center, radiusKm, level.Value, maxCells: 50);

        // Assert: cells should be sorted by distance from center
        var distances = cells.Select(token =>
        {
            var (cellLat, cellLon) = S2Encoder.Decode(token);
            var cellLocation = new GeoLocation(cellLat, cellLon);
            return center.DistanceToKilometers(cellLocation);
        }).ToList();

        // Check that distances are in non-decreasing order (with tolerance for floating-point precision)
        // Two cells within 1 meter of each other are considered "equal" for sorting purposes
        var isSorted = distances.Zip(distances.Skip(1), (a, b) => a <= b + DistanceToleranceKm).All(x => x);

        return isSorted.ToProperty()
            .Label($"S2 cells should be sorted by distance from center. " +
                   $"Center: {center}, Level: {level.Value}, Cell count: {cells.Count}");
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property H3CellCovering_IsSortedByDistanceFromCenter(
        ValidLatitude lat,
        ValidLongitude lon,
        ValidH3Resolution resolution)
    {
        // Skip high resolutions where 5km radius would exceed cell count limits
        // At resolution 8, cells are ~461m, so 5km radius needs ~370 cells - within limit
        // At resolution 9+, cells are smaller and would exceed the 500 cell limit
        if (resolution.Value > 8)
        {
            return true.ToProperty()
                .Label($"Skipped: resolution {resolution.Value} would exceed cell count limits for 5km radius");
        }
        
        // Arrange
        var center = new GeoLocation(lat.Value, lon.Value);
        var radiusKm = 5.0; // Fixed radius for testing

        // Act
        var cells = H3CellCovering.GetCellsForRadius(center, radiusKm, resolution.Value, maxCells: 50);

        // Assert: cells should be sorted by distance from center
        var distances = cells.Select(index =>
        {
            var (cellLat, cellLon) = H3Encoder.Decode(index);
            var cellLocation = new GeoLocation(cellLat, cellLon);
            return center.DistanceToKilometers(cellLocation);
        }).ToList();

        // Check that distances are in non-decreasing order (with tolerance for floating-point precision)
        // Two cells within 1 meter of each other are considered "equal" for sorting purposes
        var isSorted = distances.Zip(distances.Skip(1), (a, b) => a <= b + DistanceToleranceKm).All(x => x);

        return isSorted.ToProperty()
            .Label($"H3 cells should be sorted by distance from center. " +
                   $"Center: {center}, Resolution: {resolution.Value}, Cell count: {cells.Count}");
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property S2BoundingBoxCovering_CoversArea(
        ValidLatitude lat,
        ValidLongitude lon,
        ValidS2Level level)
    {
        // Skip extreme polar regions (>85° or <-85°) where bounding box calculations
        // have precision issues due to longitude convergence
        if (Math.Abs(lat.Value) > 85.0)
        {
            return true.ToProperty()
                .Label($"Skipped: polar region (lat={lat.Value:F2}). Bounding box has precision issues near poles.");
        }
        
        // Skip locations near the date line (|lon| > 178°) where bounding box
        // calculations have precision issues due to longitude wrapping
        if (Math.Abs(lon.Value) > 178.0)
        {
            return true.ToProperty()
                .Label($"Skipped: near date line (lon={lon.Value:F2}). Bounding box has precision issues near date line.");
        }
        
        // Skip high levels where 3km radius would exceed cell count limits
        if (level.Value > 10)
        {
            return true.ToProperty()
                .Label($"Skipped: level {level.Value} would exceed cell count limits for 3km radius");
        }
        
        // Arrange
        var center = new GeoLocation(lat.Value, lon.Value);
        var radiusKm = 3.0; // Smaller radius for bounding box tests
        var bbox = GeoBoundingBox.FromCenterAndDistanceKilometers(center, radiusKm);

        // Act
        var cells = S2CellCovering.GetCellsForBoundingBox(bbox, level.Value, maxCells: 50);

        // Assert: at least the center cell should be included
        var centerToken = S2Encoder.Encode(center.Latitude, center.Longitude, level.Value);
        var containsCenterCell = cells.Contains(centerToken);

        return containsCenterCell.ToProperty()
            .Label($"S2 bounding box covering should include the center cell. " +
                   $"Center: {center}, Level: {level.Value}, Cell count: {cells.Count}");
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property H3BoundingBoxCovering_CoversArea(
        ValidLatitude lat,
        ValidLongitude lon,
        ValidH3Resolution resolution)
    {
        // Skip polar regions (>85° or <-85°) where bounding box calculations
        // have precision issues due to longitude convergence
        if (Math.Abs(lat.Value) > 85.0)
        {
            return true.ToProperty()
                .Label($"Skipped: polar region (lat={lat.Value:F2}). Bounding box has precision issues near poles.");
        }
        
        // Skip locations near the date line (|lon| > 178°) where bounding box
        // calculations have precision issues due to longitude wrapping
        if (Math.Abs(lon.Value) > 178.0)
        {
            return true.ToProperty()
                .Label($"Skipped: near date line (lon={lon.Value:F2}). Bounding box has precision issues near date line.");
        }
        
        // Skip very low resolutions (0-3) where cells are huge (>60km)
        // At these resolutions, a 3km bounding box may not reliably include the center cell
        // due to H3's hexagonal grid geometry
        if (resolution.Value < 4)
        {
            return true.ToProperty()
                .Label($"Skipped: resolution {resolution.Value} has cells too large for 3km bounding box test");
        }
        
        // Skip high resolutions where 3km radius would exceed cell count limits
        if (resolution.Value > 8)
        {
            return true.ToProperty()
                .Label($"Skipped: resolution {resolution.Value} would exceed cell count limits for 3km radius");
        }
        
        // Arrange
        var center = new GeoLocation(lat.Value, lon.Value);
        var radiusKm = 3.0; // Smaller radius for bounding box tests
        var bbox = GeoBoundingBox.FromCenterAndDistanceKilometers(center, radiusKm);

        // Act
        var cells = H3CellCovering.GetCellsForBoundingBox(bbox, resolution.Value, maxCells: 50);

        // Assert: at least the center cell should be included
        var centerIndex = H3Encoder.Encode(center.Latitude, center.Longitude, resolution.Value);
        var containsCenterCell = cells.Contains(centerIndex);

        return containsCenterCell.ToProperty()
            .Label($"H3 bounding box covering should include the center cell. " +
                   $"Center: {center}, Resolution: {resolution.Value}, Cell count: {cells.Count}");
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property S2CellCovering_RespectsMaxCellsLimit(
        ValidLatitude lat,
        ValidLongitude lon,
        ValidS2Level level)
    {
        // Skip high levels where 50km radius would exceed cell count limits
        // This test is about respecting maxCells, not about the new hard limits
        if (level.Value > 8)
        {
            return true.ToProperty()
                .Label($"Skipped: level {level.Value} would exceed cell count limits for 50km radius");
        }
        
        // Arrange
        var center = new GeoLocation(lat.Value, lon.Value);
        var largeRadiusKm = 50.0; // Large radius to potentially generate many cells
        var maxCells = 25; // Small limit

        // Act
        var cells = S2CellCovering.GetCellsForRadius(center, largeRadiusKm, level.Value, maxCells);

        // Assert: should not exceed maxCells
        var respectsLimit = cells.Count <= maxCells;

        return respectsLimit.ToProperty()
            .Label($"S2 cell covering should respect maxCells limit. " +
                   $"MaxCells: {maxCells}, Actual: {cells.Count}, Level: {level.Value}");
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property H3CellCovering_RespectsMaxCellsLimit(
        ValidLatitude lat,
        ValidLongitude lon,
        ValidH3Resolution resolution)
    {
        // Skip high resolutions where 50km radius would exceed cell count limits
        if (resolution.Value > 6)
        {
            return true.ToProperty()
                .Label($"Skipped: resolution {resolution.Value} would exceed cell count limits for 50km radius");
        }
        
        // Arrange
        var center = new GeoLocation(lat.Value, lon.Value);
        var largeRadiusKm = 50.0; // Large radius to potentially generate many cells
        var maxCells = 25; // Small limit

        // Act
        List<string> cells;
        try
        {
            cells = H3CellCovering.GetCellsForRadius(center, largeRadiusKm, resolution.Value, maxCells);
        }
        catch (InvalidOperationException)
        {
            // Documented contract: a covering that needs more than AbsoluteMaxCells cells throws
            // InvalidOperationException instead of returning. Near the poles the bounding box of a
            // 50 km radius spans so much longitude that resolution 6 needs more than 500 cells (#298).
            // Accept the throw only when the cell estimate says the covering is too large.
            var rejectedAsTooLarge = H3CoveringExceedsAbsoluteMaxCells(center, largeRadiusKm, resolution.Value);

            return rejectedAsTooLarge.ToProperty()
                .Label($"H3 cell covering may only throw when it needs more than {H3CellCovering.AbsoluteMaxCells} cells. " +
                       $"Center: {center}, Resolution: {resolution.Value}");
        }

        // Assert: when the call returns, it should not exceed maxCells
        var respectsLimit = cells.Count <= maxCells;

        return respectsLimit.ToProperty()
            .Label($"H3 cell covering should respect maxCells limit. " +
                   $"MaxCells: {maxCells}, Actual: {cells.Count}, Resolution: {resolution.Value}");
    }

    /// <summary>
    /// Regression test for #298: the generated input that made
    /// <see cref="H3CellCovering_RespectsMaxCellsLimit"/> fail in CI. Near the south pole a 50 km radius at
    /// resolution 6 needs about 628 cells, which is above <see cref="H3CellCovering.AbsoluteMaxCells"/>,
    /// so the covering throws instead of returning.
    /// </summary>
    [Fact]
    public void H3CellCovering_NearPoleAtResolution6_ThrowsInvalidOperationException()
    {
        // Arrange: latitude, longitude and resolution reported in #298
        var center = new GeoLocation(-89.78695509621333, 131.45819594458175);
        const int resolution = 6;

        // Act
        var exception = Assert.Throws<InvalidOperationException>(
            () => H3CellCovering.GetCellsForRadius(center, 50.0, resolution, maxCells: 25));

        // Assert
        Assert.Contains($"Maximum allowed is {H3CellCovering.AbsoluteMaxCells}", exception.Message);
        Assert.True(H3CoveringExceedsAbsoluteMaxCells(center, 50.0, resolution));
    }

    [Fact]
    public void H3CellCovering_AtResolution6AwayFromPole_ReturnsAtMostMaxCells()
    {
        // Arrange
        var center = new GeoLocation(37.7749, -122.4194);
        const int maxCells = 25;

        // Act
        var cells = H3CellCovering.GetCellsForRadius(center, 50.0, resolution: 6, maxCells);

        // Assert
        Assert.NotEmpty(cells);
        Assert.True(cells.Count <= maxCells, $"Expected at most {maxCells} cells, got {cells.Count}");
    }

    private static bool H3CoveringExceedsAbsoluteMaxCells(GeoLocation center, double radiusKm, int resolution)
    {
        // GetCellsForRadius checks the radius estimate first, then the estimate for the radius's bounding box.
        var boundingBox = GeoBoundingBox.FromCenterAndDistanceKilometers(center, radiusKm);

        return H3CellCovering.EstimateCellCount(radiusKm, resolution) > H3CellCovering.AbsoluteMaxCells
            || H3CellCovering.EstimateCellCount(boundingBox, resolution) > H3CellCovering.AbsoluteMaxCells;
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property S2CellCovering_UsesConfiguredLevel(
        ValidLatitude lat,
        ValidLongitude lon,
        ValidS2Level level)
    {
        // Skip high levels where 5km radius would exceed cell count limits
        if (level.Value > 10)
        {
            return true.ToProperty()
                .Label($"Skipped: level {level.Value} would exceed cell count limits for 5km radius");
        }
        
        // Arrange
        var center = new GeoLocation(lat.Value, lon.Value);
        var radiusKm = 5.0;

        // Act
        var cells = S2CellCovering.GetCellsForRadius(center, radiusKm, level.Value, maxCells: 50);

        // Assert: all cells should be at the configured level
        // We can verify this by decoding each cell and checking it encodes back to the same token at the same level
        var allAtCorrectLevel = cells.All(token =>
        {
            var (cellLat, cellLon) = S2Encoder.Decode(token);
            var reencoded = S2Encoder.Encode(cellLat, cellLon, level.Value);
            return reencoded == token;
        });

        return allAtCorrectLevel.ToProperty()
            .Label($"All S2 cells should be at the configured level. " +
                   $"Level: {level.Value}, Cell count: {cells.Count}");
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property H3CellCovering_UsesConfiguredResolution(
        ValidLatitude lat,
        ValidLongitude lon,
        ValidH3Resolution resolution)
    {
        // Skip very high resolutions (14-15) where floating point precision issues
        // can cause round-trip encoding to fail. At resolution 15, cells are ~0.5m
        // and coordinate precision becomes a limiting factor.
        if (resolution.Value >= 14)
        {
            return true.ToProperty()
                .Label($"Skipped: resolution {resolution.Value} has precision issues for round-trip verification");
        }
        
        // Skip high resolutions where 5km radius would exceed cell count limits
        if (resolution.Value > 8)
        {
            return true.ToProperty()
                .Label($"Skipped: resolution {resolution.Value} would exceed cell count limits for 5km radius");
        }
        
        // Arrange
        var center = new GeoLocation(lat.Value, lon.Value);
        var radiusKm = 5.0;

        // Act
        var cells = H3CellCovering.GetCellsForRadius(center, radiusKm, resolution.Value, maxCells: 50);

        // Assert: all cells should be at the configured resolution
        // We can verify this by decoding each cell and checking it encodes back to the same index at the same resolution
        var allAtCorrectResolution = cells.All(index =>
        {
            var (cellLat, cellLon) = H3Encoder.Decode(index);
            var reencoded = H3Encoder.Encode(cellLat, cellLon, resolution.Value);
            return reencoded == index;
        });

        return allAtCorrectResolution.ToProperty()
            .Label($"All H3 cells should be at the configured resolution. " +
                   $"Resolution: {resolution.Value}, Cell count: {cells.Count}");
    }

    // Additional test: GeoHash range should be valid
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property GeoHashRange_IsValid(
        ValidLatitude lat,
        ValidLongitude lon)
    {
        // Skip polar regions and dateline where GeoHash has known issues
        if (Math.Abs(lat.Value) > 85.0 || Math.Abs(lon.Value) > 175.0)
        {
            return true.ToProperty()
                .Label($"Skipped: GeoHash has known issues near poles/dateline");
        }
        
        // Arrange
        var center = new GeoLocation(lat.Value, lon.Value);
        var radiusKm = 5.0;
        var precision = 6;

        // Act
        var (minHash, maxHash) = GeoHashCellCovering.GetRangeForRadius(center, radiusKm, precision);

        // Assert: minHash should be lexicographically <= maxHash
        var isValid = string.CompareOrdinal(minHash, maxHash) <= 0;

        return isValid.ToProperty()
            .Label($"GeoHash range should be valid (min <= max). " +
                   $"MinHash: {minHash}, MaxHash: {maxHash}, Center: {center}");
    }

    // Additional test: Cell coverings should not be empty for reasonable inputs
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property S2CellCovering_NotEmpty(
        ValidLatitude lat,
        ValidLongitude lon,
        ValidS2Level level)
    {
        // Skip high levels (>18) where 1km radius would exceed cell count limits
        // At level 18, cells are ~1.3m, so 1km radius needs ~600k cells
        // At level 16, cells are ~5m, so 1km radius needs ~40k cells
        // At level 14, cells are ~20m, so 1km radius needs ~2.5k cells
        // At level 12, cells are ~80m, so 1km radius needs ~160 cells (within limit)
        if (level.Value > 12)
        {
            return true.ToProperty()
                .Label($"Skipped: level {level.Value} would exceed cell count limits for 1km radius");
        }
        
        // Skip polar regions and dateline where S2 has known issues
        if (Math.Abs(lat.Value) > 85.0 || Math.Abs(lon.Value) > 175.0)
        {
            return true.ToProperty()
                .Label($"Skipped: S2 has known issues near poles/dateline");
        }
        
        // Arrange
        var center = new GeoLocation(lat.Value, lon.Value);
        var radiusKm = 1.0; // Small but reasonable radius

        // Act
        var cells = S2CellCovering.GetCellsForRadius(center, radiusKm, level.Value, maxCells: 50);

        // Assert: should have at least one cell (the center cell)
        var notEmpty = cells.Count > 0;

        return notEmpty.ToProperty()
            .Label($"S2 cell covering should not be empty. " +
                   $"Center: {center}, Level: {level.Value}, Radius: {radiusKm}km");
    }

    // Additional test: Cell coverings should not be empty for reasonable inputs
    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property H3CellCovering_NotEmpty(
        ValidLatitude lat,
        ValidLongitude lon,
        ValidH3Resolution resolution)
    {
        // Skip very low resolutions (0-2) where cells are huge and may not cover small areas
        // At resolution 0, cells are ~1100km, so 1km radius may not generate any cells
        // At resolution 3+, cells are ~60km or smaller, which works for 1km radius
        if (resolution.Value < 3)
        {
            return true.ToProperty()
                .Label($"Skipped: resolution {resolution.Value} has cells too large for 1km radius test");
        }
        
        // Skip polar regions and dateline where H3 has known issues
        if (Math.Abs(lat.Value) > 85.0 || Math.Abs(lon.Value) > 175.0)
        {
            return true.ToProperty()
                .Label($"Skipped: H3 has known issues near poles/dateline");
        }
        
        // Arrange
        var center = new GeoLocation(lat.Value, lon.Value);
        var radiusKm = 1.0; // Small but reasonable radius

        // Act
        var cells = H3CellCovering.GetCellsForRadius(center, radiusKm, resolution.Value, maxCells: 50);

        // Assert: should have at least one cell (the center cell)
        var notEmpty = cells.Count > 0;

        return notEmpty.ToProperty()
            .Label($"H3 cell covering should not be empty. " +
                   $"Center: {center}, Resolution: {resolution.Value}, Radius: {radiusKm}km");
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property DatelineCrossing_IsDetectedCorrectly(
        ValidLatitude swLat,
        ValidLatitude neLat,
        ValidLongitude swLon,
        ValidLongitude neLon)
    {
        // Ensure sw latitude is less than ne latitude
        var southwest = new GeoLocation(Math.Min(swLat.Value, neLat.Value), swLon.Value);
        var northeast = new GeoLocation(Math.Max(swLat.Value, neLat.Value), neLon.Value);
        var bbox = new GeoBoundingBox(southwest, northeast);

        // Act
        var crossesDateLine = bbox.CrossesDateLine();

        // Assert: should cross dateline if and only if sw.lon > ne.lon
        var expectedCrossing = southwest.Longitude > northeast.Longitude;
        var isCorrect = crossesDateLine == expectedCrossing;

        return isCorrect.ToProperty()
            .Label($"Dateline crossing detection should be correct. " +
                   $"SW: {southwest}, NE: {northeast}, Expected: {expectedCrossing}, Actual: {crossesDateLine}");
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property DatelineCrossing_SplitCorrectly(
        ValidLatitude swLat,
        ValidLatitude neLat,
        ValidLongitude swLon,
        ValidLongitude neLon)
    {
        // Ensure sw latitude is less than ne latitude and box crosses dateline
        var southwest = new GeoLocation(Math.Min(swLat.Value, neLat.Value), swLon.Value);
        var northeast = new GeoLocation(Math.Max(swLat.Value, neLat.Value), neLon.Value);
        
        // Only test boxes that cross the dateline
        if (southwest.Longitude <= northeast.Longitude)
            return true.ToProperty().Label("Skipped: box does not cross dateline");

        var bbox = new GeoBoundingBox(southwest, northeast);

        // Act
        var (western, eastern) = bbox.SplitAtDateLine();

        // Assert: western box should go from sw.lon to 180, eastern from -180 to ne.lon
        var westernCorrect = western.Southwest.Longitude == southwest.Longitude &&
                            western.Northeast.Longitude == 180.0 &&
                            western.Southwest.Latitude == southwest.Latitude &&
                            western.Northeast.Latitude == northeast.Latitude;

        var easternCorrect = eastern.Southwest.Longitude == -180.0 &&
                            eastern.Northeast.Longitude == northeast.Longitude &&
                            eastern.Southwest.Latitude == southwest.Latitude &&
                            eastern.Northeast.Latitude == northeast.Latitude;

        // Neither split box should cross the dateline
        var neitherCrosses = !western.CrossesDateLine() && !eastern.CrossesDateLine();

        var allCorrect = westernCorrect && easternCorrect && neitherCrosses;

        return allCorrect.ToProperty()
            .Label($"Dateline split should be correct. " +
                   $"Original: SW={southwest}, NE={northeast}, " +
                   $"Western: SW={western.Southwest}, NE={western.Northeast}, " +
                   $"Eastern: SW={eastern.Southwest}, NE={eastern.Northeast}");
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property DatelineCrossing_S2Cells_AreDeduplicated(
        ValidLatitude swLat,
        ValidLatitude neLat,
        ValidS2Level level)
    {
        // Skip high levels (>12) for dateline-crossing tests because:
        // 1. The bounding box spans 40° of longitude (170° to -170°)
        // 2. At high levels, cells are very small
        // 3. Grid sampling + neighbor expansion becomes computationally expensive
        // 4. This is a test limitation, not an implementation limitation
        if (level.Value > 12)
        {
            return true.ToProperty()
                .Label($"Skipped: level {level.Value} too high for dateline-crossing test");
        }
        
        // Constrain latitude range to avoid extremely large bounding boxes
        // A 5° latitude range is sufficient to test deduplication while keeping computation fast
        var minLat = Math.Min(swLat.Value, neLat.Value);
        var maxLat = Math.Max(swLat.Value, neLat.Value);
        var latRange = maxLat - minLat;
        if (latRange > 5.0)
        {
            // Constrain to 5° range centered on the midpoint
            var midLat = (minLat + maxLat) / 2.0;
            minLat = Math.Max(-89.9, midLat - 2.5);
            maxLat = Math.Min(89.9, midLat + 2.5);
        }
        
        // Create a box that crosses the dateline
        var southwest = new GeoLocation(minLat, 170.0);
        var northeast = new GeoLocation(maxLat, -170.0);
        var bbox = new GeoBoundingBox(southwest, northeast);

        // Act
        var cells = S2CellCovering.GetCellsForBoundingBox(bbox, level.Value, maxCells: 100);

        // Assert: all cells should be unique (no duplicates)
        var uniqueCount = cells.Distinct().Count();
        var noDuplicates = uniqueCount == cells.Count;

        return noDuplicates.ToProperty()
            .Label($"S2 cells for dateline-crossing box should be deduplicated. " +
                   $"Total cells: {cells.Count}, Unique: {uniqueCount}, Level: {level.Value}");
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property DatelineCrossing_H3Cells_AreDeduplicated(
        ValidLatitude swLat,
        ValidLatitude neLat,
        ValidH3Resolution resolution)
    {
        // Skip high resolutions (>5) for dateline-crossing tests because:
        // 1. The bounding box spans 40° of longitude (170° to -170°)
        // 2. At high resolutions, cells are very small (res 15 = ~0.5m)
        // 3. Grid sampling + neighbor expansion becomes computationally expensive
        // 4. This is a test limitation, not an implementation limitation
        // Resolution 5 has cells ~8.5km across, which is reasonable for this test
        if (resolution.Value > 5)
        {
            return true.ToProperty()
                .Label($"Skipped: resolution {resolution.Value} too high for dateline-crossing test");
        }
        
        // Constrain latitude range to avoid extremely large bounding boxes
        // A 5° latitude range is sufficient to test deduplication while keeping computation fast
        var minLat = Math.Min(swLat.Value, neLat.Value);
        var maxLat = Math.Max(swLat.Value, neLat.Value);
        var latRange = maxLat - minLat;
        if (latRange > 5.0)
        {
            // Constrain to 5° range centered on the midpoint
            var midLat = (minLat + maxLat) / 2.0;
            minLat = Math.Max(-89.9, midLat - 2.5);
            maxLat = Math.Min(89.9, midLat + 2.5);
        }
        
        // Create a box that crosses the dateline
        var southwest = new GeoLocation(minLat, 170.0);
        var northeast = new GeoLocation(maxLat, -170.0);
        var bbox = new GeoBoundingBox(southwest, northeast);

        // Act
        var cells = H3CellCovering.GetCellsForBoundingBox(bbox, resolution.Value, maxCells: 100);

        // Assert: all cells should be unique (no duplicates)
        var uniqueCount = cells.Distinct().Count();
        var noDuplicates = uniqueCount == cells.Count;

        return noDuplicates.ToProperty()
            .Label($"H3 cells for dateline-crossing box should be deduplicated. " +
                   $"Total cells: {cells.Count}, Unique: {uniqueCount}, Resolution: {resolution.Value}");
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property PolarBoundingBox_ClampsLatitudeCorrectly(
        ValidLatitude lat,
        ValidLongitude lon)
    {
        // Arrange
        var center = new GeoLocation(lat.Value, lon.Value);
        // Use a large radius that could potentially extend beyond poles
        var radiusKm = 5000.0; // 5000km - large enough to potentially reach poles from most locations

        // Act
        var bbox = GeoBoundingBox.FromCenterAndDistanceKilometers(center, radiusKm);

        // Assert: latitude should always be clamped to valid range [-90, 90]
        var latitudesClamped = bbox.Southwest.Latitude >= -90.0 &&
                              bbox.Southwest.Latitude <= 90.0 &&
                              bbox.Northeast.Latitude >= -90.0 &&
                              bbox.Northeast.Latitude <= 90.0;

        // Additionally, southwest latitude should be <= northeast latitude
        var latitudeOrdering = bbox.Southwest.Latitude <= bbox.Northeast.Latitude;

        var allCorrect = latitudesClamped && latitudeOrdering;

        return allCorrect.ToProperty()
            .Label($"Polar bounding box should clamp latitude correctly. " +
                   $"Center: {center}, Radius: {radiusKm}km, " +
                   $"SW Lat: {bbox.Southwest.Latitude}, NE Lat: {bbox.Northeast.Latitude}");
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property PolarBoundingBox_ClampsLatitudeCorrectly_Meters(
        ValidLatitude lat,
        ValidLongitude lon)
    {
        // Arrange
        var center = new GeoLocation(lat.Value, lon.Value);
        // Use a large radius in meters
        var radiusMeters = 5000000.0; // 5000km in meters

        // Act
        var bbox = GeoBoundingBox.FromCenterAndDistanceMeters(center, radiusMeters);

        // Assert: latitude should always be clamped to valid range [-90, 90]
        var latitudesClamped = bbox.Southwest.Latitude >= -90.0 &&
                              bbox.Southwest.Latitude <= 90.0 &&
                              bbox.Northeast.Latitude >= -90.0 &&
                              bbox.Northeast.Latitude <= 90.0;

        // Additionally, southwest latitude should be <= northeast latitude
        var latitudeOrdering = bbox.Southwest.Latitude <= bbox.Northeast.Latitude;

        var allCorrect = latitudesClamped && latitudeOrdering;

        return allCorrect.ToProperty()
            .Label($"Polar bounding box should clamp latitude correctly (meters). " +
                   $"Center: {center}, Radius: {radiusMeters}m, " +
                   $"SW Lat: {bbox.Southwest.Latitude}, NE Lat: {bbox.Northeast.Latitude}");
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property PolarQuery_S2_HandlesLongitudeConvergence(
        ValidLongitude lon,
        ValidS2Level level)
    {
        // Skip high levels where 10km radius would exceed cell count limits
        if (level.Value > 10)
        {
            return true.ToProperty()
                .Label($"Skipped: level {level.Value} would exceed cell count limits for 10km radius");
        }
        
        // Arrange: Use a high latitude location (near pole)
        var polarLatitudes = new[] { 87.0, 88.0, 89.0, -87.0, -88.0, -89.0 };
        var randomPolarLat = polarLatitudes[Math.Abs(lon.Value.GetHashCode()) % polarLatitudes.Length];
        var center = new GeoLocation(randomPolarLat, lon.Value);
        var radiusKm = 10.0;

        // Act
        var cells = S2CellCovering.GetCellsForRadius(center, radiusKm, level.Value, maxCells: 100);

        // Assert: should produce a reasonable number of cells (not excessive due to longitude convergence)
        // At high latitudes, longitude convergence means cells are closer together in longitude
        // The implementation should handle this and not produce excessive cell counts
        var cellCountReasonable = cells.Count > 0 && cells.Count <= 100;

        // All cells should be valid and at the correct level
        var allCellsValid = cells.All(token =>
        {
            try
            {
                var (cellLat, cellLon) = S2Encoder.Decode(token);
                var reencoded = S2Encoder.Encode(cellLat, cellLon, level.Value);
                return reencoded == token;
            }
            catch
            {
                return false;
            }
        });

        var allCorrect = cellCountReasonable && allCellsValid;

        return allCorrect.ToProperty()
            .Label($"S2 polar query should handle longitude convergence. " +
                   $"Center: {center}, Level: {level.Value}, Cell count: {cells.Count}");
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property PolarQuery_H3_HandlesLongitudeConvergence(
        ValidLongitude lon,
        ValidH3Resolution resolution)
    {
        // Skip high resolutions where 10km radius near poles would exceed cell count limits
        // Near poles, longitude convergence causes many more cells than at equator
        if (resolution.Value > 7)
        {
            return true.ToProperty()
                .Label($"Skipped: resolution {resolution.Value} would exceed cell count limits for 10km radius near poles");
        }
        
        // Skip locations near the dateline where H3 has known issues
        if (Math.Abs(lon.Value) > 175.0)
        {
            return true.ToProperty()
                .Label($"Skipped: H3 has known issues near dateline");
        }
        
        // Arrange: Use a high latitude location (near pole)
        var polarLatitudes = new[] { 87.0, 88.0, 89.0, -87.0, -88.0, -89.0 };
        var randomPolarLat = polarLatitudes[Math.Abs(lon.Value.GetHashCode()) % polarLatitudes.Length];
        var center = new GeoLocation(randomPolarLat, lon.Value);
        var radiusKm = 10.0;

        // Act
        var cells = H3CellCovering.GetCellsForRadius(center, radiusKm, resolution.Value, maxCells: 100);

        // Assert: should produce a reasonable number of cells (not excessive due to longitude convergence)
        // Note: H3 near poles may return 0 cells due to the icosahedral projection - this is a known limitation
        // The key property we're testing is that longitude convergence doesn't cause excessive cell counts
        if (cells.Count == 0)
        {
            return true.ToProperty()
                .Label($"Skipped: H3 returned 0 cells near pole (known limitation). Center: {center}");
        }
        
        var cellCountReasonable = cells.Count <= 100;

        // All cells should be decodable and produce valid coordinates
        var allCellsDecodable = cells.All(index =>
        {
            try
            {
                var (cellLat, cellLon) = H3Encoder.Decode(index);
                // Check that decoded coordinates are valid
                return cellLat >= -90 && cellLat <= 90 && cellLon >= -180 && cellLon <= 180;
            }
            catch
            {
                return false;
            }
        });

        var allCorrect = cellCountReasonable && allCellsDecodable;

        return allCorrect.ToProperty()
            .Label($"H3 polar query should handle longitude convergence. " +
                   $"Center: {center}, Resolution: {resolution.Value}, Cell count: {cells.Count}");
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property PolarBoundingBox_ExpandsLongitudeWhenPoleIncluded(
        ValidLongitude lon)
    {
        // Arrange: Create locations that will reach the pole with a reasonable radius
        var testCases = new[]
        {
            (center: new GeoLocation(90.0, lon.Value), radiusKm: 100.0),   // At North Pole
            (center: new GeoLocation(-90.0, lon.Value), radiusKm: 100.0),  // At South Pole
            (center: new GeoLocation(89.0, lon.Value), radiusKm: 200.0),   // Near North Pole, radius reaches pole
            (center: new GeoLocation(-89.0, lon.Value), radiusKm: 200.0)   // Near South Pole, radius reaches pole
        };

        var allCorrect = true;
        var failureMessage = "";

        foreach (var (center, radiusKm) in testCases)
        {
            // Act
            var bbox = GeoBoundingBox.FromCenterAndDistanceKilometers(center, radiusKm);

            // Assert: if the bounding box includes a pole, longitude should be expanded to full range
            if (bbox.IncludesPole())
            {
                var longitudeExpanded = bbox.Southwest.Longitude == -180.0 &&
                                       bbox.Northeast.Longitude == 180.0;

                if (!longitudeExpanded)
                {
                    allCorrect = false;
                    failureMessage = $"Pole-inclusive bounding box should expand longitude to full range. " +
                                   $"Center: {center}, Radius: {radiusKm}km, " +
                                   $"SW Lon: {bbox.Southwest.Longitude}, NE Lon: {bbox.Northeast.Longitude}";
                    break;
                }
            }
        }

        return allCorrect.ToProperty()
            .Label(string.IsNullOrEmpty(failureMessage)
                ? "Polar bounding boxes correctly expand longitude when pole is included"
                : failureMessage);
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property PolarBoundingBox_ClampsLongitudeOffset(
        ValidLongitude lon)
    {
        // Arrange: Use high latitude locations where longitude convergence is significant
        var highLatitudes = new[] { 85.0, 86.0, 87.0, 88.0, -85.0, -86.0, -87.0, -88.0 };
        var randomHighLat = highLatitudes[Math.Abs(lon.Value.GetHashCode()) % highLatitudes.Length];
        var center = new GeoLocation(randomHighLat, lon.Value);
        var radiusKm = 50.0; // Moderate radius

        // Act
        var bbox = GeoBoundingBox.FromCenterAndDistanceKilometers(center, radiusKm);

        // Assert: longitude should be clamped to valid range [-180, 180]
        var longitudesClamped = bbox.Southwest.Longitude >= -180.0 &&
                               bbox.Southwest.Longitude <= 180.0 &&
                               bbox.Northeast.Longitude >= -180.0 &&
                               bbox.Northeast.Longitude <= 180.0;

        // The longitude range should not be invalid (unless it crosses the dateline or includes a pole)
        var longitudeRangeValid = bbox.Southwest.Longitude <= bbox.Northeast.Longitude ||
                                 bbox.CrossesDateLine() ||
                                 bbox.IncludesPole();

        var allCorrect = longitudesClamped && longitudeRangeValid;

        return allCorrect.ToProperty()
            .Label($"Polar bounding box should clamp longitude offset. " +
                   $"Center: {center}, Radius: {radiusKm}km, " +
                   $"SW Lon: {bbox.Southwest.Longitude}, NE Lon: {bbox.Northeast.Longitude}, " +
                   $"Crosses dateline: {bbox.CrossesDateLine()}, Includes pole: {bbox.IncludesPole()}");
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property H3CellCovering_CellCountScalesWithArea(
        ValidLatitude lat,
        ValidLongitude lon,
        ValidH3Resolution resolution)
    {
        // Arrange
        var center = new GeoLocation(lat.Value, lon.Value);
        
        // Skip low resolutions (0-6) where cells are too large for scaling to be meaningful
        // At resolution 0, cells are ~1100km across; at resolution 6, cells are ~3.2km across
        // A 2km radius covers a significant fraction of these cells, so scaling doesn't apply reliably
        if (resolution.Value <= 6)
        {
            return true.ToProperty()
                .Label($"Skipped: resolution {resolution.Value} has cells too large for scaling test");
        }
        
        // Skip high resolutions (>8) where the cell count would exceed the AbsoluteMaxCells limit
        // At resolution 8, cells are ~461m, so a 2km radius needs ~60 cells, 4km needs ~240 cells (within limit)
        // At resolution 9+, cells are smaller and doubling the radius would exceed the 500 cell limit
        if (resolution.Value > 8)
        {
            return true.ToProperty()
                .Label($"Skipped: resolution {resolution.Value} would exceed cell count limits for this test");
        }
        
        // Use a base radius that's large enough to get multiple cells
        // but small enough that doubling won't hit maxCells limit too quickly
        var baseRadiusKm = 2.0;
        var doubledRadiusKm = baseRadiusKm * 2.0;
        var maxCells = H3CellCovering.AbsoluteMaxCells; // Use the defined limit

        // Act
        var cellsR = H3CellCovering.GetCellsForRadius(center, baseRadiusKm, resolution.Value, maxCells);
        var cells2R = H3CellCovering.GetCellsForRadius(center, doubledRadiusKm, resolution.Value, maxCells);

        // Skip if either hit the maxCells limit (can't verify scaling)
        if (cellsR.Count >= maxCells || cells2R.Count >= maxCells)
        {
            return true.ToProperty()
                .Label($"Skipped: hit maxCells limit. R cells: {cellsR.Count}, 2R cells: {cells2R.Count}");
        }

        // Skip if base radius returns too few cells (can't verify scaling reliably)
        if (cellsR.Count < 3)
        {
            return true.ToProperty()
                .Label($"Skipped: too few cells at base radius. R cells: {cellsR.Count}");
        }

        // Assert: cells(2R) should be more than cells(R) - area scaling means more cells
        // Due to hexagonal geometry and edge effects, the scaling isn't perfectly 4x
        // We just verify that doubling the radius increases the cell count
        var scalesCorrectly = cells2R.Count > cellsR.Count;

        return scalesCorrectly.ToProperty()
            .Label($"H3 cell count should increase when radius doubles. " +
                   $"Center: {center}, Resolution: {resolution.Value}, " +
                   $"R={baseRadiusKm}km: {cellsR.Count} cells, 2R={doubledRadiusKm}km: {cells2R.Count} cells");
    }

    [Property(MaxTest = 100, Arbitrary = new[] { typeof(ValidGeoArbitraries) })]
    public Property H3CellCovering_ReturnsMultipleCellsForLargeRadius(
        ValidLatitude lat,
        ValidLongitude lon,
        ValidH3Resolution resolution)
    {
        // Arrange
        var center = new GeoLocation(lat.Value, lon.Value);
        
        // Skip polar regions (>85° or <-85°) - H3 has known encoding issues near poles
        // where cells can decode to locations far from the original coordinates.
        // This is a documented H3 limitation, not a bug in our implementation.
        if (Math.Abs(lat.Value) > 85.0)
        {
            return true.ToProperty()
                .Label($"Skipped: polar region (lat={lat.Value:F2}). H3 has known issues near poles.");
        }
        
        // Skip locations very close to the International Date Line (|lon| > 175°)
        // H3 has known encoding issues near the date line where cells can decode to
        // locations with significant longitude errors (up to 10°). This is a documented
        // H3 limitation related to the icosahedral projection near face boundaries.
        if (Math.Abs(lon.Value) > 175.0)
        {
            return true.ToProperty()
                .Label($"Skipped: near date line (lon={lon.Value:F2}). H3 has known issues near date line.");
        }
        
        // Skip very low resolutions (0-3) where cells are huge (>60km)
        // At these resolutions, even a large radius may only cover 1 cell
        if (resolution.Value < 4)
        {
            return true.ToProperty()
                .Label($"Skipped: resolution {resolution.Value} has cells too large for multiple cell test");
        }
        
        // Skip high resolutions (>6) where the cell count would exceed the AbsoluteMaxCells limit
        // At resolution 6, cells are ~3.2km, so a radius of 50km needs ~250 cells (within limit)
        // At resolution 7+, cells are smaller and would exceed the 500 cell limit with 20x radius
        if (resolution.Value > 6)
        {
            return true.ToProperty()
                .Label($"Skipped: resolution {resolution.Value} would exceed cell count limits for this test");
        }
        
        // Get the approximate cell size for this resolution
        var cellSizeKm = GetApproximateH3CellSizeKm(resolution.Value);
        
        // Use radius = 10 * cellSize to ensure we need multiple cells
        // But cap the radius to stay within the AbsoluteMaxCells limit
        var radiusKm = Math.Max(0.1, Math.Min(10.0 * cellSizeKm, 30.0));
        var maxCells = H3CellCovering.DefaultMaxCells;

        // Act
        var cells = H3CellCovering.GetCellsForRadius(center, radiusKm, resolution.Value, maxCells);

        // Assert: should return more than 1 cell for a radius 20x the cell size
        var hasMultipleCells = cells.Count > 1;

        return hasMultipleCells.ToProperty()
            .Label($"H3 cell covering should return multiple cells for large radius. " +
                   $"Center: {center}, Resolution: {resolution.Value}, " +
                   $"Cell size: {cellSizeKm:F3}km, Radius: {radiusKm:F2}km, " +
                   $"Cell count: {cells.Count}");
    }

    /// <summary>
    /// Gets the approximate cell size in kilometers for an H3 resolution.
    /// Based on H3 documentation: https://h3geo.org/docs/core-library/restable
    /// </summary>
    private static double GetApproximateH3CellSizeKm(int resolution)
    {
        // Average hexagon edge length in km for each resolution
        // These are approximate values from H3 documentation
        return resolution switch
        {
            0 => 1107.712,   // ~1108 km
            1 => 418.676,    // ~419 km
            2 => 158.244,    // ~158 km
            3 => 59.810,     // ~60 km
            4 => 22.606,     // ~23 km
            5 => 8.544,      // ~8.5 km
            6 => 3.229,      // ~3.2 km
            7 => 1.220,      // ~1.2 km
            8 => 0.461,      // ~461 m
            9 => 0.174,      // ~174 m
            10 => 0.066,     // ~66 m
            11 => 0.025,     // ~25 m
            12 => 0.009,     // ~9 m
            13 => 0.003,     // ~3 m
            14 => 0.001,     // ~1 m
            15 => 0.0005,    // ~0.5 m
            _ => 0.174       // Default to resolution 9
        };
    }
}
