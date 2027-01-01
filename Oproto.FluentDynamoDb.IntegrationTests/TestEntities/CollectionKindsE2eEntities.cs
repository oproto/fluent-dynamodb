using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
/// <summary>Colors for the composite collection kind tests (GitHub issue #477).</summary>
public enum CollectionKindColor { Red = 1, Green = 2 }
/// <summary>Generated table class for the composite collection kind tests (GitHub issue #477).</summary>
public partial class CollectionKindsTable;
/// <summary>A nested entity stored in a list of maps.</summary>
[DynamoDbEntity]
public partial class CollectionKindsStop
{
    [DynamoDbAttribute("city")] public string City { get; set; } = string.Empty;
    public override string ToString() => $"Stop({City})";
}
/// <summary>A plain type that is stored as JSON text (<c>[JsonBlob]</c>).</summary>
public class CollectionKindsJsonStop
{
    public string City { get; set; } = string.Empty;
    public override string ToString() => $"JsonStop({City})";
}
// The entity has one collection property for every kind on purpose (DYNDB027 warns about that many collections).
#pragma warning disable DYNDB027
/// <summary>
/// An entity with a <c>[RelatedEntity]</c> list and one attribute-mapped collection property for every list, set, map and JSON blob
/// kind that the mapper reads. A composite read has to give each of them what the read of the primary item alone gives
/// (GitHub issue #477).
/// </summary>
[DynamoDbTable(typeof(CollectionKindsTable), IsDefault = true, DiscriminatorProperty = "sk", DiscriminatorPattern = "VEHICLE#*")]
[GenerateEntityProperty(Name = "Vehicles")]
public partial class CollectionKindsVehicle
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    // Lists of each element type
    [DynamoDbAttribute("l_string")] public List<string> ListString { get; set; } = new();
    [DynamoDbAttribute("l_int")] public List<int> ListInt { get; set; } = new();
    [DynamoDbAttribute("l_long")] public List<long> ListLong { get; set; } = new();
    [DynamoDbAttribute("l_decimal")] public List<decimal> ListDecimal { get; set; } = new();
    [DynamoDbAttribute("l_double")] public List<double> ListDouble { get; set; } = new();
    [DynamoDbAttribute("l_float")] public List<float> ListFloat { get; set; } = new();
    [DynamoDbAttribute("l_bool")] public List<bool> ListBool { get; set; } = new();
    [DynamoDbAttribute("l_short")] public List<short> ListShort { get; set; } = new();
    [DynamoDbAttribute("l_byte")] public List<byte> ListByte { get; set; } = new();
    [DynamoDbAttribute("l_sbyte")] public List<sbyte> ListSByte { get; set; } = new();
    [DynamoDbAttribute("l_ushort")] public List<ushort> ListUShort { get; set; } = new();
    [DynamoDbAttribute("l_uint")] public List<uint> ListUInt { get; set; } = new();
    [DynamoDbAttribute("l_ulong")] public List<ulong> ListULong { get; set; } = new();
    [DynamoDbAttribute("l_char")] public List<char> ListChar { get; set; } = new();
    [DynamoDbAttribute("l_timespan")] public List<TimeSpan> ListTimeSpan { get; set; } = new();
    [DynamoDbAttribute("l_ulid")] public List<Ulid> ListUlid { get; set; } = new();
    [DynamoDbAttribute("l_guid")] public List<Guid> ListGuid { get; set; } = new();
    [DynamoDbAttribute("l_datetime")] public List<DateTime> ListDateTime { get; set; } = new();
    [DynamoDbAttribute("l_datetimeoffset")] public List<DateTimeOffset> ListDateTimeOffset { get; set; } = new();
    [DynamoDbAttribute("l_dateonly")] public List<DateOnly> ListDateOnly { get; set; } = new();
    [DynamoDbAttribute("l_timeonly")] public List<TimeOnly> ListTimeOnly { get; set; } = new();
    [DynamoDbAttribute("l_bytes")] public List<byte[]> ListBytes { get; set; } = new();
    [DynamoDbAttribute("l_enum")] public List<CollectionKindColor> ListEnum { get; set; } = new();
    [DynamoDbMap] [DynamoDbAttribute("l_maps")] public List<CollectionKindsStop> ListMaps { get; set; } = new();
    // Nullable and interface forms of a list
    [DynamoDbAttribute("n_string")] public List<string>? NullableListString { get; set; }
    [DynamoDbAttribute("n_int")] public List<int>? NullableListInt { get; set; }
    [DynamoDbAttribute("i_ilist")] public IList<string>? IList { get; set; }
    [DynamoDbAttribute("i_icollection")] public ICollection<int>? ICollection { get; set; }
    [DynamoDbAttribute("i_ienumerable")] public IEnumerable<Guid>? IEnumerable { get; set; }
    [DynamoDbAttribute("i_ireadonlylist")] public IReadOnlyList<DateTime>? IReadOnlyList { get; set; }
    [DynamoDbAttribute("i_ireadonlycollection")] public IReadOnlyCollection<CollectionKindColor>? IReadOnlyCollection { get; set; }
    [DynamoDbMap] [DynamoDbAttribute("i_maps")] public IReadOnlyList<CollectionKindsStop>? IReadOnlyListMaps { get; set; }
    // Sets
    [DynamoDbAttribute("s_string")] public HashSet<string> SetString { get; set; } = new();
    [DynamoDbAttribute("s_int")] public HashSet<int> SetInt { get; set; } = new();
    [DynamoDbAttribute("s_long")] public HashSet<long> SetLong { get; set; } = new();
    [DynamoDbAttribute("s_decimal")] public HashSet<decimal> SetDecimal { get; set; } = new();
    [DynamoDbAttribute("s_double")] public HashSet<double> SetDouble { get; set; } = new();
    [DynamoDbAttribute("s_float")] public HashSet<float> SetFloat { get; set; } = new();
    [DynamoDbAttribute("s_bytes")] public HashSet<byte[]> SetBytes { get; set; } = new();
    [DynamoDbAttribute("s_iset")] public ISet<string>? ISet { get; set; }
    [DynamoDbAttribute("s_ireadonlyset")] public IReadOnlySet<decimal>? IReadOnlySet { get; set; }
    [DynamoDbAttribute("s_ireadonlyset_bytes")] public IReadOnlySet<byte[]>? IReadOnlySetBytes { get; set; }
    // Maps
    [DynamoDbAttribute("d_string")] public Dictionary<string, string> DictString { get; set; } = new();
    [DynamoDbAttribute("d_int")] public Dictionary<string, int> DictInt { get; set; } = new();
    [DynamoDbAttribute("d_decimal")] public Dictionary<string, decimal> DictDecimal { get; set; } = new();
    [DynamoDbAttribute("d_nullable")] public Dictionary<string, string>? NullableDictString { get; set; }
    // JSON blobs: one JSON text, not a native list or map
    [JsonBlob] [DynamoDbAttribute("j_stops")] public List<CollectionKindsJsonStop> JsonList { get; set; } = new();
    [JsonBlob] [DynamoDbAttribute("j_strings")] public List<string> JsonStrings { get; set; } = new();
    [JsonBlob] [DynamoDbAttribute("j_dict")] public Dictionary<string, CollectionKindsJsonStop> JsonDict { get; set; } = new();
    [RelatedEntity("VEHICLE#*#REMINDER#*", EntityType = typeof(CollectionKindsReminder))]
    public List<CollectionKindsReminder> Reminders { get; set; } = new();
}
#pragma warning restore DYNDB027
[DynamoDbTable(typeof(CollectionKindsTable))]
[GenerateEntityProperty(Name = "Reminders")]
public partial class CollectionKindsReminder
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("what")] public string What { get; set; } = string.Empty;
}
