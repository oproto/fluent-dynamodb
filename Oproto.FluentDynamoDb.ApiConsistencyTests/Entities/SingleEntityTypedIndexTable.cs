namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;

/// <summary>
/// Single-entity table with a plain GSI (no <c>[UseProjection]</c>), so the generated index is
/// typed to the entity and the non-generic <c>Query()</c> returns <see cref="SingleEntityTypedIndexOrder"/> (issue #238).
/// </summary>
[DynamoDbTable("singleEntityTypedIndex")]
public partial class SingleEntityTypedIndexOrder
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [GsiPartitionKey("status-index")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [GsiSortKey("status-index")]
    [DynamoDbAttribute("createdAt")]
    public string CreatedAt { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}
