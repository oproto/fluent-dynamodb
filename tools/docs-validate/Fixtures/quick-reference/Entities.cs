// Fixture "quick-reference": the entities docs/QUICK_REFERENCE.md builds its operation examples on.
// User (counters, sets, lists, timestamps), Product (partition + sort key, filterable
// attributes, a GSI), Order/OrderLine (a multi-entity table) and the composite Invoice/InvoiceLine. Entities follow .kiro/steering/entity-patterns.md.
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
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("middleName")]
    public string? MiddleName { get; set; }

    [DynamoDbAttribute("tempData")]
    public string? TempData { get; set; }

    [DynamoDbAttribute("loginCount")]
    public int LoginCount { get; set; }

    [DynamoDbAttribute("version")]
    public int Version { get; set; }

    [DynamoDbAttribute("viewCount")]
    public int ViewCount { get; set; }

    [DynamoDbAttribute("credits")]
    public int Credits { get; set; }

    [DynamoDbAttribute("score")]
    public int Score { get; set; }

    [DynamoDbAttribute("balance")]
    public decimal Balance { get; set; }

    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags { get; set; } = new();

    [DynamoDbAttribute("history")]
    public List<string> History { get; set; } = new();

    [DynamoDbAttribute("recentActivity")]
    public List<string> RecentActivity { get; set; } = new();

    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }

    [DynamoDbAttribute("updatedAt")]
    public DateTime UpdatedAt { get; set; }
}

[DynamoDbTable("products")]
[Scannable]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sku { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }

    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags { get; set; } = new();

    [DynamoDbAttribute("optionalField")]
    public string? OptionalField { get; set; }

    [DynamoDbAttribute("deletedAt")]
    public DateTime? DeletedAt { get; set; }

    [GsiPartitionKey("category-index")]
    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;
}

[DynamoDbTable("orders", IsDefault = true)]
public partial class Order
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}

[DynamoDbTable("orders")]
public partial class OrderLine
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey(Prefix = "LINE")]
    [DynamoDbAttribute("sk")]
    public string LineId { get; set; } = string.Empty;

    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
}

// Composite (multi-item) entity: an invoice header and its lines share a partition key
[DynamoDbTable("invoices", IsDefault = true)]
public partial class Invoice
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "INVOICE")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("invoiceNumber")]
    public string InvoiceNumber { get; set; } = string.Empty;

    [RelatedEntity]
    public List<InvoiceLine> Lines { get; set; } = new();
}

[DynamoDbTable("invoices")]
public partial class InvoiceLine
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("INVOICE#{InvoiceId}#LINE#{LineNumber}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string InvoiceId { get; set; } = string.Empty;

    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
}
