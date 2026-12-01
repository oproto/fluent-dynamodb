// Generator corpus: entities that exercise generator branches no other IntegrationTests entity reaches
// (for example enum, DateOnly/TimeOnly, complex and compound discriminators, default and lazy blob
// providers, constant keys). They are compile-time only: no test uses them and none needs DynamoDB.
// scripts/generated-output-diff.sh includes this project, so a generator refactor that changes the
// output for any of these entities shows up in its comparison.
using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorCorpus;

// Pattern discriminators on the sort key.
[DynamoDbTable("corpus-multi", IsDefault = true, DiscriminatorProperty = "sk", DiscriminatorPattern = "USER#*")]
[GenerateEntityProperty(Name = "Users")]
public partial class MultiUser
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string TenantId { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("name")] public string Name { get; set; } = string.Empty;

    [GsiPartitionKey("email-index", DiscriminatorProperty = "gsi1sk", DiscriminatorPattern = "USER#*")]
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;

    [GsiSortKey("email-index")]
    [DynamoDbAttribute("gsi1sk")]
    public string EmailSort { get; set; } = string.Empty;
}

[DynamoDbTable("corpus-multi", DiscriminatorProperty = "sk", DiscriminatorPattern = "ORDER#*")]
[GenerateEntityProperty(Name = "Orders")]
public partial class MultiOrder
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string TenantId { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("total")] public decimal Total { get; set; }
    [DynamoDbAttribute("placed")] public DateTime Placed { get; set; }
}

// Value discriminator on a separate attribute.
[DynamoDbTable("corpus-multi", DiscriminatorProperty = "entity_type", DiscriminatorValue = "PRODUCT")]
[GenerateEntityProperty(Name = "Products")]
public partial class MultiProduct
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string TenantId { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("entity_type")] public string EntityType { get; set; } = "PRODUCT";
    [DynamoDbAttribute("price")] public decimal Price { get; set; }
}

// Value discriminator via EntityDiscriminator shorthand.
[DynamoDbTable("corpus-multi", EntityDiscriminator = "AUDIT")]
[GenerateEntityProperty(Name = "AuditEntries")]
public partial class MultiAudit
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string TenantId { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("message")] public string Message { get; set; } = string.Empty;
}

// Wildcard in the middle of the pattern (complex pattern).
[DynamoDbTable("corpus-multi", DiscriminatorProperty = "sk", DiscriminatorPattern = "LOG#*#ENTRY#*")]
[GenerateEntityProperty(Name = "LogEntries")]
public partial class MultiLogEntry
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string TenantId { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("level")] public string Level { get; set; } = string.Empty;
}

// Compound key discrimination: both entities share the sort key prefix, partition key prefixes differ.
[DynamoDbTable("corpus-capabilities", IsDefault = true)]
[GenerateEntityProperty(Name = "PlatformCapabilities")]
public partial class PlatformCapability
{
    [PartitionKey(Prefix = "PLATFORM")] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey(Prefix = "CAP")] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("enabled")] public bool Enabled { get; set; }
}

[DynamoDbTable("corpus-capabilities")]
[GenerateEntityProperty(Name = "TenantCapabilities")]
public partial class TenantCapability
{
    [PartitionKey(Prefix = "TENANT")] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey(Prefix = "CAP")] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("limit")] public int Limit { get; set; }
}

// Key prefix based discrimination, one entity with a bare partition key.
[DynamoDbTable("corpus-capabilities")]
[GenerateEntityProperty(Name = "GlobalCapabilities")]
public partial class GlobalCapability
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey(Prefix = "CAP")] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
