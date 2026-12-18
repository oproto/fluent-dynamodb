// Fixture "geospatial": the GeoHash Store entity of docs/advanced-topics/Geospatial.md (Region partition key, GeoLocation
// sort key with GeoHash precision 7, StoreId, Name) in its own single-entity table (generated class StoresTable:
// table.Stores), for the blocks that put stores, run proximity and bounding box queries and call SpatialQueryAsync.
// The S2 and H3 variants of Store on the page are declared in the page's own blocks. Entities follow
// .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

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
