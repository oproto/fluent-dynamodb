// Fixture "computed-field-updates": the Product and Event entities of docs/core-features/ComputedFieldUpdates.md,
// each in its own single-entity table (generated classes ProductsTable: table.Products, and EventsTable:
// eventsTable.Events). Product has a computed partition key (Department, Category), a plain sort key and one
// non-key computed field (Gsi1Pk from Status and Region). Event has two non-key computed fields (Gsi1Pk from
// EventType and Status, Gsi2Pk from Year and Month). Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;
[DynamoDbTable("Products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed(nameof(Department), nameof(Category), Separator = "#")]
    public string Pk { get; set; } = string.Empty;
    [Extracted(nameof(Pk), 0)]
    public string Department { get; set; } = string.Empty;
    [Extracted(nameof(Pk), 1)]
    public string Category { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    [GsiPartitionKey("gsi1")]
    [DynamoDbAttribute("gsi1pk")]
    [Computed(nameof(Status), nameof(Region), Separator = "#")]
    public string Gsi1Pk { get; set; } = string.Empty;
    [Extracted(nameof(Gsi1Pk), 0)]
    public string Status { get; set; } = string.Empty;
    [Extracted(nameof(Gsi1Pk), 1)]
    public string Region { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}
[DynamoDbTable("Events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    [GsiPartitionKey("gsi1")]
    [DynamoDbAttribute("gsi1pk")]
    [Computed(nameof(EventType), nameof(Status), Separator = "#")]
    public string Gsi1Pk { get; set; } = string.Empty;
    [Extracted(nameof(Gsi1Pk), 0)]
    public string EventType { get; set; } = string.Empty;
    [Extracted(nameof(Gsi1Pk), 1)]
    public string Status { get; set; } = string.Empty;
    [GsiPartitionKey("gsi2")]
    [DynamoDbAttribute("gsi2pk")]
    [Computed(nameof(Year), nameof(Month), Separator = "-")]
    public string Gsi2Pk { get; set; } = string.Empty;
    [Extracted(nameof(Gsi2Pk), 0)]
    public string Year { get; set; } = string.Empty;
    [Extracted(nameof(Gsi2Pk), 1)]
    public string Month { get; set; } = string.Empty;
}
