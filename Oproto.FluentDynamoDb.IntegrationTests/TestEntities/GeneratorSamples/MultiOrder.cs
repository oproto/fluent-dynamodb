using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
[DynamoDbTable("sample-multi", DiscriminatorProperty = "sk", DiscriminatorPattern = "ORDER#*")]
[GenerateEntityProperty(Name = "Orders")]
public partial class MultiOrder
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string TenantId { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("total")] public decimal Total { get; set; }
    [DynamoDbAttribute("placed")] public DateTime Placed { get; set; }
}
