// Fixture "advanced-types-migration": the Product entity of docs/reference/AdvancedTypesMigration.md after Phase 1
// (the old comma-separated TagsString kept next to the new Tags set), in its own single-entity table (generated
// class ProductsTable: table.Products). The usage blocks of the later phases, the rollback strategies and the
// test examples build on this entity. Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

[DynamoDbTable("products")]
[Scannable]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("tags")]
    public string? TagsString { get; set; }

    [DynamoDbAttribute("tags_set")]
    public HashSet<string>? Tags { get; set; }
}
