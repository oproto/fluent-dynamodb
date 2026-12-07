// Fixture "code-examples": the TenantResource entity (computed keys, GSI) and the MetricData entity (computed
// hierarchical keys) of docs/CodeExamples.md, each in its own single-entity table (generated classes
// SaasDataTable and MetricsTable). The e-commerce and CMS entities of that page are not here: they use
// single-valued [RelatedEntity] properties whose child types the page does not declare as entities. Entities follow
// .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

[DynamoDbTable("saas_data")]
public partial class TenantResource
{
    // Computed composite keys: Pk = "{TenantId}#{ResourceType}", Sk = "{ResourceId}".
    // The source properties are filled from the key when an item is read.
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("TenantId", "ResourceType", Separator = "#")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ResourceId", Separator = "#")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public string TenantId { get; set; } = string.Empty;

    [Extracted("Pk", 1)]
    public string ResourceType { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string ResourceId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("data")]
    public string Data { get; set; } = string.Empty;

    [DynamoDbAttribute("created_at")]
    public DateTime CreatedAt { get; set; }

    [DynamoDbAttribute("updated_at")]
    public DateTime UpdatedAt { get; set; }

    // GSI for resource type queries across tenants (admin only)
    [GsiPartitionKey("ResourceTypeIndex")]
    [DynamoDbAttribute("resource_type_gsi")]
    public string ResourceTypeGsi { get; set; } = string.Empty;

    [GsiSortKey("ResourceTypeIndex")]
    [DynamoDbAttribute("created_at_gsi")]
    public DateTime CreatedAtGsi { get; set; }
}

[DynamoDbTable("metrics")]
public partial class MetricData
{
    // Source properties
    public string ServiceName { get; set; } = string.Empty;
    public string MetricName { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; }
    public string InstanceId { get; set; } = string.Empty;

    // Computed hierarchical keys
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed(nameof(ServiceName), nameof(MetricName))]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed(nameof(Timestamp), nameof(InstanceId), Format = "{0:yyyy-MM-ddTHH:mm:ss.fffZ}#{1}")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("value")]
    public double Value { get; set; }

    [DynamoDbAttribute("unit")]
    public string Unit { get; set; } = string.Empty;

    [DynamoDbAttribute("tags")]
    public Dictionary<string, string> Tags { get; set; } = new();
}
