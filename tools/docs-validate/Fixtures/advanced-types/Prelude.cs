using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Logging;
using Oproto.FluentDynamoDb.Providers.Encryption;
namespace DocsHarness;

/// <summary>Variables a docs snippet may use without declaring them (fixture "advanced-types").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static IAmazonDynamoDB dynamoDbClient = null!;
    public static AppTable table = null!;
    public static IBlobStorageProvider blobProvider = null!;
    public static IFieldEncryptor fieldEncryptor = null!;
    public static IDynamoDbLogger logger = null!;
    public static string productId = "prod-123";
    public static Product product = new();
    public static Document document = new();
}
