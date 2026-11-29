using Amazon.DynamoDBv2;

namespace DocsHarness;

/// <summary>Variables a docs snippet may use without declaring them (fixture "manual-patterns").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static UsersTable table = null!;
    public static User user = new() { UserId = "user123", Email = "john@example.com", Name = "John Doe", Age = 30, IsActive = true };
    public static string userId = "user123";
}
