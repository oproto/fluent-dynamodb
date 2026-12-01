// Generator corpus: entities that exercise generator branches no other IntegrationTests entity reaches
// (for example enum, DateOnly/TimeOnly, complex and compound discriminators, default and lazy blob
// providers, constant keys). They are compile-time only: no test uses them and none needs DynamoDB.
// scripts/generated-output-diff.sh includes this project, so a generator refactor that changes the
// output for any of these entities shows up in its comparison.
using System.Text.Json.Serialization;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Geospatial;
using Oproto.FluentDynamoDb.Providers.BlobStorage;

namespace Oproto.FluentDynamoDb.IntegrationTests.TestEntities.GeneratorCorpus;

public enum Priority { Low, Medium, High }

[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("street")] public string Street { get; set; } = string.Empty;
    [DynamoDbAttribute("city")] public string City { get; set; } = string.Empty;
    [DynamoDbAttribute("zip")] public int? Zip { get; set; }
    [DynamoDbAttribute("created")] public DateTime Created { get; set; }
}

public class DocMeta
{
    public string Author { get; set; } = string.Empty;
    public List<string> Tags { get; set; } = new();
    public Dictionary<string, string> Extra { get; set; } = new();
}

[JsonSerializable(typeof(DocMeta))]
public partial class CorpusJsonContext : JsonSerializerContext { }

/// <summary>Every supported scalar, nullable, formatted, collection, map, TTL and geospatial property type.</summary>
[DynamoDbTable("corpus-all-types", IsDefault = true)]
[Scannable]
[GenerateEntityProperty(Name = "AllTypesItems")]
public partial class AllTypesItem
{
    [PartitionKey(Prefix = "ALL")]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sort { get; set; } = string.Empty;

    // strings and numbers
    [DynamoDbAttribute("str")] public string Str { get; set; } = string.Empty;
    [DynamoDbAttribute("strN")] public string? StrN { get; set; }
    [DynamoDbAttribute("i32")] public int I32 { get; set; }
    [DynamoDbAttribute("i32N")] public int? I32N { get; set; }
    [DynamoDbAttribute("i64")] public long I64 { get; set; }
    [DynamoDbAttribute("i64N")] public long? I64N { get; set; }
    [DynamoDbAttribute("i16")] public short I16 { get; set; }
    [DynamoDbAttribute("u8")] public byte U8 { get; set; }
    [DynamoDbAttribute("s8")] public sbyte S8 { get; set; }
    [DynamoDbAttribute("u16")] public ushort U16 { get; set; }
    [DynamoDbAttribute("u32")] public uint U32 { get; set; }
    [DynamoDbAttribute("u64")] public ulong U64 { get; set; }
    [DynamoDbAttribute("f32")] public float F32 { get; set; }
    [DynamoDbAttribute("f64")] public double F64 { get; set; }
    [DynamoDbAttribute("f64N")] public double? F64N { get; set; }
    [DynamoDbAttribute("dec")] public decimal Dec { get; set; }
    [DynamoDbAttribute("decN")] public decimal? DecN { get; set; }
    [DynamoDbAttribute("flag")] public bool Flag { get; set; }
    [DynamoDbAttribute("flagN")] public bool? FlagN { get; set; }
    [DynamoDbAttribute("guid")] public Guid Guid { get; set; }
    [DynamoDbAttribute("guidN")] public Guid? GuidN { get; set; }
    [DynamoDbAttribute("prio")] public Priority Prio { get; set; }
    [DynamoDbAttribute("prioN")] public Priority? PrioN { get; set; }

