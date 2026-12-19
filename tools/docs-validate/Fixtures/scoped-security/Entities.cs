// Fixture "scoped-security": the User entity and the page's own service types for the usage blocks of
// docs/advanced-topics/ScopedSecurity.md. User lives in a single-entity table (generated class UsersTable:
// table.Users, table.StatusIndex, table.EmailIndex, table.TenantIndex). The page's service and repository
// classes are declared in their own blocks, so the blocks that only use them (the DI setup) get a minimal copy
// here. A snippet that declares the same type shadows it.
// Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
using System.Security.Claims;
using Amazon.DynamoDBv2;
namespace DocsHarness;
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    [GsiPartitionKey("tenant-index")]
    [DynamoDbAttribute("tenantId")]
    public string TenantId { get; set; } = string.Empty;
    [GsiPartitionKey("status-index")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    [GsiPartitionKey("email-index")]
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    [DynamoDbAttribute("updatedAt")]
    public DateTime UpdatedAt { get; set; }
}
public interface ITenantScopedDynamoDbService
{
    Task<IAmazonDynamoDB> GetTenantClientAsync(string tenantId, ClaimsPrincipal user);
}
public class TenantScopedDynamoDbService : ITenantScopedDynamoDbService
{
    public Task<IAmazonDynamoDB> GetTenantClientAsync(string tenantId, ClaimsPrincipal user) =>
        Task.FromResult<IAmazonDynamoDB>(new AmazonDynamoDBClient());
}
public class UserRepository
{
    public UserRepository(UsersTable table, ITenantScopedDynamoDbService scopedService)
    {
    }
}
