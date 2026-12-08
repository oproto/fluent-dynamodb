using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
/// <summary>Generated table class for the encrypted entity of the async read path tests (GitHub issue #270).</summary>
public partial class AsyncReadEncTable;
/// <summary>Entity with an encrypted property, read through batch get, transaction get, PartiQL and the operation context.</summary>
[DynamoDbTable(typeof(AsyncReadEncTable))]
public partial class AsyncReadEncItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }
    [DynamoDbAttribute("label")]
    public string? Label { get; set; }
}
