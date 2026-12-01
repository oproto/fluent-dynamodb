using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
/// <summary>Encrypted, sensitive and blob-storage properties of different shapes.</summary>
[DynamoDbTable("sample-secure", IsDefault = true)]
[GenerateEntityProperty(Name = "SecureItems")]
public partial class SecureItem
{
    [PartitionKey(Prefix = "SEC")]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sort { get; set; } = string.Empty;

    [DynamoDbAttribute("name")] public string Name { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }

    [Encrypted(KeyAlias = "alias/sample", CacheTtlSeconds = 60)]
    [Sensitive]
    [DynamoDbAttribute("card")]
    public string Card { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("salary", Format = "F2")]
    public decimal? Salary { get; set; }

    [Encrypted]
    [DynamoDbAttribute("age")]
    public int Age { get; set; }

    [Encrypted]
    [DynamoDbAttribute("birth")]
    public DateTime? Birth { get; set; }

    [Sensitive]
    [DynamoDbAttribute("notes")]
    public string? Notes { get; set; }

    [BlobStorage]
    [DynamoDbAttribute("docRef")]
    public BlobData<byte[]>? Document { get; set; }

    [BlobStorage(Provider = "images")]
    [DynamoDbAttribute("imgRef")]
    public BlobData<byte[]>? Image { get; set; }

    [BlobStorage(LazyLoad = true)]
    [DynamoDbAttribute("lazyRef")]
    public BlobData<byte[]>? Lazy { get; set; }
}
