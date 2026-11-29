using Amazon.DynamoDBv2;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "linq-expressions").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static AppTable table = null!;
    public static string userId = "USER#123";
    public static string tenantId = "TENANT#1";
    public static string customerId = "CUSTOMER#123";
    public static string categoryId = "CATEGORY#books";
}
