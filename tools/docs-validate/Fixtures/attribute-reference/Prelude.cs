using Amazon.DynamoDBv2;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "attribute-reference").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static UsersTable usersTable = null!;
    public static ProductsTable productsTable = null!;
    public static OrdersTable ordersTable = null!;
    public static FinancialTransactionsTable table = null!;
    public static string userId = "user-123";
    public static DateTime date = new(2024, 1, 15, 0, 0, 0, DateTimeKind.Utc);
    public static string accountId = "account-1";
    public static string transactionId = "txn-1";
    public static decimal newBalance = 100m;
    public static Transaction transaction = new();
    public static Transaction debitTransaction = new();
    public static Transaction creditTransaction = new();
}
