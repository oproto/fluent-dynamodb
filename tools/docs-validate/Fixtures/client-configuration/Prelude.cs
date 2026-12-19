using Amazon.DynamoDBv2;
using Microsoft.Extensions.DependencyInjection;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "client-configuration").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static UsersTable table = null!;
    public static IServiceCollection services = null!;
    public static string userId = "user-123";
    public static string productId = "product-1";
}
