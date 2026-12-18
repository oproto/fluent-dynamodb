using Amazon.DynamoDBv2;
using Amazon.S3;
using Microsoft.Extensions.Logging;
using Oproto.FluentDynamoDb.Logging;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace DocsHarness;

/// <summary>Variables a docs snippet may use without declaring them (fixture "configuration").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static IAmazonS3 s3Client = null!;
    public static ILoggerFactory loggerFactory = null!;
    public static IDynamoDbLogger logger = null!;
    public static IFieldEncryptor encryptor = null!;
    public static UsersTable table = null!;
    public static string userId = "user-123";
    public static string tenantId = "tenant-1";
    public static string otherTenantId = "tenant-2";
    public static User user = new();
}
