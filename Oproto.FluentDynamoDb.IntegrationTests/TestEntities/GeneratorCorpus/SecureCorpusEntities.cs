// Generator corpus: entities that exercise generator branches no other IntegrationTests entity reaches
// (for example enum, DateOnly/TimeOnly, complex and compound discriminators, default and lazy blob
// providers, constant keys). They are compile-time only: no test uses them and none needs DynamoDB.
// scripts/generated-output-diff.sh includes this project, so a generator refactor that changes the
// output for any of these entities shows up in its comparison.
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.BlobStorage;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorCorpus;

/// <summary>Encrypted, sensitive and blob-storage properties of different shapes.</summary>
[DynamoDbTable("corpus-secure", IsDefault = true)]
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

    [Encrypted(KeyAlias = "alias/corpus", CacheTtlSeconds = 60)]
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
