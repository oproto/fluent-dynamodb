using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Geospatial;
using Oproto.FluentDynamoDb.Metadata;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
[DynamoDbTable("sample-products", IsDefault = true)]
[Scannable]
[GenerateEntityProperty(Name = "Products")]
public partial class Product
{
    [PartitionKey(Prefix = "PRODUCT")]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = "META";

    // GSI partition and sort key with a custom accessor name.
    [GsiPartitionKey("category-index", Name = "CategoryIndex")]
    [GsiPartitionKey("brand-category-index")]
    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;

    [GsiSortKey("category-index")]
    [DynamoDbAttribute("price", Format = "F2")]
    public decimal Price { get; set; }

    // GSI with UseProjection on a projection type.
    [GsiPartitionKey("status-index")]
    [UseProjection(typeof(ProductStatusSummary))]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    // KeysOnly GSI.
    [GsiPartitionKey("sku-index", ProjectionType = Metadata.ProjectionType.KeysOnly)]
    [DynamoDbAttribute("sku")]
    public string Sku { get; set; } = string.Empty;

    // One property that is a GSI partition key for one index and a sort key for another.
    [GsiPartitionKey("brand-index")]
    [GsiSortKey("brand-category-index")]
    [DynamoDbAttribute("brand")]
    public string Brand { get; set; } = string.Empty;

    // GSI with computed key prefix.
    [GsiPartitionKey("region-index")]
    [DynamoDbAttribute("gsiRegion")]
    [Computed("REGION#{Region}")]
    public string RegionKey { get; set; } = string.Empty;

    [Extracted("RegionKey", 0)]
    public string Region { get; set; } = string.Empty;

    // LSI sort keys.
    [LsiSortKey("created-lsi")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }

    [LsiSortKey("rating-lsi", ProjectionType = Metadata.ProjectionType.KeysOnly)]
    [GsiSortKey("brand-index")]
    [DynamoDbAttribute("rating")]
    public int Rating { get; set; }

    // Geospatial GSI.
    [GsiPartitionKey("geo-index")]
    [DynamoDbAttribute("geoCell", GeoHashPrecision = 6)]
    public GeoLocation Location { get; set; }

    [DynamoDbAttribute("title")] public string Title { get; set; } = string.Empty;
}
