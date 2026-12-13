#pragma warning disable DYNDB021, DYNDB023, DYNDB027
using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.UnitTests.DateTimeStrict;

// GitHub issue #330, PR 5: entities for the Strict check of lambda conditions, filters, key conditions and update values.
// StrictKinds, LenientKinds, StrictSlot, StrictExpiring, StrictSecret and StrictParent of StrictEntities.cs are used as well.

/// <summary>A Declared entity: its metadata and its requests are those of Lenient.</summary>
public partial class DeclaredKindsTable;

[DynamoDbTable(typeof(DeclaredKindsTable), DateTimeEnforcement = DateTimeEnforcement.Declared)]
public partial class DeclaredKinds
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("utc_value", DateTimeKind = DateTimeKind.Utc)] public DateTime UtcValue { get; set; }
    [DynamoDbAttribute("dates", DateTimeKind = DateTimeKind.Utc)] public List<DateTime> Dates { get; set; } = new();
}

/// <summary>A computed attribute that is not a key and is built from a mapped Strict DateTime: an update that assigns the sources recomputes it (W10).</summary>
public partial class StrictRecomputeTable;

[DynamoDbTable(typeof(StrictRecomputeTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictRecompute
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("search")] [Computed("Day", "Marker", Separator = "#")] public string Search { get; set; } = string.Empty;
    [DynamoDbAttribute("day", DateTimeKind = DateTimeKind.Utc)] public DateTime Day { get; set; }
    [DynamoDbAttribute("marker")] public string Marker { get; set; } = string.Empty;
}

public partial class LenientRecomputeTable;

[DynamoDbTable(typeof(LenientRecomputeTable))]
public partial class LenientRecompute
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("search")] [Computed("Day", "Marker", Separator = "#")] public string Search { get; set; } = string.Empty;
    [DynamoDbAttribute("day", DateTimeKind = DateTimeKind.Utc)] public DateTime Day { get; set; }
    [DynamoDbAttribute("marker")] public string Marker { get; set; } = string.Empty;
}
