using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
// Dynamic fields.
[DynamoDbTable("sample-nodes", IsDefault = true)]
[EnableDynamicFields]
[GenerateEntityProperty(Name = "Nodes")]
public partial class TreeNode
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("v")] public int Version { get; set; }
}
