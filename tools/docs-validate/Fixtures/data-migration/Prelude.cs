using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb.Providers.Encryption;
namespace DocsHarness;
/// <summary>
/// Variables a docs snippet may use without declaring them (fixture "data-migration"). The page's console-app
/// setup declares client, encryptor and context; the snippets that continue from it find them here.
/// </summary>
public abstract class PreludeBase
{
    public static IAmazonDynamoDB client = null!;
    public static IFieldEncryptor fieldEncryptor = null!;
    public static IFieldEncryptor encryptor = null!;
    public static FieldEncryptionContext context = null!;
}
