# Oproto.FluentDynamoDb.Geospatial

Geospatial query support for Oproto.FluentDynamoDb with multiple spatial indexing systems. This package enables efficient location-based queries in DynamoDB with type-safe APIs and seamless integration with the FluentDynamoDb library.

## Features

- **Multiple Spatial Index Types**: Choose between GeoHash, S2, and H3 based on your needs
- **GeoLocation Type**: Type-safe geographic coordinates with validation
- **Distance Calculations**: Built-in Haversine formula for accurate distance calculations in meters, kilometers, and miles
- **Flexible Encoding**: GeoHash, S2 (Google), and H3 (Uber) spatial indexing systems
- **Lambda Expression Queries**: Type-safe proximity and bounding box queries
- **Bounding Box Support**: Create rectangular geographic areas for queries
- **Coordinate Storage**: Optional full-resolution coordinate storage alongside spatial indices
- **Pagination Support**: Efficient paginated queries with spiral ordering
- **Trim and AOT analyzers**: The package builds with the trim and AOT analyzers enabled and reports no trim or AOT warnings. The Native AOT test application of the repository does not use this package
- **Zero External Dependencies**: Custom implementations with no external geospatial libraries

## Installation

```bash
dotnet add package Oproto.FluentDynamoDb.Geospatial
```

