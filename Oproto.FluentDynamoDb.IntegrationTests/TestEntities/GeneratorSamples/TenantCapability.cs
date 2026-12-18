using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
[DynamoDbTable("sample-capabilities")]
[GenerateEntityProperty(Name = "TenantCapabilities")]
public partial class TenantCapability
{
    [PartitionKey(Prefix = "TENANT")] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey(Prefix = "CAP")] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("limit")] public int Limit { get; set; }
}
