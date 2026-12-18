using Amazon.DynamoDBv2;

namespace DocsHarness;

/// <summary>Variables a docs snippet may use without declaring them (fixture "computed-key-overloads").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static EventsTable table = null!;
    public static Event newEvent = new();
}
