// Fixture "key-input-mode": the three entities docs/core-features/KeyInputMode.md uses to show how a key prefix
// interacts with KeyInputMode. Each one is its own single-entity table, so a usage block can write
// `new OrdersTable(client, "orders", options)` without repeating the entity declaration shown above it.
// Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

// Prefixed partition key and prefixed sort key
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "LINE")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}

// No prefix on the key
[DynamoDbTable("Simple")]
public partial class SimpleEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
}

// Prefix on the partition key only
[DynamoDbTable("Mixed")]
public partial class MixedEntity
{
    [PartitionKey(Prefix = "PFX")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}
