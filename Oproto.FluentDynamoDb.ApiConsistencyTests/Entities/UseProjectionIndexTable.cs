namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;

/// <summary>
/// Entity whose GSI uses [UseProjection], so the generator emits a typed index class
/// with generic and non-generic Query methods (issue #234).
/// </summary>
[DynamoDbTable("useProjectionIndex")]
public partial class UseProjectionIndexEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [GsiPartitionKey("status-index", Name = "StatusIndex")]
    [UseProjection(typeof(UseProjectionIndexSummary))]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// Projection used by <see cref="UseProjectionIndexEntity"/>'s status index.
/// </summary>
[DynamoDbProjection(typeof(UseProjectionIndexEntity))]
public partial class UseProjectionIndexSummary
{
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
