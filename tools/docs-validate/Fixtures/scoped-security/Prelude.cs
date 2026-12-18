using System.Security.Claims;
using Amazon.DynamoDBv2;
using Amazon.SecurityToken;
using Microsoft.Extensions.DependencyInjection;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "scoped-security").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static IAmazonDynamoDB scopedClient = null!;
    public static IServiceCollection services = null!;
    public static UsersTable table = null!;
    public static IAmazonSecurityTokenService _stsClient = null!;
    public static ITenantScopedDynamoDbService _scopedService = null!;
    public static ClaimsPrincipal currentUser = null!;
    public static DateTime credentialExpiration = DateTime.UtcNow;
    public static string userId = "user-123";
    public static string tenantId = "tenant-1";
    public static string roleArn = "arn:aws:iam::123456789012:role/TenantRole-tenant-1";
    public static string sessionName = "tenant-tenant-1-session";
    public static User user1 = new();
    public static User user2 = new();
}
