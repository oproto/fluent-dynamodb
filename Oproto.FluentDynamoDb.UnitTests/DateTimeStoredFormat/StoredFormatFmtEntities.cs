using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat;
[DynamoDbTable(typeof(SfFmtTable))]
public partial class SfFmt
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "p";
    [DynamoDbAttribute("ku_fo", DateTimeKind = System.DateTimeKind.Utc, Format = "o")] public DateTime KuFo { get; set; }
    [DynamoDbAttribute("ku_fu", DateTimeKind = System.DateTimeKind.Utc, Format = "u")] public DateTime KuFu { get; set; }
    [DynamoDbAttribute("ku_fr", DateTimeKind = System.DateTimeKind.Utc, Format = "r")] public DateTime KuFr { get; set; }
    [DynamoDbAttribute("ku_fRcap", DateTimeKind = System.DateTimeKind.Utc, Format = "R")] public DateTime KuFRcap { get; set; }
    [DynamoDbAttribute("ku_fUcap", DateTimeKind = System.DateTimeKind.Utc, Format = "U")] public DateTime KuFUcap { get; set; }
    [DynamoDbAttribute("ku_fK", DateTimeKind = System.DateTimeKind.Utc, Format = "yyyy-MM-ddTHH:mm:ssK")] public DateTime KuFK { get; set; }
    [DynamoDbAttribute("ku_fzzz", DateTimeKind = System.DateTimeKind.Utc, Format = "yyyy-MM-ddTHH:mm:sszzz")] public DateTime KuFzzz { get; set; }
    [DynamoDbAttribute("ku_fbareZ", DateTimeKind = System.DateTimeKind.Utc, Format = "yyyy-MM-ddTHH:mm:ssZ")] public DateTime KuFbareZ { get; set; }
    [DynamoDbAttribute("ku_fquotedZ", DateTimeKind = System.DateTimeKind.Utc, Format = "yyyy-MM-dd'T'HH:mm:ss'Z'")] public DateTime KuFquotedZ { get; set; }
    [DynamoDbAttribute("ku_fgmt", DateTimeKind = System.DateTimeKind.Utc, Format = "yyyy-MM-dd'T'HH:mm:ss 'GMT'")] public DateTime KuFgmt { get; set; }
    [DynamoDbAttribute("ku_fdate", DateTimeKind = System.DateTimeKind.Utc, Format = "yyyy-MM-dd")] public DateTime KuFdate { get; set; }
    [DynamoDbAttribute("kl_fo", DateTimeKind = System.DateTimeKind.Local, Format = "o")] public DateTime KlFo { get; set; }
    [DynamoDbAttribute("kl_fu", DateTimeKind = System.DateTimeKind.Local, Format = "u")] public DateTime KlFu { get; set; }
    [DynamoDbAttribute("kl_fr", DateTimeKind = System.DateTimeKind.Local, Format = "r")] public DateTime KlFr { get; set; }
    [DynamoDbAttribute("kl_fRcap", DateTimeKind = System.DateTimeKind.Local, Format = "R")] public DateTime KlFRcap { get; set; }
    [DynamoDbAttribute("kl_fUcap", DateTimeKind = System.DateTimeKind.Local, Format = "U")] public DateTime KlFUcap { get; set; }
    [DynamoDbAttribute("kl_fK", DateTimeKind = System.DateTimeKind.Local, Format = "yyyy-MM-ddTHH:mm:ssK")] public DateTime KlFK { get; set; }
    [DynamoDbAttribute("kl_fzzz", DateTimeKind = System.DateTimeKind.Local, Format = "yyyy-MM-ddTHH:mm:sszzz")] public DateTime KlFzzz { get; set; }
    [DynamoDbAttribute("kl_fbareZ", DateTimeKind = System.DateTimeKind.Local, Format = "yyyy-MM-ddTHH:mm:ssZ")] public DateTime KlFbareZ { get; set; }
    [DynamoDbAttribute("kl_fquotedZ", DateTimeKind = System.DateTimeKind.Local, Format = "yyyy-MM-dd'T'HH:mm:ss'Z'")] public DateTime KlFquotedZ { get; set; }
    [DynamoDbAttribute("kl_fgmt", DateTimeKind = System.DateTimeKind.Local, Format = "yyyy-MM-dd'T'HH:mm:ss 'GMT'")] public DateTime KlFgmt { get; set; }
    [DynamoDbAttribute("kl_fdate", DateTimeKind = System.DateTimeKind.Local, Format = "yyyy-MM-dd")] public DateTime KlFdate { get; set; }
    [DynamoDbAttribute("ks_fo", DateTimeKind = System.DateTimeKind.Unspecified, Format = "o")] public DateTime KsFo { get; set; }
    [DynamoDbAttribute("ks_fu", DateTimeKind = System.DateTimeKind.Unspecified, Format = "u")] public DateTime KsFu { get; set; }
    [DynamoDbAttribute("ks_fr", DateTimeKind = System.DateTimeKind.Unspecified, Format = "r")] public DateTime KsFr { get; set; }
    [DynamoDbAttribute("ks_fRcap", DateTimeKind = System.DateTimeKind.Unspecified, Format = "R")] public DateTime KsFRcap { get; set; }
    [DynamoDbAttribute("ks_fUcap", DateTimeKind = System.DateTimeKind.Unspecified, Format = "U")] public DateTime KsFUcap { get; set; }
    [DynamoDbAttribute("ks_fK", DateTimeKind = System.DateTimeKind.Unspecified, Format = "yyyy-MM-ddTHH:mm:ssK")] public DateTime KsFK { get; set; }
    [DynamoDbAttribute("ks_fzzz", DateTimeKind = System.DateTimeKind.Unspecified, Format = "yyyy-MM-ddTHH:mm:sszzz")] public DateTime KsFzzz { get; set; }
    [DynamoDbAttribute("ks_fbareZ", DateTimeKind = System.DateTimeKind.Unspecified, Format = "yyyy-MM-ddTHH:mm:ssZ")] public DateTime KsFbareZ { get; set; }
    [DynamoDbAttribute("ks_fquotedZ", DateTimeKind = System.DateTimeKind.Unspecified, Format = "yyyy-MM-dd'T'HH:mm:ss'Z'")] public DateTime KsFquotedZ { get; set; }
    [DynamoDbAttribute("ks_fgmt", DateTimeKind = System.DateTimeKind.Unspecified, Format = "yyyy-MM-dd'T'HH:mm:ss 'GMT'")] public DateTime KsFgmt { get; set; }
    [DynamoDbAttribute("ks_fdate", DateTimeKind = System.DateTimeKind.Unspecified, Format = "yyyy-MM-dd")] public DateTime KsFdate { get; set; }
}
public partial class SfFmtTable { }
public static class SfFmtCombos
{
    public static readonly (string Prop, string Attr, string Kind, string Format)[] All = new (string, string, string, string)[] {
        ("KuFo", "ku_fo", "Utc", "o"),
        ("KuFu", "ku_fu", "Utc", "u"),
        ("KuFr", "ku_fr", "Utc", "r"),
        ("KuFRcap", "ku_fRcap", "Utc", "R"),
        ("KuFUcap", "ku_fUcap", "Utc", "U"),
        ("KuFK", "ku_fK", "Utc", "yyyy-MM-ddTHH:mm:ssK"),
        ("KuFzzz", "ku_fzzz", "Utc", "yyyy-MM-ddTHH:mm:sszzz"),
        ("KuFbareZ", "ku_fbareZ", "Utc", "yyyy-MM-ddTHH:mm:ssZ"),
        ("KuFquotedZ", "ku_fquotedZ", "Utc", "yyyy-MM-dd'T'HH:mm:ss'Z'"),
        ("KuFgmt", "ku_fgmt", "Utc", "yyyy-MM-dd'T'HH:mm:ss 'GMT'"),
        ("KuFdate", "ku_fdate", "Utc", "yyyy-MM-dd"),
        ("KlFo", "kl_fo", "Local", "o"),
        ("KlFu", "kl_fu", "Local", "u"),
        ("KlFr", "kl_fr", "Local", "r"),
        ("KlFRcap", "kl_fRcap", "Local", "R"),
        ("KlFUcap", "kl_fUcap", "Local", "U"),
        ("KlFK", "kl_fK", "Local", "yyyy-MM-ddTHH:mm:ssK"),
        ("KlFzzz", "kl_fzzz", "Local", "yyyy-MM-ddTHH:mm:sszzz"),
        ("KlFbareZ", "kl_fbareZ", "Local", "yyyy-MM-ddTHH:mm:ssZ"),
        ("KlFquotedZ", "kl_fquotedZ", "Local", "yyyy-MM-dd'T'HH:mm:ss'Z'"),
        ("KlFgmt", "kl_fgmt", "Local", "yyyy-MM-dd'T'HH:mm:ss 'GMT'"),
        ("KlFdate", "kl_fdate", "Local", "yyyy-MM-dd"),
        ("KsFo", "ks_fo", "Unspecified", "o"),
        ("KsFu", "ks_fu", "Unspecified", "u"),
        ("KsFr", "ks_fr", "Unspecified", "r"),
        ("KsFRcap", "ks_fRcap", "Unspecified", "R"),
        ("KsFUcap", "ks_fUcap", "Unspecified", "U"),
        ("KsFK", "ks_fK", "Unspecified", "yyyy-MM-ddTHH:mm:ssK"),
        ("KsFzzz", "ks_fzzz", "Unspecified", "yyyy-MM-ddTHH:mm:sszzz"),
        ("KsFbareZ", "ks_fbareZ", "Unspecified", "yyyy-MM-ddTHH:mm:ssZ"),
        ("KsFquotedZ", "ks_fquotedZ", "Unspecified", "yyyy-MM-dd'T'HH:mm:ss'Z'"),
        ("KsFgmt", "ks_fgmt", "Unspecified", "yyyy-MM-dd'T'HH:mm:ss 'GMT'"),
        ("KsFdate", "ks_fdate", "Unspecified", "yyyy-MM-dd"),
    };
    public static SfFmt Make(DateTime v) => new SfFmt {
        KuFo = v,
        KuFu = v,
        KuFr = v,
        KuFRcap = v,
        KuFUcap = v,
        KuFK = v,
        KuFzzz = v,
        KuFbareZ = v,
        KuFquotedZ = v,
        KuFgmt = v,
        KuFdate = v,
        KlFo = v,
        KlFu = v,
        KlFr = v,
        KlFRcap = v,
        KlFUcap = v,
        KlFK = v,
        KlFzzz = v,
        KlFbareZ = v,
        KlFquotedZ = v,
        KlFgmt = v,
        KlFdate = v,
        KsFo = v,
        KsFu = v,
        KsFr = v,
        KsFRcap = v,
        KsFUcap = v,
        KsFK = v,
        KsFzzz = v,
        KsFbareZ = v,
        KsFquotedZ = v,
        KsFgmt = v,
        KsFdate = v,
    };
}

