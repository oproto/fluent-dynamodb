using Amazon.DynamoDBv2;
using Amazon.S3;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Oproto.FluentDynamoDb.Providers.Encryption;
namespace DocsHarness;

/// <summary>Variables a docs snippet may use without declaring them (fixture "named-blob-providers").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static IAmazonS3 s3Client = null!;
    public static IServiceCollection services = null!;
    public static ILoggerFactory loggerFactory = null!;
    public static IFieldEncryptor encryptor = null!;
}
