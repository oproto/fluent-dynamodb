using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
// Wildcard in the middle of the pattern (complex pattern).
[DynamoDbTable("sample-multi", DiscriminatorProperty = "sk", DiscriminatorPattern = "LOG#*#ENTRY#*")]
[GenerateEntityProperty(Name = "LogEntries")]
public partial class MultiLogEntry
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string TenantId { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("level")] public string Level { get; set; } = string.Empty;
}
