using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

// Each entity has two collections (DYNDB027 warns at three complex properties).

/// <summary>Generated table class for <see cref="DateTimeListE2eItem"/>.</summary>
public partial class DateTimeListE2eTable;

/// <summary>Two lists of dates that declare <c>Utc</c> and <c>Local</c>, and a marker that a conditional update sets.</summary>
[DynamoDbTable(typeof(DateTimeListE2eTable))]
public partial class DateTimeListE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("marker")] public string Marker { get; set; } = string.Empty;
    [DynamoDbAttribute("slots_utc", DateTimeKind = DateTimeKind.Utc)] public List<DateTime> SlotsUtc { get; set; } = new();
    [DynamoDbAttribute("slots_local", DateTimeKind = DateTimeKind.Local)] public List<DateTime> SlotsLocal { get; set; } = new();
}

/// <summary>Generated table class for <see cref="DateTimeListFormatE2eItem"/>.</summary>
public partial class DateTimeListFormatE2eTable;

/// <summary>A list of dates with a declared kind and a <c>Format</c>, and one with no declared kind.</summary>
[DynamoDbTable(typeof(DateTimeListFormatE2eTable))]
public partial class DateTimeListFormatE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("marker")] public string Marker { get; set; } = string.Empty;
    [DynamoDbAttribute("slots_fmt", DateTimeKind = DateTimeKind.Utc, Format = "yyyy-MM-dd HH:mm:ss")] public List<DateTime> SlotsFormat { get; set; } = new();
    [DynamoDbAttribute("slots_none")] public List<DateTime> SlotsNone { get; set; } = new();
}

/// <summary>Generated table class for <see cref="DateTimeDictionaryE2eItem"/>.</summary>
public partial class DateTimeDictionaryE2eTable;

/// <summary>Two dictionaries of dates that declare <c>Utc</c> and <c>Local</c> with a <c>Format</c>.</summary>
[DynamoDbTable(typeof(DateTimeDictionaryE2eTable))]
public partial class DateTimeDictionaryE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("marker")] public string Marker { get; set; } = string.Empty;
    [DynamoDbAttribute("moments_utc", DateTimeKind = DateTimeKind.Utc)] public Dictionary<string, DateTime> MomentsUtc { get; set; } = new();
    [DynamoDbAttribute("moments_local_fmt", DateTimeKind = DateTimeKind.Local, Format = "yyyy-MM-dd HH:mm:ss")] public Dictionary<string, DateTime> MomentsLocalFormat { get; set; } = new();
}

/// <summary>Generated table class for <see cref="DateTimeJsonBlobE2eItem"/>.</summary>
public partial class DateTimeJsonBlobE2eTable;

/// <summary>A list and a dictionary of dates that are stored as one JSON string (<c>[JsonBlob]</c>), not as a native list or map.</summary>
[DynamoDbTable(typeof(DateTimeJsonBlobE2eTable))]
public partial class DateTimeJsonBlobE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("marker")] public string Marker { get; set; } = string.Empty;

    [JsonBlob]
    [DynamoDbAttribute("slots_json", DateTimeKind = DateTimeKind.Utc)]
    public List<DateTime> SlotsJson { get; set; } = new();

    [JsonBlob]
    [DynamoDbAttribute("moments_json", DateTimeKind = DateTimeKind.Utc)]
    public Dictionary<string, DateTime> MomentsJson { get; set; } = new();
}

/// <summary>Projection of <see cref="DateTimeJsonBlobE2eItem"/>: a projection property does not carry the <c>[JsonBlob]</c> of its source (the source decides).</summary>
[DynamoDbProjection(typeof(DateTimeJsonBlobE2eItem))]
public partial class DateTimeJsonBlobE2eView
{
    public string Pk { get; set; } = string.Empty;
    public List<DateTime> SlotsJson { get; set; } = new();
    public Dictionary<string, DateTime> MomentsJson { get; set; } = new();
}
/// <summary>A nested map with a list of dates that declares <c>Utc</c>, and a dictionary of dates.</summary>
[DynamoDbEntity]
public partial class DateTimeNestedColE2eInner
{
    [DynamoDbAttribute("slots", DateTimeKind = DateTimeKind.Utc)] public List<DateTime> Slots { get; set; } = new();

    [DynamoDbAttribute("moments", DateTimeKind = DateTimeKind.Utc)] public Dictionary<string, DateTime> Moments { get; set; } = new();
}

/// <summary>Generated table class for <see cref="DateTimeNestedColE2eItem"/>.</summary>
public partial class DateTimeNestedColE2eTable;

/// <summary>An item with a nested map that holds a list and a dictionary of dates.</summary>
[DynamoDbTable(typeof(DateTimeNestedColE2eTable))]
public partial class DateTimeNestedColE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("marker")] public string Marker { get; set; } = string.Empty;

    [DynamoDbMap]
    [DynamoDbAttribute("inner")]
    public DateTimeNestedColE2eInner Inner { get; set; } = new();
}
