using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
/// <summary>Colors for the interface collection end-to-end tests.</summary>
public enum InterfaceCollectionColor { Red = 1, Green = 2 }
/// <summary>A nested entity stored in a list of maps.</summary>
[DynamoDbEntity]
public partial class InterfaceCollectionAddress
{
    [DynamoDbAttribute("street")] public string Street { get; set; } = string.Empty;
}
/// <summary>Generated table class for the interface collection end-to-end tests (GitHub issue #339).</summary>
public partial class InterfaceCollectionE2eTable;
// The entity has one list property for every element type on purpose (DYNDB027 warns about that many collections).
#pragma warning disable DYNDB027
/// <summary>
/// Entity whose collection properties are declared with interface types. The mapper stores lists as L and sets as
/// SS, NS or BS, the same as for <c>List&lt;T&gt;</c> and <c>HashSet&lt;T&gt;</c>.
/// </summary>
[DynamoDbTable(typeof(InterfaceCollectionE2eTable))]
public partial class InterfaceCollectionE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("ilist")] public IList<string>? IList { get; set; }
    [DynamoDbAttribute("icollection")] public ICollection<int>? ICollection { get; set; }
    [DynamoDbAttribute("ienumerable")] public IEnumerable<Guid>? IEnumerable { get; set; }
    [DynamoDbAttribute("ireadonlylist")] public IReadOnlyList<DateTime>? IReadOnlyList { get; set; }
    [DynamoDbAttribute("ireadonlycollection")] public IReadOnlyCollection<InterfaceCollectionColor>? IReadOnlyCollection { get; set; }
    [DynamoDbAttribute("iset")] public ISet<string>? ISet { get; set; }
    [DynamoDbAttribute("isetnum")] public ISet<int>? ISetNumbers { get; set; }
    [DynamoDbAttribute("ireadonlyset")] public IReadOnlySet<decimal>? IReadOnlySet { get; set; }
    [DynamoDbAttribute("ireadonlysetbytes")] public IReadOnlySet<byte[]>? IReadOnlySetBytes { get; set; }
    [DynamoDbMap] [DynamoDbAttribute("addresses")] public IReadOnlyList<InterfaceCollectionAddress>? Addresses { get; set; }
    // One property for every element type that a list or a set supports (the review of GitHub issue #339).
    [DynamoDbAttribute("l_string")] public IList<string>? ListString { get; set; }
    [DynamoDbAttribute("l_int")] public IList<int>? ListInt { get; set; }
    [DynamoDbAttribute("l_long")] public IList<long>? ListLong { get; set; }
    [DynamoDbAttribute("l_decimal")] public IList<decimal>? ListDecimal { get; set; }
    [DynamoDbAttribute("l_double")] public IList<double>? ListDouble { get; set; }
    [DynamoDbAttribute("l_float")] public IList<float>? ListFloat { get; set; }
    [DynamoDbAttribute("l_bool")] public IList<bool>? ListBool { get; set; }
    [DynamoDbAttribute("l_short")] public IList<short>? ListShort { get; set; }
    [DynamoDbAttribute("l_byte")] public IList<byte>? ListByte { get; set; }
    [DynamoDbAttribute("l_sbyte")] public IList<sbyte>? ListSByte { get; set; }
    [DynamoDbAttribute("l_ushort")] public IList<ushort>? ListUShort { get; set; }
    [DynamoDbAttribute("l_uint")] public IList<uint>? ListUInt { get; set; }
    [DynamoDbAttribute("l_ulong")] public IList<ulong>? ListULong { get; set; }
    [DynamoDbAttribute("l_char")] public IList<char>? ListChar { get; set; }
    [DynamoDbAttribute("l_timespan")] public IList<TimeSpan>? ListTimeSpan { get; set; }
    [DynamoDbAttribute("l_ulid")] public IList<Ulid>? ListUlid { get; set; }
    [DynamoDbAttribute("l_guid")] public IList<Guid>? ListGuid { get; set; }
    [DynamoDbAttribute("l_datetime")] public IList<DateTime>? ListDateTime { get; set; }
    [DynamoDbAttribute("l_datetimeoffset")] public IList<DateTimeOffset>? ListDateTimeOffset { get; set; }
    [DynamoDbAttribute("l_dateonly")] public IList<DateOnly>? ListDateOnly { get; set; }
    [DynamoDbAttribute("l_timeonly")] public IList<TimeOnly>? ListTimeOnly { get; set; }
    [DynamoDbAttribute("l_bytes")] public IList<byte[]>? ListBytes { get; set; }
    [DynamoDbAttribute("l_enum")] public IList<InterfaceCollectionColor>? ListEnum { get; set; }
    [DynamoDbAttribute("s_string")] public ISet<string>? SetString { get; set; }
    [DynamoDbAttribute("s_int")] public ISet<int>? SetInt { get; set; }
    [DynamoDbAttribute("s_long")] public ISet<long>? SetLong { get; set; }
    [DynamoDbAttribute("s_decimal")] public ISet<decimal>? SetDecimal { get; set; }
    [DynamoDbAttribute("s_double")] public ISet<double>? SetDouble { get; set; }
    [DynamoDbAttribute("s_float")] public ISet<float>? SetFloat { get; set; }
    [DynamoDbAttribute("s_bytes")] public ISet<byte[]>? SetBytes { get; set; }
    [DynamoDbAttribute("once")] public IEnumerable<string>? OnceNames { get; set; }
    [DynamoDbMap] [DynamoDbAttribute("once_maps")] public IEnumerable<InterfaceCollectionAddress>? OnceAddresses { get; set; }
}
#pragma warning restore DYNDB027
// The view repeats every property on purpose, to compare it with the entity read.
#pragma warning disable PROJ101
/// <summary>Projection of <see cref="InterfaceCollectionE2eItem"/> with every interface collection shape.</summary>
[DynamoDbProjection(typeof(InterfaceCollectionE2eItem))]
public partial class InterfaceCollectionE2eView
{
    public string Pk { get; set; } = string.Empty;
    public IList<string>? IList { get; set; }
    public ISet<int>? ISetNumbers { get; set; }
    public IReadOnlyList<InterfaceCollectionAddress>? Addresses { get; set; }
}
#pragma warning restore PROJ101
