using Amazon.DynamoDBv2;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "source-generator-guide").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static TransactionsTable table = null!;
    public static Transaction transaction = new();
}
