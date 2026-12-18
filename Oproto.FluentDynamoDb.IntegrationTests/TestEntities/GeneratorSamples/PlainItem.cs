using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
// Table in a custom namespace, PK only, with stream conversion.
[DynamoDbTable("sample-plain", Namespace = "Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples.Tables")]
[GenerateStreamConversion]
public partial class PlainItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Id { get; set; } = string.Empty;
    [DynamoDbAttribute("name")] public string Name { get; set; } = string.Empty;
    [DynamoDbAttribute("count")] public int Count { get; set; }
}
