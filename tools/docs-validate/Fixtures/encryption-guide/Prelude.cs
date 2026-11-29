using Amazon.DynamoDBv2;
using Amazon.KeyManagementService;
using Microsoft.Extensions.Logging;

namespace DocsHarness;

/// <summary>Variables a docs snippet may use without declaring them (fixture "encryption-guide").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static ILoggerFactory loggerFactory = null!;
    public static UsersTable table = null!;
    public static IAmazonKeyManagementService kmsClient = null!;
    public static string kmsKeyId = "arn:aws:kms:us-east-1:123456789012:key/12345678-1234-1234-1234-123456789012";
    public static byte[] key = new byte[32];
    public static byte[] iv = new byte[16];
    public static string userId = "user-123";
    public static string newSsn = "123-45-6789";
}