    // date and time
    [DynamoDbAttribute("dt")] public DateTime Dt { get; set; }
    [DynamoDbAttribute("dtN")] public DateTime? DtN { get; set; }
    [DynamoDbAttribute("dtUtc", DateTimeKind = DateTimeKind.Utc)] public DateTime DtUtc { get; set; }
    [DynamoDbAttribute("dtLocalN", DateTimeKind = DateTimeKind.Local)] public DateTime? DtLocalN { get; set; }
    [DynamoDbAttribute("dtFmt", Format = "yyyy-MM-dd")] public DateTime DtFmt { get; set; }
    [DynamoDbAttribute("dtFmtUtcN", Format = "yyyy-MM-ddTHH:mm:ss", DateTimeKind = DateTimeKind.Utc)] public DateTime? DtFmtUtcN { get; set; }
    [DynamoDbAttribute("dto")] public DateTimeOffset Dto { get; set; }
    [DynamoDbAttribute("dtoN")] public DateTimeOffset? DtoN { get; set; }
    [DynamoDbAttribute("dateOnly")] public DateOnly DateOnlyV { get; set; }
    [DynamoDbAttribute("dateOnlyN")] public DateOnly? DateOnlyN { get; set; }
    [DynamoDbAttribute("dateOnlyFmt", Format = "MM/dd/yyyy")] public DateOnly DateOnlyFmt { get; set; }
    [DynamoDbAttribute("timeOnly")] public TimeOnly TimeOnlyV { get; set; }
    [DynamoDbAttribute("timeOnlyN")] public TimeOnly? TimeOnlyN { get; set; }
    [DynamoDbAttribute("timeOnlyFmt", Format = "h:mm tt")] public TimeOnly TimeOnlyFmt { get; set; }

    // formats
    [DynamoDbAttribute("decFmt", Format = "F2")] public decimal DecFmt { get; set; }
    [DynamoDbAttribute("decFmtN", Format = "F2")] public decimal? DecFmtN { get; set; }
    [DynamoDbAttribute("intFmt", Format = "D5")] public int IntFmt { get; set; }
    [DynamoDbAttribute("dblFmt", Format = "F3")] public double DblFmt { get; set; }

    // TTL
    [TimeToLive]
    [DynamoDbAttribute("ttl")]
    public DateTime? ExpiresAt { get; set; }

    // collections
    [DynamoDbAttribute("strSet")] public HashSet<string> StrSet { get; set; } = new();
    [DynamoDbAttribute("strSetN")] public HashSet<string>? StrSetN { get; set; }
    [DynamoDbAttribute("intSet")] public HashSet<int> IntSet { get; set; } = new();
    [DynamoDbAttribute("decSet")] public HashSet<decimal>? DecSet { get; set; }
    [DynamoDbAttribute("strList")] public List<string> StrList { get; set; } = new();
    [DynamoDbAttribute("strListN")] public List<string>? StrListN { get; set; }
    [DynamoDbAttribute("intList")] public List<int> IntList { get; set; } = new();
    [DynamoDbAttribute("dateList")] public List<DateOnly> DateList { get; set; } = new();
    [DynamoDbAttribute("dtList")] public List<DateTime>? DtList { get; set; }
    [DynamoDbAttribute("guidList")] public List<Guid>? GuidList { get; set; }
    [DynamoDbAttribute("strDict")] public Dictionary<string, string> StrDict { get; set; } = new();
    [DynamoDbAttribute("strDictN")] public Dictionary<string, string>? StrDictN { get; set; }

    // maps
    [DynamoDbMap]
    [DynamoDbAttribute("address")]
    public Address Address { get; set; } = new();

    [DynamoDbMap]
    [DynamoDbAttribute("addressN")]
    public Address? AddressN { get; set; }

    [DynamoDbMap]
    [DynamoDbAttribute("addresses")]
    public List<Address> Addresses { get; set; } = new();

    [DynamoDbMap]
    [DynamoDbAttribute("addressesN")]
    public List<Address>? AddressesN { get; set; }

    // JSON blob
    [JsonBlob]
    [DynamoDbAttribute("meta")]
    public DocMeta Meta { get; set; } = new();

    [JsonBlob]
    [DynamoDbAttribute("metaN")]
    public DocMeta? MetaN { get; set; }

    // geospatial
    [DynamoDbAttribute("geo")]
    public GeoLocation Geo { get; set; }

    [DynamoDbAttribute("geoN")]
    public GeoLocation? GeoN { get; set; }

    [DynamoDbAttribute("geoHash7", GeoHashPrecision = 7)]
    [StoreCoordinates(LatitudeAttributeName = "gLat", LongitudeAttributeName = "gLon")]
    public GeoLocation GeoCoords { get; set; }

    [DynamoDbAttribute("geoS2", SpatialIndexType = SpatialIndexType.S2, S2Level = 12)]
    public GeoLocation GeoS2 { get; set; }

    [DynamoDbAttribute("geoH3", SpatialIndexType = SpatialIndexType.H3, H3Resolution = 8)]
    [StoreCoordinates(LatitudeAttributeName = "h3Lat", LongitudeAttributeName = "h3Lon")]
    public GeoLocation GeoH3 { get; set; }
}
