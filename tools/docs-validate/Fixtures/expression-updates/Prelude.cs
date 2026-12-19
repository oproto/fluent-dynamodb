using Amazon.DynamoDBv2;
using Microsoft.Extensions.Logging;
using Oproto.FluentDynamoDb.Providers.Encryption;
namespace DocsHarness;

/// <summary>Variables a docs snippet may use without declaring them (fixture "expression-updates").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static ILoggerFactory loggerFactory = null!;
    public static ILogger logger = null!;
    public static IFieldEncryptor encryptor = null!;
    public static UsersTable usersTable = null!;
    public static ProductsTable productsTable = null!;
    public static string userId = "user123";
}
