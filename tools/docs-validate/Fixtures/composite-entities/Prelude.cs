using Amazon.DynamoDBv2;
using Microsoft.Extensions.Logging;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "composite-entities").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static OrdersTable table = null!;
    public static CustomersTable customerTable = null!;
    public static TransactionsTable transactionTable = null!;
    public static ILogger _logger = null!;
    public static Order order = new();
    public static string orderId = "order123";
    public static string customerId = "customer123";
}
