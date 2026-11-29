// Fixture "client-configuration": the single-entity tables the ClientConfiguration page creates with differently
// configured clients (users and products: generated classes UsersTable and ProductsTable), plus the helper
// classes the page declares in one block and uses in another (LocalDevelopmentSetup, MultiRegionClientFactory,
// DynamoDbClientFactory, DynamoDbConfiguration). A snippet that declares the same type shadows it.
// Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
using Amazon.DynamoDBv2;
using Microsoft.Extensions.Configuration;
namespace DocsHarness;
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
public class LocalDevelopmentSetup
{
    public IAmazonDynamoDB CreateLocalClient() =>
        new AmazonDynamoDBClient(new AmazonDynamoDBConfig { ServiceURL = "http://localhost:8000", AuthenticationRegion = "us-east-1" });
}
public class MultiRegionClientFactory
{
    public IAmazonDynamoDB GetClient(string region) => new AmazonDynamoDBClient();
}
public class DynamoDbClientFactory
{
    public IAmazonDynamoDB CreateClient() => new AmazonDynamoDBClient();
}
public static class DynamoDbConfiguration
{
    public static IAmazonDynamoDB CreateProductionClient(IConfiguration config) => new AmazonDynamoDBClient();
}
