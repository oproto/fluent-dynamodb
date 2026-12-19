// Fixture "entity-specific-builders": the User, Order and Session entities docs/examples/EntitySpecificBuildersExamples.md
// builds its service classes on, each in its own single-entity table (generated classes UsersTable, OrdersTable and
// SessionsTable: table.Users, table.Orders, table.Sessions). The properties are the ones the page's update, condition
// and locking examples set. Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    [DynamoDbAttribute("username")]
    public string Username { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    [DynamoDbAttribute("phone")]
    public string? Phone { get; set; }
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    [DynamoDbAttribute("role")]
    public string Role { get; set; } = string.Empty;
    [DynamoDbAttribute("emailVerified")]
    public bool EmailVerified { get; set; }
    [DynamoDbAttribute("version")]
    public int Version { get; set; }
    [DynamoDbAttribute("loginCount")]
    public int LoginCount { get; set; }
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
    [DynamoDbAttribute("updatedAt")]
    public DateTime UpdatedAt { get; set; }
    [DynamoDbAttribute("lastLoginAt")]
    public DateTime? LastLoginAt { get; set; }
    [DynamoDbAttribute("activatedAt")]
    public DateTime? ActivatedAt { get; set; }
    [DynamoDbAttribute("deletedAt")]
    public DateTime? DeletedAt { get; set; }
    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags { get; set; } = new();
    [DynamoDbAttribute("preferences")]
    public Dictionary<string, string> Preferences { get; set; } = new();
    [DynamoDbAttribute("recentItems")]
    public List<string> RecentItems { get; set; } = new();
    [DynamoDbAttribute("metadata")]
    public Dictionary<string, string> Metadata { get; set; } = new();
    [DynamoDbAttribute("tempData")]
    public string? TempData { get; set; }
}
[DynamoDbEntity]
public partial class OrderItem
{
    [DynamoDbAttribute("productId")]
    public string ProductId { get; set; } = string.Empty;
    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}
[DynamoDbTable("orders")]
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
    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
    [DynamoDbMap]
    [DynamoDbAttribute("items")]
    public List<OrderItem> Items { get; set; } = new();
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
    [DynamoDbAttribute("updatedAt")]
    public DateTime UpdatedAt { get; set; }
    [DynamoDbAttribute("cancelledAt")]
    public DateTime? CancelledAt { get; set; }
}
[DynamoDbTable("sessions")]
public partial class Session
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string SessionId { get; set; } = string.Empty;
    [DynamoDbAttribute("userId")]
    public string UserId { get; set; } = string.Empty;
    [DynamoDbAttribute("isActive")]
    public bool IsActive { get; set; }
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
    [DynamoDbAttribute("expiresAt")]
    public DateTime ExpiresAt { get; set; }
    [DynamoDbAttribute("lastActivityAt")]
    public DateTime? LastActivityAt { get; set; }
    [DynamoDbAttribute("invalidatedAt")]
    public DateTime? InvalidatedAt { get; set; }
}
