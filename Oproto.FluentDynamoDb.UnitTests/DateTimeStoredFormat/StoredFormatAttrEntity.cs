using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat;
[DynamoDbTable(typeof(SfAttrTable))]
public partial class SfAttr
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "p";
    [DynamoDbAttribute("kn_fnone")] public DateTime KnFnone { get; set; }
    [DynamoDbAttribute("kn_fo", Format = "o")] public DateTime KnFo { get; set; }
    [DynamoDbAttribute("kn_fdate", Format = "yyyy-MM-dd")] public DateTime KnFdate { get; set; }
    [DynamoDbAttribute("kn_ftime", Format = "yyyy-MM-ddTHH:mm:ss")] public DateTime KnFtime { get; set; }
    [DynamoDbAttribute("kn_fzzz", Format = "yyyy-MM-ddTHH:mm:sszzz")] public DateTime KnFzzz { get; set; }
    [DynamoDbAttribute("kn_fK", Format = "yyyy-MM-ddTHH:mm:ssK")] public DateTime KnFK { get; set; }
    [DynamoDbAttribute("kn_fs", Format = "s")] public DateTime KnFs { get; set; }
    [DynamoDbAttribute("kn_fu", Format = "u")] public DateTime KnFu { get; set; }
    [DynamoDbAttribute("ku_fnone", DateTimeKind = System.DateTimeKind.Utc)] public DateTime KuFnone { get; set; }
    [DynamoDbAttribute("ku_fo", DateTimeKind = System.DateTimeKind.Utc, Format = "o")] public DateTime KuFo { get; set; }
    [DynamoDbAttribute("ku_fdate", DateTimeKind = System.DateTimeKind.Utc, Format = "yyyy-MM-dd")] public DateTime KuFdate { get; set; }
    [DynamoDbAttribute("ku_ftime", DateTimeKind = System.DateTimeKind.Utc, Format = "yyyy-MM-ddTHH:mm:ss")] public DateTime KuFtime { get; set; }
    [DynamoDbAttribute("ku_fzzz", DateTimeKind = System.DateTimeKind.Utc, Format = "yyyy-MM-ddTHH:mm:sszzz")] public DateTime KuFzzz { get; set; }
    [DynamoDbAttribute("ku_fK", DateTimeKind = System.DateTimeKind.Utc, Format = "yyyy-MM-ddTHH:mm:ssK")] public DateTime KuFK { get; set; }
    [DynamoDbAttribute("ku_fs", DateTimeKind = System.DateTimeKind.Utc, Format = "s")] public DateTime KuFs { get; set; }
    [DynamoDbAttribute("ku_fu", DateTimeKind = System.DateTimeKind.Utc, Format = "u")] public DateTime KuFu { get; set; }
    [DynamoDbAttribute("kl_fnone", DateTimeKind = System.DateTimeKind.Local)] public DateTime KlFnone { get; set; }
    [DynamoDbAttribute("kl_fo", DateTimeKind = System.DateTimeKind.Local, Format = "o")] public DateTime KlFo { get; set; }
    [DynamoDbAttribute("kl_fdate", DateTimeKind = System.DateTimeKind.Local, Format = "yyyy-MM-dd")] public DateTime KlFdate { get; set; }
    [DynamoDbAttribute("kl_ftime", DateTimeKind = System.DateTimeKind.Local, Format = "yyyy-MM-ddTHH:mm:ss")] public DateTime KlFtime { get; set; }
    [DynamoDbAttribute("kl_fzzz", DateTimeKind = System.DateTimeKind.Local, Format = "yyyy-MM-ddTHH:mm:sszzz")] public DateTime KlFzzz { get; set; }
    [DynamoDbAttribute("kl_fK", DateTimeKind = System.DateTimeKind.Local, Format = "yyyy-MM-ddTHH:mm:ssK")] public DateTime KlFK { get; set; }
    [DynamoDbAttribute("kl_fs", DateTimeKind = System.DateTimeKind.Local, Format = "s")] public DateTime KlFs { get; set; }
    [DynamoDbAttribute("kl_fu", DateTimeKind = System.DateTimeKind.Local, Format = "u")] public DateTime KlFu { get; set; }
    [DynamoDbAttribute("ks_fnone", DateTimeKind = System.DateTimeKind.Unspecified)] public DateTime KsFnone { get; set; }
    [DynamoDbAttribute("ks_fo", DateTimeKind = System.DateTimeKind.Unspecified, Format = "o")] public DateTime KsFo { get; set; }
    [DynamoDbAttribute("ks_fdate", DateTimeKind = System.DateTimeKind.Unspecified, Format = "yyyy-MM-dd")] public DateTime KsFdate { get; set; }
    [DynamoDbAttribute("ks_ftime", DateTimeKind = System.DateTimeKind.Unspecified, Format = "yyyy-MM-ddTHH:mm:ss")] public DateTime KsFtime { get; set; }
    [DynamoDbAttribute("ks_fzzz", DateTimeKind = System.DateTimeKind.Unspecified, Format = "yyyy-MM-ddTHH:mm:sszzz")] public DateTime KsFzzz { get; set; }
    [DynamoDbAttribute("ks_fK", DateTimeKind = System.DateTimeKind.Unspecified, Format = "yyyy-MM-ddTHH:mm:ssK")] public DateTime KsFK { get; set; }
    [DynamoDbAttribute("ks_fs", DateTimeKind = System.DateTimeKind.Unspecified, Format = "s")] public DateTime KsFs { get; set; }
    [DynamoDbAttribute("ks_fu", DateTimeKind = System.DateTimeKind.Unspecified, Format = "u")] public DateTime KsFu { get; set; }
}
public partial class SfAttrTable { }
public static class SfAttrCombos
{
    public static readonly (string Prop, string Attr, string? Kind, string? Format)[] All = new (string, string, string?, string?)[] {
        ("KnFnone", "kn_fnone", null, null),
        ("KnFo", "kn_fo", null, "o"),
        ("KnFdate", "kn_fdate", null, "yyyy-MM-dd"),
        ("KnFtime", "kn_ftime", null, "yyyy-MM-ddTHH:mm:ss"),
        ("KnFzzz", "kn_fzzz", null, "yyyy-MM-ddTHH:mm:sszzz"),
        ("KnFK", "kn_fK", null, "yyyy-MM-ddTHH:mm:ssK"),
        ("KnFs", "kn_fs", null, "s"),
        ("KnFu", "kn_fu", null, "u"),
        ("KuFnone", "ku_fnone", "Utc", null),
        ("KuFo", "ku_fo", "Utc", "o"),
        ("KuFdate", "ku_fdate", "Utc", "yyyy-MM-dd"),
        ("KuFtime", "ku_ftime", "Utc", "yyyy-MM-ddTHH:mm:ss"),
        ("KuFzzz", "ku_fzzz", "Utc", "yyyy-MM-ddTHH:mm:sszzz"),
        ("KuFK", "ku_fK", "Utc", "yyyy-MM-ddTHH:mm:ssK"),
        ("KuFs", "ku_fs", "Utc", "s"),
        ("KuFu", "ku_fu", "Utc", "u"),
        ("KlFnone", "kl_fnone", "Local", null),
        ("KlFo", "kl_fo", "Local", "o"),
        ("KlFdate", "kl_fdate", "Local", "yyyy-MM-dd"),
        ("KlFtime", "kl_ftime", "Local", "yyyy-MM-ddTHH:mm:ss"),
        ("KlFzzz", "kl_fzzz", "Local", "yyyy-MM-ddTHH:mm:sszzz"),
        ("KlFK", "kl_fK", "Local", "yyyy-MM-ddTHH:mm:ssK"),
        ("KlFs", "kl_fs", "Local", "s"),
        ("KlFu", "kl_fu", "Local", "u"),
        ("KsFnone", "ks_fnone", "Unspecified", null),
        ("KsFo", "ks_fo", "Unspecified", "o"),
        ("KsFdate", "ks_fdate", "Unspecified", "yyyy-MM-dd"),
        ("KsFtime", "ks_ftime", "Unspecified", "yyyy-MM-ddTHH:mm:ss"),
        ("KsFzzz", "ks_fzzz", "Unspecified", "yyyy-MM-ddTHH:mm:sszzz"),
        ("KsFK", "ks_fK", "Unspecified", "yyyy-MM-ddTHH:mm:ssK"),
        ("KsFs", "ks_fs", "Unspecified", "s"),
        ("KsFu", "ks_fu", "Unspecified", "u"),
    };
    public static SfAttr Make(DateTime v) => new SfAttr {
        KnFnone = v,
        KnFo = v,
        KnFdate = v,
        KnFtime = v,
        KnFzzz = v,
        KnFK = v,
        KnFs = v,
        KnFu = v,
        KuFnone = v,
        KuFo = v,
        KuFdate = v,
        KuFtime = v,
        KuFzzz = v,
        KuFK = v,
        KuFs = v,
        KuFu = v,
        KlFnone = v,
        KlFo = v,
        KlFdate = v,
        KlFtime = v,
        KlFzzz = v,
        KlFK = v,
        KlFs = v,
        KlFu = v,
        KsFnone = v,
        KsFo = v,
        KsFdate = v,
        KsFtime = v,
        KsFzzz = v,
        KsFK = v,
        KsFs = v,
        KsFu = v,
    };
}
