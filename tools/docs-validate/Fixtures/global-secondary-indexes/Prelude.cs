using Amazon.DynamoDBv2;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "global-secondary-indexes").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static OrdersTable table = null!;
    public static EventsTable eventTable = null!;
    public static DocumentsTable documentTable = null!;
    public static UsersTable userTable = null!;
    public static RelationshipsTable relationshipTable = null!;
    public static ProductsTable productTable = null!;
    public static TasksTable taskTable = null!;
}
