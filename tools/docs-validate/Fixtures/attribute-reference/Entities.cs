// Fixture "attribute-reference": the entities that the usage examples of docs/reference/AttributeReference.md
// use (User with a Format attribute, Product with a Format price, the LSI Order, and the
// [RequireWriteTransaction] Transaction with its Account), each table with its own generated class
// (UsersTable, ProductsTable, OrdersTable, FinancialTransactionsTable). Entities follow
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

    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;

    [DynamoDbAttribute("created_at", Format = "o")]
    public DateTime CreatedAt { get; set; }

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}

[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Category { get; set; } = string.Empty;

    [DynamoDbAttribute("price", Format = "F2")]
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

    [LsiSortKey("orders-by-date")]
    [DynamoDbAttribute("order_date")]
    public string OrderDate { get; set; } = string.Empty;

    [LsiSortKey("orders-by-status")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}

[DynamoDbTable("FinancialTransactions", IsDefault = true)]
[RequireWriteTransaction]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string TransactionId { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
}

[DynamoDbTable("FinancialTransactions")]
public partial class Account
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string BalanceId { get; set; } = string.Empty;

    [DynamoDbAttribute("balance")]
    public decimal Balance { get; set; }
}