// key component with a format specifier: the text is value.ToString(specifier, InvariantCulture), no conversion
[DynamoDbTable(typeof(SfKS_oTable))]
public partial class SfKS_o
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "";
    [SortKey] [DynamoDbAttribute("sk")] [Computed("G#{Day:o}#M#{Marker}")] public string Sk { get; set; } = "";
    [Extracted("Sk", 0)] public DateTime Day { get; set; }
    [Extracted("Sk", 1)] public string Marker { get; set; } = "";
}
public partial class SfKS_oTable { }

[DynamoDbTable(typeof(SfKS_uTable))]
public partial class SfKS_u
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "";
    [SortKey] [DynamoDbAttribute("sk")] [Computed("G#{Day:u}#M#{Marker}")] public string Sk { get; set; } = "";
    [Extracted("Sk", 0)] public DateTime Day { get; set; }
    [Extracted("Sk", 1)] public string Marker { get; set; } = "";
}
public partial class SfKS_uTable { }

[DynamoDbTable(typeof(SfKS_rTable))]
public partial class SfKS_r
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "";
    [SortKey] [DynamoDbAttribute("sk")] [Computed("G#{Day:r}#M#{Marker}")] public string Sk { get; set; } = "";
    [Extracted("Sk", 0)] public DateTime Day { get; set; }
    [Extracted("Sk", 1)] public string Marker { get; set; } = "";
}
public partial class SfKS_rTable { }

