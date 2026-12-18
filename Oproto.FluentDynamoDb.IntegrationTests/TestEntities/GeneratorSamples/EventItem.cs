using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
/// <summary>Computed partition key with separator, extracted components.</summary>
[DynamoDbTable("sample-events", IsDefault = true)]
[GenerateEntityProperty(Name = "Events")]
public partial class EventItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("Year", "Month", "Day", Separator = "#")]
    public string Pk { get; set; } = string.Empty;

    [Extracted("Pk", 0)] public int Year { get; set; }
    [Extracted("Pk", 1)] public int Month { get; set; }
    [Extracted("Pk", 2)] public int Day { get; set; }

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("title")] public string Title { get; set; } = string.Empty;
}
