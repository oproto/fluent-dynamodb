using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

/// <summary>
/// Generated table class for the projection encryption and blob end-to-end tests.
/// </summary>
public partial class ProjectionE2eIoTable;

/// <summary>Payload stored as a JSON blob.</summary>
public class ProjectionE2ePayload
{
    public string Text { get; set; } = string.Empty;
    public int Number { get; set; }
}

// The entity has three blob properties on purpose: it trips the "design may not scale" advisory.
#pragma warning disable DYNDB027
/// <summary>
/// Entity with encrypted, blob and JSON blob properties (GitHub issues #267 and #268). Attribute names carry an
/// "m_" prefix, a leftover of the stage 3a tests, from before the default projection was aliased (stage 4).
/// They stay: the aliasing tests use other entities for reserved words.
/// The label index declares a projection with the encrypted and blob properties.
/// </summary>
[DynamoDbTable(typeof(ProjectionE2eIoTable))]
public partial class ProjectionE2eIoItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [GsiPartitionKey("label-index", Name = "LabelIndex")]
    [UseProjection(typeof(ProjectionE2eIoSummary))]
    [DynamoDbAttribute("m_label")]
    public string Label { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("m_secret")]
    public string? Secret { get; set; }

    [Encrypted]
    [DynamoDbAttribute("m_pin")]
    public int? Pin { get; set; }

    [BlobStorage]
    [DynamoDbAttribute("m_doc")]
    public BlobData<byte[]>? Document { get; set; }

    [BlobStorage(LazyLoad = true)]
    [DynamoDbAttribute("m_big")]
    public BlobData<byte[]>? Large { get; set; }

    [BlobStorage]
    [JsonBlob]
    [DynamoDbAttribute("m_body")]
    public BlobData<ProjectionE2ePayload>? Body { get; set; }
}
#pragma warning restore DYNDB027

/// <summary>Projection with the encrypted properties, the blobs and the partition key.</summary>
[DynamoDbProjection(typeof(ProjectionE2eIoItem))]
public partial class ProjectionE2eIoSummary
{
    [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("m_label")] public string Label { get; set; } = string.Empty;
    [DynamoDbAttribute("m_secret")] public string? Secret { get; set; }
    [DynamoDbAttribute("m_pin")] public int? Pin { get; set; }
    [DynamoDbAttribute("m_doc")] public BlobData<byte[]>? Document { get; set; }
    [DynamoDbAttribute("m_big")] public BlobData<byte[]>? Large { get; set; }
}

/// <summary>Projection that reads an encrypted property and omits the partition key.</summary>
[DynamoDbProjection(typeof(ProjectionE2eIoItem))]
public partial class ProjectionE2eIoNoKey
{
    [DynamoDbAttribute("m_label")] public string Label { get; set; } = string.Empty;
    [DynamoDbAttribute("m_secret")] public string? Secret { get; set; }
}

/// <summary>Projection with the JSON blob.</summary>
[DynamoDbProjection(typeof(ProjectionE2eIoItem))]
public partial class ProjectionE2eIoBody
{
    [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("m_body")] public BlobData<ProjectionE2ePayload>? Body { get; set; }
}

/// <summary>Projection without any encrypted or blob property.</summary>
[DynamoDbProjection(typeof(ProjectionE2eIoItem))]
public partial class ProjectionE2eIoPlain
{
    [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("m_label")] public string Label { get; set; } = string.Empty;
}
