using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Oproto.FluentDynamoDb.Logging;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace DocsHarness;

/// <summary>
/// Variables a docs snippet may use without declaring them (fixture "logging"). Snippet wrapper classes derive from
/// this class, so a snippet's own locals and members shadow these fields. The values are never executed.
/// Only ordinary domain locals and infrastructure locals belong here, never anything that would make a
/// nonexistent library API compile.
/// </summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static ProductsTable table = null!;
    public static IServiceProvider serviceProvider = null!;
    public static ILoggerFactory loggerFactory = null!;
    public static IDynamoDbLogger logger = null!;
    public static IFieldEncryptor encryptor = null!;
    public static ILoggingBuilder logging = null!;
    public static Product entity = new();
    public static Dictionary<string, AttributeValue> item = new();
    public static Dictionary<string, AttributeValue> invalidItem = new();
    public static string[] keys = Array.Empty<string>();
    public static string productId = "product-123";
    public static string userId = "user-123";
    public static string tenantId = "tenant-1";
    public static string requestId = "request-1";
    public static string propertyName = "Name";
    public static string propertyType = "String";
    public static string entityType = "Product";
    public static int eventId = 3020;
}
