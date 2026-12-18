using Amazon.DynamoDBv2;

namespace DocsHarness;

/// <summary>Variables a docs snippet may use without declaring them (fixture "expression-formatting").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static AppTable table = null!;
    public static User user = new() { UserId = "user123", Name = "Jane Doe", Status = "active" };
    public static string userId = "user123";
    public static string customerId = "customer123";
    public static string orderId = "order123";
    public static string productId = "prod123";
    public static int currentVersion = 1;
    public static int sequenceNumber = 42;
    public static decimal minTotal = 100.00m;
    public static DateTime startDate = new(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public static DateTime endDate = new(2024, 12, 31, 23, 59, 59, DateTimeKind.Utc);
}
