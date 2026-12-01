using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
// Pattern discriminators on the sort key.
[DynamoDbTable("sample-multi", IsDefault = true, DiscriminatorProperty = "sk", DiscriminatorPattern = "USER#*")]
[GenerateEntityProperty(Name = "Users")]
public partial class MultiUser
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string TenantId { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("name")] public string Name { get; set; } = string.Empty;

    [GsiPartitionKey("email-index", DiscriminatorProperty = "gsi1sk", DiscriminatorPattern = "USER#*")]
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;

    [GsiSortKey("email-index")]
    [DynamoDbAttribute("gsi1sk")]
    public string EmailSort { get; set; } = string.Empty;
}
