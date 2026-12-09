using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

// Each entity has at most two dictionaries (DYNDB027 warns at three complex properties).

/// <summary>Generated table class for the whole-dictionary update tests (GitHub issue #385).</summary>
public partial class MapUpdateE2eTable;

/// <summary>
/// Dictionaries of strings and integers and a list of dates that declares a kind. An update that assigns a whole
/// dictionary must store what a Put stores.
/// </summary>
[DynamoDbTable(typeof(MapUpdateE2eTable))]
public partial class MapUpdateE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("names")] public Dictionary<string, string> Names { get; set; } = new();
    [DynamoDbAttribute("counts")] public Dictionary<string, int> Counts { get; set; } = new();
    [DynamoDbAttribute("slots_utc", DateTimeKind = DateTimeKind.Utc)] public List<DateTime> SlotsUtc { get; set; } = new();
}

/// <summary>Generated table class for <see cref="MapUpdateKindE2eItem"/>.</summary>
public partial class MapUpdateKindE2eTable;

/// <summary>Dictionaries of dates with no declared kind and with <c>Utc</c>.</summary>
[DynamoDbTable(typeof(MapUpdateKindE2eTable))]
public partial class MapUpdateKindE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("moments")] public Dictionary<string, DateTime> Moments { get; set; } = new();
    [DynamoDbAttribute("moments_utc", DateTimeKind = DateTimeKind.Utc)] public Dictionary<string, DateTime> MomentsUtc { get; set; } = new();
}

/// <summary>Generated table class for <see cref="MapUpdateFormatE2eItem"/>.</summary>
public partial class MapUpdateFormatE2eTable;

/// <summary>Dictionaries of dates with <c>Local</c> and with <c>Utc</c> and a <c>Format</c>.</summary>
[DynamoDbTable(typeof(MapUpdateFormatE2eTable))]
public partial class MapUpdateFormatE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("moments_local", DateTimeKind = DateTimeKind.Local)] public Dictionary<string, DateTime> MomentsLocal { get; set; } = new();
    [DynamoDbAttribute("moments_fmt", DateTimeKind = DateTimeKind.Utc, Format = "yyyy-MM-dd HH:mm:ss")] public Dictionary<string, DateTime> MomentsFormat { get; set; } = new();
}
