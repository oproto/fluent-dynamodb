// Fixture "computed-key-overloads": the Event entity of docs/core-features/ComputedKeyOverloads.md (computed
// partition key from Year, Month and Day, prefixed sort key, Status and Title) in its own single-entity table
// (generated class EventsTable: table.Events, plus the table-level typed GetAsync/DeleteAsync/Get overloads that
// only single-entity tables get). Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
namespace DocsHarness;

[DynamoDbTable("events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed(nameof(Year), nameof(Month), nameof(Day), Separator = "#")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "EVT")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public int Year { get; set; }

    [Extracted("Pk", 1)]
    public int Month { get; set; }

    [Extracted("Pk", 2)]
    public int Day { get; set; }

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("title")]
    public string Title { get; set; } = string.Empty;
}
