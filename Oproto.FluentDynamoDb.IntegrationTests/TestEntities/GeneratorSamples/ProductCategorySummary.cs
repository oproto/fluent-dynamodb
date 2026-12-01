using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
[DynamoDbProjection(typeof(Product))]
public partial class ProductCategorySummary
{
    [DynamoDbAttribute("category")] public string Category { get; set; } = string.Empty;
    [DynamoDbAttribute("title")] public string Title { get; set; } = string.Empty;
}
