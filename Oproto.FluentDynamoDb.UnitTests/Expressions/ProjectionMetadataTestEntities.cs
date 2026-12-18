using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Metadata;

namespace Oproto.FluentDynamoDb.UnitTests.Expressions;

// Entities, projections and tables for ExpressionTranslatorProjectionMetadataTests (projection redesign stage 5, #259).
// Every projection here is generated from its source entity by the real source generator.

/// <summary>Generated table class of <see cref="QmOrder"/> (single-entity table).</summary>
public partial class QmOrdersTable { }

/// <summary>
/// Single-entity table with prefixed table keys, a [UseProjection] GSI with a sort key, a KeysOnly GSI
/// and an LSI.
/// </summary>
[DynamoDbTable(typeof(QmOrdersTable))]
public partial class QmOrder
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [GsiPartitionKey("status-index", Name = "StatusIndex")]
    [UseProjection(typeof(QmOrderSummary))]
    [DynamoDbAttribute("ord_status")]
    public string Status { get; set; } = string.Empty;

    [GsiSortKey("status-index")]
    [DynamoDbAttribute("created")]
    public string Created { get; set; } = string.Empty;

    [GsiPartitionKey("category-index", Name = "CategoryIndex", ProjectionType = ProjectionType.KeysOnly)]
    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;

    [DynamoDbAttribute("note")]
    public string? Note { get; set; }

    [LsiSortKey("total-index", Name = "TotalIndex")]
    [DynamoDbAttribute("ord_total")]
    public int Total { get; set; }

#pragma warning disable SEC001 // the test never encrypts: the query path only reads the property metadata
    [Encrypted]
    [Sensitive]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }
#pragma warning restore SEC001

    [DynamoDbAttribute("title")]
    public string? Title { get; set; }

    // Sensitive but not encrypted: a filter on it is allowed, and its value must be redacted in the log (#251).
    [Sensitive]
    [DynamoDbAttribute("phone")]
    public string? Phone { get; set; }
}

/// <summary>Projection declared on the status index. Holds the table keys, the status index keys, a non-key and a sensitive property.</summary>
[DynamoDbProjection(typeof(QmOrder))]
public partial class QmOrderSummary
{
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("ord_status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("created")]
    public string Created { get; set; } = string.Empty;

    [DynamoDbAttribute("ord_total")]
    public int Total { get; set; }

    [DynamoDbAttribute("title")]
    public string? Title { get; set; }

    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }

    [DynamoDbAttribute("phone")]
    public string? Phone { get; set; }
}

/// <summary>Projection without any key property.</summary>
[DynamoDbProjection(typeof(QmOrder))]
public partial class QmOrderTitleView
{
    [DynamoDbAttribute("title")]
    public string? Title { get; set; }

    [DynamoDbAttribute("ord_total")]
    public int Total { get; set; }
}

/// <summary>Generated table class of <see cref="QmEvent"/>.</summary>
public partial class QmEventsTable { }

/// <summary>Entity with a computed partition key and a prefixed sort key.</summary>
[DynamoDbTable(typeof(QmEventsTable))]
public partial class QmEvent
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("Year", "Month", Separator = "#")]
    public string Pk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public int Year { get; set; }

    [Extracted("Pk", 1)]
    public int Month { get; set; }

    [SortKey(Prefix = "EVT")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("title")]
    public string? Title { get; set; }
}

/// <summary>Projection of the computed-key entity. It includes an [Extracted] property that has no stored attribute.</summary>
[DynamoDbProjection(typeof(QmEvent))]
public partial class QmEventView
{
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    public int Year { get; set; }

    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("title")]
    public string? Title { get; set; }
}

/// <summary>Generated table class of the multi-entity table.</summary>
public partial class QmShopTable { }

/// <summary>Order of a multi-entity table. The category index is shared with <see cref="QmShopCustomer"/>.</summary>
[DynamoDbTable(typeof(QmShopTable), IsDefault = true, DiscriminatorProperty = "ord_type", DiscriminatorValue = "ORDER")]
public partial class QmShopOrder
{
    [PartitionKey(Prefix = "SHOP")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("ord_type")]
    public string Kind { get; set; } = "ORDER";

    [GsiPartitionKey("category-index", Name = "CategoryIndex")]
    [DynamoDbAttribute("category")]
    public string? Category { get; set; }

    [DynamoDbAttribute("ord_status")]
    public string? Status { get; set; }
}

/// <summary>Customer of the multi-entity table.</summary>
[DynamoDbTable(typeof(QmShopTable), DiscriminatorProperty = "ord_type", DiscriminatorValue = "CUSTOMER")]
public partial class QmShopCustomer
{
    [PartitionKey(Prefix = "SHOP")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("ord_type")]
    public string Kind { get; set; } = "CUSTOMER";

    [GsiPartitionKey("category-index")]
    [DynamoDbAttribute("category")]
    public string? Category { get; set; }

    [DynamoDbAttribute("email")]
    public string? Email { get; set; }
}

/// <summary>Discriminated projection of <see cref="QmShopOrder"/>.</summary>
[DynamoDbProjection(typeof(QmShopOrder))]
public partial class QmShopOrderView
{
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("category")]
    public string? Category { get; set; }

    [DynamoDbAttribute("ord_status")]
    public string? Status { get; set; }
}
