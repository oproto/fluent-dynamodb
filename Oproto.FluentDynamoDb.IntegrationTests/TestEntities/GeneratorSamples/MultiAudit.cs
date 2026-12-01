using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
// Value discriminator via EntityDiscriminator shorthand.
[DynamoDbTable("sample-multi", EntityDiscriminator = "AUDIT")]
[GenerateEntityProperty(Name = "AuditEntries")]
public partial class MultiAudit
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string TenantId { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("message")] public string Message { get; set; } = string.Empty;
}
