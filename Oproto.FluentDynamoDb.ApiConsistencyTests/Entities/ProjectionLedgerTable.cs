namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;

/// <summary>Table class of a multi-entity table whose entities have an exact-value discriminator.</summary>
public partial class ProjectionLedgerTable;

/// <summary>Default entity of the ledger table (discriminator value ORDER).</summary>
[DynamoDbTable(typeof(ProjectionLedgerTable), IsDefault = true, DiscriminatorProperty = "type", DiscriminatorValue = "ORDER")]
public partial class ProjectionLedgerOrder
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("type")]
    public string Kind { get; set; } = "ORDER";

    [DynamoDbAttribute("status")]
    public string? Status { get; set; }
}

/// <summary>Second entity of the ledger table (discriminator value CUSTOMER).</summary>
[DynamoDbTable(typeof(ProjectionLedgerTable), DiscriminatorProperty = "type", DiscriminatorValue = "CUSTOMER")]
public partial class ProjectionLedgerCustomer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("type")]
    public string Kind { get; set; } = "CUSTOMER";

    [DynamoDbAttribute("email")]
    public string? Email { get; set; }
}

/// <summary>
/// Projection of the discriminated order. Implements <c>IDiscriminatedProjection</c>, which
/// <c>ToDiscriminatedListAsync</c> needs.
/// </summary>
[DynamoDbProjection(typeof(ProjectionLedgerOrder))]
public partial class ProjectionLedgerOrderView
{
    public string Pk { get; set; } = string.Empty;
    public string Sk { get; set; } = string.Empty;
    public string? Status { get; set; }
}
