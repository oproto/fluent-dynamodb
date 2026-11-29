// Fixture "multi-entity": the e-commerce entities docs/advanced-topics/MultiEntityTables.md builds its usage
// examples on: Order (the default entity), OrderLine, Payment and Shipment in one multi-entity table
// (generated class EcommerceTable: table.Orders, table.OrderLines, table.Payments, table.Shipments,
// table.StatusIndex). Sort keys are hierarchical ([Computed] with [Extracted] source properties), as on the page.
// Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }

    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";

    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

[DynamoDbTable("ecommerce")]
public partial class OrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}#LINE#{LineNumber:D3}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;

    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }

    [DynamoDbAttribute("productId")]
    public string ProductId { get; set; } = string.Empty;

    [DynamoDbAttribute("productName")]
    public string ProductName { get; set; } = string.Empty;

    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}

[DynamoDbTable("ecommerce")]
public partial class Payment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}#PAYMENT")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("paymentId")]
    public string PaymentId { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }

    [DynamoDbAttribute("method")]
    public string Method { get; set; } = string.Empty;

    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";

    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    [DynamoDbAttribute("processedAt")]
    public DateTime? ProcessedAt { get; set; }
}

[DynamoDbTable("ecommerce")]
public partial class Shipment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}#SHIPMENT")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("trackingNumber")]
    public string TrackingNumber { get; set; } = string.Empty;

    [DynamoDbAttribute("carrier")]
    public string Carrier { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "preparing";

    [DynamoDbAttribute("shippedAt")]
    public DateTime? ShippedAt { get; set; }

    [DynamoDbAttribute("deliveredAt")]
    public DateTime? DeliveredAt { get; set; }
}
