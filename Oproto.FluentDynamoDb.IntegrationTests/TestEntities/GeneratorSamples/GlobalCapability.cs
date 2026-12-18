using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
// Key prefix based discrimination, one entity with a bare partition key.
[DynamoDbTable("sample-capabilities")]
[GenerateEntityProperty(Name = "GlobalCapabilities")]
public partial class GlobalCapability
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey(Prefix = "CAP")] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
