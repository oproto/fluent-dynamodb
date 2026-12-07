using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
/// <summary>An enum for the encrypted enum round trip.</summary>
public enum EncryptedShade { Red = 1, Green = 2, Blue = 3 }
/// <summary>
/// Generated table class for the encrypted enum tests (GitHub issue #314).
/// </summary>
public partial class EncryptedEnumE2eTable;
/// <summary>Entity with an <c>[Encrypted]</c> enum and an <c>[Encrypted]</c> nullable enum.</summary>
[DynamoDbTable(typeof(EncryptedEnumE2eTable))]
public partial class EncryptedEnumE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("shade")] public EncryptedShade Shade { get; set; }
    [Encrypted] [DynamoDbAttribute("shade_opt")] public EncryptedShade? ShadeOptional { get; set; }
}
