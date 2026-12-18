using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
[DynamoDbEntity]
public partial class ChildRef
{
    [DynamoDbAttribute("amt")] public decimal Amount { get; set; }
    [DynamoDbAttribute("status")] public string Status { get; set; } = string.Empty;
}
