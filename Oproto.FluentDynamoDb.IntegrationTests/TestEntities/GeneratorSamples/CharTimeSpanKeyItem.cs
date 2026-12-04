using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorSamples;
/// <summary>A bare TimeSpan sort key (stored as N) and a char partition key (stored as S).</summary>
[DynamoDbTable("sample-char-timespan-keys")]
[GenerateEntityProperty(Name = "CharTimeSpanKeyItems")]
public partial class CharTimeSpanKeyItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public char Kind { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public TimeSpan At { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
