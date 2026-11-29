// Fixture "global-secondary-indexes": the entities docs/advanced-topics/GlobalSecondaryIndexes.md builds its
// query examples on. Each entity is its own single-entity table (OrdersTable, EventsTable, ...), so a usage
// block can write `table.StatusIndex.Query<Order>(...)` without repeating the entity declaration shown above it.
// Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;
[DynamoDbTable("orders")]
[Scannable]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
    [DynamoDbAttribute("customerId")]
    public string CustomerId { get; set; } = string.Empty;
    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}
[DynamoDbTable("events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string EventId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    [GsiPartitionKey("TenantTypeIndex")]
    [Computed(nameof(TenantId), nameof(EventType), Format = "TENANT#{0}#TYPE#{1}")]
    [DynamoDbAttribute("gsi1pk")]
    public string TenantTypeKey { get; set; } = string.Empty;
}
[DynamoDbTable("documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string DocumentId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    [GsiPartitionKey("TenantIndex")]
    [Computed(nameof(TenantId), Format = "TENANT#{0}")]
    [DynamoDbAttribute("gsi1pk")]
    public string TenantKey { get; set; } = string.Empty;
    [GsiSortKey("TenantIndex")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
    [DynamoDbAttribute("title")]
    public string Title { get; set; } = string.Empty;
}
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    [GsiPartitionKey("PremiumIndex")]
    [DynamoDbAttribute("premiumStatus")]
    public string? PremiumStatus { get; set; }
    [GsiSortKey("PremiumIndex")]
    [DynamoDbAttribute("premiumSince")]
    public DateTime? PremiumSince { get; set; }
}
[DynamoDbTable("relationships")]
public partial class Relationship
{
    public string UserId { get; set; } = string.Empty;
    public string FollowerId { get; set; } = string.Empty;
    [PartitionKey]
    [Computed(nameof(UserId), Format = "USER#{0}")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey]
    [Computed(nameof(FollowerId), Format = "FOLLOWER#{0}")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    [GsiPartitionKey("InvertedIndex")]
    [Computed(nameof(FollowerId), Format = "USER#{0}")]
    [DynamoDbAttribute("gsi1pk")]
    public string InvertedPk { get; set; } = string.Empty;
    [GsiSortKey("InvertedIndex")]
    [Computed(nameof(UserId), Format = "FOLLOWING#{0}")]
    [DynamoDbAttribute("gsi1sk")]
    public string InvertedSk { get; set; } = string.Empty;
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
}
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Status { get; set; } = "active";
    [GsiPartitionKey("CategoryStatusIndex")]
    [Computed(nameof(Category), nameof(Status), Format = "CATEGORY#{0}#STATUS#{1}")]
    [DynamoDbAttribute("gsi1pk")]
    public string CategoryStatusKey { get; set; } = string.Empty;
    [GsiSortKey("CategoryStatusIndex")]
    [DynamoDbAttribute("price")]
    public decimal PriceKey { get; set; }
}
[DynamoDbTable("tasks")]
public partial class WorkItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string WorkItemId { get; set; } = string.Empty;
    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("dueDate")]
    public DateTime DueDate { get; set; }
    [DynamoDbAttribute("title")]
    public string Title { get; set; } = string.Empty;
}
