using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
// Write transactions and scanning.
[DynamoDbTable("sample-results", IsDefault = true)]
[RequireWriteTransaction]
[Scannable]
[GenerateEntityProperty(Name = "ResultItems")]
public partial class ResultItem
{
    [PartitionKey(Prefix = "RES")] [DynamoDbAttribute("pk")] public string Id { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("version")] public int Version { get; set; }
    [DynamoDbAttribute("tags")] public HashSet<string>? Tags { get; set; }
}
