using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

/// <summary>Enum for the encrypted enum property with a <c>Format</c> of <see cref="EncryptedFormatE2eItem"/>.</summary>
public enum EncryptedFormatE2eLevel
{
    Low,
    High,
}

/// <summary>
/// Generated table class for the tests of GitHub issue #425 (a <c>Format</c> on an <c>[Encrypted]</c> property is applied before
/// the value is encrypted, in a Put and in an update, and the reader falls back to the invariant text of earlier 1.2 builds).
/// </summary>
public partial class EncryptedFormatE2eTable;

// The entity has many encrypted properties on purpose: it trips the "design may not scale" advisory.
#pragma warning disable DYNDB027
/// <summary>
/// Entity with an <c>[Encrypted]</c> property for every type that accepts a <c>Format</c>, with formats that change the text
/// (grouping, padding, rounding, a shorter date or time, hexadecimal, an exponent, the number of an enum), with types that ignore a
/// <c>Format</c> (<c>Guid</c>, <c>string</c>, an enum with <c>X</c>), and with two plain properties that declare a <c>Format</c> as a control.
/// </summary>
[DynamoDbTable(typeof(EncryptedFormatE2eTable))]
public partial class EncryptedFormatE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [Encrypted] [DynamoDbAttribute("e_dateTimeDate", Format = "yyyy-MM-dd")] public DateTime DateTimeDate { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateTimeUtc", Format = "yyyy-MM-dd HH:mm", DateTimeKind = DateTimeKind.Utc)] public DateTime DateTimeUtc { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateTimeMinuteN", Format = "yyyy-MM-dd HH:mm")] public DateTime? DateTimeMinuteN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateTimeZ", Format = "yyyy-MM-ddTHH:mm:ss.fffZ")] public DateTime DateTimeZ { get; set; }
    [Encrypted] [DynamoDbAttribute("e_offset", Format = "yyyy-MM-dd HH:mm zzz")] public DateTimeOffset Offset { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateOnly", Format = "yyyyMMdd")] public DateOnly DateOnlyCompact { get; set; }
    [Encrypted] [DynamoDbAttribute("e_timeOnly", Format = "HH:mm")] public TimeOnly TimeOnlyMinute { get; set; }
    [Encrypted] [DynamoDbAttribute("e_intGrouped", Format = "N0")] public int IntGrouped { get; set; }
    [Encrypted] [DynamoDbAttribute("e_intPadded", Format = "D5")] public int IntPadded { get; set; }
    [Encrypted] [DynamoDbAttribute("e_longHex", Format = "X")] public long LongHex { get; set; }
    [Encrypted] [DynamoDbAttribute("e_decimalGrouped", Format = "N2")] public decimal DecimalGrouped { get; set; }
    [Encrypted] [DynamoDbAttribute("e_decimalRounded", Format = "F2")] public decimal DecimalRounded { get; set; }
    [Encrypted] [DynamoDbAttribute("e_decimalGroupedN", Format = "N2")] public decimal? DecimalGroupedN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_doubleExp", Format = "E3")] public double DoubleExp { get; set; }
    [Encrypted] [DynamoDbAttribute("e_floatRounded", Format = "F1")] public float FloatRounded { get; set; }
    [Encrypted] [DynamoDbAttribute("e_levelNumber", Format = "D")] public EncryptedFormatE2eLevel LevelNumber { get; set; }
    [Encrypted] [DynamoDbAttribute("e_guidN", Format = "N")] public Guid GuidN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_longHexDigits", Format = "X")] public long LongHexDigits { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateOnlyDotted", Format = "dd.MM.yyyy")] public DateOnly DateOnlyDotted { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateOnlyDayFirstIso", Format = "yyyy-dd-MM")] public DateOnly DateOnlyDayFirstIso { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateTimeLocal", Format = "yyyy-MM-dd HH:mm", DateTimeKind = DateTimeKind.Local)] public DateTime DateTimeLocal { get; set; } = DateTime.SpecifyKind(new DateTime(2000, 1, 1), DateTimeKind.Local);
    [Encrypted] [DynamoDbAttribute("e_textX", Format = "X")] public string TextX { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("e_levelX", Format = "X")] public EncryptedFormatE2eLevel LevelX { get; set; }

    // Control: not encrypted, so the Format is part of the stored text, in a Put and in an update
    [DynamoDbAttribute("plain_date", Format = "yyyy-MM-dd")] public DateTime PlainDate { get; set; }
    [DynamoDbAttribute("plain_padded", Format = "D5")] public int PlainPadded { get; set; }
}
#pragma warning restore DYNDB027

