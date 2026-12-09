using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

/// <summary>
/// Second-level map of <see cref="NestedReadMeta"/> (GitHub issue #335). The attribute names are the camel-case form of the
/// property names, which is the name that an update through a nested path writes (issue #382).
/// </summary>
[DynamoDbEntity]
public partial class NestedReadInner
{
    [DynamoDbAttribute("hits")]
    public int Hits { get; set; }

    [DynamoDbAttribute("scores")]
    public List<int> Scores { get; set; } = new();
}

/// <summary>Map with a number, a list, a set, an optional string and a nested map (GitHub issue #335).</summary>
[DynamoDbEntity]
public partial class NestedReadMeta
{
    [DynamoDbAttribute("counter")]
    public int Counter { get; set; }

    [DynamoDbAttribute("keywords")]
    public List<string> Keywords { get; set; } = new();

    [DynamoDbAttribute("labels")]
    public HashSet<string> Labels { get; set; } = new();

    [DynamoDbAttribute("note")]
    public string? Note { get; set; }

    [DynamoDbMap]
    [DynamoDbAttribute("inner")]
    public NestedReadInner Inner { get; set; } = new();
}

/// <summary>Host entity for reading nested map members in update lambdas (GitHub issue #335).</summary>
[DynamoDbTable("nested-read-product", IsDefault = true)]
[GenerateEntityProperty(Name = "Entities")]
public partial class NestedReadProduct
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbMap]
    [DynamoDbAttribute("meta")]
    public NestedReadMeta Meta { get; set; } = new();
}
