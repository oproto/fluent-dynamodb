// The shapes under test need a reserved-word attribute name, a Dictionary or List of a complex type and several complex properties. The
// design warnings DYNDB021, DYNDB023 and DYNDB027 are not under test here, so this file keeps the build at the warning count of develop.
#pragma warning disable DYNDB021, DYNDB023, DYNDB027
using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.UnitTests.DateTimeStrict;

// GitHub issue #330, PR 4: entities of DateTimeEnforcement.Strict for attribute values. Each Strict entity has a Lenient twin with
// the same members, so a test can compare the item that a value that passes the check writes with the item of Lenient.

/// <summary>Every shape of a scalar and a collection, each declared with a kind: the item of a value that passes is the item of the Lenient twin.</summary>
public partial class StrictKindsTable;
[DynamoDbTable(typeof(StrictKindsTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictKinds
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("utc_value", DateTimeKind = DateTimeKind.Utc)] public DateTime UtcValue { get; set; }
    [DynamoDbAttribute("local_value", DateTimeKind = DateTimeKind.Local)] public DateTime LocalValue { get; set; }
    [DynamoDbAttribute("wall_value", DateTimeKind = DateTimeKind.Unspecified)] public DateTime WallValue { get; set; }
    [DynamoDbAttribute("utc_maybe", DateTimeKind = DateTimeKind.Utc)] public DateTime? UtcMaybe { get; set; }
    [DynamoDbAttribute("utc_day", DateTimeKind = DateTimeKind.Utc, Format = "yyyy-MM-dd")] public DateTime UtcDay { get; set; }
    [DynamoDbAttribute("utc_round", DateTimeKind = DateTimeKind.Utc, Format = "o")] public DateTime UtcRound { get; set; }
    [Sensitive] [DynamoDbAttribute("private_utc", DateTimeKind = DateTimeKind.Utc)] public DateTime PrivateUtc { get; set; }
    [DynamoDbAttribute("dates", DateTimeKind = DateTimeKind.Utc)] public List<DateTime> Dates { get; set; } = new();
    [DynamoDbAttribute("sequence", DateTimeKind = DateTimeKind.Utc)] public IEnumerable<DateTime> Sequence { get; set; } = new List<DateTime>();
    [Sensitive] [DynamoDbAttribute("private_dates", DateTimeKind = DateTimeKind.Utc)] public List<DateTime> PrivateDates { get; set; } = new();
    [DynamoDbAttribute("meta", DateTimeKind = DateTimeKind.Utc)] public Dictionary<string, DateTime> Meta { get; set; } = new();
    [Sensitive] [DynamoDbAttribute("private_meta", DateTimeKind = DateTimeKind.Local)] public Dictionary<string, DateTime> PrivateMeta { get; set; } = new();
}

public partial class LenientKindsTable;
[DynamoDbTable(typeof(LenientKindsTable))]
public partial class LenientKinds
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("utc_value", DateTimeKind = DateTimeKind.Utc)] public DateTime UtcValue { get; set; }
    [DynamoDbAttribute("local_value", DateTimeKind = DateTimeKind.Local)] public DateTime LocalValue { get; set; }
    [DynamoDbAttribute("wall_value", DateTimeKind = DateTimeKind.Unspecified)] public DateTime WallValue { get; set; }
    [DynamoDbAttribute("utc_maybe", DateTimeKind = DateTimeKind.Utc)] public DateTime? UtcMaybe { get; set; }
    [DynamoDbAttribute("utc_day", DateTimeKind = DateTimeKind.Utc, Format = "yyyy-MM-dd")] public DateTime UtcDay { get; set; }
    [DynamoDbAttribute("utc_round", DateTimeKind = DateTimeKind.Utc, Format = "o")] public DateTime UtcRound { get; set; }
    [Sensitive] [DynamoDbAttribute("private_utc", DateTimeKind = DateTimeKind.Utc)] public DateTime PrivateUtc { get; set; }
    [DynamoDbAttribute("dates", DateTimeKind = DateTimeKind.Utc)] public List<DateTime> Dates { get; set; } = new();
    [DynamoDbAttribute("sequence", DateTimeKind = DateTimeKind.Utc)] public IEnumerable<DateTime> Sequence { get; set; } = new List<DateTime>();
    [Sensitive] [DynamoDbAttribute("private_dates", DateTimeKind = DateTimeKind.Utc)] public List<DateTime> PrivateDates { get; set; } = new();
    [DynamoDbAttribute("meta", DateTimeKind = DateTimeKind.Utc)] public Dictionary<string, DateTime> Meta { get; set; } = new();
    [Sensitive] [DynamoDbAttribute("private_meta", DateTimeKind = DateTimeKind.Local)] public Dictionary<string, DateTime> PrivateMeta { get; set; } = new();
}

