using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
/// <summary>Enum for the encrypted enum properties of <see cref="EncryptedParseLeakItem"/>.</summary>
public enum EncryptedParseLeakColor
{
    Red,
    Green,
}
/// <summary>
/// Generated table class for the tests of GitHub issue #344 (no plaintext of an <c>[Encrypted]</c> or
/// <c>[Sensitive]</c> property in the exception chain of a failed read).
/// </summary>
public partial class EncryptedParseLeakTable;
// The entity has many encrypted properties on purpose: it trips the "design may not scale" advisory.
#pragma warning disable DYNDB027
/// <summary>
/// Entity with an <c>[Encrypted]</c> property of every scalar type that is parsed from the decrypted text, plain,
/// nullable and with a <c>Format</c> or <c>DateTimeKind</c>, and with <c>[Sensitive]</c> properties that are not
/// encrypted. The tests store a text that does not parse in one property and read the item back.
/// </summary>
[DynamoDbTable(typeof(EncryptedParseLeakTable))]
[Scannable]
[GenerateStreamConversion]
public partial class EncryptedParseLeakItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("e_int")] public int EncInt { get; set; }
    [Encrypted] [DynamoDbAttribute("e_intN")] public int? EncIntN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_long")] public long EncLong { get; set; }
    [Encrypted] [DynamoDbAttribute("e_longN")] public long? EncLongN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_short")] public short EncShort { get; set; }
    [Encrypted] [DynamoDbAttribute("e_shortN")] public short? EncShortN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_decimal")] public decimal EncDecimal { get; set; }
    [Encrypted] [DynamoDbAttribute("e_decimalN")] public decimal? EncDecimalN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_double")] public double EncDouble { get; set; }
    [Encrypted] [DynamoDbAttribute("e_doubleN")] public double? EncDoubleN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_float")] public float EncFloat { get; set; }
    [Encrypted] [DynamoDbAttribute("e_floatN")] public float? EncFloatN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_bool")] public bool EncBool { get; set; }
    [Encrypted] [DynamoDbAttribute("e_boolN")] public bool? EncBoolN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_guid")] public Guid EncGuid { get; set; }
    [Encrypted] [DynamoDbAttribute("e_guidN")] public Guid? EncGuidN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateTime")] public DateTime EncDateTime { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateTimeN")] public DateTime? EncDateTimeN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateTimeUtc", DateTimeKind = DateTimeKind.Utc)] public DateTime EncDateTimeUtc { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateTimeLocal", DateTimeKind = DateTimeKind.Local)] public DateTime EncDateTimeLocal { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateTimeFormat", Format = "yyyy-MM-dd HH:mm:ss")] public DateTime EncDateTimeFormat { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dto")] public DateTimeOffset EncDateTimeOffset { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dtoN")] public DateTimeOffset? EncDateTimeOffsetN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateOnly")] public DateOnly EncDateOnly { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateOnlyN")] public DateOnly? EncDateOnlyN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateOnlyFormat", Format = "MM/dd/yyyy")] public DateOnly EncDateOnlyFormat { get; set; }
    [Encrypted] [DynamoDbAttribute("e_timeOnly")] public TimeOnly EncTimeOnly { get; set; }
    [Encrypted] [DynamoDbAttribute("e_timeOnlyN")] public TimeOnly? EncTimeOnlyN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_timeOnlyFormat", Format = "HH:mm")] public TimeOnly EncTimeOnlyFormat { get; set; }
    [Encrypted] [DynamoDbAttribute("e_timeSpan")] public TimeSpan EncTimeSpan { get; set; }
    [Encrypted] [DynamoDbAttribute("e_timeSpanN")] public TimeSpan? EncTimeSpanN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_char")] public char EncChar { get; set; }
    [Encrypted] [DynamoDbAttribute("e_charN")] public char? EncCharN { get; set; }
    // Neither sensitive nor encrypted: a failed parse keeps the message of the BCL (see PlainProperty_ParseFailure_KeepsTheBclMessage).
    [DynamoDbAttribute("p_dateOnly")] public DateOnly PlainDateOnly { get; set; }
    // An encrypted enum is stored as its name and read with Enum.TryParse (GitHub issue #314).
    [Encrypted] [DynamoDbAttribute("e_enum")] public EncryptedParseLeakColor EncEnum { get; set; }
    [Encrypted] [DynamoDbAttribute("e_enumN")] public EncryptedParseLeakColor? EncEnumN { get; set; }
    // [Sensitive] without [Encrypted]: stored as plain text, redacted in logs.
    [Sensitive] [DynamoDbAttribute("s_dateTime")] public DateTime SenDateTime { get; set; }
    [Sensitive] [DynamoDbAttribute("s_dto")] public DateTimeOffset SenDateTimeOffset { get; set; }
    [Sensitive] [DynamoDbAttribute("s_dateOnly")] public DateOnly SenDateOnly { get; set; }
    [Sensitive] [DynamoDbAttribute("s_timeOnly")] public TimeOnly SenTimeOnly { get; set; }
    [Sensitive] [DynamoDbAttribute("s_guid")] public Guid SenGuid { get; set; }
    [Sensitive] [DynamoDbAttribute("s_enum")] public EncryptedParseLeakColor SenEnum { get; set; }
    // The plain read has a block of its own for a nullable value, a declared kind and a format string.
    [Sensitive] [DynamoDbAttribute("s_dateTimeN")] public DateTime? SenDateTimeN { get; set; }
    [Sensitive] [DynamoDbAttribute("s_dateTimeUtc", DateTimeKind = DateTimeKind.Utc)] public DateTime SenDateTimeUtc { get; set; }
    [Sensitive] [DynamoDbAttribute("s_dateTimeFormat", Format = "yyyy-MM-dd HH:mm:ss")] public DateTime SenDateTimeFormat { get; set; }
    [Sensitive] [DynamoDbAttribute("s_dateOnlyFormat", Format = "MM/dd/yyyy")] public DateOnly SenDateOnlyFormat { get; set; }
    [Sensitive] [DynamoDbAttribute("s_intFormat", Format = "D5")] public int SenIntFormat { get; set; }
    [Sensitive] [DynamoDbAttribute("s_decimalFormat", Format = "F2")] public decimal SenDecimalFormat { get; set; }
}
#pragma warning restore DYNDB027
#pragma warning disable PROJ101, PROJ102
/// <summary>Projection of <see cref="EncryptedParseLeakItem"/> with every property that is parsed from text.</summary>
[DynamoDbProjection(typeof(EncryptedParseLeakItem))]
public partial class EncryptedParseLeakView
{
    public string Pk { get; set; } = string.Empty;
    public int EncInt { get; set; }
    public int? EncIntN { get; set; }
    public long EncLong { get; set; }
    public long? EncLongN { get; set; }
    public short EncShort { get; set; }
    public short? EncShortN { get; set; }
    public decimal EncDecimal { get; set; }
    public decimal? EncDecimalN { get; set; }
    public double EncDouble { get; set; }
    public double? EncDoubleN { get; set; }
    public float EncFloat { get; set; }
    public float? EncFloatN { get; set; }
    public bool EncBool { get; set; }
    public bool? EncBoolN { get; set; }
    public Guid EncGuid { get; set; }
    public Guid? EncGuidN { get; set; }
    public DateTime EncDateTime { get; set; }
    public DateTime? EncDateTimeN { get; set; }
    public DateTime EncDateTimeUtc { get; set; }
    public DateTime EncDateTimeLocal { get; set; }
    public DateTime EncDateTimeFormat { get; set; }
    public DateTimeOffset EncDateTimeOffset { get; set; }
    public DateTimeOffset? EncDateTimeOffsetN { get; set; }
    public DateOnly EncDateOnly { get; set; }
    public DateOnly? EncDateOnlyN { get; set; }
    public DateOnly EncDateOnlyFormat { get; set; }
    public TimeOnly EncTimeOnly { get; set; }
    public TimeOnly? EncTimeOnlyN { get; set; }
    public TimeOnly EncTimeOnlyFormat { get; set; }
    public TimeSpan EncTimeSpan { get; set; }
    public TimeSpan? EncTimeSpanN { get; set; }
    public char EncChar { get; set; }
    public char? EncCharN { get; set; }
    public EncryptedParseLeakColor EncEnum { get; set; }
    public EncryptedParseLeakColor? EncEnumN { get; set; }
    public DateTime SenDateTime { get; set; }
    public DateTimeOffset SenDateTimeOffset { get; set; }
    public DateOnly SenDateOnly { get; set; }
    public TimeOnly SenTimeOnly { get; set; }
    public Guid SenGuid { get; set; }
    public EncryptedParseLeakColor SenEnum { get; set; }
    public DateTime? SenDateTimeN { get; set; }
    public DateTime SenDateTimeUtc { get; set; }
    public DateTime SenDateTimeFormat { get; set; }
    public DateOnly SenDateOnlyFormat { get; set; }
    public int SenIntFormat { get; set; }
    public decimal SenDecimalFormat { get; set; }
}
#pragma warning restore PROJ101, PROJ102
