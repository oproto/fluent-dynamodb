// Fixture "source-generator-guide": the Transaction entity that docs/SourceGeneratorGuide.md defines in its
// "Define Your Entity" step (plain partition and sort key, a GSI with the custom property name StatusIndex) in
// its own single-entity table (generated class TransactionsTable: table.Transactions, table.StatusIndex and the
// table-level operations). Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

[DynamoDbTable("transactions")]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string TenantId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string TransactionId { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }

    [DynamoDbAttribute("description")]
    public string Description { get; set; } = string.Empty;

    // GSI with custom property name
    [GsiPartitionKey("status-index", Name = "StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [GsiSortKey("status-index")]
    [DynamoDbAttribute("created_date")]
    public DateTime CreatedDate { get; set; }
}
