namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;

/// <summary>Second-level map for reading nested members in update lambdas (GitHub issue #335).</summary>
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

/// <summary>A map type that refers to itself: its update expressions class must not recurse when it is constructed.</summary>
[DynamoDbEntity]
public partial class NestedReadNode
{
    [DynamoDbAttribute("label")]
    public string Label { get; set; } = string.Empty;

    [DynamoDbMap]
    [DynamoDbAttribute("child")]
    public NestedReadNode? Child { get; set; }
}

/// <summary>Host entity for reading nested map members in update lambdas (GitHub issue #335).</summary>
[DynamoDbTable("nestedReadHost")]
public partial class NestedReadHost
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbMap]
    [DynamoDbAttribute("meta")]
    public NestedReadMeta Meta { get; set; } = new();

    [DynamoDbMap]
    [DynamoDbAttribute("node")]
    public NestedReadNode Node { get; set; } = new();
}
