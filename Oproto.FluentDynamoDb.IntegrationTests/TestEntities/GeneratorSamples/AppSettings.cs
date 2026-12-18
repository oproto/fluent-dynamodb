using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
[DynamoDbTable("sample-config", IsDefault = true)]
[GenerateEntityProperty(Name = "Settings")]
public partial class AppSettings
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; } = "APP_CONFIG";

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; } = "SETTINGS";

    [DynamoDbAttribute("theme")] public string Theme { get; set; } = string.Empty;
}
