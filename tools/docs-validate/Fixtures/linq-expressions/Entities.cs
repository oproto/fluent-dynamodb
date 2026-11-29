// Fixture "linq-expressions": the User, Order and Product entities docs/core-features/LinqExpressions.md
// builds its examples on, in one multi-entity table (generated class AppTable: table.Users, table.Orders,
// table.Products). The entities match the "Example Entities" block at the top of that page.
// Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;
[DynamoDbTable("app", IsDefault = true)]
[Scannable]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    [DynamoDbAttribute("email")]
    [Sensitive]
    public string Email { get; set; } = string.Empty;
    [DynamoDbAttribute("ssn")]
    [Sensitive]
    public string SocialSecurityNumber { get; set; } = string.Empty;
    [DynamoDbAttribute("phoneNumber")]
    public string? PhoneNumber { get; set; }
    [DynamoDbAttribute("age")]
    public int Age { get; set; }
    [DynamoDbAttribute("score")]
    public int Score { get; set; }
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    [DynamoDbAttribute("type")]
    public string Type { get; set; } = string.Empty;
    [GsiPartitionKey("region-index")]
    [DynamoDbAttribute("region")]
    public string Region { get; set; } = string.Empty;
    [DynamoDbAttribute("active")]
    public bool Active { get; set; }
    [DynamoDbAttribute("premium")]
    public bool Premium { get; set; }
    [DynamoDbAttribute("deleted")]
    public bool Deleted { get; set; }
    [DynamoDbAttribute("emailVerified")]
    public bool EmailVerified { get; set; }
    [DynamoDbAttribute("deletedAt")]
    public DateTime? DeletedAt { get; set; }
    [DynamoDbAttribute("items")]
    public List<string> Items { get; set; } = new();
}
public enum OrderPriority
{
    Low,
    Normal,
    High
}
[DynamoDbTable("app")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    // ISO dates ("2024-05-17") sort correctly as strings
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string OrderDate { get; set; } = string.Empty;
    [DynamoDbAttribute("orderId")]
    public string OrderId { get; set; } = string.Empty;
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    [DynamoDbAttribute("priority")]
    public OrderPriority Priority { get; set; }
    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
    [DynamoDbAttribute("items")]
    public List<string> Items { get; set; } = new();
    [DynamoDbAttribute("createdDate")]
    public DateTime CreatedDate { get; set; }
    [DynamoDbAttribute("archived")]
    public bool Archived { get; set; }
}
[DynamoDbTable("app")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CategoryId { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string ProductId { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
