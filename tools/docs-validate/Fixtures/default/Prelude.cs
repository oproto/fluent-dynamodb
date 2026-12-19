using Amazon.DynamoDBv2;
using Amazon.S3;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace DocsHarness;

/// <summary>
/// Variables a docs snippet may use without declaring them. Snippet wrapper classes derive from this class, so
/// a snippet's own locals and members shadow these fields. The values are never executed.
/// Only ordinary domain locals and infrastructure locals belong here, never anything that would make a
/// nonexistent library API compile.
/// </summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static DocsTable table = null!;

    // Docs often name the table variable after the entity it holds
    public static DocsTable userTable = null!;
    public static DocsTable orderTable = null!;

    // Fields of the class a member-only snippet is imagined to sit in
    public static DocsTable _table = null!;
    public static IAmazonDynamoDB _client = null!;

    public static string userId = "user-123";
    public static string userId1 = "user-1";
    public static string userId2 = "user-2";
    public static string orderId = "order-456";
    public static string customerId = "customer-789";
    public static string tenantId = "tenant-1";
    public static string productId = "product-1";
    public static string eventId = "event-1";
    public static string pk = "pk-value";
    public static string sk = "sk-value";
    public static string newName = "New Name";
    public static int currentVersion = 1;
    public static int expectedVersion = 1;

    public static User user = new();
    public static User user1 = new();
    public static User user2 = new();
    public static User newUser = new();
    public static Order order = new();
    public static Product product = new();
    public static Customer customer = new();

    // Infrastructure locals used by the DI, logging, encryption and blob storage pages
    public static IServiceCollection services = null!;
    public static ILoggerFactory loggerFactory = null!;
    public static ILogger logger = null!;
    public static ILoggingBuilder logging = null!;
    public static IFieldEncryptor encryptor = null!;
    public static IAmazonS3 s3Client = null!;
}
