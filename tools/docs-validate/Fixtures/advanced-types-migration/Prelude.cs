using Amazon.DynamoDBv2;
using Microsoft.Extensions.Logging;
namespace DocsHarness;

/// <summary>Variables a docs snippet may use without declaring them (fixture "advanced-types-migration").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static ProductsTable table = null!;
    public static ProductsTable _table = null!;
    public static ILogger _logger = null!;
    public static string productId = "prod-123";
    public static Product product = new();
}
