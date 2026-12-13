using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.AotTests;

/// <summary>
/// A <c>DateTimeEnforcement.Strict</c> entity (GitHub issue #330, PR 4). <see cref="AotStrictDateTimeTests"/> writes it through the
/// generated mapper in the native binary: the guard is a plain static method with no reflection, so it trims and compiles ahead of time.
/// </summary>
[DynamoDbTable("aot-strict-datetime", DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class AotStrictDateTimeItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("created", DateTimeKind = DateTimeKind.Utc)]
    public DateTime CreatedAt { get; set; }

    [DynamoDbAttribute("updated", DateTimeKind = DateTimeKind.Local)]
    public DateTime? UpdatedAt { get; set; }

    [DynamoDbAttribute("dates", DateTimeKind = DateTimeKind.Utc)]
    public List<DateTime> Dates { get; set; } = new();

    [DynamoDbAttribute("meta", DateTimeKind = DateTimeKind.Utc)]
    public Dictionary<string, DateTime> Meta { get; set; } = new();

    [DynamoDbMap]
    [DynamoDbAttribute("nested_value")]
    public AotStrictDateTimeInner? Inner { get; set; }
}

[DynamoDbEntity(DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class AotStrictDateTimeInner
{
    [DynamoDbAttribute("moment", DateTimeKind = DateTimeKind.Utc)]
    public DateTime Moment { get; set; }
}
