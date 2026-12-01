using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
[DynamoDbTable("sample-constant-keys", IsDefault = true)]
[GenerateEntityProperty(Name = "Customers")]
public partial class ConstantKeyCustomer
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk => "PROFILE";

    [DynamoDbAttribute("name")] public string Name { get; set; } = string.Empty;
}
