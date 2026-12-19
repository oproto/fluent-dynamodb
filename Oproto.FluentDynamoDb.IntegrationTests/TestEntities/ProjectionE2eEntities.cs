using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
/// <summary>
/// Generated table class for the projection end-to-end tests.
/// </summary>
public partial class ProjectionE2eTable;
/// <summary>
/// Entity for the projection end-to-end tests. Non-key attributes are nullable so that a
/// projection that leaves them out still hydrates. "status" and "name" are DynamoDB reserved
/// words on purpose; "category", "price" and "title" are not.
/// </summary>
[DynamoDbTable(typeof(ProjectionE2eTable))]
[Scannable]
public partial class ProjectionE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    // GSI with a declared projection: the generator emits a typed index class for it.
    [GsiPartitionKey("category-index", Name = "CategoryIndex")]
    [UseProjection(typeof(ProjectionE2eCategorySummary))]
    [DynamoDbAttribute("category")]
    public string? Category { get; set; }
    [DynamoDbAttribute("price")]
    public int? Price { get; set; }
    [DynamoDbAttribute("title")]
    public string? Title { get; set; }
    // Reserved word
    [DynamoDbAttribute("status")]
    public string? Status { get; set; }
    // Reserved word
    [DynamoDbAttribute("name")]
    public string? Name { get; set; }
}
/// <summary>Hand-written projection with non-reserved attribute names.</summary>
[DynamoDbProjection(typeof(ProjectionE2eItem))]
public partial class ProjectionE2ePriceSummary
{
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("price")]
    public int? Price { get; set; }
}
/// <summary>Projection declared on the category index. "price" is a non-key property.</summary>
[DynamoDbProjection(typeof(ProjectionE2eItem))]
public partial class ProjectionE2eCategorySummary
{
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("category")]
    public string? Category { get; set; }
    [DynamoDbAttribute("price")]
    public int? Price { get; set; }
}
/// <summary>Hand-written projection whose attributes ("status", "name") are reserved words.</summary>
[DynamoDbProjection(typeof(ProjectionE2eItem))]
public partial class ProjectionE2eReservedSummary
{
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("status")]
    public string? Status { get; set; }
    [DynamoDbAttribute("name")]
    public string? Name { get; set; }
}
