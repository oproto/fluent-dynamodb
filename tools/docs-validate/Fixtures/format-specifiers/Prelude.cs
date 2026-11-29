using Amazon.DynamoDBv2;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "format-specifiers").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static AppTable table = null!;
    public static string userId = "user123";
    public static string customerId = "customer123";
    public static string orderId = "order123";
    public static string productId = "prod123";
    public static string eventId = "event123";
    public static string scheduleId = "sched123";
    public static string metricId = "metric123";
    public static string accountId = "acct123";
    public static string invoiceId = "inv123";
    public static string txId = "tx123";
    public static DateTime date = new(2024, 1, 15);
    public static DateTime startDate = new(2024, 1, 1);
    public static DateTime endDate = new(2024, 1, 31);
    public static int sequenceNumber = 42;
}
