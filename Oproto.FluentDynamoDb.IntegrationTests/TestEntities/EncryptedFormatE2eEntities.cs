using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

/// <summary>Enum for the encrypted enum property with a <c>Format</c> of <see cref="EncryptedFormatE2eItem"/>.</summary>
public enum EncryptedFormatE2eLevel
{
    Low,
    High,
}

/// <summary>
/// Generated table class for the tests of GitHub issue #425 (an update of an <c>[Encrypted]</c> property that declares a
/// <c>Format</c> writes the text of a Put).
/// </summary>
public partial class EncryptedFormatE2eTable;

// The entity has many encrypted properties on purpose: it trips the "design may not scale" advisory.
#pragma warning disable DYNDB027
/// <summary>
/// Entity with an <c>[Encrypted]</c> property for every type that accepts a <c>Format</c>, with formats that change the text
/// (grouping, padding, rounding, a shorter date or time, hexadecimal, an exponent, the number of an enum), and with two plain
/// properties that declare a <c>Format</c> as a control.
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

    // Control: not encrypted, so the Format is part of the stored text, in a Put and in an update
    [DynamoDbAttribute("plain_date", Format = "yyyy-MM-dd")] public DateTime PlainDate { get; set; }
    [DynamoDbAttribute("plain_padded", Format = "D5")] public int PlainPadded { get; set; }
}
#pragma warning restore DYNDB027
