#pragma warning disable DYNDB021, DYNDB023, DYNDB027 // test entities use reserved words, a nested map and a list of nested maps on purpose
using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.UnitTests.HasValueConditions;
/// <summary>The enum of <see cref="HvItem"/>.</summary>
public enum HvColor
{
    Red = 0,
    Green = 1
}
/// <summary>A nested map with a nullable number, and a nullable number with a <c>Format</c>.</summary>
[DynamoDbEntity]
public partial class HvAddress
{
    [DynamoDbAttribute("city")] public string? City { get; set; }
    [DynamoDbAttribute("zip")] public int? Zip { get; set; }
    [DynamoDbAttribute("zip5", Format = "D5")] public int? Zip5 { get; set; }
}
/// <summary>The element of a list of nested maps.</summary>
[DynamoDbEntity]
public partial class HvLine
{
    [DynamoDbAttribute("qty")] public int? Qty { get; set; }
}
/// <summary>Generated table class for <see cref="HvItem"/> (GitHub issue #443).</summary>
public partial class HvTable;
/// <summary>
/// An entity with a nullable property of every type that a lambda condition can test with <c>HasValue</c> or <c>.Value</c> (GitHub issue #443).
/// It has no index, because every generated index class adds CS0108 warnings.
/// </summary>
[DynamoDbTable(typeof(HvTable))]
[Scannable]
public partial class HvItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("name")] public string? Name { get; set; }
    [DynamoDbAttribute("active")] public bool Active { get; set; }
    [DynamoDbAttribute("int_n")] public int? IntN { get; set; }
    [DynamoDbAttribute("int_nd5", Format = "D5")] public int? IntND5 { get; set; }
    [DynamoDbAttribute("age")] public int? Age { get; set; }
    [DynamoDbAttribute("short_n")] public short? ShortN { get; set; }
    [DynamoDbAttribute("short_nd5", Format = "D5")] public short? ShortND5 { get; set; }
    [DynamoDbAttribute("byte_nd5", Format = "D5")] public byte? ByteND5 { get; set; }
    [DynamoDbAttribute("sbyte_nd5", Format = "D5")] public sbyte? SbyteND5 { get; set; }
    [DynamoDbAttribute("ushort_nd5", Format = "D5")] public ushort? UshortND5 { get; set; }
    [DynamoDbAttribute("decimal_n")] public decimal? DecimalN { get; set; }
    [DynamoDbAttribute("dt_n", DateTimeKind = DateTimeKind.Utc)] public DateTime? DateTimeN { get; set; }
    [DynamoDbAttribute("dto_n")] public DateTimeOffset? DateTimeOffsetN { get; set; }
    [DynamoDbAttribute("enum_n")] public HvColor? EnumN { get; set; }
    [DynamoDbAttribute("guid_n")] public Guid? GuidN { get; set; }
    [DynamoDbAttribute("flag")] public bool? Flag { get; set; }
    [DynamoDbAttribute("long_n")] public long? LongN { get; set; }
    [DynamoDbAttribute("double_n")] public double? DoubleN { get; set; }
    [DynamoDbAttribute("char_n")] public char? CharN { get; set; }
    [DynamoDbAttribute("span_n")] public TimeSpan? SpanN { get; set; }
    [DynamoDbMap] [DynamoDbAttribute("address")] public HvAddress Address { get; set; } = new();
    [DynamoDbMap] [DynamoDbAttribute("lines")] public List<HvLine> Lines { get; set; } = new();
    [TimeToLive] [DynamoDbAttribute("ttl")] public DateTime? Ttl { get; set; }
}
/// <summary>Generated table class for <see cref="HvEncryptedItem"/> (GitHub issue #443).</summary>
public partial class HvEncryptedTable;
/// <summary>An entity with an <c>[Encrypted]</c> nullable number.</summary>
[DynamoDbTable(typeof(HvEncryptedTable))]
[Scannable]
public partial class HvEncryptedItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("name")] public string? Name { get; set; }
    [Encrypted] [DynamoDbAttribute("secret_n")] public int? SecretN { get; set; }
}
/// <summary>Generated table class for <see cref="HvStrictItem"/> (GitHub issue #443).</summary>
public partial class HvStrictTable;
/// <summary>An entity with <c>DateTimeEnforcement.Strict</c>: a <c>DateTime</c> value of another <c>Kind</c> than the declared one is rejected.</summary>
[DynamoDbTable(typeof(HvStrictTable), DateTimeEnforcement = DateTimeEnforcement.Strict)]
[Scannable]
public partial class HvStrictItem
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("name")] public string? Name { get; set; }
    [DynamoDbAttribute("dt_n", DateTimeKind = DateTimeKind.Utc)] public DateTime? DateTimeN { get; set; }
}
