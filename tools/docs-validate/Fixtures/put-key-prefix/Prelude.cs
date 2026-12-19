using Amazon.DynamoDBv2;
using Microsoft.Extensions.Logging;

namespace DocsHarness;

/// <summary>Variables a docs snippet may use without declaring them (fixture "put-key-prefix").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static ILoggerFactory loggerFactory = null!;
    public static OrdersTable table = null!;
    public static Order order = new();
    public static Order anotherOrder = new();
    public static string orderId = "12345";
    public static string lineId = "abc";
    public static string metaType = "receipt";
}
