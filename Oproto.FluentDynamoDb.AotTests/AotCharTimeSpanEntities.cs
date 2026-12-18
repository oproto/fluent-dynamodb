using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.AotTests;

/// <summary>
/// Entity with char and TimeSpan in every shape (GitHub issue #285). <see cref="AotCharTimeSpanTests"/> maps it and
/// translates filters on it in the native binary.
/// </summary>
[DynamoDbTable("aot-char-timespan")]
public partial class AotCharTimeSpanItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("tk")]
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
