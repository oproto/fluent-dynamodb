using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
// Projection of the char and TimeSpan properties.
[DynamoDbProjection(typeof(CharTimeSpanItem))]
public partial class CharTimeSpanView
{
    [DynamoDbAttribute("c")] public char C { get; set; }
    [DynamoDbAttribute("cN")] public char? CN { get; set; }
    [DynamoDbAttribute("ts")] public TimeSpan Ts { get; set; }
    [DynamoDbAttribute("tsN")] public TimeSpan? TsN { get; set; }
    [DynamoDbAttribute("cList")] public List<char> CList { get; set; } = new();
    [DynamoDbAttribute("tsList")] public List<TimeSpan> TsList { get; set; } = new();
}
