using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

/// <summary>
/// Default entity of a multi-entity table with an Include GSI and an Include LSI that list
/// <c>ProjectedProperties</c> (GitHub issue #300).
/// The listed C# property names map to the attribute names <c>total</c> and <c>cust_name</c>.
/// </summary>
[DynamoDbTable("test-include-projection", IsDefault = true)]
public partial class IncludeProjectionEntity
{
    [PartitionKey(Prefix = "INC")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [GsiPartitionKey("status-index", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.Include,
        ProjectedProperties = new[] { nameof(Total), nameof(CustomerName) })]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [LsiSortKey("created-index", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.Include,
        ProjectedProperties = new[] { nameof(Total) })]
    [DynamoDbAttribute("created_at")]
    public string CreatedAt { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }

    [DynamoDbAttribute("cust_name")]
    public string CustomerName { get; set; } = string.Empty;

    [DynamoDbAttribute("internal_note")]
    public string InternalNote { get; set; } = string.Empty;
}

/// <summary>
/// Second entity of the table of <see cref="IncludeProjectionEntity"/>.
/// </summary>
[DynamoDbTable("test-include-projection")]
public partial class IncludeProjectionNote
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
