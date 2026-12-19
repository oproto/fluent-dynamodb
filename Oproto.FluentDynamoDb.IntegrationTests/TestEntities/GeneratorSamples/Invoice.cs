using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
// Bare [RelatedEntity] inferred from the child's key structure.
[DynamoDbTable("sample-invoices", IsDefault = true)]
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
