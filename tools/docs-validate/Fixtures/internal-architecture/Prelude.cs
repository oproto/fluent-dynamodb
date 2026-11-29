using Amazon.DynamoDBv2;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "internal-architecture").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static UsersTable table = null!;
    public static string tenantId = "tenant-1";
    public static string userId = "user-123";
}
