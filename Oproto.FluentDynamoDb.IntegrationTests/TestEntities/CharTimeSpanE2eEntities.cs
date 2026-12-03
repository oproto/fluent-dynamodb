using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

/// <summary>
/// Generated table class for the char and TimeSpan end-to-end tests (GitHub issue #285).
/// </summary>
public partial class CharTimeSpanE2eTable;

/// <summary>
/// Entity with one property of every char and TimeSpan shape. The sort key is a bare <see cref="TimeSpan"/>, which
/// is stored as a DynamoDB number (the tick count), so a sort-key query returns the items in time order.
/// A <see cref="char"/> is stored as a one-character string.
/// </summary>
[DynamoDbTable(typeof(CharTimeSpanE2eTable))]
[Scannable]
public partial class CharTimeSpanE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("tk")]
    public TimeSpan At { get; set; }

    [DynamoDbAttribute("c")] public char C { get; set; }
    [DynamoDbAttribute("cN")] public char? CN { get; set; }
    [DynamoDbAttribute("ts")] public TimeSpan Ts { get; set; }
    [DynamoDbAttribute("tsN")] public TimeSpan? TsN { get; set; }
    [DynamoDbAttribute("cList")] public List<char> CList { get; set; } = new();
    [DynamoDbAttribute("tsList")] public List<TimeSpan> TsList { get; set; } = new();
}

// The view repeats every property on purpose, to compare it with the entity read.
#pragma warning disable PROJ101
/// <summary>Projection of <see cref="CharTimeSpanE2eItem"/> with the same char and TimeSpan shapes.</summary>
[DynamoDbProjection(typeof(CharTimeSpanE2eItem))]
public partial class CharTimeSpanE2eView
{
    [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("tk")] public TimeSpan At { get; set; }
    [DynamoDbAttribute("c")] public char C { get; set; }
    [DynamoDbAttribute("cN")] public char? CN { get; set; }
    [DynamoDbAttribute("ts")] public TimeSpan Ts { get; set; }
    [DynamoDbAttribute("tsN")] public TimeSpan? TsN { get; set; }
    [DynamoDbAttribute("cList")] public List<char> CList { get; set; } = new();
    [DynamoDbAttribute("tsList")] public List<TimeSpan> TsList { get; set; } = new();
}
#pragma warning restore PROJ101
