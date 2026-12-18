// Fixture "named-blob-providers": the entities of docs/core-features/NamedBlobProviders.md. MediaItem (table "Media", generated
// class MediaTable) with blob properties on the default, "images" and "documents" providers, TenantDocument (table
// "TenantDocuments", generated class TenantDocumentsTable) with blob properties on four providers, and the plain
// DocumentMetadata and AuditEntry types stored as JSON blobs, and the projection MediaThumbnail of MediaItem. Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

public class DocumentMetadata
{
    public string Author { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

public class AuditEntry
{
    public string Action { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
}

[DynamoDbTable("Media")]
public partial class MediaItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [BlobStorage(Provider = "images")]
    [DynamoDbAttribute("thumbnail")]
    public BlobData<byte[]> Thumbnail { get; set; }

    [BlobStorage(Provider = "documents")]
    [DynamoDbAttribute("contract")]
    public BlobData<byte[]> ContractPdf { get; set; }

    [BlobStorage]
    [DynamoDbAttribute("attachment")]
    public BlobData<byte[]> Attachment { get; set; }
}

[DynamoDbTable("TenantDocuments")]
public partial class TenantDocument
{
    [PartitionKey(Prefix = "TENANT")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "DOC")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("title")]
    public string Title { get; set; } = string.Empty;

    [BlobStorage(Provider = "compliance")]
    [DynamoDbAttribute("pdfContent")]
    public BlobData<byte[]> PdfContent { get; set; }

    [BlobStorage(Provider = "cdn")]
    [DynamoDbAttribute("thumbnail")]
    public BlobData<byte[]> Thumbnail { get; set; }

    [BlobStorage(Provider = "temp", LazyLoad = true)]
    [DynamoDbAttribute("workingCopy")]
    public BlobData<byte[]> WorkingCopy { get; set; }

    [BlobStorage]
    [JsonBlob]
    [DynamoDbAttribute("auditLog")]
    public BlobData<AuditEntry[]> AuditLog { get; set; }
}

[DynamoDbProjection(typeof(MediaItem))]
public partial class MediaThumbnail
{
    public string Pk { get; set; } = string.Empty;
    public BlobData<byte[]>? Thumbnail { get; set; }
}