[DynamoDbTable(typeof(SfKS_RcapTable))]
public partial class SfKS_Rcap
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "";
    [SortKey] [DynamoDbAttribute("sk")] [Computed("G#{Day:R}#M#{Marker}")] public string Sk { get; set; } = "";
    [Extracted("Sk", 0)] public DateTime Day { get; set; }
    [Extracted("Sk", 1)] public string Marker { get; set; } = "";
}
public partial class SfKS_RcapTable { }

[DynamoDbTable(typeof(SfKS_UcapTable))]
public partial class SfKS_Ucap
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "";
    [SortKey] [DynamoDbAttribute("sk")] [Computed("G#{Day:U}#M#{Marker}")] public string Sk { get; set; } = "";
    [Extracted("Sk", 0)] public DateTime Day { get; set; }
    [Extracted("Sk", 1)] public string Marker { get; set; } = "";
}
public partial class SfKS_UcapTable { }

[DynamoDbTable(typeof(SfKS_KTable))]
public partial class SfKS_K
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "";
    [SortKey] [DynamoDbAttribute("sk")] [Computed("G#{Day:yyyy-MM-ddTHH:mm:ssK}#M#{Marker}")] public string Sk { get; set; } = "";
    [Extracted("Sk", 0)] public DateTime Day { get; set; }
    [Extracted("Sk", 1)] public string Marker { get; set; } = "";
}
public partial class SfKS_KTable { }

