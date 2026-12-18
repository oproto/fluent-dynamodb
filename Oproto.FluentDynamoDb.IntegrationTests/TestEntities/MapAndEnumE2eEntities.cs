using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
/// <summary>An enum for the map, list and format tests.</summary>
public enum MapShade { Red = 1, Green = 2, Blue = 3 }
/// <summary>
/// Generated table class for the map and enum end-to-end tests (GitHub issue #248).
/// </summary>
public partial class MapAndEnumE2eTable;
/// <summary>
/// Entity with a <c>Dictionary&lt;string, T&gt;</c> property for every supported value type, a list of enums and an enum
/// with <c>Format = "D"</c> (plain and nullable).
/// </summary>
[DynamoDbTable(typeof(MapAndEnumE2eTable))]
public partial class MapAndEnumE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("m_int")] public Dictionary<string, int> IntMap { get; set; } = new();
    [DynamoDbAttribute("m_long")] public Dictionary<string, long> LongMap { get; set; } = new();
    [DynamoDbAttribute("m_decimal")] public Dictionary<string, decimal> DecimalMap { get; set; } = new();
    [DynamoDbAttribute("m_double")] public Dictionary<string, double> DoubleMap { get; set; } = new();
    [DynamoDbAttribute("m_bool")] public Dictionary<string, bool> BoolMap { get; set; } = new();
    [DynamoDbAttribute("m_guid")] public Dictionary<string, Guid> GuidMap { get; set; } = new();
    [DynamoDbAttribute("m_datetime")] public Dictionary<string, DateTime> DateTimeMap { get; set; } = new();
    [DynamoDbAttribute("m_dto")] public Dictionary<string, DateTimeOffset> OffsetMap { get; set; } = new();
    [DynamoDbAttribute("m_shade")] public Dictionary<string, MapShade> ShadeMap { get; set; } = new();
    [DynamoDbAttribute("m_bytes")] public Dictionary<string, byte[]> BytesMap { get; set; } = new();
    [DynamoDbAttribute("m_raw")] public Dictionary<string, AttributeValue> RawMap { get; set; } = new();
    [DynamoDbAttribute("m_opt")] public Dictionary<string, int>? OptionalMap { get; set; }
    [DynamoDbAttribute("shades")] public List<MapShade> Shades { get; set; } = new();
    [DynamoDbAttribute("shade_d", Format = "D")] public MapShade ShadeNumber { get; set; }
    [DynamoDbAttribute("shade_opt", Format = "D")] public MapShade? ShadeOptional { get; set; }
}
/// <summary>Entity with an enum sort key stored with <c>Format = "D"</c>.</summary>
[DynamoDbTable(typeof(MapAndEnumKeyE2eTable))]
public partial class MapAndEnumKeyE2eItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk", Format = "D")]
    public MapShade Shade { get; set; }
    [DynamoDbAttribute("note")] public string Note { get; set; } = string.Empty;
}
/// <summary>Generated table class for <see cref="MapAndEnumKeyE2eItem"/>.</summary>
public partial class MapAndEnumKeyE2eTable;
