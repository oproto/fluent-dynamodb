using Amazon.DynamoDBv2;
using Microsoft.Extensions.Logging;
namespace DocsHarness;

/// <summary>Variables a docs snippet may use without declaring them (fixture "schema-validation").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static UsersTable _table = null!;
    public static ILogger _logger = null!;
    public static ILoggerFactory loggerFactory = null!;
    public static string userId = "user-123";
}
