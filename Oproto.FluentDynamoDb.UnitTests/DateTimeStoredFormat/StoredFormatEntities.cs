#pragma warning disable DYNDB021, DYNDB023, DYNDB027, SEC001 // test entities use reserved words, nested maps, dictionaries and [Encrypted] on purpose
using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat;

// Entities of the characterization tests of this folder (GitHub issue #306, spec of #330, PR 1). They copy the entities of the probe that
// produced the expected text in Expected/*.tsv, with the prefix Sf. They have no GSI and no stream conversion: a GSI adds a CS0108 warning
// to the generated table class, and the entities with a GSI are compiled at test time by the tests in SourceGenerator.UnitTests/Generators/DateTimeStoredFormat.
// ---- other attribute value shapes: nullable, collections, DateTimeOffset, DateOnly, TimeOnly, TTL -------------
[DynamoDbTable(typeof(SfShapesTable))]
public partial class SfShapes
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "p";
    [DynamoDbAttribute("nullable_utc", DateTimeKind = System.DateTimeKind.Utc)] public DateTime? NullableUtc { get; set; }
    [DynamoDbAttribute("list_utc", DateTimeKind = System.DateTimeKind.Utc)] public List<DateTime> ListUtc { get; set; } = new();
    [DynamoDbAttribute("list_none")] public List<DateTime> ListNone { get; set; } = new();
    [DynamoDbAttribute("dto_utc", DateTimeKind = System.DateTimeKind.Utc)] public DateTimeOffset DtoUtc { get; set; }
    [DynamoDbAttribute("dto_date", Format = "yyyy-MM-dd")] public DateTimeOffset DtoDate { get; set; }
    [DynamoDbAttribute("date_only")] public DateOnly DateOnlyValue { get; set; }
    [DynamoDbAttribute("time_only")] public TimeOnly TimeOnlyValue { get; set; }
    [TimeToLive] [DynamoDbAttribute("ttl")] public DateTime Ttl { get; set; }
    [DynamoDbAttribute("span")] public TimeSpan Span { get; set; }
}
public partial class SfShapesTable { }

// ---- how a DateTimeKind declaration is (not) seen: the generator reads the attribute argument syntactically -----
// ---- computed key components -----------------------------------------------------------------------------------
[DynamoDbTable(typeof(SfKSepTable))]
public partial class SfKSep
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "";
    [SortKey] [DynamoDbAttribute("sk")] [Computed("Day", "Marker", Separator = "#")] public string Sk { get; set; } = "";
    [Extracted("Sk", 0)] public DateTime Day { get; set; }
    [Extracted("Sk", 1)] public string Marker { get; set; } = "";
}
public partial class SfKSepTable { }

[DynamoDbTable(typeof(SfKFmtTable))]
public partial class SfKFmt
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "";
    [SortKey] [DynamoDbAttribute("sk")] [Computed("G#{Day}#M#{Marker}")] public string Sk { get; set; } = "";
    [Extracted("Sk", 0)] public DateTime Day { get; set; }
    [Extracted("Sk", 1)] public string Marker { get; set; } = "";
}
public partial class SfKFmtTable { }

[DynamoDbTable(typeof(SfKSpecDateTable))]
public partial class SfKSpecDate
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "";
    [SortKey] [DynamoDbAttribute("sk")] [Computed("G#{Day:yyyy-MM-dd}#M#{Marker}")] public string Sk { get; set; } = "";
    [Extracted("Sk", 0)] public DateTime Day { get; set; }
    [Extracted("Sk", 1)] public string Marker { get; set; } = "";
}
public partial class SfKSpecDateTable { }

[DynamoDbTable(typeof(SfKSpecOTable))]
public partial class SfKSpecO
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "";
    [SortKey] [DynamoDbAttribute("sk")] [Computed("G#{Day:O}#M#{Marker}")] public string Sk { get; set; } = "";
    [Extracted("Sk", 0)] public DateTime Day { get; set; }
    [Extracted("Sk", 1)] public string Marker { get; set; } = "";
}
public partial class SfKSpecOTable { }

