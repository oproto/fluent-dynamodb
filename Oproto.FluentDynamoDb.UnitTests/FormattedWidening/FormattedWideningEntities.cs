using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.UnitTests.FormattedWidening;

/// <summary>Entity for GitHub issue #436: a <c>Format</c> on <c>short</c>, <c>byte</c>, <c>sbyte</c> and <c>ushort</c> properties, not nullable and nullable.</summary>
[DynamoDbTable(typeof(FwTable))]
[Scannable]
public partial class FwItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("short_d5", Format = "D5")] public short ShortD5 { get; set; }
    [DynamoDbAttribute("byte_d5", Format = "D5")] public byte ByteD5 { get; set; }
    [DynamoDbAttribute("sbyte_zero", Format = "0")] public sbyte SbyteZero { get; set; }
    [DynamoDbAttribute("ushort_n0", Format = "N0")] public ushort UshortN0 { get; set; }
    [DynamoDbAttribute("short_n", Format = "D5")] public short? ShortN { get; set; }
    [DynamoDbAttribute("byte_n", Format = "N0")] public byte? ByteN { get; set; }
    [DynamoDbAttribute("sbyte_n", Format = "D3")] public sbyte? SbyteN { get; set; }
    [DynamoDbAttribute("ushort_n", Format = "0")] public ushort? UshortN { get; set; }
    [DynamoDbAttribute("int_d5", Format = "D5")] public int IntD5 { get; set; }
    [DynamoDbAttribute("plain_short")] public short PlainShort { get; set; }
}

public partial class FwTable;

/// <summary>A <c>ushort</c> partition key and an <c>sbyte</c> sort key with a <c>Format</c>: both are stored in <c>S</c>.</summary>
[DynamoDbTable(typeof(FwKeyTable))]
public partial class FwKeyItem
{
    [PartitionKey] [DynamoDbAttribute("pk", Format = "D5")] public ushort Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk", Format = "D3")] public sbyte Sk { get; set; }
    [DynamoDbAttribute("v", Format = "D5")] public short V { get; set; }
}

public partial class FwKeyTable;
/// <summary>Nullable <c>short</c>, <c>byte</c>, <c>sbyte</c> and <c>ushort</c> properties with the formats D5, N0 and 0 each (HasValue and GetValueOrDefault are rejected).</summary>
[DynamoDbTable(typeof(FwNullableTable))]
[Scannable]
public partial class FwNullableItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("short_d5", Format = "D5")] public short? ShortD5 { get; set; }
    [DynamoDbAttribute("short_n0", Format = "N0")] public short? ShortN0 { get; set; }
    [DynamoDbAttribute("short_zero", Format = "0")] public short? ShortZero { get; set; }
    [DynamoDbAttribute("byte_d5", Format = "D5")] public byte? ByteD5 { get; set; }
    [DynamoDbAttribute("byte_n0", Format = "N0")] public byte? ByteN0 { get; set; }
    [DynamoDbAttribute("byte_zero", Format = "0")] public byte? ByteZero { get; set; }
    [DynamoDbAttribute("sbyte_d5", Format = "D5")] public sbyte? SbyteD5 { get; set; }
    [DynamoDbAttribute("sbyte_n0", Format = "N0")] public sbyte? SbyteN0 { get; set; }
    [DynamoDbAttribute("sbyte_zero", Format = "0")] public sbyte? SbyteZero { get; set; }
    [DynamoDbAttribute("ushort_d5", Format = "D5")] public ushort? UshortD5 { get; set; }
    [DynamoDbAttribute("ushort_n0", Format = "N0")] public ushort? UshortN0 { get; set; }
    [DynamoDbAttribute("ushort_zero", Format = "0")] public ushort? UshortZero { get; set; }
    [DynamoDbAttribute("plain_short")] public short PlainShort { get; set; }
}
public partial class FwNullableTable;
