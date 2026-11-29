using Amazon.DynamoDBv2;
using Microsoft.Extensions.Logging;
using Oproto.FluentDynamoDb.Providers.Encryption;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "getting-started").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static ILoggerFactory loggerFactory = null!;
    public static IFieldEncryptor encryptor = null!;
    public static UsersTable table = null!;
    public static UsersTable usersTable = null!;
    public static OrdersTable ordersTable = null!;
    public static ProductsTable productsTable = null!;
    public static string userId = "user-123";
    public static User user = new();
    public static User user1 = new();
    public static User user2 = new();
    public static Order order = new();
    public static Product product = new();
}
