using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
// Single-entity table with GSI and LSI on the same entity and the default projection type.
[DynamoDbTable("sample-orders-index")]
[GenerateEntityProperty(Name = "IndexedOrders")]
public partial class IndexedOrder
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;

    [GsiPartitionKey("status-date-index")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [GsiSortKey("status-date-index")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }

    [LsiSortKey("lsi-amount")]
    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
}
