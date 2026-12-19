using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

/// <summary>
/// Generated table class for the projection type-matrix end-to-end tests.
/// </summary>
public partial class ProjectionE2eTypeTable;

/// <summary>Enum used by the type-matrix entity.</summary>
public enum ProjectionE2eColor
{
    Red = 1,
    Green = 2,
    Blue = 3
}

/// <summary>Nested map type used by the type-matrix entity.</summary>
[DynamoDbEntity]
public partial class ProjectionE2eAddress
{
    [DynamoDbAttribute("street")]
    public string Street { get; set; } = string.Empty;

    [DynamoDbAttribute("zip")]
    public int Zip { get; set; }
}

// The type matrix is deliberately wide: it trips the "too many properties" and "projection includes all
// properties" advisories on purpose.
#pragma warning disable DYNDB027, PROJ101, PROJ102

/// <summary>
/// Entity with one property of every type a projection must read like an entity (GitHub issue #246).
/// Attribute names carry an "m_" prefix: DynamoDB reserved words contain no underscore, so none of them is
/// reserved. The prefix dates from before the default projection was aliased (stage 4) and stays.
/// No <c>byte[]</c> or <c>T[]</c> (the entity mapper does not support them; <c>char</c> and <c>TimeSpan</c> are in
/// <c>CharTimeSpanE2eItem</c>), and
/// no blob, JSON blob or encrypted property (those are in <c>ProjectionE2eIoItem</c>).
/// </summary>
[DynamoDbTable(typeof(ProjectionE2eTypeTable))]
public partial class ProjectionE2eTypeItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("m_flag")] public bool Flag { get; set; }
    [DynamoDbAttribute("m_flagn")] public bool? FlagN { get; set; }
    [DynamoDbAttribute("m_byte")] public byte Byte { get; set; }
    [DynamoDbAttribute("m_sbyte")] public sbyte SByte { get; set; }
    [DynamoDbAttribute("m_short")] public short Short { get; set; }
    [DynamoDbAttribute("m_ushort")] public ushort UShort { get; set; }
    [DynamoDbAttribute("m_int")] public int Int { get; set; }
    [DynamoDbAttribute("m_intn")] public int? IntN { get; set; }
    [DynamoDbAttribute("m_uint")] public uint UInt { get; set; }
    [DynamoDbAttribute("m_long")] public long Long { get; set; }
    [DynamoDbAttribute("m_ulong")] public ulong ULong { get; set; }
    [DynamoDbAttribute("m_float")] public float Float { get; set; }
    [DynamoDbAttribute("m_double")] public double Double { get; set; }
    [DynamoDbAttribute("m_decimal")] public decimal Decimal { get; set; }
    [DynamoDbAttribute("m_decimaln")] public decimal? DecimalN { get; set; }
    [DynamoDbAttribute("m_color")] public ProjectionE2eColor Color { get; set; }
    [DynamoDbAttribute("m_colorn")] public ProjectionE2eColor? ColorN { get; set; }
    [DynamoDbAttribute("m_string")] public string Text { get; set; } = string.Empty;
    [DynamoDbAttribute("m_guid")] public Guid Guid { get; set; }
    [DynamoDbAttribute("m_guidn")] public Guid? GuidN { get; set; }
    [DynamoDbAttribute("m_dateonly")] public DateOnly DateOnly { get; set; }
    [DynamoDbAttribute("m_dateonlyf", Format = "MM/dd/yyyy")] public DateOnly DateOnlyFormatted { get; set; }
    [DynamoDbAttribute("m_timeonly")] public TimeOnly TimeOnly { get; set; }
    [DynamoDbAttribute("m_timeonlyf", Format = "h:mm tt")] public TimeOnly TimeOnlyFormatted { get; set; }
    [DynamoDbAttribute("m_dto")] public DateTimeOffset DateTimeOffset { get; set; }
    [DynamoDbAttribute("m_dt")] public DateTime DateTime { get; set; }
    [DynamoDbAttribute("m_dtutc", DateTimeKind = DateTimeKind.Utc)] public DateTime DateTimeUtc { get; set; }
    [DynamoDbAttribute("m_dtf", Format = "yyyy-MM-dd HH:mm:ss")] public DateTime DateTimeFormatted { get; set; }
    [DynamoDbAttribute("m_dtn")] public DateTime? DateTimeN { get; set; }
    [DynamoDbAttribute("m_dtnutc", DateTimeKind = DateTimeKind.Utc)] public DateTime? DateTimeNullableUtc { get; set; }
    [DynamoDbAttribute("m_tags")] public List<string> Tags { get; set; } = new();
    [DynamoDbAttribute("m_nums")] public List<int> Numbers { get; set; } = new();
    [DynamoDbAttribute("m_tagset")] public HashSet<string> TagSet { get; set; } = new();
    [DynamoDbAttribute("m_numset")] public HashSet<int> NumberSet { get; set; } = new();
    [DynamoDbMap][DynamoDbAttribute("m_dict")] public Dictionary<string, string> Dictionary { get; set; } = new();
    [DynamoDbMap][DynamoDbAttribute("m_addr")] public ProjectionE2eAddress Address { get; set; } = new();
    [DynamoDbMap][DynamoDbAttribute("m_addrs")] public List<ProjectionE2eAddress> Addresses { get; set; } = new();
    [TimeToLive][DynamoDbAttribute("m_ttl")] public DateTime ExpiresAt { get; set; }
}

