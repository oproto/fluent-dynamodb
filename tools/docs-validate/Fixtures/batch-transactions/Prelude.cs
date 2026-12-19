using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb.Providers.Encryption;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "batch-transactions").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static IFieldEncryptor encryptor = null!;
    public static UsersTable userTable = null!;
    public static OrdersTable orderTable = null!;
    public static OrderItemsTable orderItemTable = null!;
    public static AccountsTable accountTable = null!;
    public static ProductsTable productTable = null!;
    public static InventoryTable inventoryTable = null!;
    public static PaymentsTable paymentTable = null!;
    public static AuditTable auditTable = null!;
    public static TransactionsTable transactionTable = null!;
    public static EmailLookupTable emailIndexTable = null!;
    public static string userId = "user123";
    public static string orderId = "order456";
    public static string customerId = "customer123";
    public static string accountId = "account123";
    public static string productId = "product123";
    public static int currentVersion = 1;
    public static User user = new();
    public static User user1 = new();
    public static User user2 = new();
    public static Order order = new();
    public static AuditEntry auditEntry = new();
    public static Payment payment = new();
}
