using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;

/// <summary>Generated table class for the formatted small number end-to-end tests (GitHub issue #431).</summary>
public partial class FormattedSmallNumberE2eTable;

/// <summary>
/// An entity with a <c>Format</c> on <c>short</c>, <c>byte</c>, <c>sbyte</c>, <c>ushort</c>, <c>uint</c> and <c>ulong</c> properties,
/// not nullable and nullable (#431). Each is stored as the formatted text in <c>S</c>, like the <c>int</c> control.
/// </summary>
[DynamoDbTable(typeof(FormattedSmallNumberE2eTable))]
[Scannable]
public partial class FormattedSmallNumberE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("short_d5", Format = "D5")] public short ShortD5 { get; set; }
    [DynamoDbAttribute("byte_d5", Format = "D5")] public byte ByteD5 { get; set; }
    [DynamoDbAttribute("sbyte_d5", Format = "D5")] public sbyte SbyteD5 { get; set; }
    [DynamoDbAttribute("ushort_n0", Format = "N0")] public ushort UshortN0 { get; set; }
    [DynamoDbAttribute("uint_n0", Format = "N0")] public uint UintN0 { get; set; }
    [DynamoDbAttribute("ulong_zero", Format = "0")] public ulong UlongZero { get; set; }
    [DynamoDbAttribute("short_n", Format = "D5")] public short? ShortN { get; set; }
    [DynamoDbAttribute("byte_n", Format = "D5")] public byte? ByteN { get; set; }
    [DynamoDbAttribute("sbyte_n", Format = "D5")] public sbyte? SbyteN { get; set; }
    [DynamoDbAttribute("ushort_n", Format = "N0")] public ushort? UshortN { get; set; }
    [DynamoDbAttribute("uint_n", Format = "N0")] public uint? UintN { get; set; }
    [DynamoDbAttribute("ulong_n", Format = "0")] public ulong? UlongN { get; set; }
    [DynamoDbAttribute("int_d5", Format = "D5")] public int IntD5 { get; set; }
}

/// <summary>Generated table class for the formatted small number key tests (GitHub issue #436).</summary>
public partial class FormattedSmallNumberKeyE2eTable;

/// <summary>
/// A <c>ushort</c> partition key and an <c>sbyte</c> sort key with a <c>Format</c> (#436). Both are stored in <c>S</c>, so a key condition has to
/// send the formatted text.
/// </summary>
[DynamoDbTable(typeof(FormattedSmallNumberKeyE2eTable))]
public partial class FormattedSmallNumberKeyE2eItem
{
    [PartitionKey] [DynamoDbAttribute("pk", Format = "D5")] public ushort Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk", Format = "D3")] public sbyte Sk { get; set; }
    [DynamoDbAttribute("v", Format = "D5")] public short V { get; set; }
}

// The view repeats every property on purpose, to compare it with the entity read.
#pragma warning disable PROJ101
/// <summary>Projection of <see cref="FormattedSmallNumberE2eItem"/> with the same formatted properties.</summary>
[DynamoDbProjection(typeof(FormattedSmallNumberE2eItem))]
public partial class FormattedSmallNumberE2eView
{
    public string Pk { get; set; } = string.Empty;
    public short ShortD5 { get; set; }
    public byte ByteD5 { get; set; }
    public sbyte SbyteD5 { get; set; }
    public ushort UshortN0 { get; set; }
    public uint UintN0 { get; set; }
    public ulong UlongZero { get; set; }
    public short? ShortN { get; set; }
    public byte? ByteN { get; set; }
    public sbyte? SbyteN { get; set; }
    public ushort? UshortN { get; set; }
    public uint? UintN { get; set; }
    public ulong? UlongN { get; set; }
    public int IntD5 { get; set; }
}
#pragma warning restore PROJ101
