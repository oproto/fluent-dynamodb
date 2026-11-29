using Amazon.DynamoDBv2;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "discriminators").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static EntitiesTable table = null!;
}
