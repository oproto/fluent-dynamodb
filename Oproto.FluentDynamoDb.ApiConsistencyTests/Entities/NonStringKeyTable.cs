namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
/// <summary>
/// Entity with a computed partition key (<c>TENANT#7#2025-03-04</c>) and a bare <see cref="DateTimeOffset"/>
/// sort key. The typed overloads take the sort key as a <see cref="DateTimeOffset"/> (issue #433).
/// </summary>
[DynamoDbTable(typeof(DayKeyTable))]
public partial class DayKeyEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("TenantId", "Day", Format = "TENANT#{0}#{1}")]
    public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0)]
    public int TenantId { get; set; }
    [Extracted("Pk", 1)]
    public DateOnly Day { get; set; }
    [SortKey]
    [DynamoDbAttribute("sk")]
    public DateTimeOffset At { get; set; }
}
/// <summary>Type-based table reference for <see cref="DayKeyEntity"/>.</summary>
public partial class DayKeyTable { }
/// <summary>
/// Entity with a bare <see cref="DateTime"/> partition key and a computed sort key. The typed overloads take the
/// partition key as a <see cref="DateTime"/> (issue #433).
/// </summary>
[DynamoDbTable(typeof(BareDateKeyTable))]
public partial class BareDateKeyEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public DateTime Day { get; set; }
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("Region", "Seq", Format = "R#{0}#{1}")]
    public string Sk { get; set; } = string.Empty;
    [Extracted("Sk", 0)]
    public string Region { get; set; } = string.Empty;
    [Extracted("Sk", 1)]
    public int Seq { get; set; }
}
/// <summary>Type-based table reference for <see cref="BareDateKeyEntity"/>.</summary>
public partial class BareDateKeyTable { }
