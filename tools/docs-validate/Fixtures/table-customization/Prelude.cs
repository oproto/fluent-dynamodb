using Amazon.DynamoDBv2;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "table-customization").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
}
