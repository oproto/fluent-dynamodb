using Oproto.FluentDynamoDb.Attributes;


namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

/// <summary>
/// Generated table class for the single-valued [RelatedEntity] tests (GitHub issue #282).
/// </summary>
public partial class SingleRelatedTable;

/// <summary>
/// Header with single-valued related entities (exact pattern, bare form, explicit entity type, two properties of one
/// type with different patterns) next to a related collection.
/// </summary>
[DynamoDbTable(typeof(SingleRelatedTable), IsDefault = true)]
[GenerateEntityProperty(Name = "Headers")]
public partial class SingleRelatedHeader
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = "META";

    [DynamoDbAttribute("total")]
    public int Total { get; set; }

    // Exact pattern: the item whose sort key is "SHIPPING"
    [RelatedEntity("SHIPPING")]
    public SingleRelatedShipping? Ship { get; set; }

    // Bare form: the pattern is inferred from the child's sort key (BILLING#*)
    [RelatedEntity]
    public SingleRelatedBilling? Bill { get; set; }

    // Explicit entity type, with an initializer
    [RelatedEntity("PRIMARY", EntityType = typeof(SingleRelatedContact))]
    public SingleRelatedContact Primary { get; set; } = new();

    // Same type as Primary, another pattern
    [RelatedEntity("SECONDARY", EntityType = typeof(SingleRelatedContact))]
    public SingleRelatedContact? Secondary { get; set; }

    [RelatedEntity("LINE#*", EntityType = typeof(SingleRelatedLine))]
    public List<SingleRelatedLine> Lines { get; set; } = new();
}

[DynamoDbTable(typeof(SingleRelatedTable))]
[GenerateEntityProperty(Name = "Shippings")]
public partial class SingleRelatedShipping
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = "SHIPPING";

    [DynamoDbAttribute("carrier")]
    public string Carrier { get; set; } = string.Empty;
}

[DynamoDbTable(typeof(SingleRelatedTable))]
[GenerateEntityProperty(Name = "Billings")]
public partial class SingleRelatedBilling
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey(Prefix = "BILLING")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("card_last4")]
    public string CardLast4 { get; set; } = string.Empty;
}

[DynamoDbTable(typeof(SingleRelatedTable))]
[GenerateEntityProperty(Name = "Contacts")]
public partial class SingleRelatedContact
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("contact_name")]
    public string ContactName { get; set; } = string.Empty;
}

[DynamoDbTable(typeof(SingleRelatedTable))]
[GenerateEntityProperty(Name = "Lines")]
public partial class SingleRelatedLine
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey(Prefix = "LINE")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("qty")]
    public int Qty { get; set; }
}

/// <summary>
/// Generated table class for the single-valued [RelatedEntity] tests of an entity that is mapped asynchronously
/// (it has an [Encrypted] property).
/// </summary>
public partial class SingleRelatedAsyncTable;

[DynamoDbTable(typeof(SingleRelatedAsyncTable), IsDefault = true)]
[GenerateEntityProperty(Name = "Headers")]
public partial class SingleRelatedAsyncHeader
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = "META";

    [Encrypted]
    [DynamoDbAttribute("secret_note")]
    public string SecretNote { get; set; } = string.Empty;

    // Exact pattern, entity type inferred from the property type
    [RelatedEntity("SHIPPING")]
    public SingleRelatedAsyncShipping? Ship { get; set; }

    // Exact pattern, explicit entity type
    [RelatedEntity("PACKING", EntityType = typeof(SingleRelatedAsyncShipping))]
    public SingleRelatedAsyncShipping? Packing { get; set; }

    [RelatedEntity("LINE#*", EntityType = typeof(SingleRelatedAsyncLine))]
    public List<SingleRelatedAsyncLine> Lines { get; set; } = new();
}

[DynamoDbTable(typeof(SingleRelatedAsyncTable))]
[GenerateEntityProperty(Name = "Shippings")]
public partial class SingleRelatedAsyncShipping
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = "SHIPPING";

    [DynamoDbAttribute("carrier")]
    public string Carrier { get; set; } = string.Empty;
}

[DynamoDbTable(typeof(SingleRelatedAsyncTable))]
[GenerateEntityProperty(Name = "Lines")]
public partial class SingleRelatedAsyncLine
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey(Prefix = "LINE")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("qty")]
    public int Qty { get; set; }
}

/// <summary>
/// Generated table class for a single-valued [RelatedEntity] whose child has a related collection of its own.
/// </summary>
public partial class SingleRelatedNestedTable;

[DynamoDbTable(typeof(SingleRelatedNestedTable), IsDefault = true)]
[GenerateEntityProperty(Name = "Headers")]
public partial class SingleRelatedNestedHeader
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = "META";

    [RelatedEntity("DETAIL", EntityType = typeof(SingleRelatedNestedDetail))]
    public SingleRelatedNestedDetail? Detail { get; set; }
}

[DynamoDbTable(typeof(SingleRelatedNestedTable))]
[GenerateEntityProperty(Name = "Details")]
public partial class SingleRelatedNestedDetail
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = "DETAIL";

    [DynamoDbAttribute("note")]
    public string Note { get; set; } = string.Empty;

    [RelatedEntity("DETAIL#PART#*", EntityType = typeof(SingleRelatedNestedPart))]
    public List<SingleRelatedNestedPart> Parts { get; set; } = new();
}

[DynamoDbTable(typeof(SingleRelatedNestedTable))]
[GenerateEntityProperty(Name = "Parts")]
public partial class SingleRelatedNestedPart
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("part_no")]
    public string PartNo { get; set; } = string.Empty;
}
