// The shapes under test need a reserved-word attribute name, a Dictionary or List of a complex type and several complex properties. The
// design warnings DYNDB021, DYNDB023 and DYNDB027 are not under test here, so this file keeps the build at the warning count of develop.
#pragma warning disable DYNDB021, DYNDB023, DYNDB027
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

/// <summary>
/// A <c>Strict</c> entity with <c>DateTime</c> key components (PR 6): the key builder and the mapper check the kind in the native binary.
/// </summary>
[DynamoDbTable("aot-strict-datetime-key", DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class AotStrictDateTimeKeyItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("Day", "Marker", Separator = "#")]
    public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0, DateTimeKind = DateTimeKind.Utc)]
    public DateTime Day { get; set; }
    [Extracted("Pk", 1)]
    public string Marker { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("S#{Stamp:yyyy-MM-ddTHH:mm:ssK}#{Zone}")]
    public string Sk { get; set; } = string.Empty;
    [Extracted("Sk", 0, DateTimeKind = DateTimeKind.Local)]
    public DateTime Stamp { get; set; }
    [Extracted("Sk", 1)]
    public string Zone { get; set; } = string.Empty;
}
