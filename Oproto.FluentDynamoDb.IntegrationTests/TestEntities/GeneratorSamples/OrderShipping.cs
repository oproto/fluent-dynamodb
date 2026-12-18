using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
[DynamoDbTable("sample-orders")]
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
