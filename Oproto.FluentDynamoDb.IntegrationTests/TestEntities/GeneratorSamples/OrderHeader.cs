using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
// Parent with a single (non-collection) related entity and a collection with a parent-property placeholder.
[DynamoDbTable("sample-orders", IsDefault = true)]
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
