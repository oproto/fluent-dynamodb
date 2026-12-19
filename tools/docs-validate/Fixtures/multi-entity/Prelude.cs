using Amazon.DynamoDBv2;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "multi-entity").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static EcommerceTable ecommerceTable = null!;
    public static string customerId = "customer123";
    public static string orderId = "order456";
    public static Order order = new();
    public static Order order1 = new();
    public static Order order2 = new();
    public static OrderLine line = new();
    public static OrderLine line1 = new();
    public static OrderLine line2 = new();
    public static OrderLine line3 = new();
}
