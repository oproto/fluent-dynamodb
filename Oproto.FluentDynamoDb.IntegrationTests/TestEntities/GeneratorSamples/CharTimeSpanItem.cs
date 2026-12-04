using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
/// <summary>
/// char and TimeSpan as plain properties, nullable, in lists, as a bare TimeSpan sort key, in an index and in
/// computed keys with extracted components. A char is stored as a one-character string, a TimeSpan as its tick count.
/// </summary>
[DynamoDbTable("sample-char-timespan", IsDefault = true)]
[GenerateEntityProperty(Name = "CharTimeSpanItems")]
public partial class CharTimeSpanItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("Duration", "Marker", Separator = "#")]
    public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0)] public TimeSpan Duration { get; set; }
    [Extracted("Pk", 1)] public char Marker { get; set; }
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("DUR#{Window}#M#{Letter}")]
    public string Sk { get; set; } = string.Empty;
    [Extracted("Sk", 0)] public TimeSpan Window { get; set; }
    [Extracted("Sk", 1)] public char Letter { get; set; }
    [DynamoDbAttribute("c")] public char C { get; set; }
    [DynamoDbAttribute("cN")] public char? CN { get; set; }
    [DynamoDbAttribute("ts")] public TimeSpan Ts { get; set; }
    [DynamoDbAttribute("tsN")] public TimeSpan? TsN { get; set; }
    [DynamoDbAttribute("cList")] public List<char> CList { get; set; } = new();
    [DynamoDbAttribute("tsList")] public List<TimeSpan> TsList { get; set; } = new();
    [GsiPartitionKey("by-length", ProjectionType = Metadata.ProjectionType.KeysOnly)]
    [DynamoDbAttribute("gpk")]
    public string Group { get; set; } = string.Empty;
    [GsiSortKey("by-length")]
    [DynamoDbAttribute("len")]
    public TimeSpan Length { get; set; }
}
