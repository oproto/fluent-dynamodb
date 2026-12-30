using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
/// <summary>Generated table class for the empty map and list end-to-end tests (GitHub issue #471).</summary>
public partial class EmptyCollectionE2eTable;
/// <summary>A nested map with a dictionary and a list, both without an initializer.</summary>
[DynamoDbEntity]
public partial class EmptyCollectionE2eMeta
{
    [DynamoDbAttribute("label")] public string? Label { get; set; }
    [DynamoDbAttribute("counts")] public Dictionary<string, int>? Counts { get; set; }
    [DynamoDbAttribute("tags")] public List<string>? Tags { get; set; }
}
/// <summary>
/// The tag of the use case in issue #471: a usage counter and a map of counters per type (<c>ADD #uct.#type :n</c> needs the map
/// to exist). The collections have no initializer, so null (not written) and empty (written empty) are both possible.
/// </summary>
[DynamoDbTable(typeof(EmptyCollectionE2eTable))]
public partial class EmptyCollectionE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("uc")] public int UsageCount { get; set; }
    [DynamoDbAttribute("uct")] public Dictionary<string, int>? UsageByType { get; set; }
    [DynamoDbAttribute("labels")] public Dictionary<string, string>? Labels { get; set; }
    [DynamoDbAttribute("names")] public List<string>? Names { get; set; }
    [DynamoDbAttribute("sequence")] public IEnumerable<int>? Sequence { get; set; }
    [DynamoDbAttribute("slots", DateTimeKind = DateTimeKind.Utc)] public List<DateTime>? Slots { get; set; }
    [DynamoDbAttribute("tagset")] public HashSet<string>? TagSet { get; set; }
    [DynamoDbMap] [DynamoDbAttribute("meta")] public EmptyCollectionE2eMeta? Meta { get; set; }
}
