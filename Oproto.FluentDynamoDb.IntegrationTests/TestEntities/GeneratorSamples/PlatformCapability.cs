using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
// Compound key discrimination: both entities share the sort key prefix, partition key prefixes differ.
[DynamoDbTable("sample-capabilities", IsDefault = true)]
[GenerateEntityProperty(Name = "PlatformCapabilities")]
public partial class PlatformCapability
{
    [PartitionKey(Prefix = "PLATFORM")] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey(Prefix = "CAP")] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("enabled")] public bool Enabled { get; set; }
}
