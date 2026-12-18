using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
/// <summary>Prefixed keys with custom separator, constant keys.</summary>
[DynamoDbTable("sample-prefixed", IsDefault = true)]
[GenerateEntityProperty(Name = "Prefixed")]
public partial class PrefixedItem
{
    [PartitionKey(Prefix = "USER", Separator = "_")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "PROFILE", Separator = ":")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("name")] public string Name { get; set; } = string.Empty;
}
