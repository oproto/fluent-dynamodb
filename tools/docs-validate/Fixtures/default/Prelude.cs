using Amazon.DynamoDBv2;

namespace DocsHarness;

/// <summary>
/// Variables a docs snippet may use without declaring them. Snippet wrapper classes derive from this class, so
/// a snippet's own locals and members shadow these fields. The values are never executed.
/// </summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static DocsTable table = null!;

    public static string userId = "user-123";
    public static string orderId = "order-456";
    public static string customerId = "customer-789";
    public static string tenantId = "tenant-1";
    public static string pk = "pk-value";
    public static string sk = "sk-value";

    public static User user = new();
    public static Order order = new();
}
