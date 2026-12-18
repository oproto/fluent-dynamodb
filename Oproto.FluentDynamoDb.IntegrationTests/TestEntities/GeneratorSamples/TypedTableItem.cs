using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
[DynamoDbTable(typeof(CustomTable))]
[GenerateAccessors(Operations = TableOperation.Get | TableOperation.Put, Modifier = AccessModifier.Internal)]
public partial class TypedTableItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("name")] public string Name { get; set; } = string.Empty;
}
