// Fixture "batch-transactions": the entities docs/core-features/BatchOperations.md and Transactions.md build
// their examples on. Each entity is its own single-entity table (UsersTable, OrdersTable, AccountsTable, ...), so
// a usage block can write `DynamoDbBatch.Write.Add(userTable.Put(user))` across several tables without
// repeating the entity declarations shown at the top of the page. Entities follow
// .kiro/steering/entity-patterns.md.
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
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "active";
    [DynamoDbAttribute("age")]
    public int Age { get; set; }
    [DynamoDbAttribute("version")]
    public int Version { get; set; }
    [DynamoDbAttribute("updatedAt")]
    public DateTime? UpdatedAt { get; set; }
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
    public string Status { get; set; } = "pending";
}
[DynamoDbTable("order-items")]
public partial class OrderItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string ProductId { get; set; } = string.Empty;
    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
}
[DynamoDbTable("accounts")]
public partial class Account
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;
    [DynamoDbAttribute("balance")]
    public decimal Balance { get; set; }
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "active";
    [DynamoDbAttribute("version")]
    public int Version { get; set; }
    [DynamoDbAttribute("updatedAt")]
    public DateTime? UpdatedAt { get; set; }
}
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
[DynamoDbTable("inventory")]
public partial class Inventory
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
}
[DynamoDbTable("payments")]
public partial class Payment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PaymentId { get; set; } = string.Empty;
    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
}
[DynamoDbTable("audit")]
public partial class AuditEntry
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AuditId { get; set; } = Guid.NewGuid().ToString();
    [DynamoDbAttribute("action")]
    public string Action { get; set; } = string.Empty;
    [DynamoDbAttribute("userId")]
    public string UserId { get; set; } = string.Empty;
    [DynamoDbAttribute("timestamp")]
    public DateTime Timestamp { get; set; }
}
[DynamoDbTable("transactions")]
public partial class TransactionRecord
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string TransactionId { get; set; } = string.Empty;
    [DynamoDbAttribute("fromAccount")]
    public string FromAccount { get; set; } = string.Empty;
    [DynamoDbAttribute("toAccount")]
    public string ToAccount { get; set; } = string.Empty;
    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    [DynamoDbAttribute("timestamp")]
    public DateTime Timestamp { get; set; }
}
[DynamoDbTable("email-lookup")]
public partial class EmailIndex
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Email { get; set; } = string.Empty;
    [DynamoDbAttribute("userId")]
    public string UserId { get; set; } = string.Empty;
}
