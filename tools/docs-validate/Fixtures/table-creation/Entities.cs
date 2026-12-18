// Fixture "table-creation": the User entity of docs/advanced-topics/TableCreation.md (UserId key, Name, Email, Status with
// the status-index GSI exposed as table.StatusIndex) and an Order entity (CustomerId and OrderId key), each in its own
// single-entity table (generated classes UsersTable and OrdersTable, which carry the generated CreateTableAsync and
// ValidateSchemaAsync). Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;

    [GsiPartitionKey("status-index", Name = "StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}

[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;
}
