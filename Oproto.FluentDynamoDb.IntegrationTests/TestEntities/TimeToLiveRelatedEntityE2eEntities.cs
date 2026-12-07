using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
/// <summary>Generated table class for the TTL with related entities end-to-end test (GitHub issue #348).</summary>
public partial class TtlRelatedE2eTable;
/// <summary>A parent with a <c>[TimeToLive]</c> property and a related collection.</summary>
[DynamoDbTable(typeof(TtlRelatedE2eTable), IsDefault = true)]
public partial class TtlRelatedParent
{
    [PartitionKey(Prefix = "C")] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey(Prefix = "I")] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [TimeToLive] [DynamoDbAttribute("ttl")] public DateTime? Expires { get; set; }
    [RelatedEntity] public List<TtlRelatedChild> Lines { get; set; } = new();
}
/// <summary>A child item of <see cref="TtlRelatedParent"/>.</summary>
[DynamoDbTable(typeof(TtlRelatedE2eTable))]
public partial class TtlRelatedChild
{
    [PartitionKey(Prefix = "C")] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey(Prefix = "L")] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
}