// partition key and both GSI keys built from a DateTime component
// the component is a mapped property with a declared kind: its column converts, the key text does not
// ([Extracted] and [DynamoDbAttribute] on one property is error FDDB124, so a source property is a plain property here)
[DynamoDbTable(typeof(SfKOwnTable))]
public partial class SfKOwn
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "";
    [SortKey] [DynamoDbAttribute("sk")] [Computed("Day", "Marker", Separator = "#")] public string Sk { get; set; } = "";
    [DynamoDbAttribute("day_col", DateTimeKind = System.DateTimeKind.Utc)] public DateTime Day { get; set; }
    [DynamoDbAttribute("marker_col")] public string Marker { get; set; } = "";
}
public partial class SfKOwnTable { }

// a DateTime that is the key itself (an attribute value, not key text), partition key and GSI sort key, kind declared
// encrypted DateTime with a declared kind
[DynamoDbTable(typeof(SfEncTable))]
public partial class SfEnc
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "p";
    [Encrypted] [DynamoDbAttribute("secret_utc", DateTimeKind = System.DateTimeKind.Utc)] public DateTime SecretUtc { get; set; }
    [Encrypted] [DynamoDbAttribute("secret_none")] public DateTime SecretNone { get; set; }
}
public partial class SfEncTable { }

// a computed attribute that is not a key, built from two mapped properties: an update that assigns both recomputes it
[DynamoDbTable(typeof(SfKNonKeyTable))]
public partial class SfKNonKey
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "";
    [DynamoDbAttribute("search")] [Computed("Day", "Marker", Separator = "#")] public string Search { get; set; } = "";
    [DynamoDbAttribute("day")] public DateTime Day { get; set; }
    [DynamoDbAttribute("marker")] public string Marker { get; set; } = "";
}
public partial class SfKNonKeyTable { }

// a DateTime inside a [DynamoDbMap] nested type
[DynamoDbEntity]
public partial class SfInner
{
    [DynamoDbAttribute("at_utc", DateTimeKind = System.DateTimeKind.Utc)] public DateTime AtUtc { get; set; }
    [DynamoDbAttribute("at_none")] public DateTime AtNone { get; set; }
}
[DynamoDbTable(typeof(SfNestedHostTable))]
public partial class SfNestedHost
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "p";
    [DynamoDbMap] [DynamoDbAttribute("inner")] public SfInner Inner { get; set; } = new();
}
public partial class SfNestedHostTable { }
// ---- review pass 3: whole-value assignment of a map and a list in an update (U3) ---------------------------------
[DynamoDbTable(typeof(SfMapHostTable))]
public partial class SfMapHost
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "p";
    [DynamoDbAttribute("map_dt")] public Dictionary<string, DateTime> MapDt { get; set; } = new();
    [DynamoDbAttribute("map_dt_utc", DateTimeKind = System.DateTimeKind.Utc)] public Dictionary<string, DateTime> MapDtUtc { get; set; } = new();
    [DynamoDbAttribute("map_str")] public Dictionary<string, string> MapStr { get; set; } = new();
    [DynamoDbAttribute("list_dt_utc", DateTimeKind = System.DateTimeKind.Utc)] public List<DateTime> ListDtUtc { get; set; } = new();
}
public partial class SfMapHostTable { }
// ---- review pass 3: key helper methods of a bare DateTime table key (G1): entity GetPartitionKey(item) and the keys-only record ----

// a DateTime that is the key itself (an attribute value, not key text), partition key, kind declared
[DynamoDbTable(typeof(SfBareKeyTable))]
public partial class SfBareKey
{
    [PartitionKey] [DynamoDbAttribute("pk", DateTimeKind = System.DateTimeKind.Utc)] public DateTime Pk { get; set; }
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = "";
}
public partial class SfBareKeyTable { }
