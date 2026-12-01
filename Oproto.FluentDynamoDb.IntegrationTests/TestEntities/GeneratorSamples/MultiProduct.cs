using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
// Value discriminator on a separate attribute.
[DynamoDbTable("sample-multi", DiscriminatorProperty = "entity_type", DiscriminatorValue = "PRODUCT")]
[GenerateEntityProperty(Name = "Products")]
public partial class MultiProduct
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string TenantId { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("entity_type")] public string EntityType { get; set; } = "PRODUCT";
    [DynamoDbAttribute("price")] public decimal Price { get; set; }
}
