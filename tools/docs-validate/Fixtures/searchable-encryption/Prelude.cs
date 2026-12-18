using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb.Providers.Encryption;
namespace DocsHarness;
/// <summary>Variables a docs snippet may use without declaring them (fixture "searchable-encryption").</summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static EmployeesTable employees = null!;
    public static FluentDynamoDbOptions options = new();
    public static IFieldEncryptor fieldEncryptor = null!;
    public static byte[] masterKey = new byte[32];
    public static string tenantId = "tenant-a";
    public static string employeeId = "e1";
}
