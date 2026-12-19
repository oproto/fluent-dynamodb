namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;

[DynamoDbTable("dynamicFields")]
[EnableDynamicFields]
public partial class DynamicFieldsEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;

    [DynamoDbAttribute("v")]
    public int Version { get; set; }
}
