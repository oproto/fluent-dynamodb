namespace Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;

/// <summary>
/// Entity for testing projection interface compatibility with QueryRequestBuilder.
/// </summary>
[DynamoDbTable("projectionTest")]
public partial class ProjectionTestEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;
    
    /// <summary>
    /// GSI1 partition key - enables querying by status.
    /// </summary>
    [GsiPartitionKey("gsi1", Name = "StatusIndex")]
    [DynamoDbAttribute("gsi1pk")]
    public string Status { get; set; } = string.Empty;
    
    /// <summary>
    /// GSI1 sort key - enables range queries within a status.
    /// </summary>
    [GsiSortKey("gsi1")]
    [DynamoDbAttribute("gsi1sk")]
    public string StatusSortKey { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    
    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
    
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
    
    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;
}

/// <summary>
/// Projection model for ProjectionTestEntity.
/// Implements IReadOnlyEntity and IProjectionModel for QueryRequestBuilder compatibility.
/// </summary>
[DynamoDbProjection(typeof(ProjectionTestEntity))]
public partial class ProjectionTestProjection
{
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
    
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    
    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
    
    [DynamoDbAttribute("gsi1pk")]
    public string? Status { get; set; }
}

/// <summary>Enum used by the type-matrix entity.</summary>
public enum ProjectionMatrixColor
{
    Red = 1,
    Green = 2,
    Blue = 3
}

/// <summary>Nested map type used by the type-matrix entity.</summary>
[DynamoDbEntity]
public partial class ProjectionMatrixAddress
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
/// Compile-only: <c>byte[]</c>, <c>T[]</c>, <c>char</c> and <c>TimeSpan</c> are left out because the entity
/// mapper does not support them either. No blob or encrypted property: those need an optional package.
/// </summary>
[DynamoDbTable("projectionTypeMatrix")]
public partial class ProjectionTypeMatrixEntity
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
    [DynamoDbAttribute("m_color")] public ProjectionMatrixColor Color { get; set; }
    [DynamoDbAttribute("m_colorn")] public ProjectionMatrixColor? ColorN { get; set; }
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
    [DynamoDbAttribute("m_tags")] public List<string> Tags { get; set; } = new();
    [DynamoDbAttribute("m_nums")] public List<int> Numbers { get; set; } = new();
    [DynamoDbAttribute("m_tagset")] public HashSet<string> TagSet { get; set; } = new();
    [DynamoDbAttribute("m_numset")] public HashSet<int> NumberSet { get; set; } = new();
    [DynamoDbMap][DynamoDbAttribute("m_dict")] public Dictionary<string, string> Dictionary { get; set; } = new();
    [DynamoDbMap][DynamoDbAttribute("m_dicto")] public Dictionary<string, object> ObjectDictionary { get; set; } = new();
    [DynamoDbMap][DynamoDbAttribute("m_addr")] public ProjectionMatrixAddress Address { get; set; } = new();
    [DynamoDbMap][DynamoDbAttribute("m_addrs")] public List<ProjectionMatrixAddress> Addresses { get; set; } = new();
    [TimeToLive][DynamoDbAttribute("m_ttl")] public DateTime ExpiresAt { get; set; }
}

/// <summary>
/// Projection of <see cref="ProjectionTypeMatrixEntity"/> with the same property types. Compiling it proves
/// that the generated projection mapper reads every one of them.
/// </summary>
[DynamoDbProjection(typeof(ProjectionTypeMatrixEntity))]
public partial class ProjectionTypeMatrixProjection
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
    [DynamoDbAttribute("m_color")] public ProjectionMatrixColor Color { get; set; }
    [DynamoDbAttribute("m_colorn")] public ProjectionMatrixColor? ColorN { get; set; }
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
    [DynamoDbAttribute("m_tags")] public List<string> Tags { get; set; } = new();
    [DynamoDbAttribute("m_nums")] public List<int> Numbers { get; set; } = new();
    [DynamoDbAttribute("m_tagset")] public HashSet<string> TagSet { get; set; } = new();
    [DynamoDbAttribute("m_numset")] public HashSet<int> NumberSet { get; set; } = new();
    [DynamoDbAttribute("m_dict")] public Dictionary<string, string> Dictionary { get; set; } = new();
    [DynamoDbAttribute("m_dicto")] public Dictionary<string, object> ObjectDictionary { get; set; } = new();
    [DynamoDbAttribute("m_addr")] public ProjectionMatrixAddress Address { get; set; } = new();
    [DynamoDbAttribute("m_addrs")] public List<ProjectionMatrixAddress> Addresses { get; set; } = new();
    [DynamoDbAttribute("m_ttl")] public DateTime ExpiresAt { get; set; }
}

#pragma warning restore DYNDB027, PROJ101, PROJ102
