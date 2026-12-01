// Generator corpus: entities that exercise generator branches no other IntegrationTests entity reaches
// (for example enum, DateOnly/TimeOnly, complex and compound discriminators, default and lazy blob
// providers, constant keys). They are compile-time only: no test uses them and none needs DynamoDB.
// scripts/generated-output-diff.sh includes this project, so a generator refactor that changes the
// output for any of these entities shows up in its comparison.
using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorCorpus;

// Bare [RelatedEntity] inferred from the child's key structure.
[DynamoDbTable("corpus-invoices", IsDefault = true)]
[GenerateEntityProperty(Name = "Invoices")]
public partial class Invoice
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "INVOICE")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("invoiceNumber")] public string InvoiceNumber { get; set; } = string.Empty;
    [DynamoDbAttribute("issued")] public DateTime Issued { get; set; }

    [RelatedEntity]
    public List<InvoiceLine> Lines { get; set; } = new();

    // Explicit pattern with wildcard.
    [RelatedEntity("PAYMENT#*", EntityType = typeof(InvoicePayment))]
    public List<InvoicePayment>? Payments { get; set; }
}

[DynamoDbTable("corpus-invoices")]
public partial class InvoiceLine
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("INVOICE#{InvoiceId}#LINE#{LineNumber}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)] public string InvoiceId { get; set; } = string.Empty;
    [Extracted("Sk", 1)] public int LineNumber { get; set; }
    [DynamoDbAttribute("amount")] public decimal Amount { get; set; }
}

[DynamoDbTable("corpus-invoices")]
public partial class InvoicePayment
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "PAYMENT")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("method")] public string Method { get; set; } = string.Empty;
    [DynamoDbAttribute("amount")] public decimal Amount { get; set; }
}

// Parent with a single (non-collection) related entity and a collection with a parent-property placeholder.
[DynamoDbTable("corpus-orders", IsDefault = true)]
[GenerateEntityProperty(Name = "Orders")]
public partial class OrderHeader
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = "METADATA";

    [DynamoDbAttribute("customerId")] public string CustomerId { get; set; } = string.Empty;
    [DynamoDbAttribute("total")] public decimal Total { get; set; }

    [RelatedEntity("ITEM#*")]
    public List<OrderItem>? Items { get; set; }
}

[DynamoDbTable("corpus-orders")]
public partial class OrderShipping
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = "SHIPPING";

    [DynamoDbAttribute("carrier")] public string Carrier { get; set; } = string.Empty;
}

[DynamoDbTable("corpus-orders")]
public partial class OrderItem
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey(Prefix = "ITEM")]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;

    [DynamoDbAttribute("sku")] public string Sku { get; set; } = string.Empty;
    [DynamoDbAttribute("qty")] public int Quantity { get; set; }
}
