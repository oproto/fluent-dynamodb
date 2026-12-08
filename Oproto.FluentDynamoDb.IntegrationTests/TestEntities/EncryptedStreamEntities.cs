using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

/// <summary>Generated table class for the encrypted stream entity (GitHub issue #338).</summary>
public partial class EncryptedStreamTable;

/// <summary>
/// Entity with an encrypted property and stream conversion: the stream mapper has FromDynamoDbStreamAsync and
/// FromStreamImageAsync, and the sync methods throw. Read through the Lambda event types and the stream pipeline.
/// </summary>
[DynamoDbTable(typeof(EncryptedStreamTable), DiscriminatorProperty = "entity_type", DiscriminatorValue = "ENC_ITEM")]
[GenerateStreamConversion]
public partial class StreamEncItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("entity_type")]
    public string EntityType { get; set; } = "ENC_ITEM";

    [Encrypted]
    [DynamoDbAttribute("secret")]
    public string? Secret { get; set; }

    [DynamoDbAttribute("label")]
    public string? Label { get; set; }
}
