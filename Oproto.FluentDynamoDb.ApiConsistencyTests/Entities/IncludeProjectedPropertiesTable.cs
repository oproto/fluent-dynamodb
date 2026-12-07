namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;

/// <summary>
/// Default entity of a multi-entity table whose Include GSI and Include LSI list <c>ProjectedProperties</c>
/// (issue #300). Listing the projected properties does not change the generated shape of the indexes.
/// </summary>
[DynamoDbTable("includeProjectedProperties", IsDefault = true)]
public partial class IncludeProjectedOrder
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [GsiPartitionKey("status-index", Name = "StatusIndex",
        ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.Include,
        ProjectedProperties = new[] { nameof(Total), nameof(CustomerName) })]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [LsiSortKey("created-index", Name = "CreatedIndex",
        ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.Include,
        ProjectedProperties = new[] { nameof(Total) })]
    [DynamoDbAttribute("createdAt")]
    public string CreatedAt { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }

    [DynamoDbAttribute("customer_name")]
    public string CustomerName { get; set; } = string.Empty;
}

/// <summary>
/// Second entity of the table of <see cref="IncludeProjectedOrder"/>.
/// </summary>
[DynamoDbTable("includeProjectedProperties")]
public partial class IncludeProjectedNote
{
    [PartitionKey(Prefix = "NOTE")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("text")]
    public string Text { get; set; } = string.Empty;
}