/// <summary>Generated table class for the computed-source tests of GitHub issue #425.</summary>
public partial class EncryptedFormatComputedE2eTable;

/// <summary>
/// Entity whose <c>[Encrypted]</c> <c>DateTime</c> with a <c>Format</c> is also the source of a computed non-key field. An update of
/// the source recomputes the field and writes the source column on a separate path of the translator (issue #425).
/// </summary>
[DynamoDbTable(typeof(EncryptedFormatComputedE2eTable))]
public partial class EncryptedFormatComputedE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("day_key")]
    [Computed("DAY#{Stamp:yyyy-MM-dd}#{Marker}")]
    public string DayKey { get; set; } = string.Empty;

    [Encrypted] [DynamoDbAttribute("e_stamp", Format = "yyyy-MM-dd")] public DateTime Stamp { get; set; }
    [DynamoDbAttribute("marker")] public string Marker { get; set; } = string.Empty;
}
/// <summary>Generated table class for the computed-source tests with number, date and enum sources (issue #425).</summary>
public partial class EncryptedFormatComputedMixedE2eTable;
/// <summary>
/// Entity whose <c>[Encrypted]</c> number, <c>DateOnly</c>, enum and <c>decimal</c> properties with a <c>Format</c> are the sources of a
/// computed non-key field. An update of the sources writes their columns on the computed-field path of the translator (issue #425).
/// </summary>
[DynamoDbTable(typeof(EncryptedFormatComputedMixedE2eTable))]
public partial class EncryptedFormatComputedMixedE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("mix_key")]
    [Computed("MIX#{Count}#{Day}#{Level}#{Amount}")]
    public string MixKey { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("e_count", Format = "D5")] public int Count { get; set; }
    [Encrypted] [DynamoDbAttribute("e_day", Format = "dd.MM.yyyy")] public DateOnly Day { get; set; }
    [Encrypted] [DynamoDbAttribute("e_level", Format = "D")] public EncryptedFormatE2eLevel Level { get; set; }
    [Encrypted] [DynamoDbAttribute("e_amount", Format = "N2")] public decimal Amount { get; set; }
}
/// <summary>
/// A projection of <see cref="EncryptedFormatE2eItem"/> with encrypted properties that declare a <c>Format</c>: a query that returns it
/// reads them through the async projection mapper.
/// </summary>
[DynamoDbProjection(typeof(EncryptedFormatE2eItem))]
public partial class EncryptedFormatE2eSummary
{
    public string Pk { get; set; } = string.Empty;
    public DateOnly DateOnlyCompact { get; set; }
    public DateTime DateTimeUtc { get; set; }
    public int IntPadded { get; set; }
    public decimal DecimalGrouped { get; set; }
    public EncryptedFormatE2eLevel LevelNumber { get; set; }
}
/// <summary>Generated table class for the composite-entity read of GitHub issue #425.</summary>
public partial class EncryptedFormatCompositeE2eTable;
/// <summary>Composite parent with an encrypted <c>DateOnly</c> that declares a <c>Format</c>, and an encrypted related collection.</summary>
[DynamoDbTable(typeof(EncryptedFormatCompositeE2eTable), IsDefault = true)]
public partial class EncryptedFormatCompositeE2eParent
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("e_day", Format = "yyyyMMdd")] public DateOnly Day { get; set; }
    [RelatedEntity("ORDER#*#LINE#*", EntityType = typeof(EncryptedFormatCompositeE2eLine))]
    public List<EncryptedFormatCompositeE2eLine> Lines { get; set; } = new();
}
/// <summary>Related child of <see cref="EncryptedFormatCompositeE2eParent"/> with an encrypted number that declares a <c>Format</c>.</summary>
[DynamoDbTable(typeof(EncryptedFormatCompositeE2eTable))]
public partial class EncryptedFormatCompositeE2eLine
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("e_quantity", Format = "D5")] public int Quantity { get; set; }
}
/// <summary>Generated table class for the blind index test with an encrypted source that declares a <c>Format</c>.</summary>
public partial class BiE2eFormatTable;
/// <summary>
/// A blind index whose <c>[Encrypted]</c> <c>string</c> source declares a <c>Format</c> (a <c>string</c> ignores it, issue #425): the hash,
/// the re-check and the search value are the plain string, as for a source without a <c>Format</c>.
/// </summary>
[DynamoDbTable(typeof(BiE2eFormatTable))]
[Scannable]
public partial class BiE2eFormatItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn", Format = "X")] public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn))]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}
