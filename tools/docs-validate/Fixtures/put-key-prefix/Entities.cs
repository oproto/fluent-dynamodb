// Fixture "put-key-prefix": the Order entity docs/core-features/PutKeyPrefixBehavior.md uses in every Put example
// (prefixed partition key "ORDER", prefixed sort key "META", a status and a total) in its own single-entity table,
// so a usage block can write `table.Orders.Put(order)` or `new OrdersTable(client, "orders", options)` without
// repeating the entity declaration shown at the top of the page.
// Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "META")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}
