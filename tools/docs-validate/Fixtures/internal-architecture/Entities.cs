// Fixture "internal-architecture": the User entity of docs/advanced-topics/InternalArchitecture.md (composite key
// TenantId + UserId, Name, Email, Status) in its own single-entity table (generated class UsersTable: table.Users),
// for the blocks that call the generated builder and direct async methods. Entities follow
// .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("tenantId")]
    public string TenantId { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("userId")]
    public string UserId { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}
