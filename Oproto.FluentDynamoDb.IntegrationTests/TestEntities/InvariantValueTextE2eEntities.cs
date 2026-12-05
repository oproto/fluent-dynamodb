using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

/// <summary>
/// Generated table class for the invariant value text tests (issues #277 and #305).
/// </summary>
public partial class InvariantValueTextE2eTable;

// The entity has many encrypted properties on purpose: it trips the "design may not scale" advisory.
#pragma warning disable DYNDB027
/// <summary>
/// Entity with plain number properties (stored as <c>N</c>), plain date and time properties (stored as <c>S</c>) and an
/// <c>[Encrypted]</c> property of each type whose text is culture dependent, plus an encrypted <c>int</c> as a control.
/// </summary>
[DynamoDbTable(typeof(InvariantValueTextE2eTable))]
public partial class InvariantValueTextE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("p_decimal")] public decimal PlainDecimal { get; set; }
    [DynamoDbAttribute("p_decimalN")] public decimal? PlainDecimalN { get; set; }
    [DynamoDbAttribute("p_double")] public double PlainDouble { get; set; }
    [DynamoDbAttribute("p_doubleN")] public double? PlainDoubleN { get; set; }
    [DynamoDbAttribute("p_float")] public float PlainFloat { get; set; }
    [DynamoDbAttribute("p_floatN")] public float? PlainFloatN { get; set; }
    [DynamoDbAttribute("p_int")] public int PlainInt { get; set; }
    [DynamoDbAttribute("p_dateTime")] public DateTime PlainDateTime { get; set; }
    [DynamoDbAttribute("p_dto")] public DateTimeOffset PlainDateTimeOffset { get; set; }
    [DynamoDbAttribute("p_dateOnly")] public DateOnly PlainDateOnly { get; set; }
    [DynamoDbAttribute("p_timeOnly")] public TimeOnly PlainTimeOnly { get; set; }

    [Encrypted] [DynamoDbAttribute("e_decimal")] public decimal EncDecimal { get; set; }
    [Encrypted] [DynamoDbAttribute("e_decimalN")] public decimal? EncDecimalN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_double")] public double EncDouble { get; set; }
    [Encrypted] [DynamoDbAttribute("e_doubleN")] public double? EncDoubleN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_float")] public float EncFloat { get; set; }
    [Encrypted] [DynamoDbAttribute("e_floatN")] public float? EncFloatN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateTime")] public DateTime EncDateTime { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateTimeN")] public DateTime? EncDateTimeN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dto")] public DateTimeOffset EncDateTimeOffset { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dtoN")] public DateTimeOffset? EncDateTimeOffsetN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateOnly")] public DateOnly EncDateOnly { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateOnlyN")] public DateOnly? EncDateOnlyN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_timeOnly")] public TimeOnly EncTimeOnly { get; set; }
    [Encrypted] [DynamoDbAttribute("e_timeOnlyN")] public TimeOnly? EncTimeOnlyN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_int")] public int EncInt { get; set; }
}
#pragma warning restore DYNDB027
