namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;

/// <summary>char and TimeSpan properties (GitHub issue #285): a char partition key and a bare TimeSpan sort key.</summary>
[DynamoDbTable("charTimeSpan")]
public partial class CharTimeSpanEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public char Kind { get; set; }

    [SortKey]
    [DynamoDbAttribute("sk")]
    public TimeSpan At { get; set; }

    [DynamoDbAttribute("c")]
    public char C { get; set; }

    [DynamoDbAttribute("cN")]
    public char? CN { get; set; }

    [DynamoDbAttribute("ts")]
    public TimeSpan Ts { get; set; }

    [DynamoDbAttribute("tsN")]
    public TimeSpan? TsN { get; set; }

    [DynamoDbAttribute("cList")]
    public List<char> CList { get; set; } = new();

    [DynamoDbAttribute("tsList")]
    public List<TimeSpan> TsList { get; set; } = new();
}