[DynamoDbTable(typeof(SfKS_zzzTable))]
public partial class SfKS_zzz
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "";
    [SortKey] [DynamoDbAttribute("sk")] [Computed("G#{Day:yyyy-MM-ddTHH:mm:sszzz}#M#{Marker}")] public string Sk { get; set; } = "";
    [Extracted("Sk", 0)] public DateTime Day { get; set; }
    [Extracted("Sk", 1)] public string Marker { get; set; } = "";
}
public partial class SfKS_zzzTable { }

[DynamoDbTable(typeof(SfKS_bareZTable))]
public partial class SfKS_bareZ
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "";
    [SortKey] [DynamoDbAttribute("sk")] [Computed("G#{Day:yyyy-MM-ddTHH:mm:ssZ}#M#{Marker}")] public string Sk { get; set; } = "";
    [Extracted("Sk", 0)] public DateTime Day { get; set; }
    [Extracted("Sk", 1)] public string Marker { get; set; } = "";
}
public partial class SfKS_bareZTable { }

[DynamoDbTable(typeof(SfKS_quotedZTable))]
public partial class SfKS_quotedZ
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "";
    [SortKey] [DynamoDbAttribute("sk")] [Computed("G#{Day:yyyy-MM-dd'T'HH:mm:ss'Z'}#M#{Marker}")] public string Sk { get; set; } = "";
    [Extracted("Sk", 0)] public DateTime Day { get; set; }
    [Extracted("Sk", 1)] public string Marker { get; set; } = "";
}
public partial class SfKS_quotedZTable { }

[DynamoDbTable(typeof(SfKS_gmtTable))]
public partial class SfKS_gmt
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "";
    [SortKey] [DynamoDbAttribute("sk")] [Computed("G#{Day:yyyy-MM-dd'T'HH:mm:ss 'GMT'}#M#{Marker}")] public string Sk { get; set; } = "";
    [Extracted("Sk", 0)] public DateTime Day { get; set; }
    [Extracted("Sk", 1)] public string Marker { get; set; } = "";
}
public partial class SfKS_gmtTable { }

[DynamoDbTable(typeof(SfKS_dateTable))]
public partial class SfKS_date
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "";
    [SortKey] [DynamoDbAttribute("sk")] [Computed("G#{Day:yyyy-MM-dd}#M#{Marker}")] public string Sk { get; set; } = "";
    [Extracted("Sk", 0)] public DateTime Day { get; set; }
    [Extracted("Sk", 1)] public string Marker { get; set; } = "";
}
public partial class SfKS_dateTable { }

