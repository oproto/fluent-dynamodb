namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;

/// <summary>List and set properties for the bare update forms (GitHub issue #252): <c>Set(x => x.Tags.Append("a"))</c>.</summary>
[DynamoDbTable("listSetUpdate")]
public partial class ListSetUpdateEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("tags")]
    public List<string> Tags { get; set; } = new();

    [DynamoDbAttribute("scores")]
    public List<int> Scores { get; set; } = new();

    [DynamoDbAttribute("categories")]
    public HashSet<string> Categories { get; set; } = new();
}
