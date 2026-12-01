using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
/// <summary>Named and positional format computed keys, format specifiers, GSI with computed key.</summary>
[DynamoDbTable("sample-invoice-lines", IsDefault = true)]
[GenerateEntityProperty(Name = "InvoiceLines")]
public partial class InvoiceLineItem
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

    [GsiPartitionKey("by-day")]
    [DynamoDbAttribute("gsi1pk")]
    [Computed("DAY#{Day:yyyy-MM-dd}")]
    public string Gsi1Pk { get; set; } = string.Empty;

    [Extracted("Gsi1Pk", 0)] public DateTime Day { get; set; }

    [GsiSortKey("by-day")]
    [DynamoDbAttribute("gsi1sk")]
    [Computed("Sequence", Format = "SEQ#{0:D4}")]
    public string Gsi1Sk { get; set; } = string.Empty;

    [Extracted("Gsi1Sk", 0)] public int Sequence { get; set; }

    [DynamoDbAttribute("amount", Format = "F2")] public decimal Amount { get; set; }
}
