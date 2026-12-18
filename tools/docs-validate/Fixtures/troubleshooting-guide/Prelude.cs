using Amazon.DynamoDBv2;
using Microsoft.Extensions.Logging;

namespace DocsHarness;

/// <summary>Variables a docs snippet may use without declaring them (fixture "troubleshooting-guide").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static ILoggerFactory loggerFactory = null!;
    public static UsersTable table = null!;
    public static UsersTable _table = null!;
    public static User user = new();
    public static string userId = "user-123";
    public static string tenantId = "tenant-1";
    public static string newName = "New Name";
    public static int currentVersion = 1;
}
