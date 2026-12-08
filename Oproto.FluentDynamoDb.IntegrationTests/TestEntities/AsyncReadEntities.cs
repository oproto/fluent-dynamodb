using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
/// <summary>Generated table class for the encrypted entity of the async read path tests (GitHub issue #270).</summary>
public partial class AsyncReadEncTable;
/// <summary>Generated table class for the blob entity of the async read path tests (GitHub issue #270).</summary>
public partial class AsyncReadBlobTable;
/// <summary>Entity with an encrypted property, read through batch get, transaction get, PartiQL and the operation context.</summary>
[DynamoDbTable(typeof(AsyncReadEncTable))]
public partial class AsyncReadEncItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }
    [DynamoDbAttribute("label")]
    public string? Label { get; set; }
}
/// <summary>Entity with a blob property, read through batch get, transaction get, PartiQL and the operation context.</summary>
[DynamoDbTable(typeof(AsyncReadBlobTable))]
public partial class AsyncReadBlobItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [BlobStorage]
    [DynamoDbAttribute("doc")]
    public BlobData<byte[]>? Document { get; set; }
    [DynamoDbAttribute("label")]
    public string? Label { get; set; }
}
