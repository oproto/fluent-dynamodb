using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb.Logging;
using Oproto.FluentDynamoDb.Storage;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "dynamic-table").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static IDynamoDbLogger logger = null!;
    // The DynamicTable the DynamicTable page creates in its first block, with a string partition key "pk" and sort key "sk"
    public static DynamicTable table = null!;
}
