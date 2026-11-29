// Fixture "logging": the tables the logging pages (LoggingConfiguration, LoggingTroubleshooting,
// LogLevelsAndEventIds, StructuredLogging, runtime-logging-configuration) construct with different logger options:
// products (generated class ProductsTable), high-volume (HighVolumeTable) and my (MyTable), so a usage block can
// build them without repeating an entity declaration. Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}

[DynamoDbTable("high-volume")]
public partial class VolumeRecord
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
}

[DynamoDbTable("my")]
public partial class MyItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
}