Or add to your `.csproj` file (use the current version from [NuGet](https://www.nuget.org/packages/Oproto.FluentDynamoDb.Geospatial)):

```xml
<PackageReference Include="Oproto.FluentDynamoDb.Geospatial" Version="1.2.0" />
```

The package depends on `Oproto.FluentDynamoDb` of the same version, and NuGet installs it with the package. Keep both packages on the same version.

## Configuration

Geospatial features require explicit configuration using `FluentDynamoDbOptions`. Use the `AddGeospatial()` extension method to enable geospatial support:

```csharp
using Oproto.FluentDynamoDb;

var options = new FluentDynamoDbOptions()
    .AddGeospatial();

var table = new StoresTable(client, "stores", options);
```

### Error Without Configuration

If you attempt to use geospatial features without calling `AddGeospatial()`, you'll receive an error:

> "Geospatial features require configuration. Add the Oproto.FluentDynamoDb.Geospatial package and call options.AddGeospatial() when creating your table."

### Combining with Other Features

Chain `AddGeospatial()` with other configuration methods:

```csharp
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Logging.Extensions;

var options = new FluentDynamoDbOptions()
    .WithLogger(loggerFactory.ToDynamoDbLogger<StoresTable>())
    .AddGeospatial();

var table = new StoresTable(client, "stores", options);
```

## Quick Start

### 1. Define Your Entity

A proximity query matches the partition key exactly and ranges over the location, so the location property is the sort key (or the sort key of a GSI) and the partition key groups the items that are searched together, here a `Region`. Choose your spatial index type based on your needs:

**Option A: GeoHash (Simple, Fast)**

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Geospatial;

[DynamoDbTable("stores")]
public partial class Store
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Region { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("location", GeoHashPrecision = 7)]
    public GeoLocation Location { get; set; }

    [DynamoDbAttribute("store_id")]
    public string StoreId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
```

**Option B: S2 (Global Coverage, Better at Poles)**

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Geospatial;

[DynamoDbTable("stores")]
public partial class Store
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Region { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("location", SpatialIndexType = SpatialIndexType.S2, S2Level = 16)]
    public GeoLocation Location { get; set; }

    [DynamoDbAttribute("store_id")]
    public string StoreId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
```

**Option C: H3 (Hexagonal, Most Uniform Coverage)**

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Geospatial;

[DynamoDbTable("stores")]
public partial class Store
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Region { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("location", SpatialIndexType = SpatialIndexType.H3, H3Resolution = 9)]
    public GeoLocation Location { get; set; }

    [DynamoDbAttribute("store_id")]
    public string StoreId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
```

### 2. Create and Store Locations

```csharp
using Oproto.FluentDynamoDb.Geospatial;

var store = new Store
{
    Region = "west",
    StoreId = "STORE#123",
    Location = new GeoLocation(37.7749, -122.4194), // San Francisco
    Name = "Downtown Store"
};

await table.Stores.PutAsync(store);
```

### 3. Query by Proximity

**GeoHash (lambda expression API):**

```csharp
using Oproto.FluentDynamoDb.Geospatial.GeoHash;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Find stores within 5 kilometers
var center = new GeoLocation(37.7749, -122.4194);
var nearbyStores = await table.Stores
    .Query(x => x.Region == "west" && x.Location.WithinDistanceKilometers(center, 5))
    .ToListAsync();

// Sort by actual distance
var sortedStores = nearbyStores
    .OrderBy(s => s.Location.DistanceToKilometers(center))
    .ToList();
```

**S2 and H3 (`SpatialQueryAsync` with lambda expressions):**

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Geospatial;
using Oproto.FluentDynamoDb.Pagination;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Find ALL stores within 5km (non-paginated - fastest)
var center = new GeoLocation(37.7749, -122.4194);
var result = await table.SpatialQueryAsync<Store>(
    locationSelector: store => store.Location,
    spatialIndexType: SpatialIndexType.S2,
    precision: 16,
    center: center,
    radiusKilometers: 5,
    queryBuilder: (query, cell, pagination) => query
        // Lambda expression: x.Location == cell works due to implicit cast
        // The GeoLocation.SpatialIndex property is compared to the cell token
        .Where(x => x.Region == "west" && x.Location == cell)
        .Paginate(pagination),
    pageSize: null  // No pagination - queries all cells in parallel
);

// Results are automatically sorted by distance
foreach (var store in result.Items)
{
    var distance = store.Location.DistanceToKilometers(center);
    Console.WriteLine($"{store.Name}: {distance:F2}km away");
}
```

For H3, pass `SpatialIndexType.H3` and the resolution (for example `9`) as `precision`.

**Understanding the Lambda Expression Syntax:**

The `x.Location == cell` syntax works because:
1. When a `GeoLocation` is deserialized from DynamoDB, it stores the original spatial index value (GeoHash/S2 token/H3 index) in the `SpatialIndex` property
2. `GeoLocation` has an implicit cast to `string?` that returns the `SpatialIndex` value
3. This enables natural comparison syntax in lambda expressions without explicitly accessing `.SpatialIndex`

**Alternative Query Expression Styles:**

```csharp
// 1. Implicit cast (recommended - most concise)
.Where(x => x.Region == "west" && x.Location == cell)

// 2. Explicit property access (also works)
.Where(x => x.Region == "west" && x.Location.SpatialIndex == cell)

// 3. Format string. "location" is a DynamoDB reserved word, so alias it
.Where("pk = {0} AND #loc = {1}", "west", cell)
    .WithAttribute("#loc", "location")

// 4. Plain text with parameters
.Where("pk = :pk AND #loc = :loc")
    .WithAttribute("#loc", "location")
    .WithValue(":pk", "west")
    .WithValue(":loc", cell)
```

All four approaches produce the same DynamoDB query, but lambda expressions provide compile-time type safety.

## Basic Usage Examples

### Working with GeoLocation

```csharp
using Oproto.FluentDynamoDb.Geospatial;
using Oproto.FluentDynamoDb.Geospatial.GeoHash;

// Create a location from coordinates
var sanFrancisco = new GeoLocation(37.7749, -122.4194);
var newYork = new GeoLocation(40.7128, -74.0060);

// Calculate distances in different units
double distanceMeters = sanFrancisco.DistanceToMeters(newYork);      // ~4,130,000 meters
double distanceKm = sanFrancisco.DistanceToKilometers(newYork);      // ~4,130 km
double distanceMiles = sanFrancisco.DistanceToMiles(newYork);        // ~2,566 miles

// Encode to GeoHash
string hash = sanFrancisco.ToGeoHash(7); // "9q8yyk8"

// Decode from GeoHash (center point of the cell)
var location = GeoHashExtensions.FromGeoHash("9q8yyk8");

// Understanding the SpatialIndex Property
// When created from coordinates, SpatialIndex is null
Console.WriteLine(sanFrancisco.SpatialIndex); // null
```

```csharp
using Oproto.FluentDynamoDb.Requests.Extensions;

// When deserialized from DynamoDB, SpatialIndex contains the stored value
// This enables efficient query comparisons without recalculation
var store = (await table.Stores.Query(x => x.Region == "west").Take(1).ToListAsync()).First();
Console.WriteLine(store.Location.SpatialIndex); // "9q8yyk8" (or S2 token/H3 index)

// The implicit cast enables natural comparison syntax
if (store.Location == "9q8yyk8")
{
    Console.WriteLine("Location matches the expected cell");
}
```

### Proximity Queries (All Distance Units)

```csharp
using Oproto.FluentDynamoDb.Geospatial.GeoHash;
using Oproto.FluentDynamoDb.Requests.Extensions;

var center = new GeoLocation(37.7749, -122.4194);

// Query with meters
var storesInMeters = await table.Stores
    .Query(x => x.Region == "west" && x.Location.WithinDistanceMeters(center, 5000))
    .ToListAsync();

// Query with kilometers
var storesInKm = await table.Stores
    .Query(x => x.Region == "west" && x.Location.WithinDistanceKilometers(center, 5))
    .ToListAsync();

// Query with miles
var storesInMiles = await table.Stores
    .Query(x => x.Region == "west" && x.Location.WithinDistanceMiles(center, 3.1))
    .ToListAsync();
```

### Bounding Box Queries

```csharp
using Oproto.FluentDynamoDb.Geospatial.GeoHash;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Define a rectangular area
var southwest = new GeoLocation(37.7, -122.5);
var northeast = new GeoLocation(37.8, -122.4);

var storesInArea = await table.Stores
    .Query(x => x.Region == "west" && x.Location.WithinBoundingBox(southwest, northeast))
    .ToListAsync();

// Or create from center and distance
var center = new GeoLocation(37.7749, -122.4194);
var bbox = GeoBoundingBox.FromCenterAndDistanceKilometers(center, 5);
var storesInBbox = await table.Stores
    .Query(x => x.Region == "west" && x.Location.WithinBoundingBox(bbox.Southwest, bbox.Northeast))
    .ToListAsync();
```

### Manual Query Pattern

```csharp
using Oproto.FluentDynamoDb.Geospatial.GeoHash;
using Oproto.FluentDynamoDb.Requests.Extensions;

// For advanced scenarios
var center = new GeoLocation(37.7749, -122.4194);
var bbox = GeoBoundingBox.FromCenterAndDistanceKilometers(center, 5);
var (minHash, maxHash) = bbox.GetGeoHashRange(7);

var stores = await table.Stores.Query()
    .Where("pk = :pk AND #loc BETWEEN :minHash AND :maxHash")
    .WithAttribute("#loc", "location")
    .WithValue(":pk", "west")
    .WithValue(":minHash", minHash)
    .WithValue(":maxHash", maxHash)
    .ToListAsync();
```

## Choosing a Spatial Index Type

### Quick Comparison

| Feature | GeoHash | S2 | H3 |
|---------|---------|----|----|
| **Cell Shape** | Rectangle | Square | Hexagon |
| **Precision Levels** | 1-12 | 0-30 | 0-15 |
| **Default** | 6 (~610m) | 16 (~1.5km) | 9 (~174m) |
| **Query Type** | Single BETWEEN | Multiple queries | Multiple queries |
| **Best For** | Simple queries | Global coverage | Uniform coverage |
| **Pole Handling** | Poor | Good | Excellent |

### When to Use Each

**Use GeoHash when:**
- ✅ Simple proximity queries
- ✅ Low latency critical (single query)
- ✅ Mid-latitude locations
- ✅ Backward compatibility needed

**Use S2 when:**
- ✅ Global coverage needed
- ✅ Polar regions important
- ✅ Hierarchical queries
- ✅ Area uniformity matters

**Use H3 when:**
- ✅ Most uniform coverage needed
- ✅ Hexagonal neighbors important
- ✅ Grid analysis required
- ✅ Visual appeal matters

### Precision Guide

**GeoHash:**
| Precision | Cell Size | Use Case |
|-----------|-----------|----------|
| 5 | ~2.4 km | Neighborhood |
| **6** | **~610 m** | **Default - District** |
| 7 | ~76 m | Street-level |
| 8 | ~19 m | Building-level |

**S2:**
| Level | Cell Size | Use Case |
|-------|-----------|----------|
| 14 | ~6 km | District |
| **16** | **~1.5 km** | **Default - Neighborhood** |
| 18 | ~400 m | Street-level |
| 20 | ~100 m | Building-level |

**H3:**
| Resolution | Cell Edge | Use Case |
|------------|-----------|----------|
| 7 | ~1.2 km | Neighborhood |
| 8 | ~460 m | Local area |
| **9** | **~174 m** | **Default - Street-level** |
| 10 | ~66 m | Building-level |

**⚠️ Warning**: Higher precision = more cells = slower paginated queries. See [Precision Guide](PRECISION_GUIDE.md) for details.

## Important Limitations

### DynamoDB Query Patterns

1. **Rectangular Queries Only**: DynamoDB BETWEEN queries create rectangular bounding boxes, not circles
   - Results may include locations outside the circular distance
   - Use post-filtering with `DistanceTo()` methods for exact circular queries

2. **No Native Distance Sorting**: DynamoDB cannot sort by distance from a point
   - Retrieve results and sort in memory using `DistanceTo()` methods
   - Pagination with distance sorting requires custom implementation

3. **Single Range Query**: DynamoDB supports one BETWEEN condition per query
   - Boundary cases may require querying neighbor cells
   - Multiple non-contiguous areas require multiple queries

### Edge Cases

- **Poles**: GeoHash precision decreases near poles due to longitude convergence
- **Date Line**: Queries crossing the international date line (±180°) require special handling
- **Cell Boundaries**: Locations near GeoHash cell boundaries may require querying neighbor cells for complete results

## Performance Considerations

- **Encoding/Decoding**: Very fast (<1 microsecond), O(precision) complexity
- **Query Efficiency**: Lower precision = fewer items scanned but less accurate
- **Memory**: All types are readonly structs with minimal heap allocations
- **Caching**: Consider caching frequently used GeoHash values for hot paths

## Understanding the SpatialIndex Property

The `GeoLocation` struct includes a `SpatialIndex` property that stores the original spatial index value (GeoHash/S2 token/H3 index) when deserialized from DynamoDB. This enables efficient spatial queries using natural lambda expression syntax.

### When is SpatialIndex Populated?

**SpatialIndex is NULL when:**
- Creating a location directly from coordinates: `new GeoLocation(37.7749, -122.4194)`
- Using extension methods: `location.ToGeoHash(7)` returns a string, not a GeoLocation with SpatialIndex
- Decoding a cell with `GeoHashExtensions.FromGeoHash()`, `S2Extensions.FromS2Token()` or `H3Extensions.FromH3Index()` (the result is the cell center)

**SpatialIndex is POPULATED when:**
- Deserializing from DynamoDB (source generator automatically includes it)
- The value matches what's stored in the DynamoDB attribute

### Implicit Cast Behavior

`GeoLocation` has an implicit cast to `string?` that returns the `SpatialIndex` value:

```csharp
GeoLocation location = store.Location;  // read from DynamoDB

// These are equivalent:
string? index1 = location.SpatialIndex;  // Explicit property access
string? index2 = location;               // Implicit cast

// Both return the same value (e.g., "9q8yyk8" for GeoHash)
```

### Using in Lambda Expressions

The implicit cast enables natural comparison syntax in spatial queries:

```csharp
// ✅ Recommended: Implicit cast (most concise)
.Where(x => x.Region == "west" && x.Location == cell)

// ✅ Also works: Explicit property access
.Where(x => x.Region == "west" && x.Location.SpatialIndex == cell)

// Both compile to the same DynamoDB expression: location = :cell
```

### Equality Operators

`GeoLocation` provides equality operators for comparing with spatial index strings:

```csharp
var location = store.Location;  // read from DynamoDB
string cell = "9q8yyk8";

// All of these work:
if (location == cell) { }                    // Implicit cast
if (cell == location) { }                    // Reverse order
if (location.SpatialIndex == cell) { }       // Explicit property
if (location != cell) { }                    // Inequality
```

### Why This Matters

Without the `SpatialIndex` property, spatial queries would need to:
1. Recalculate the spatial index for every comparison (slow)
2. Use string-based expressions instead of lambda expressions (no type safety)

With the `SpatialIndex` property:
1. ✅ No recalculation needed - value is preserved from DynamoDB
2. ✅ Type-safe lambda expressions work naturally
3. ✅ Compile-time checking of property names
4. ✅ IntelliSense support in IDEs

### Example: Complete Flow
This flow uses the S2 `Store` of Option B (`SpatialIndexType.S2`, `S2Level = 16`), so the stored value and the cells of the query are S2 tokens of level 16.

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Geospatial;
using Oproto.FluentDynamoDb.Pagination;
using Oproto.FluentDynamoDb.Requests.Extensions;

// 1. Create and store a location
var newStore = new Store
{
    Region = "west",
    StoreId = "STORE#123",
    Location = new GeoLocation(37.7749, -122.4194), // SpatialIndex is null
    Name = "Downtown Store"
};
await table.Stores.PutAsync(newStore);
// DynamoDB now contains: { "location": "8085809e9", ... }

// 2. Query using spatial index
var center = new GeoLocation(37.7749, -122.4194);
var result = await table.SpatialQueryAsync<Store>(
    locationSelector: store => store.Location,
    spatialIndexType: SpatialIndexType.S2,
    precision: 16,
    center: center,
    radiusKilometers: 5,
    queryBuilder: (query, cell, pagination) => query
        // cell is an S2 token of level 16
        // x.Location == cell works because the implicit cast of the GeoLocation returns its SpatialIndex
        .Where(x => x.Region == "west" && x.Location == cell)
        .Paginate(pagination)
);

// 3. Retrieved locations have SpatialIndex populated
foreach (var store in result.Items)
{
    Console.WriteLine($"Store: {store.Name}");
    Console.WriteLine($"Coordinates: {store.Location.Latitude}, {store.Location.Longitude}");
    Console.WriteLine($"Spatial Index: {store.Location.SpatialIndex}"); // "8085809e9"
    
    // Can compare directly
    if (store.Location == "8085809e9")
    {
        Console.WriteLine("This is the exact cell we queried!");
    }
}
```

## Advanced Features

### Paginated Queries

For large result sets, use pagination:

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Geospatial;
using Oproto.FluentDynamoDb.Pagination;
using Oproto.FluentDynamoDb.Requests.Extensions;

var center = new GeoLocation(37.7749, -122.4194);
var result = await table.SpatialQueryAsync<Store>(
    locationSelector: store => store.Location,
    spatialIndexType: SpatialIndexType.S2,
    precision: 16,
    center: center,
    radiusKilometers: 10,
    queryBuilder: (query, cell, pagination) => query
        .Where(x => x.Region == "west" && x.Location == cell)
        .Paginate(pagination),
    pageSize: 50  // Paginated - queries cells sequentially in spiral order
);

Console.WriteLine($"Found {result.Items.Count} stores (page 1)");
Console.WriteLine($"Has more: {result.ContinuationToken != null}");

// Get next page
if (result.ContinuationToken != null)
{
    var nextPage = await table.SpatialQueryAsync<Store>(
        locationSelector: store => store.Location,
        spatialIndexType: SpatialIndexType.S2,
        precision: 16,
        center: center,
        radiusKilometers: 10,
        queryBuilder: (query, cell, pagination) => query
            .Where(x => x.Region == "west" && x.Location == cell)
            .Paginate(pagination),
        pageSize: 50,
        continuationToken: result.ContinuationToken
    );
}
```

### Storing Exact Coordinates

Preserve full-resolution coordinates alongside spatial indices with `[StoreCoordinates]`:

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Geospatial;

[DynamoDbTable("stores")]
public partial class Store
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Region { get; set; } = string.Empty;

    // Spatial index for queries, plus the exact coordinates in two more attributes
    [SortKey]
    [DynamoDbAttribute("location", SpatialIndexType = SpatialIndexType.S2, S2Level = 16)]
    [StoreCoordinates(LatitudeAttributeName = "lat", LongitudeAttributeName = "lon")]
    public GeoLocation Location { get; set; }
}

// Deserialization automatically uses exact coordinates if available
// Falls back to spatial index (cell center) if coordinates are missing
```

The [Coordinate Storage Guide](COORDINATE_STORAGE_GUIDE.md) describes the storage modes.

### Working with Cells Directly

```csharp
using Oproto.FluentDynamoDb.Geospatial.S2;
using Oproto.FluentDynamoDb.Geospatial.H3;

var location = new GeoLocation(37.7749, -122.4194);

// S2 cells
var s2Cell = location.ToS2Cell(level: 16);
var s2Neighbors = s2Cell.GetNeighbors();  // 8 neighbors
var s2Parent = s2Cell.GetParent();        // Level 15
var s2Children = s2Cell.GetChildren();    // 4 children

// H3 cells
var h3Cell = location.ToH3Cell(resolution: 9);
var h3Neighbors = h3Cell.GetNeighbors();  // 6 neighbors (hexagons)
var h3Parent = h3Cell.GetParent();        // Resolution 8
var h3Children = h3Cell.GetChildren();    // 7 children
```

## Documentation

For comprehensive documentation, examples, and advanced usage patterns, see:
- [S2 and H3 Usage Guide](S2_H3_USAGE_GUIDE.md) - Choosing between index types
- [Precision Selection Guide](PRECISION_GUIDE.md) - Choosing precision levels and avoiding query explosion
- [Performance Guide](PERFORMANCE_GUIDE.md) - Query optimization and performance tuning
- [Coordinate Storage Guide](COORDINATE_STORAGE_GUIDE.md) - Storing full-resolution coordinates
- [Examples](EXAMPLES.md) - More code examples and patterns

## Requirements

- .NET 8 or .NET 10 (the package targets `net8.0` and `net10.0`)
- `Oproto.FluentDynamoDb` of the same version as this package (a dependency, installed with it)

## Acknowledgments

This package includes implementations based on algorithms from:

- **[Google S2 Geometry Library](https://github.com/google/s2geometry)** - The S2 spatial indexing algorithms are derived from Google's S2 Geometry Library (Apache License 2.0)
- **[Uber H3](https://github.com/uber/h3)** - The H3 hexagonal indexing algorithms are derived from Uber's H3 library (Apache License 2.0)

See [THIRD-PARTY-NOTICES.md](https://github.com/oproto/fluent-dynamodb/blob/main/THIRD-PARTY-NOTICES.md) for full attribution and license details.

## Links

- 📚 **Documentation**: [fluentdynamodb.dev](https://fluentdynamodb.dev/)
- 🐙 **GitHub**: [github.com/oproto/fluent-dynamodb](https://github.com/oproto/fluent-dynamodb)
- 📦 **NuGet**: [Oproto.FluentDynamoDb.Geospatial](https://www.nuget.org/packages/Oproto.FluentDynamoDb.Geospatial)

## License

MIT License - see [LICENSE](https://github.com/oproto/fluent-dynamodb/blob/main/LICENSE) for details.
