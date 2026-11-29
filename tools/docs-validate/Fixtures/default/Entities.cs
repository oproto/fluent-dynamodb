// Sample entities for the docs snippet harness. They follow .kiro/steering/entity-patterns.md:
// partial classes, [DynamoDbTable] only, no manual IDynamoDbEntity, no manual CreatePk/CreateSk,
// key prefixes through Prefix, indexes through [GsiPartitionKey]/[GsiSortKey]/[LsiSortKey].
//
// All entities share one table ("docs", generated class DocsTable), so snippets can write
// table.Users, table.Orders, table.Products, ... exactly as the docs do.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

[DynamoDbTable("docs", IsDefault = true)]
public partial class User
{
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;

    [DynamoDbAttribute("age")]
    public int Age { get; set; }

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("count")]
    public int Count { get; set; }

    [DynamoDbAttribute("version")]
    public int Version { get; set; }

    [DynamoDbAttribute("middleName")]
    public string? MiddleName { get; set; }

    [DynamoDbAttribute("tempData")]
    public string? TempData { get; set; }

    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }

    [DynamoDbAttribute("updatedAt")]
    public DateTime UpdatedAt { get; set; }

    [DynamoDbAttribute("loginCount")]
    public int LoginCount { get; set; }

    [DynamoDbAttribute("tenantId")]
    public string TenantId { get; set; } = string.Empty;

    [DynamoDbAttribute("tags")]
    public List<string> Tags { get; set; } = new();

    [DynamoDbAttribute("categories")]
    public HashSet<string> Categories { get; set; } = new();
}

[DynamoDbTable("docs")]
public partial class Order
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;

    [GsiPartitionKey("status-index", Name = "StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [LsiSortKey("lsi1")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }

    [DynamoDbAttribute("totalAmount")]
    public decimal TotalAmount { get; set; }

    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;

    [DynamoDbAttribute("version")]
    public int Version { get; set; }

    [DynamoDbAttribute("discount")]
    public decimal? Discount { get; set; }

    [DynamoDbAttribute("cancellationReason")]
    public string? CancellationReason { get; set; }

    [DynamoDbAttribute("tags")]
    public List<string> Tags { get; set; } = new();
}

[DynamoDbTable("docs")]
public partial class OrderLine
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey(Prefix = "LINE")]
    [DynamoDbAttribute("sk")]
    public string LineId { get; set; } = string.Empty;

    [DynamoDbAttribute("productId")]
    public string ProductId { get; set; } = string.Empty;

    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
}

[DynamoDbTable("docs")]
public partial class Product
{
    [PartitionKey(Prefix = "PRODUCT")]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;

    [GsiPartitionKey("gsi1")]
    [DynamoDbAttribute("gsi1pk")]
    public string CategoryId { get; set; } = string.Empty;

    [GsiSortKey("gsi1")]
    [DynamoDbAttribute("gsi1sk")]
    public string CategorySort { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}

[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("street")]
    public string Street { get; set; } = string.Empty;

    [DynamoDbAttribute("city")]
    public string City { get; set; } = string.Empty;
}

[DynamoDbTable("docs")]
public partial class Customer
{
    [PartitionKey(Prefix = "ACCOUNT")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    // Constant sort key: Get/Delete/Update take only the partition key
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk => "PROFILE";

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbMap]
    [DynamoDbAttribute("address")]
    public Address ShippingAddress { get; set; } = new();
}

[DynamoDbTable("docs")]
[Scannable]
[GenerateEntityProperty(Name = "Logs")]
public partial class LogEntry
{
    [PartitionKey(Prefix = "LOG")]
    [DynamoDbAttribute("pk")]
    public string LogId { get; set; } = string.Empty;

    [DynamoDbAttribute("level")]
    public string Level { get; set; } = string.Empty;

    [DynamoDbAttribute("message")]
    public string Message { get; set; } = string.Empty;
}

// Composite (multi-item) entity and computed keys, as in .kiro/steering/fluentdynamodb.md
[DynamoDbTable("docs")]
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

[DynamoDbTable("docs")]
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

[DynamoDbTable("docs")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("Year", "Month", "Day", Separator = "#")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public int Year { get; set; }

    [Extracted("Pk", 1)]
    public int Month { get; set; }

    [Extracted("Pk", 2)]
    public int Day { get; set; }

    [DynamoDbAttribute("title")]
    public string Title { get; set; } = string.Empty;
}
