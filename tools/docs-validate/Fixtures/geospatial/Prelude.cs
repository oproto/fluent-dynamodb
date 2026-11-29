using Amazon.DynamoDBv2;
using Microsoft.Extensions.Logging;
namespace DocsHarness;

/// <summary>Variables a docs snippet may use without declaring them (fixture "geospatial").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static StoresTable table = null!;
    public static ILoggerFactory loggerFactory = null!;
}
