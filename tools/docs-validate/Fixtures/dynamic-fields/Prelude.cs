using Amazon.DynamoDBv2;
using Microsoft.Extensions.Logging;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "dynamic-fields").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static AppTable table = null!;
    // Field of the service class a member-only snippet of the balance tree example sits in
    public static BalanceTreeTable _table = null!;
    public static ILogger logger = null!;
    public static Product product = new();
    public static Node node = new();
    public static ChildReference childRef = new();
    public static string productId = "product-1";
    public static string tenantPk = "TENANT#t1";
    public static string pk = "pk-value";
    public static string sk = "sk-value";
    // Placeholder for the application's own rule in the balance tree example
    public static Func<string, bool> ShouldRemove = _ => false;
    public static byte[] thumbnailBytes = Array.Empty<byte>();
}