/// <summary>Projection of <see cref="ProjectionE2eTypeItem"/> with the same property types.</summary>
[DynamoDbProjection(typeof(ProjectionE2eTypeItem))]
public partial class ProjectionE2eTypeSummary
{
    [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("m_flag")] public bool Flag { get; set; }
    [DynamoDbAttribute("m_flagn")] public bool? FlagN { get; set; }
    [DynamoDbAttribute("m_byte")] public byte Byte { get; set; }
    [DynamoDbAttribute("m_sbyte")] public sbyte SByte { get; set; }
    [DynamoDbAttribute("m_short")] public short Short { get; set; }
    [DynamoDbAttribute("m_ushort")] public ushort UShort { get; set; }
    [DynamoDbAttribute("m_int")] public int Int { get; set; }
    [DynamoDbAttribute("m_intn")] public int? IntN { get; set; }
    [DynamoDbAttribute("m_uint")] public uint UInt { get; set; }
    [DynamoDbAttribute("m_long")] public long Long { get; set; }
    [DynamoDbAttribute("m_ulong")] public ulong ULong { get; set; }
    [DynamoDbAttribute("m_float")] public float Float { get; set; }
    [DynamoDbAttribute("m_double")] public double Double { get; set; }
    [DynamoDbAttribute("m_decimal")] public decimal Decimal { get; set; }
    [DynamoDbAttribute("m_decimaln")] public decimal? DecimalN { get; set; }
    [DynamoDbAttribute("m_color")] public ProjectionE2eColor Color { get; set; }
    [DynamoDbAttribute("m_colorn")] public ProjectionE2eColor? ColorN { get; set; }
    [DynamoDbAttribute("m_string")] public string Text { get; set; } = string.Empty;
    [DynamoDbAttribute("m_guid")] public Guid Guid { get; set; }
    [DynamoDbAttribute("m_guidn")] public Guid? GuidN { get; set; }
    [DynamoDbAttribute("m_dateonly")] public DateOnly DateOnly { get; set; }
    [DynamoDbAttribute("m_dateonlyf")] public DateOnly DateOnlyFormatted { get; set; }
    [DynamoDbAttribute("m_timeonly")] public TimeOnly TimeOnly { get; set; }
    [DynamoDbAttribute("m_timeonlyf")] public TimeOnly TimeOnlyFormatted { get; set; }
    [DynamoDbAttribute("m_dto")] public DateTimeOffset DateTimeOffset { get; set; }
    [DynamoDbAttribute("m_dt")] public DateTime DateTime { get; set; }
    [DynamoDbAttribute("m_dtutc")] public DateTime DateTimeUtc { get; set; }
    [DynamoDbAttribute("m_dtf")] public DateTime DateTimeFormatted { get; set; }
    [DynamoDbAttribute("m_dtn")] public DateTime? DateTimeN { get; set; }
    [DynamoDbAttribute("m_dtnutc")] public DateTime? DateTimeNullableUtc { get; set; }
    [DynamoDbAttribute("m_tags")] public List<string> Tags { get; set; } = new();
    [DynamoDbAttribute("m_nums")] public List<int> Numbers { get; set; } = new();
    [DynamoDbAttribute("m_tagset")] public HashSet<string> TagSet { get; set; } = new();
    [DynamoDbAttribute("m_numset")] public HashSet<int> NumberSet { get; set; } = new();
    [DynamoDbAttribute("m_dict")] public Dictionary<string, string> Dictionary { get; set; } = new();
    [DynamoDbAttribute("m_addr")] public ProjectionE2eAddress Address { get; set; } = new();
    [DynamoDbAttribute("m_addrs")] public List<ProjectionE2eAddress> Addresses { get; set; } = new();
    [DynamoDbAttribute("m_ttl")] public DateTime ExpiresAt { get; set; }
}

#pragma warning restore DYNDB027, PROJ101, PROJ102
