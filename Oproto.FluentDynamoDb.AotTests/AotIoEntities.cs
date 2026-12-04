using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
namespace Oproto.FluentDynamoDb.AotTests;

/// <summary>
/// Entity with an encrypted and a blob storage property, and a projection of it. The projection gets the
/// generated <c>FromDynamoDbAsync</c> that <see cref="AotProjectionTests"/> runs in the native binary.
/// </summary>
[DynamoDbTable("aot-io")]
public partial class AotIoItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("label")]
    public string Label { get; set; } = string.Empty;

#pragma warning disable SEC001 // The Kms package is deliberately not referenced: the sample only needs the attribute.
    [Encrypted]
    [DynamoDbAttribute("secret")]
    public string? Secret { get; set; }
#pragma warning restore SEC001

    [BlobStorage]
    [DynamoDbAttribute("doc")]
    public BlobData<byte[]>? Document { get; set; }

    // Nested map with an encrypted member: AotProjectionTests checks that an expression on it is rejected (#251).
    [DynamoDbMap]
    [DynamoDbAttribute("profile")]
    public AotIoProfile? Profile { get; set; }
}

[DynamoDbEntity]
public partial class AotIoProfile
{
    [DynamoDbAttribute("city")]
    public string? City { get; set; }

#pragma warning disable SEC001
    [Encrypted]
    [DynamoDbAttribute("tax_id")]
    public string? TaxId { get; set; }
#pragma warning restore SEC001
}

[DynamoDbProjection(typeof(AotIoItem))]
public partial class AotIoSummary
{
    [DynamoDbAttribute("label")]
    public string Label { get; set; } = string.Empty;

    [DynamoDbAttribute("secret")]
    public string? Secret { get; set; }

    [DynamoDbAttribute("doc")]
    public BlobData<byte[]>? Document { get; set; }
}

/// <summary>Projection without encrypted or blob properties: it inherits the default <c>FromDynamoDbAsync</c>.</summary>
[DynamoDbProjection(typeof(AotIoItem))]
public partial class AotIoPlainSummary
{
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("label")]
    public string Label { get; set; } = string.Empty;
}
