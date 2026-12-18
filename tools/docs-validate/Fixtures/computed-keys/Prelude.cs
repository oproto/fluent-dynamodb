using Amazon.DynamoDBv2;

namespace DocsHarness;

/// <summary>Variables a docs snippet may use without declaring them (fixture "computed-keys").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static DocsTable table = null!;

    public static string userId = "user-123";
    public static string customerId = "customer-789";
    public static string tenantId = "tenant-1";
    public static string pk = "pk-value";
    public static string sk = "sk-value";
}
