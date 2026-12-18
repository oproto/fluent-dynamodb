using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
/// <summary>
/// Generated table class for the byte[] end-to-end tests (GitHub issues #247 and #279).
/// </summary>
public partial class ByteArrayE2eTable;
/// <summary>
/// Entity with a plain <c>byte[]</c>, a nullable one and an encrypted one. A <c>byte[]</c> is stored as Binary (B).
/// </summary>
[DynamoDbTable(typeof(ByteArrayE2eTable))]
[Scannable]
public partial class ByteArrayE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("payload")] public byte[] Payload { get; set; } = Array.Empty<byte>();
    [DynamoDbAttribute("thumb")] public byte[]? Thumbnail { get; set; }
    [Encrypted] [DynamoDbAttribute("secret_bytes")] public byte[]? SecretBytes { get; set; }
}
// The view repeats every property on purpose, to compare it with the entity read.
#pragma warning disable PROJ101
/// <summary>Projection of <see cref="ByteArrayE2eItem"/> with every byte[] shape.</summary>
[DynamoDbProjection(typeof(ByteArrayE2eItem))]
public partial class ByteArrayE2eView
{
    [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("payload")] public byte[] Payload { get; set; } = Array.Empty<byte>();
    [DynamoDbAttribute("thumb")] public byte[]? Thumbnail { get; set; }
    [DynamoDbAttribute("secret_bytes")] public byte[]? SecretBytes { get; set; }
}
#pragma warning restore PROJ101
/// <summary>Generated table class for the composite entity with a byte[] property.</summary>
public partial class ByteArrayCompositeTable;
/// <summary>A header with a related collection of lines that carry a byte[].</summary>
[DynamoDbTable(typeof(ByteArrayCompositeTable), IsDefault = true)]
public partial class ByteArrayHeader
{
    [PartitionKey(Prefix = "DOC")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey(Prefix = "DOC")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("stamp")] public byte[] Stamp { get; set; } = Array.Empty<byte>();
    [RelatedEntity("DOC#*#LINE#*", EntityType = typeof(ByteArrayLine))]
    public List<ByteArrayLine> Lines { get; set; } = new();
}
/// <summary>A child item of <see cref="ByteArrayHeader"/>.</summary>
[DynamoDbTable(typeof(ByteArrayCompositeTable))]
public partial class ByteArrayLine
{
    [PartitionKey(Prefix = "DOC")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("blob")] public byte[]? Blob { get; set; }
}
