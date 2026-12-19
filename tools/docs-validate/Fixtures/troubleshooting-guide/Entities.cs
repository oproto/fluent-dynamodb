// Fixture "troubleshooting-guide": the User entity the usage blocks of docs/TroubleshootingGuide.md work with
// (prefixed partition key, a tenant GSI and a status GSI, a version for optimistic locking) in its own
// single-entity table (generated class UsersTable: table.Users, table.TenantIndex, table.StatusIndex), and its
// projection UserSummary.
// Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

[DynamoDbTable("users")]
[Scannable]
public partial class User
{
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;

    [GsiPartitionKey("tenant-index")]
    [DynamoDbAttribute("tenantId")]
    public string TenantId { get; set; } = string.Empty;

    [GsiPartitionKey("status-index")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;

    [DynamoDbAttribute("version")]
    public int Version { get; set; }
}
[DynamoDbProjection(typeof(User))]
public partial class UserSummary
{
    public string Id { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
}
