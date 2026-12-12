using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

// GitHub issue #391: a lambda condition or update value on a [TimeToLive] property is the Unix seconds in an N that a Put writes.
// An entity has one [TimeToLive] property, so each stored shape has an entity of its own. None has an index, because every
// generated index class adds CS0108 warnings.

/// <summary>Generated table class for <see cref="TtlDateTimeE2eItem"/>.</summary>
public partial class TtlDateTimeE2eTable;

/// <summary>A <c>[TimeToLive] DateTime</c>.</summary>
[DynamoDbTable(typeof(TtlDateTimeE2eTable))]
public partial class TtlDateTimeE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [TimeToLive] [DynamoDbAttribute("ttl")] public DateTime Ttl { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}

/// <summary>Generated table class for <see cref="TtlNullableDateTimeE2eItem"/>.</summary>
public partial class TtlNullableDateTimeE2eTable;

/// <summary>A <c>[TimeToLive] DateTime?</c>.</summary>
[DynamoDbTable(typeof(TtlNullableDateTimeE2eTable))]
public partial class TtlNullableDateTimeE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [TimeToLive] [DynamoDbAttribute("ttl")] public DateTime? Ttl { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}

/// <summary>Generated table class for <see cref="TtlDateTimeOffsetE2eItem"/>.</summary>
public partial class TtlDateTimeOffsetE2eTable;

/// <summary>A <c>[TimeToLive] DateTimeOffset</c>.</summary>
[DynamoDbTable(typeof(TtlDateTimeOffsetE2eTable))]
public partial class TtlDateTimeOffsetE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [TimeToLive] [DynamoDbAttribute("ttl")] public DateTimeOffset Ttl { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}

/// <summary>Generated table class for <see cref="TtlNullableDateTimeOffsetE2eItem"/>.</summary>
public partial class TtlNullableDateTimeOffsetE2eTable;

/// <summary>A <c>[TimeToLive] DateTimeOffset?</c>.</summary>
[DynamoDbTable(typeof(TtlNullableDateTimeOffsetE2eTable))]
public partial class TtlNullableDateTimeOffsetE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [TimeToLive] [DynamoDbAttribute("ttl")] public DateTimeOffset? Ttl { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}

/// <summary>Generated table class for <see cref="TtlFormattedE2eItem"/>.</summary>
public partial class TtlFormattedE2eTable;

/// <summary>
/// A <c>[TimeToLive] DateTime</c> that also declares a <c>Format</c> and a <c>DateTimeKind</c>: the mapper ignores both for a
/// TTL property (it writes Unix seconds), so a condition and an update ignore them too.
/// </summary>
[DynamoDbTable(typeof(TtlFormattedE2eTable))]
public partial class TtlFormattedE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [TimeToLive] [DynamoDbAttribute("ttl", Format = "yyyy-MM-dd", DateTimeKind = DateTimeKind.Local)] public DateTime Ttl { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