public static class SfKsCombos
{
    public static readonly (string Name, string Spec, Func<DateTime, string> Map, Func<DateTime, string> Keys, Func<string, string> Read)[] All = new (string, string, Func<DateTime, string>, Func<DateTime, string>, Func<string, string>)[] {
        ("o", "o", d => SfKS_o.ToDynamoDb(new SfKS_o { Pk = "p", Day = d, Marker = "m" })["sk"].S, d => SfKS_o.Keys.Sk(d, "m"), t => { var c = SfKS_o.Keys.ExtractSkComponents(t); return c.Day.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", System.Globalization.CultureInfo.InvariantCulture) + "[" + c.Day.Kind + "]"; }),
        ("u", "u", d => SfKS_u.ToDynamoDb(new SfKS_u { Pk = "p", Day = d, Marker = "m" })["sk"].S, d => SfKS_u.Keys.Sk(d, "m"), t => { var c = SfKS_u.Keys.ExtractSkComponents(t); return c.Day.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", System.Globalization.CultureInfo.InvariantCulture) + "[" + c.Day.Kind + "]"; }),
        ("r", "r", d => SfKS_r.ToDynamoDb(new SfKS_r { Pk = "p", Day = d, Marker = "m" })["sk"].S, d => SfKS_r.Keys.Sk(d, "m"), t => { var c = SfKS_r.Keys.ExtractSkComponents(t); return c.Day.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", System.Globalization.CultureInfo.InvariantCulture) + "[" + c.Day.Kind + "]"; }),
        ("Rcap", "R", d => SfKS_Rcap.ToDynamoDb(new SfKS_Rcap { Pk = "p", Day = d, Marker = "m" })["sk"].S, d => SfKS_Rcap.Keys.Sk(d, "m"), t => { var c = SfKS_Rcap.Keys.ExtractSkComponents(t); return c.Day.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", System.Globalization.CultureInfo.InvariantCulture) + "[" + c.Day.Kind + "]"; }),
        ("Ucap", "U", d => SfKS_Ucap.ToDynamoDb(new SfKS_Ucap { Pk = "p", Day = d, Marker = "m" })["sk"].S, d => SfKS_Ucap.Keys.Sk(d, "m"), t => { var c = SfKS_Ucap.Keys.ExtractSkComponents(t); return c.Day.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", System.Globalization.CultureInfo.InvariantCulture) + "[" + c.Day.Kind + "]"; }),
        ("K", "yyyy-MM-ddTHH:mm:ssK", d => SfKS_K.ToDynamoDb(new SfKS_K { Pk = "p", Day = d, Marker = "m" })["sk"].S, d => SfKS_K.Keys.Sk(d, "m"), t => { var c = SfKS_K.Keys.ExtractSkComponents(t); return c.Day.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", System.Globalization.CultureInfo.InvariantCulture) + "[" + c.Day.Kind + "]"; }),
        ("zzz", "yyyy-MM-ddTHH:mm:sszzz", d => SfKS_zzz.ToDynamoDb(new SfKS_zzz { Pk = "p", Day = d, Marker = "m" })["sk"].S, d => SfKS_zzz.Keys.Sk(d, "m"), t => { var c = SfKS_zzz.Keys.ExtractSkComponents(t); return c.Day.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", System.Globalization.CultureInfo.InvariantCulture) + "[" + c.Day.Kind + "]"; }),
        ("bareZ", "yyyy-MM-ddTHH:mm:ssZ", d => SfKS_bareZ.ToDynamoDb(new SfKS_bareZ { Pk = "p", Day = d, Marker = "m" })["sk"].S, d => SfKS_bareZ.Keys.Sk(d, "m"), t => { var c = SfKS_bareZ.Keys.ExtractSkComponents(t); return c.Day.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", System.Globalization.CultureInfo.InvariantCulture) + "[" + c.Day.Kind + "]"; }),
        ("quotedZ", "yyyy-MM-dd'T'HH:mm:ss'Z'", d => SfKS_quotedZ.ToDynamoDb(new SfKS_quotedZ { Pk = "p", Day = d, Marker = "m" })["sk"].S, d => SfKS_quotedZ.Keys.Sk(d, "m"), t => { var c = SfKS_quotedZ.Keys.ExtractSkComponents(t); return c.Day.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", System.Globalization.CultureInfo.InvariantCulture) + "[" + c.Day.Kind + "]"; }),
        ("gmt", "yyyy-MM-dd'T'HH:mm:ss 'GMT'", d => SfKS_gmt.ToDynamoDb(new SfKS_gmt { Pk = "p", Day = d, Marker = "m" })["sk"].S, d => SfKS_gmt.Keys.Sk(d, "m"), t => { var c = SfKS_gmt.Keys.ExtractSkComponents(t); return c.Day.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", System.Globalization.CultureInfo.InvariantCulture) + "[" + c.Day.Kind + "]"; }),
        ("date", "yyyy-MM-dd", d => SfKS_date.ToDynamoDb(new SfKS_date { Pk = "p", Day = d, Marker = "m" })["sk"].S, d => SfKS_date.Keys.Sk(d, "m"), t => { var c = SfKS_date.Keys.ExtractSkComponents(t); return c.Day.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", System.Globalization.CultureInfo.InvariantCulture) + "[" + c.Day.Kind + "]"; }),
    };
}

