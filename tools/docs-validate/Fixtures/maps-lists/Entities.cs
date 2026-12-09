// Fixture "maps-lists": the Customer, Order, Product, Item and Setting entities docs/core-features/MapsAndLists.md
// builds its examples on, with their nested [DynamoDbEntity] types, in one multi-entity table (generated class
// AppTable: table.Customers, table.Orders, table.Products, table.Items, table.Settings). The entities match the
// declaration blocks of that page. Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;
[DynamoDbEntity]
public partial class Country
{
    [DynamoDbAttribute("code")]
    public string Code { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("street")]
    public string Street { get; set; } = string.Empty;
    [DynamoDbAttribute("city")]
    public string City { get; set; } = string.Empty;
    [DynamoDbAttribute("state")]
    public string State { get; set; } = string.Empty;
    [DynamoDbAttribute("zipCode")]
    public string ZipCode { get; set; } = string.Empty;
    [DynamoDbMap]
    [DynamoDbAttribute("country")]
    public Country Country { get; set; } = new();
}
[DynamoDbEntity]
public partial class LineItem
{
    [DynamoDbAttribute("productId")]
    public string ProductId { get; set; } = string.Empty;
    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}
[DynamoDbEntity]
public partial class Metadata
{
    [DynamoDbAttribute("keywords")]
    public List<string> Keywords { get; set; } = new();
    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags { get; set; } = new();
}
[DynamoDbEntity]
public partial class Stats
{
    [DynamoDbAttribute("viewCount")]
    public int ViewCount { get; set; }
    [DynamoDbAttribute("likeCount")]
    public int LikeCount { get; set; }
}
[DynamoDbEntity]
public partial class Metrics
{
    [DynamoDbAttribute("score")]
    public int Score { get; set; }
}
[DynamoDbEntity]
public partial class Preferences
{
    [DynamoDbAttribute("notificationsEnabled")]
    public bool NotificationsEnabled { get; set; }
}
[DynamoDbTable("app", IsDefault = true)]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    [DynamoDbAttribute("version")]
    public int Version { get; set; }
    [DynamoDbMap]
    [DynamoDbAttribute("address")]
    public Address ShippingAddress { get; set; } = new();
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
    [DynamoDbMap]
    [DynamoDbAttribute("shippingAddress")]
    public Address ShippingAddress { get; set; } = new();
}
[DynamoDbTable("app")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    [DynamoDbAttribute("tags")]
    public List<string> Tags { get; set; } = new();
    [DynamoDbAttribute("categories")]
    public HashSet<string> Categories { get; set; } = new();
    [DynamoDbAttribute("specs")]
    public Dictionary<string, string> Specs { get; set; } = new();
    [DynamoDbAttribute("relatedIds")]
    public HashSet<int> RelatedProductIds { get; set; } = new();
    [DynamoDbMap]
    [DynamoDbAttribute("lineItems")]
    public List<LineItem> LineItems { get; set; } = new();
    [DynamoDbMap]
    [DynamoDbAttribute("metadata")]
    public Metadata Metadata { get; set; } = new();
    [DynamoDbMap]
    [DynamoDbAttribute("stats")]
    public Stats Stats { get; set; } = new();
}
[DynamoDbTable("app")]
public partial class Item
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Category { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string ItemId { get; set; } = string.Empty;
    [DynamoDbAttribute("tags")]
    public List<string> Tags { get; set; } = new();
    [DynamoDbMap]
    [DynamoDbAttribute("metrics")]
    public Metrics Metrics { get; set; } = new();
}
[DynamoDbTable("app")]
public partial class Setting
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    [DynamoDbMap]
    [DynamoDbAttribute("preferences")]
    public Preferences Preferences { get; set; } = new();
}
