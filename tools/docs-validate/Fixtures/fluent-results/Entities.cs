// Fixture "fluent-results": the entities docs/core-features/FluentResults.md builds its examples on, in one
// multi-entity table (generated class AppTable: table.Users, table.Orders, table.Products, table.Accounts,
// table.Audits, table.Inventory, table.Logs, table.Stores, table.LocationIndex, table.TenantIndex). User has a tenant GSI and carries [UseFluentResults] so
// the generated *AsyncResult accessor methods can be shown. Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
using Oproto.FluentDynamoDb.Geospatial;
namespace DocsHarness;
[DynamoDbTable("app", IsDefault = true)]
[UseFluentResults(HideGeneratedAsyncMethods = false)]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    [DynamoDbAttribute("age")]
    public int Age { get; set; }
    [DynamoDbAttribute("version")]
    public int Version { get; set; }
    [DynamoDbAttribute("updatedAt")]
    public DateTime? UpdatedAt { get; set; }
    [GsiPartitionKey("tenant-index")]
    [DynamoDbAttribute("tenantId")]
    public string TenantId { get; set; } = string.Empty;
    [GsiSortKey("tenant-index")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
}
[DynamoDbTable("app")]
[Scannable]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}
[DynamoDbTable("app")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
[DynamoDbTable("app")]
public partial class Account
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;
    [DynamoDbAttribute("balance")]
    public decimal Balance { get; set; }
}
[DynamoDbTable("app")]
public partial class Audit
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AuditId { get; set; } = string.Empty;
    [DynamoDbAttribute("version")]
    public int Version { get; set; }
}
[DynamoDbTable("app")]
[GenerateEntityProperty(Name = "Inventory")]
public partial class Inventory
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string WarehouseId { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string ProductId { get; set; } = string.Empty;
    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
}
[DynamoDbTable("app")]
[Scannable]
[GenerateEntityProperty(Name = "Logs")]
public partial class LogEntry
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string LogId { get; set; } = string.Empty;
    [DynamoDbAttribute("level")]
    public string Level { get; set; } = string.Empty;
    [DynamoDbAttribute("timestamp")]
    public DateTime Timestamp { get; set; }
}
[DynamoDbTable("app")]
public partial class Store
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string StoreId { get; set; } = string.Empty;
    [DynamoDbAttribute("location")]
    public GeoLocation Location { get; set; }
    [DynamoDbAttribute("geoHashCell")]
    public string GeoHashCell { get; set; } = string.Empty;
    [DynamoDbAttribute("s2Cell")]
    public string S2Cell { get; set; } = string.Empty;
    [GsiPartitionKey("location-index")]
    [DynamoDbAttribute("h3Cell")]
    public string H3Cell { get; set; } = string.Empty;
}
