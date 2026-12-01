using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("street")] public string Street { get; set; } = string.Empty;
    [DynamoDbAttribute("city")] public string City { get; set; } = string.Empty;
    [DynamoDbAttribute("zip")] public int? Zip { get; set; }
    [DynamoDbAttribute("created")] public DateTime Created { get; set; }
}
