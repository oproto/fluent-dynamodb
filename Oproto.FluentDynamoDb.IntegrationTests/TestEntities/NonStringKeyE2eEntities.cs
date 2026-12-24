using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
/// <summary>Generated table class for <see cref="DayKeyE2eItem"/> (GitHub issue #433).</summary>
public partial class DayKeyE2eTable;
/// <summary>
/// Computed partition key (<c>TENANT#7#2025-03-04</c>) and a bare <see cref="DateTimeOffset"/> sort key, which is
/// stored as text. The typed <c>Get</c> and <c>Delete</c> overloads take the sort key as a <see cref="DateTimeOffset"/>.
/// </summary>
[DynamoDbTable(typeof(DayKeyE2eTable))]
public partial class DayKeyE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("TenantId", "Day", Format = "TENANT#{0}#{1}")]
    public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0)] public int TenantId { get; set; }
    [Extracted("Pk", 1)] public DateOnly Day { get; set; }
    [SortKey]
    [DynamoDbAttribute("sk")]
    public DateTimeOffset At { get; set; }
    [DynamoDbAttribute("title")] public string Title { get; set; } = string.Empty;
}
/// <summary>Generated table class for <see cref="BareKeyComputedSortE2eItem"/> (GitHub issue #433).</summary>
public partial class BareKeyComputedSortE2eTable;
/// <summary>A bare <see cref="int"/> partition key (stored as a number) and a computed sort key.</summary>
[DynamoDbTable(typeof(BareKeyComputedSortE2eTable))]
public partial class BareKeyComputedSortE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public int Number { get; set; }
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("Region", "Seq", Format = "R#{0}#{1}")]
    public string Sk { get; set; } = string.Empty;
    [Extracted("Sk", 0)] public string Region { get; set; } = string.Empty;
    [Extracted("Sk", 1)] public int Seq { get; set; }
    [DynamoDbAttribute("title")] public string Title { get; set; } = string.Empty;
}
