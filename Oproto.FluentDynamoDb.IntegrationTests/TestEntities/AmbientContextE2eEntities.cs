using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

/// <summary>
/// Generated table class for the ambient encryption context id end-to-end tests (GitHub issue #276), single item entity.
/// </summary>
public partial class AmbientContextE2eTable;

/// <summary>Entity with one <c>[Encrypted]</c> property, read through the single item terminals.</summary>
[DynamoDbTable(typeof(AmbientContextE2eTable))]
[Scannable]
public partial class AmbientContextE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("secret")]
    public string? Secret { get; set; }
    /// <summary>Not in the projection, so the projection does not cover every property (PROJ101).</summary>
    [DynamoDbAttribute("label")]
    public string? Label { get; set; }
}

/// <summary>Projection of <see cref="AmbientContextE2eItem"/> with the encrypted property.</summary>
[DynamoDbProjection(typeof(AmbientContextE2eItem))]
public partial class AmbientContextE2eItemView
{
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("secret")]
    public string? Secret { get; set; }
}

/// <summary>
/// Generated table class for the ambient encryption context id end-to-end tests (GitHub issue #276), composite entities.
/// </summary>
public partial class AmbientContextE2eCompositeTable;

/// <summary>Composite parent with an encrypted property and an encrypted related collection.</summary>
[DynamoDbTable(typeof(AmbientContextE2eCompositeTable), IsDefault = true)]
public partial class AmbientContextE2eCustomer
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("secret")]
    public string? Secret { get; set; }

    [RelatedEntity("CUSTOMER#*#NOTE#*", EntityType = typeof(AmbientContextE2eNote))]
    public List<AmbientContextE2eNote> Notes { get; set; } = new();
}

/// <summary>Related child of <see cref="AmbientContextE2eCustomer"/> with an encrypted property.</summary>
[DynamoDbTable(typeof(AmbientContextE2eCompositeTable))]
public partial class AmbientContextE2eNote
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("note_text")]
    public string? Text { get; set; }
}
