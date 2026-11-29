using Amazon.DynamoDBv2;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "computed-field-updates").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static ProductsTable table = null!;
    public static EventsTable eventsTable = null!;
    public static string pk = "pk-value";
    public static string sk = "sk-value";
}
