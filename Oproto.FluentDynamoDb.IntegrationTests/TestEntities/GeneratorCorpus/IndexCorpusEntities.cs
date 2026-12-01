// Generator corpus: entities that exercise generator branches no other IntegrationTests entity reaches
// (for example enum, DateOnly/TimeOnly, complex and compound discriminators, default and lazy blob
// providers, constant keys). They are compile-time only: no test uses them and none needs DynamoDB.
// scripts/generated-output-diff.sh includes this project, so a generator refactor that changes the
// output for any of these entities shows up in its comparison.
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Geospatial;
using Oproto.FluentDynamoDb.Metadata;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorCorpus;

[DynamoDbTable("corpus-products", IsDefault = true)]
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

// Projections: all properties of the source, then a subset.
[DynamoDbProjection(typeof(Product))]
public partial class ProductStatusSummary
{
    [DynamoDbAttribute("pk")] public string ProductId { get; set; } = string.Empty;
    [DynamoDbAttribute("status")] public string Status { get; set; } = string.Empty;
    [DynamoDbAttribute("title")] public string Title { get; set; } = string.Empty;
    [DynamoDbAttribute("price", Format = "F2")] public decimal Price { get; set; }
    [DynamoDbAttribute("createdAt")] public DateTime CreatedAt { get; set; }
    [DynamoDbAttribute("rating")] public int? Rating { get; set; }
}

[DynamoDbProjection(typeof(Product))]
public partial class ProductCategorySummary
{
    [DynamoDbAttribute("category")] public string Category { get; set; } = string.Empty;
    [DynamoDbAttribute("title")] public string Title { get; set; } = string.Empty;
}

// Single-entity table with GSI and LSI on the same entity and the default projection type.
[DynamoDbTable("corpus-orders-index")]
[GenerateEntityProperty(Name = "IndexedOrders")]
public partial class IndexedOrder
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;

    [GsiPartitionKey("status-date-index")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [GsiSortKey("status-date-index")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }

    [LsiSortKey("lsi-amount")]
    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
}
