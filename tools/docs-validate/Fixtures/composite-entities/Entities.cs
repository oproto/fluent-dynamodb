// Fixture "composite-entities": the entities docs/advanced-topics/CompositeEntities.md builds its usage
// examples on. Three tables, each with a parent entity and the child entities that [RelatedEntity] collects:
// OrdersTable (Order with Items, OrderItem, OrderLine, Payment), CustomersTable (Address) and
// TransactionsTable (Transaction with LedgerEntries and AuditTrail, LedgerEntry, AuditEntry).
// Children share the parent's partition key and extend its sort key. Entities follow
// .kiro/steering/entity-patterns.md. Single-valued [RelatedEntity] properties are not included: the page's
// fragments for them name child types that this fixture does not declare.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;
[DynamoDbTable("orders", IsDefault = true)]
public partial class Order
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = "METADATA";
    [DynamoDbAttribute("customerId")]
    public string CustomerId { get; set; } = string.Empty;
    [DynamoDbAttribute("orderDate")]
    public DateTime OrderDate { get; set; }
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
    [DynamoDbAttribute("shippingAddress")]
    public string ShippingAddress { get; set; } = string.Empty;
    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
    [RelatedEntity("ITEM#*")]
    public List<OrderItem>? Items { get; set; }
}
[DynamoDbTable("orders")]
public partial class OrderItem
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    [SortKey(Prefix = "ITEM")]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;
    [DynamoDbAttribute("productId")]
    public string ProductId { get; set; } = string.Empty;
    [DynamoDbAttribute("productName")]
    public string ProductName { get; set; } = string.Empty;
    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
    [DynamoDbAttribute("unitPrice")]
    public decimal UnitPrice { get; set; }
    [DynamoDbAttribute("discount")]
    public decimal Discount { get; set; }
    public decimal Subtotal => (UnitPrice * Quantity) - Discount;
}
[DynamoDbTable("orders")]
public partial class OrderLine
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    [SortKey(Prefix = "LINE")]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;
    [DynamoDbAttribute("productId")]
    public string ProductId { get; set; } = string.Empty;
}
[DynamoDbTable("orders")]
public partial class Payment
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    [SortKey(Prefix = "PAYMENT")]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;
    [DynamoDbAttribute("paymentMethod")]
    public string PaymentMethod { get; set; } = string.Empty;
    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
}
[DynamoDbTable("customers")]
[GenerateEntityProperty(Name = "Addresses")]
public partial class Address
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    [SortKey(Prefix = "ADDRESS")]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;
    [DynamoDbAttribute("type")]
    public string Type { get; set; } = string.Empty;
    [DynamoDbAttribute("street")]
    public string Street { get; set; } = string.Empty;
    [DynamoDbAttribute("city")]
    public string City { get; set; } = string.Empty;
    [DynamoDbAttribute("state")]
    public string State { get; set; } = string.Empty;
    [DynamoDbAttribute("zipCode")]
    public string ZipCode { get; set; } = string.Empty;
    [DynamoDbAttribute("isDefault")]
    public bool IsDefault { get; set; }
}
[DynamoDbTable("transactions", IsDefault = true)]
public partial class Transaction
{
    [PartitionKey]
    [Computed("TENANT#{TenantId}#TXN#{TransactionId}")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0)]
    public string TenantId { get; set; } = string.Empty;
    [Extracted("Pk", 1)]
    public string TransactionId { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = "SUMMARY";
    [DynamoDbAttribute("description")]
    public string Description { get; set; } = string.Empty;
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "draft";
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
    [DynamoDbAttribute("createdBy")]
    public string CreatedBy { get; set; } = string.Empty;
    [RelatedEntity("LEDGER#*")]
    public List<LedgerEntry>? LedgerEntries { get; set; }
    [RelatedEntity("AUDIT#*")]
    public List<AuditEntry>? AuditTrail { get; set; }
}
[DynamoDbTable("transactions")]
[GenerateEntityProperty(Name = "LedgerEntries")]
public partial class LedgerEntry
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey(Prefix = "LEDGER")]
    [DynamoDbAttribute("sk")]
    public string LedgerId { get; set; } = string.Empty;
    [DynamoDbAttribute("accountId")]
    public string AccountId { get; set; } = string.Empty;
    [DynamoDbAttribute("debitAmount")]
    public decimal DebitAmount { get; set; }
    [DynamoDbAttribute("creditAmount")]
    public decimal CreditAmount { get; set; }
    [DynamoDbAttribute("description")]
    public string Description { get; set; } = string.Empty;
}
[DynamoDbTable("transactions")]
[GenerateEntityProperty(Name = "AuditEntries")]
public partial class AuditEntry
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey(Prefix = "AUDIT")]
    [DynamoDbAttribute("sk")]
    public string AuditId { get; set; } = string.Empty;
    [DynamoDbAttribute("action")]
    public string Action { get; set; } = string.Empty;
    [DynamoDbAttribute("timestamp")]
    public DateTime Timestamp { get; set; }
    [DynamoDbAttribute("userId")]
    public string UserId { get; set; } = string.Empty;
    [DynamoDbAttribute("details")]
    public string Details { get; set; } = string.Empty;
    [DynamoDbAttribute("changes")]
    public Dictionary<string, string> Changes { get; set; } = new();
}

[DynamoDbTable("transaction-summaries")]
public partial class TransactionSummary
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = "summary";
}

[DynamoDbTable("user-profiles")]
public partial class UserProfile
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = "PROFILE";
}
