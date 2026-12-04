using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

/// <summary>
/// Generated table class for the encrypted scalar update tests (the deferred encryption of update values).
/// </summary>
public partial class EncryptedScalarsE2eTable;

// The entity has many encrypted properties on purpose: it trips the "design may not scale" advisory.
#pragma warning disable DYNDB027
/// <summary>
/// Entity with an <c>[Encrypted]</c> property of every scalar type, plain and nullable. The update tests assign each
/// one through <c>Update(...).Set(...)</c> and check the stored attribute is ciphertext, like a Put writes.
/// </summary>
[DynamoDbTable(typeof(EncryptedScalarsE2eTable))]
public partial class EncryptedScalarsE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [Encrypted] [DynamoDbAttribute("e_int")] public int IntV { get; set; }
    [Encrypted] [DynamoDbAttribute("e_intN")] public int? IntN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_long")] public long LongV { get; set; }
    [Encrypted] [DynamoDbAttribute("e_longN")] public long? LongN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_decimal")] public decimal DecimalV { get; set; }
    [Encrypted] [DynamoDbAttribute("e_decimalN")] public decimal? DecimalN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_double")] public double DoubleV { get; set; }
    [Encrypted] [DynamoDbAttribute("e_doubleN")] public double? DoubleN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_bool")] public bool BoolV { get; set; }
    [Encrypted] [DynamoDbAttribute("e_boolN")] public bool? BoolN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateTime")] public DateTime DateTimeV { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateTimeN")] public DateTime? DateTimeN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dto")] public DateTimeOffset DateTimeOffsetV { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dtoN")] public DateTimeOffset? DateTimeOffsetN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_guid")] public Guid GuidV { get; set; }
    [Encrypted] [DynamoDbAttribute("e_guidN")] public Guid? GuidN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateOnly")] public DateOnly DateOnlyV { get; set; }
    [Encrypted] [DynamoDbAttribute("e_dateOnlyN")] public DateOnly? DateOnlyN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_timeOnly")] public TimeOnly TimeOnlyV { get; set; }
    [Encrypted] [DynamoDbAttribute("e_timeOnlyN")] public TimeOnly? TimeOnlyN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_char")] public char CharV { get; set; }
    [Encrypted] [DynamoDbAttribute("e_charN")] public char? CharN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_timeSpan")] public TimeSpan TimeSpanV { get; set; }
    [Encrypted] [DynamoDbAttribute("e_timeSpanN")] public TimeSpan? TimeSpanN { get; set; }
    [Encrypted] [DynamoDbAttribute("e_string")] public string? StringV { get; set; }
}
#pragma warning restore DYNDB027
