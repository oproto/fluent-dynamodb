// Fixture "dynamic-fields": the entities docs/core-features/DynamicFields.md builds its examples on.
// Product and Node share one multi-entity table (generated class AppTable: table.Products, table.Nodes);
// BalanceTreeNode has its own single-entity table (generated class BalanceTreeTable). All use [EnableDynamicFields].
// Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;
[DynamoDbTable("app", IsDefault = true)]
[EnableDynamicFields]
[Scannable]
public partial class Product
{
    [PartitionKey(Prefix = "PRODUCT")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}
[DynamoDbTable("app")]
[EnableDynamicFields]
public partial class Node
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}
[DynamoDbEntity]
public partial class ChildReference
{
    [DynamoDbAttribute("subtotal")]
    public decimal Subtotal { get; set; }
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
    // The balance tree example of the same page uses the same type name for its child reference
    [DynamoDbAttribute("cst")]
    public decimal CurrentSubtreeTo { get; set; }
    [DynamoDbAttribute("csf")]
    public decimal CurrentSubtreeFrom { get; set; }
    [DynamoDbAttribute("fst")]
    public decimal FinalSubtreeTo { get; set; }
    [DynamoDbAttribute("fsf")]
    public decimal FinalSubtreeFrom { get; set; }
}
[DynamoDbTable("BalanceTree")]
[EnableDynamicFields]
public partial class BalanceTreeNode
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("v")]
    public int Version { get; set; }
    [DynamoDbAttribute("balance")]
    public decimal Balance { get; set; }
}
