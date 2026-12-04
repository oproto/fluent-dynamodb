using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Providers.Encryption;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "projection-models").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static TransactionsTable table = null!;
    public static ProductsTable productsTable = null!;
    public static IFieldEncryptor fieldEncryptor = null!;
    public static IBlobStorageProvider blobProvider = null!;
    public static string transactionId = "txn-123";
    public static string employeeId = "emp-123";
}
