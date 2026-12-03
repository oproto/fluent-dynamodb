using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

// Entities for the aliasing end-to-end tests of projection redesign stage 4 (#265, #258).
// Reserved words ("status", "name", "type"), a hyphenated name ("user-name") and a KeysOnly index whose key
// is a reserved word go through every generated projection path.

/// <summary>Generated table class for the aliasing end-to-end tests (single-entity table).</summary>
public partial class ProjectionE2eAliasTable;

/// <summary>
/// Single-entity table with: a [UseProjection] index on a non-reserved key whose projection holds reserved
/// words and a hyphenated name, a KeysOnly index whose partition key "status" is a reserved word,
/// and a plain index.
/// </summary>
[DynamoDbTable(typeof(ProjectionE2eAliasTable))]
public partial class ProjectionE2eAliasItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [GsiPartitionKey("category-index", Name = "CategoryIndex")]
    [UseProjection(typeof(ProjectionE2eAliasSummary))]
    [DynamoDbAttribute("category")]
    public string? Category { get; set; }

    // Reserved word, partition key of a KeysOnly index
    [GsiPartitionKey("state-index", Name = "StateIndex", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
    [DynamoDbAttribute("status")]
    public string? Status { get; set; }

    // Plain index of a single-entity table: whole entities
    [GsiPartitionKey("tag-index", Name = "TagIndex")]
    [DynamoDbAttribute("tag")]
    public string? Tag { get; set; }

    // Reserved word
    [DynamoDbAttribute("name")]
    public string? Name { get; set; }

    // Hyphenated name
    [DynamoDbAttribute("user-name")]
    public string? UserName { get; set; }

    [DynamoDbAttribute("note")]
    public string? Note { get; set; }
}

/// <summary>Projection declared on the category index: reserved words and a hyphenated name.</summary>
[DynamoDbProjection(typeof(ProjectionE2eAliasItem))]
public partial class ProjectionE2eAliasSummary
{
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("category")]
    public string? Category { get; set; }

    [DynamoDbAttribute("status")]
    public string? Status { get; set; }

    [DynamoDbAttribute("name")]
    public string? Name { get; set; }

    [DynamoDbAttribute("user-name")]
    public string? UserName { get; set; }
}

/// <summary>Generated table class for the discriminated multi-entity aliasing tests.</summary>
public partial class ProjectionE2eShapeTable;

/// <summary>
/// Order of a multi-entity table. The discriminator attribute "type" is a DynamoDB reserved word and is not a key
/// attribute. The category index (shared with the customer) has [UseProjection] on this entity.
/// </summary>
[DynamoDbTable(typeof(ProjectionE2eShapeTable), IsDefault = true, DiscriminatorProperty = "type", DiscriminatorValue = "ORDER")]
public partial class ProjectionE2eShapeOrder
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("type")]
    public string Kind { get; set; } = "ORDER";

    [GsiPartitionKey("category-index", Name = "CategoryIndex")]
    [UseProjection(typeof(ProjectionE2eShapeOrderView))]
    [DynamoDbAttribute("category")]
    public string? Category { get; set; }

    [DynamoDbAttribute("status")]
    public string? Status { get; set; }

    [DynamoDbAttribute("note")]
    public string? Note { get; set; }
}

/// <summary>Customer of the same table, discriminated by "type".</summary>
[DynamoDbTable(typeof(ProjectionE2eShapeTable), DiscriminatorProperty = "type", DiscriminatorValue = "CUSTOMER")]
public partial class ProjectionE2eShapeCustomer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("type")]
    public string Kind { get; set; } = "CUSTOMER";

    [GsiPartitionKey("category-index")]
    [DynamoDbAttribute("category")]
    public string? Category { get; set; }

    [DynamoDbAttribute("email")]
    public string? Email { get; set; }
}

/// <summary>Discriminated projection: the discriminator attribute "type" is a reserved word and is requested.</summary>
[DynamoDbProjection(typeof(ProjectionE2eShapeOrder))]
public partial class ProjectionE2eShapeOrderView
{
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string? Status { get; set; }
}
