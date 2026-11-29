using Amazon.DynamoDBv2;
using Microsoft.Extensions.Logging;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "fluent-results").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static ILogger logger = null!;
    public static AppTable table = null!;
    public static string userId = "user-123";
    public static string customerId = "customer-123";
    public static string orderId = "order-456";
    public static string productId = "product-789";
    public static string tenantId = "tenant-1";
    public static string userId1 = "user-1";
    public static string userId2 = "user-2";
    public static string userId3 = "user-3";
    public static string oldUserId = "user-0";
    public static string warehouseId = "warehouse-1";
    public static string accountId = "account-1";
    public static string auditId = "audit-1";
    public static string newName = "New Name";
    public static decimal amount = 100m;
    public static int orderQuantity = 2;
    public static int currentVersion = 3;
    public static int expectedVersion = 3;
    public static DateTime startDate = DateTime.UtcNow.AddDays(-30);
    public static DateTime cutoffDate = DateTime.UtcNow.AddDays(-7);
    public static User user = new();
    public static User newUser = new();
    public static User updatedUser = new();
    public static Order order = new();
}
