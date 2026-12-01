using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
// Projections: all properties of the source, then a subset.
[DynamoDbProjection(typeof(Product))]
public partial class ProductStatusSummary
{
    [DynamoDbAttribute("pk")] public string ProductId { get; set; } = string.Empty;
    [DynamoDbAttribute("status")] public string Status { get; set; } = string.Empty;
    [DynamoDbAttribute("title")] public string Title { get; set; } = string.Empty;
    [DynamoDbAttribute("price", Format = "F2")] public decimal Price { get; set; }
    [DynamoDbAttribute("createdAt")] public DateTime CreatedAt { get; set; }
    [DynamoDbAttribute("rating")] public int? Rating { get; set; }
}
