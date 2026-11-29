using Amazon.DynamoDBv2;

namespace DocsHarness;

/// <summary>Variables a docs snippet may use without declaring them (fixture "projection-models").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static TransactionsTable table = null!;
    public static ProductsTable productsTable = null!;

    public static string transactionId = "txn-123";
}
