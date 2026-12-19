using Amazon.DynamoDBv2;
using Microsoft.Extensions.Logging;
namespace DocsHarness;

/// <summary>Variables a docs snippet may use without declaring them (fixture "quick-reference").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static IAmazonDynamoDB scopedClient = null!;
    public static UsersTable usersTable = null!;
    public static ProductsTable productsTable = null!;
    public static OrdersTable ordersTable = null!;
    public static InvoicesTable invoicesTable = null!;
    public static string userId = "user123";
    public static string customerId = "customer123";
    public static string pk = "product-1";
    public static string sk = "v1";
    public static User user = new();
    public static Product product = new();
    public static Order order = new();
}