/// <summary>[Encrypted] values: the plaintext of a value that passes is the one of every other mode.</summary>
public partial class StrictSecretTable;
[DynamoDbTable(typeof(StrictSecretTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictSecret
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("secret_utc", DateTimeKind = DateTimeKind.Utc)] public DateTime SecretUtc { get; set; }
    [Encrypted] [DynamoDbAttribute("secret_local", DateTimeKind = DateTimeKind.Local)] public DateTime? SecretLocal { get; set; }
}

public partial class LenientSecretTable;
[DynamoDbTable(typeof(LenientSecretTable))]
public partial class LenientSecret
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("secret_utc", DateTimeKind = DateTimeKind.Utc)] public DateTime SecretUtc { get; set; }
    [Encrypted] [DynamoDbAttribute("secret_local", DateTimeKind = DateTimeKind.Local)] public DateTime? SecretLocal { get; set; }
}

/// <summary>[TimeToLive] values (decision D11): Unspecified is rejected, Utc and Local pass, and no declaration is needed.</summary>
public partial class StrictExpiringTable;
[DynamoDbTable(typeof(StrictExpiringTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictExpiring
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [TimeToLive] [DynamoDbAttribute("expires_at")] public DateTime ExpiresAt { get; set; }
}

public partial class StrictExpiringMaybeTable;
[DynamoDbTable(typeof(StrictExpiringMaybeTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictExpiringMaybe
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [TimeToLive] [DynamoDbAttribute("expires_at")] public DateTime? ExpiresAt { get; set; }
}

public partial class LenientExpiringTable;
[DynamoDbTable(typeof(LenientExpiringTable))]
public partial class LenientExpiring
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [TimeToLive] [DynamoDbAttribute("expires_at")] public DateTime ExpiresAt { get; set; }
}

/// <summary>Nested types: each resolves its own mode (decision D20).</summary>
[DynamoDbEntity(DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictInner
{
    [DynamoDbAttribute("moment", DateTimeKind = DateTimeKind.Utc)] public DateTime Moment { get; set; }
}

[DynamoDbEntity]
public partial class WeakInner
{
    [DynamoDbAttribute("moment", DateTimeKind = DateTimeKind.Utc)] public DateTime Moment { get; set; }
}

public partial class StrictParentTable;
[DynamoDbTable(typeof(StrictParentTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictParent
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbMap] [DynamoDbAttribute("inner")] public StrictInner? Inner { get; set; }
    [DynamoDbMap] [DynamoDbAttribute("inners")] public List<StrictInner> Inners { get; set; } = new();
#pragma warning disable DYNDB158 // The weaker nested type is the point of the test: its value is written unchecked, and the build says so
    [DynamoDbMap] [DynamoDbAttribute("weak")] public WeakInner? Weak { get; set; }
#pragma warning restore DYNDB158
}

/// <summary>A Strict nested type with a map that the parent does not hide: a [Sensitive] parent must hide the key of the map as well.</summary>
[DynamoDbEntity(DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictVisits
{
    [DynamoDbAttribute("moment", DateTimeKind = DateTimeKind.Utc)] public DateTime Moment { get; set; }
    [DynamoDbAttribute("visits", DateTimeKind = DateTimeKind.Utc)] public Dictionary<string, DateTime> Visits { get; set; } = new();
}
public partial class StrictPrivateParentTable;
[DynamoDbTable(typeof(StrictPrivateParentTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictPrivateParent
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Sensitive] [DynamoDbMap] [DynamoDbAttribute("private_inner")] public StrictVisits? PrivateInner { get; set; }
    [Sensitive] [DynamoDbMap] [DynamoDbAttribute("private_inners")] public List<StrictVisits> PrivateInners { get; set; } = new();
    [DynamoDbMap] [DynamoDbAttribute("inner")] public StrictVisits? Inner { get; set; }
}
/// <summary>A parent that says nothing about Strict and holds a Strict nested type: the guard of the nested type still runs.</summary>
public partial class LenientParentTable;
[DynamoDbTable(typeof(LenientParentTable))]
public partial class LenientParent
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbMap] [DynamoDbAttribute("inner")] public StrictInner? Inner { get; set; }
}

/// <summary>A bare DateTime key: the typed Get, Update and Delete check the argument.</summary>
public partial class StrictSlotTable;
[DynamoDbTable(typeof(StrictSlotTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictSlot
{
    [PartitionKey] [DynamoDbAttribute("day", DateTimeKind = DateTimeKind.Utc)] public DateTime Day { get; set; }
    [SortKey] [DynamoDbAttribute("seq", DateTimeKind = DateTimeKind.Local)] public DateTime Seq { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}

/// <summary>A Strict entity with a computed key whose component is a DateTime declared Utc, in the Separator form.</summary>
public partial class StrictKeyedTable;
[DynamoDbTable(typeof(StrictKeyedTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictKeyed
{
    [PartitionKey] [DynamoDbAttribute("pk")] [Computed("Day", "Marker", Separator = "#")] public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0, DateTimeKind = DateTimeKind.Utc)] public DateTime Day { get; set; }
    [Extracted("Pk", 1)] public string Marker { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
/// <summary>
/// A Strict entity with every kind of key component (GitHub issue #330, PR 6): an [Extracted] component of the partition key without
/// a specifier (Utc), an [Extracted] component of the sort key with a specifier (Local), and a mapped component of a computed attribute (Utc; a GSI key is covered by the generator tests, because the generated GSI accessor of a table with no projection hides an inherited method and adds a build warning).
/// </summary>
public partial class StrictCalendarTable;
[DynamoDbTable(typeof(StrictCalendarTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictCalendar
{
    [PartitionKey] [DynamoDbAttribute("pk")] [Computed("Day", "Marker", Separator = "#")] public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0, DateTimeKind = DateTimeKind.Utc)] public DateTime Day { get; set; }
    [Extracted("Pk", 1)] public string Marker { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] [Computed("S#{Stamp:yyyy-MM-ddTHH:mm:ssK}#{Zone}")] public string Sk { get; set; } = string.Empty;
    [Extracted("Sk", 0, DateTimeKind = DateTimeKind.Local)] public DateTime Stamp { get; set; }
    [Extracted("Sk", 1)] public string Zone { get; set; } = string.Empty;
    [DynamoDbAttribute("start", DateTimeKind = DateTimeKind.Utc)] public DateTime Start { get; set; }
    [DynamoDbAttribute("tag")] public string Tag { get; set; } = string.Empty;
    [DynamoDbAttribute("gsi_pk")] [Computed("Start", "Tag", Separator = "-")] public string GsiPk { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
/// <summary>The Lenient twin of <see cref="StrictCalendar"/>: the same members, no mode, and the same declarations.</summary>
public partial class LenientCalendarTable;
[DynamoDbTable(typeof(LenientCalendarTable))]
public partial class LenientCalendar
{
    [PartitionKey] [DynamoDbAttribute("pk")] [Computed("Day", "Marker", Separator = "#")] public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0, DateTimeKind = DateTimeKind.Utc)] public DateTime Day { get; set; }
    [Extracted("Pk", 1)] public string Marker { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] [Computed("S#{Stamp:yyyy-MM-ddTHH:mm:ssK}#{Zone}")] public string Sk { get; set; } = string.Empty;
    [Extracted("Sk", 0, DateTimeKind = DateTimeKind.Local)] public DateTime Stamp { get; set; }
    [Extracted("Sk", 1)] public string Zone { get; set; } = string.Empty;
    [DynamoDbAttribute("start", DateTimeKind = DateTimeKind.Utc)] public DateTime Start { get; set; }
    [DynamoDbAttribute("tag")] public string Tag { get; set; } = string.Empty;
    [DynamoDbAttribute("gsi_pk")] [Computed("Start", "Tag", Separator = "-")] public string GsiPk { get; set; } = string.Empty;
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
/// <summary>A Strict entity whose key component sets Lenient: the mode of the component is its own, so its builder has no check.</summary>
public partial class StrictKeyedLenientDayTable;
[DynamoDbTable(typeof(StrictKeyedLenientDayTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictKeyedLenientDay
{
    [PartitionKey] [DynamoDbAttribute("pk")] [Computed("Day", "Marker", Separator = "#")] public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0, DateTimeKind = DateTimeKind.Local, DateTimeEnforcement = DateTimeEnforcement.Lenient)] public DateTime Day { get; set; }
    [Extracted("Pk", 1)] public string Marker { get; set; } = string.Empty;
}
/// <summary>A Strict entity whose key components are not DateTime: nothing is checked.</summary>
public partial class StrictNumberedKeyTable;
[DynamoDbTable(typeof(StrictNumberedKeyTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictNumberedKey
{
    [PartitionKey] [DynamoDbAttribute("pk")] [Computed("Number", "Marker", Separator = "#")] public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0)] public int Number { get; set; }
    [Extracted("Pk", 1)] public string Marker { get; set; } = string.Empty;
}
/// <summary>A Strict entity whose Utc component has a specifier that writes no zone: the key read gives the component back with another Kind.</summary>
public partial class StrictDayKeyedTable;
[DynamoDbTable(typeof(StrictDayKeyedTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictDayKeyed
{
    [PartitionKey] [DynamoDbAttribute("pk")] [Computed("D#{Day:yyyy-MM-dd}#{Marker}")] public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0, DateTimeKind = DateTimeKind.Utc)] public DateTime Day { get; set; }
    [Extracted("Pk", 1)] public string Marker { get; set; } = string.Empty;
}
