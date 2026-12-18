using Amazon.DynamoDBv2;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "maps-lists").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static AppTable table = null!;
    public static string customerId = "customer-123";
    public static string orderId = "order-456";
    public static string productId = "product-789";
    public static string category = "electronics";
    public static string userId = "user-123";
    public static Customer customer = new();
}
