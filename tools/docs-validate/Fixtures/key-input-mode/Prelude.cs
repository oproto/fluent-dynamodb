using Amazon.DynamoDBv2;
using Microsoft.Extensions.Logging;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "key-input-mode").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static ILoggerFactory loggerFactory = null!;
    public static OrdersTable table = null!;
    public static SimpleTable simpleTable = null!;
    public static MixedTable mixedTable = null!;
    public static string orderId = "12345";
}
