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

/// <summary>Generated table class for the stream entity with an encrypted byte array (GitHub issue #365).</summary>
public partial class EncryptedStreamSignedTable;

/// <summary>Entity with an encrypted <c>byte[]</c> and stream conversion: the stream mapper decrypts the raw bytes.</summary>
[DynamoDbTable(typeof(EncryptedStreamSignedTable))]
[GenerateStreamConversion]
public partial class StreamSignedItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [Encrypted]
    [DynamoDbAttribute("sig_bytes")]
    public byte[]? Signature { get; set; }
}
