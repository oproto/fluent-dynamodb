using Amazon.DynamoDBv2;
using Microsoft.Extensions.Logging;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "developer-guide").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static ILoggerFactory loggerFactory = null!;
    public static UsersTable table = null!;
    public static ProductsTable productsTable = null!;
    public static User user = new();
    public static User newUser = new();
    public static int currentVersion = 1;
}
