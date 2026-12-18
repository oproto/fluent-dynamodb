using Oproto.FluentDynamoDb.Attributes;
using KeysOnly = Oproto.FluentDynamoDb.Metadata.ProjectionType;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

// Entities for the keys-only record end-to-end tests (GitHub issue #319): each GSI key has one type and
// ProjectionType.KeysOnly, so the generator emits a record per index (<Name>KeysProjection) that reads the key
// from the attribute value. The base table keys are strings (a non-string base table key is issue #293).
// Ulid has no entity here: the integration project has no Ulid package. Its record text is pinned by the
// generator tests. sbyte has none either: the generated table creation maps an sbyte key to the attribute type S, so
// the index cannot be created (see .agents/tasks/fix-key-types/issue-drafts/sbyte-index-key-attribute-type.md).

/// <summary>Enum used as an index key.</summary>
public enum KeysOnlyKeyColor
{
    Red = 1,
    Green = 2,
    Blue = 3
}

public partial class KeysOnlyKeyTypeTable;

// The entity has many typed properties on purpose: it trips the "design may not scale" advisory.
#pragma warning disable DYNDB027
/// <summary>An entity with a keys-only index per non-numeric key type, a GSI sort key and an LSI sort key.</summary>
[DynamoDbTable(typeof(KeysOnlyKeyTypeTable))]
public partial class KeysOnlyKeyTypeItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;

    [GsiPartitionKey("guid-index", Name = "GuidIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_guid")] public Guid GuidKey { get; set; }

    [GsiPartitionKey("datetime-index", Name = "DateTimeIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_dt")] public DateTime DateTimeKey { get; set; }

    [GsiPartitionKey("dto-index", Name = "DateTimeOffsetIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_dto")] public DateTimeOffset DateTimeOffsetKey { get; set; }

    [GsiPartitionKey("dateonly-index", Name = "DateOnlyIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_do")] public DateOnly DateOnlyKey { get; set; }

    [GsiPartitionKey("timeonly-index", Name = "TimeOnlyIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_to")] public TimeOnly TimeOnlyKey { get; set; }

    [GsiPartitionKey("color-index", Name = "ColorIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_color")] public KeysOnlyKeyColor ColorKey { get; set; }

    [GsiPartitionKey("char-index", Name = "CharIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_char")] public char CharKey { get; set; }

    [GsiPartitionKey("timespan-index", Name = "TimeSpanIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_ts")] public TimeSpan TimeSpanKey { get; set; }

    // Nullable index keys: the index is sparse, the items of the tests have a value.
    [GsiPartitionKey("guidn-index", Name = "GuidNIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_guidn")] public Guid? GuidNullableKey { get; set; }

    [GsiPartitionKey("datetimen-index", Name = "DateTimeNIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_dtn")] public DateTime? DateTimeNullableKey { get; set; }

    [GsiPartitionKey("coloren-index", Name = "ColorNIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_colorn")] public KeysOnlyKeyColor? ColorNullableKey { get; set; }

    // A GSI whose sort key is a Guid.
    [GsiPartitionKey("mixed-index", Name = "MixedIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_mixed_pk")] public string MixedPartition { get; set; } = string.Empty;

    [GsiSortKey("mixed-index")]
    [DynamoDbAttribute("k_mixed_sk")] public Guid MixedSort { get; set; }

    // An LSI whose sort key is a DateOnly.
    [LsiSortKey("lsi-date", Name = "LsiDateIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_lsi_date")] public DateOnly LsiDateKey { get; set; }
}

public partial class KeysOnlyNumberKeyTable;

/// <summary>An entity with a keys-only index per number type.</summary>
[DynamoDbTable(typeof(KeysOnlyNumberKeyTable))]
public partial class KeysOnlyNumberKeyItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;

    [GsiPartitionKey("int-index", Name = "IntIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_int")] public int IntKey { get; set; }

    [GsiPartitionKey("long-index", Name = "LongIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_long")] public long LongKey { get; set; }

    [GsiPartitionKey("decimal-index", Name = "DecimalIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_decimal")] public decimal DecimalKey { get; set; }

    [GsiPartitionKey("double-index", Name = "DoubleIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_double")] public double DoubleKey { get; set; }

    [GsiPartitionKey("float-index", Name = "FloatIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_float")] public float FloatKey { get; set; }

    [GsiPartitionKey("short-index", Name = "ShortIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_short")] public short ShortKey { get; set; }

    [GsiPartitionKey("byte-index", Name = "ByteIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_byte")] public byte ByteKey { get; set; }

    [GsiPartitionKey("ushort-index", Name = "UShortIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_ushort")] public ushort UShortKey { get; set; }

    [GsiPartitionKey("uint-index", Name = "UIntIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_uint")] public uint UIntKey { get; set; }

    [GsiPartitionKey("ulong-index", Name = "ULongIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_ulong")] public ulong ULongKey { get; set; }

    [GsiPartitionKey("intn-index", Name = "IntNIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_intn")] public int? IntNullableKey { get; set; }

    [GsiPartitionKey("decimaln-index", Name = "DecimalNIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_decimaln")] public decimal? DecimalNullableKey { get; set; }
}

public partial class KeysOnlyFormattedKeyTable;

/// <summary>
/// An entity with a keys-only index per formatted key (a <c>Format</c> on the key property): the entity mapper stores
/// the formatted text in <c>S</c> and the record must read it back with the format. A number with a format is stored
/// as <c>S</c> although table creation declares its key as <c>N</c> (see .agents/tasks/fix-key-types/issue-drafts/formatted-number-key-attribute-type.md), so only date and time keys are here. The generator tests cover the number types.
/// </summary>
[DynamoDbTable(typeof(KeysOnlyFormattedKeyTable))]
public partial class KeysOnlyFormattedKeyItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;

    [GsiPartitionKey("fdt-index", Name = "FormattedDateTimeIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_fdt", Format = "yyyyMMdd")] public DateTime FormattedDateTimeKey { get; set; }

    [GsiPartitionKey("fdto-index", Name = "FormattedDateTimeOffsetIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_fdto", Format = "yyyy-MM-dd HH:mm:ss zzz")] public DateTimeOffset FormattedDateTimeOffsetKey { get; set; }

    [GsiPartitionKey("fdo-index", Name = "FormattedDateOnlyIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_fdo", Format = "MM/dd/yyyy")] public DateOnly FormattedDateOnlyKey { get; set; }

    [GsiPartitionKey("fto-index", Name = "FormattedTimeOnlyIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_fto", Format = "HHmmss")] public TimeOnly FormattedTimeOnlyKey { get; set; }

    // A GSI sort key with a format.
    [GsiPartitionKey("fmixed-index", Name = "FormattedMixedIndex", ProjectionType = KeysOnly.KeysOnly)]
    [DynamoDbAttribute("k_fmixed_pk")] public string FormattedMixedPartition { get; set; } = string.Empty;
    [GsiSortKey("fmixed-index")]
    [DynamoDbAttribute("k_fmixed_sk", Format = "MM/dd/yyyy")] public DateOnly FormattedMixedSort { get; set; }
}
