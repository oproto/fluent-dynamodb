using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
// Entity of the end-to-end tests of the error type that the Result terminals return for a failed condition (GitHub issue #460).
/// <summary>Generated table class of <see cref="ResultErrorE2eItem"/>.</summary>
public partial class ResultErrorE2eTable;
[DynamoDbTable(typeof(ResultErrorE2eTable))]
[UseFluentResults]
public partial class ResultErrorE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    [DynamoDbAttribute("version")]
    public int Version { get; set; }
}
