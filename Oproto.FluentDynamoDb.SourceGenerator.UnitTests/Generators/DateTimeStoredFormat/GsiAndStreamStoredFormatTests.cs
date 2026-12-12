using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using AwesomeAssertions;
using Xunit;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.DateTimeStoredFormat;

/// <summary>
/// Characterization (GitHub issue #306, spec of #330, PR 1) of the paths that need a GSI, a keys-only record or a stream mapper:
/// a <see cref="DateTime"/> that is part of a GSI key (computed key text and a bare key), the key-text helpers of a bare
/// <see cref="DateTime"/> key (<c>GetPartitionKey()</c>, <c>GetSortKey()</c>, the static <c>GetPartitionKey(item)</c>), and the read of a
/// Lambda stream image. These entities are compiled at test time, because a GSI adds a CS0108 warning to the generated table class
/// of every project that builds one, and this change adds no warning. The expected text of every row was captured from a probe that ran
/// the same code on <c>develop</c> (rows in <c>Expected/*.tsv</c>). No library code is touched by these tests.
/// </summary>
[Collection("LocalTimeZone")]
[Trait("Category", "Unit")]
[Trait("Category", "TimeZone")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class GsiAndStreamStoredFormatTests
{
    private static readonly Lazy<Assembly> Compiled = new(() => StreamCompilation.Compile(Source).RequireAssembly());

    public static IEnumerable<object[]> K2Rows() => ExpectedRows.Load("K2", 1);
    public static IEnumerable<object[]> B1GsiRows() => ExpectedRows.Load("B1gsi", 1);
    public static IEnumerable<object[]> G1Rows() => ExpectedRows.Load("G1", 2);
    public static IEnumerable<object[]> T1Rows() => ExpectedRows.Load("T1", 3);

    private static string Call(string method, params object[] args)
    {
        var driver = Compiled.Value.GetType("DtStoredFormat.Driver", throwOnError: true)!;
        try
        {
            return (string)driver.GetMethod(method)!.Invoke(null, args)!;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw ex.InnerException;
        }
    }

    // K2: a DateTime component of a computed partition key and of a computed GSI sort key has the same key text as in any other key:
    // the clock as it is with a literal Z, for the mapper, Keys.Pk, Keys.Gsi1.Sk and the typed Get overload.
    [ZoneTheory]
    [MemberData(nameof(K2Rows))]
    public void K2_ComputedPartitionAndGsiKeys_WriteTheCanonicalKeyText(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
            Call("K2", StoredFormatEnvironment.ClockValue(key)).Should().Be(expected, $"{key} in {zone} under {culture}"));
    }

    // B1 (GSI): a bare DateTime GSI key is written by the mapper with the declared kind, and a lambda condition on it
    // applies the same conversion (#378).
    [ZoneTheory]
    [MemberData(nameof(B1GsiRows))]
    public void B1_BareGsiKey_ConditionAgreesWithThePut(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
            Call("B1Gsi", StoredFormatEnvironment.ClockValue(key)).Should().Be(expected, $"{key} in {zone} under {culture}"));
    }

    // G1 (spec 3.4, decision D22): the key-text helpers of a bare DateTime key return a label for the value that was READ:
    // the clock plus a literal Z, three fraction digits, no conversion. The label is true only for a key declared Utc.
    [ZoneTheory]
    [MemberData(nameof(G1Rows))]
    public void G1_KeyTextHelpers_LabelTheReadClockWithAZ(string zone, string key, string expected)
    {
        var k = ExpectedRows.Key(key);
        StoredFormatEnvironment.Run(zone, culture =>
            Call("G1", k[0], StoredFormatEnvironment.ClockValue(k[1])).Should().Be(expected, $"{key} in {zone} under {culture}"));
    }

    // T1: the Lambda stream image is read with the same rules as an item: every row equals the row of the entity read (R1) with the same
    // declaration and text, in each zone.
    [ZoneTheory]
    [MemberData(nameof(T1Rows))]
    public void T1_StreamRead_EqualsTheEntityRead(string zone, string key, string expected)
    {
        var k = ExpectedRows.Key(key);
        StoredFormatEnvironment.Run(zone, culture =>
            Call("T1", k[0], k[1], k[2]).Should().Be(expected, $"{key} in {zone} under {culture}"));
    }

    private const string Source = """
        #nullable enable
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using System.Globalization;
        using System.Text;
        using Amazon.DynamoDBv2;
        using Amazon.DynamoDBv2.Model;
        using Amazon.Runtime;
        using Oproto.FluentDynamoDb.Attributes;
        using Oproto.FluentDynamoDb.Expressions;
        using Oproto.FluentDynamoDb.Requests.Extensions;
        namespace DtStoredFormat;

        // partition key and GSI sort key built from a DateTime component
        [DynamoDbTable(typeof(KGsiTable))]
        public partial class KGsi
        {
            [PartitionKey] [DynamoDbAttribute("pk")] [Computed("Day", "Marker", Separator = "#")] public string Pk { get; set; } = "";
            [Extracted("Pk", 0)] public DateTime Day { get; set; }
            [Extracted("Pk", 1)] public string Marker { get; set; } = "";
            [GsiPartitionKey("Gsi1")] [DynamoDbAttribute("g1pk")] public string G1Pk { get; set; } = "";
            [GsiSortKey("Gsi1")] [DynamoDbAttribute("g1sk")] [Computed("GDay", "GMarker", Separator = "#")] public string G1Sk { get; set; } = "";
            [Extracted("G1Sk", 0)] public DateTime GDay { get; set; }
            [Extracted("G1Sk", 1)] public string GMarker { get; set; } = "";
        }
        public partial class KGsiTable { }

        // a DateTime that is the key itself, partition key and GSI sort key, kind declared
        [DynamoDbTable(typeof(BareKeyTable))]
        public partial class BareKey
        {
            [PartitionKey] [DynamoDbAttribute("pk", DateTimeKind = System.DateTimeKind.Utc)] public DateTime Pk { get; set; }
            [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = "";
            [GsiPartitionKey("Gsi1")] [DynamoDbAttribute("g1pk")] public string G1Pk { get; set; } = "";
            [GsiSortKey("Gsi1")] [DynamoDbAttribute("g1sk", DateTimeKind = System.DateTimeKind.Utc)] public DateTime G1Sk { get; set; }
        }
        public partial class BareKeyTable { }

        // bare DateTime table keys with a keys-only GSI record, one entity per declaration
        [DynamoDbTable(typeof(KoNoneTable))]
        public partial class KoNone
        {
            [PartitionKey] [DynamoDbAttribute("pk")] public DateTime Pk { get; set; }
            [SortKey] [DynamoDbAttribute("sk")] public DateTime Sk { get; set; }
            [GsiPartitionKey("Gsi1", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)] [DynamoDbAttribute("g1pk")] public string G1Pk { get; set; } = "";
        }
        public partial class KoNoneTable { }
        [DynamoDbTable(typeof(KoUtcTable))]
        public partial class KoUtc
        {
            [PartitionKey] [DynamoDbAttribute("pk", DateTimeKind = System.DateTimeKind.Utc)] public DateTime Pk { get; set; }
            [SortKey] [DynamoDbAttribute("sk", DateTimeKind = System.DateTimeKind.Utc)] public DateTime Sk { get; set; }
            [GsiPartitionKey("Gsi1", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)] [DynamoDbAttribute("g1pk")] public string G1Pk { get; set; } = "";
        }
        public partial class KoUtcTable { }
        [DynamoDbTable(typeof(KoLocalTable))]
        public partial class KoLocal
        {
            [PartitionKey] [DynamoDbAttribute("pk", DateTimeKind = System.DateTimeKind.Local)] public DateTime Pk { get; set; }
            [SortKey] [DynamoDbAttribute("sk", DateTimeKind = System.DateTimeKind.Local)] public DateTime Sk { get; set; }
            [GsiPartitionKey("Gsi1", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)] [DynamoDbAttribute("g1pk")] public string G1Pk { get; set; } = "";
        }
        public partial class KoLocalTable { }
        [DynamoDbTable(typeof(KoUnspecTable))]
        public partial class KoUnspec
        {
            [PartitionKey] [DynamoDbAttribute("pk", DateTimeKind = System.DateTimeKind.Unspecified)] public DateTime Pk { get; set; }
            [SortKey] [DynamoDbAttribute("sk", DateTimeKind = System.DateTimeKind.Unspecified)] public DateTime Sk { get; set; }
            [GsiPartitionKey("Gsi1", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)] [DynamoDbAttribute("g1pk")] public string G1Pk { get; set; } = "";
        }
        public partial class KoUnspecTable { }

        // a stream mapper, one property per declared kind with and without Format "o"
        [DynamoDbTable(typeof(StreamAttrTable))]
        [GenerateStreamConversion]
        public partial class StreamAttr
        {
            [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = "p";
            [DynamoDbAttribute("kn_fnone")] public DateTime KnFnone { get; set; }
            [DynamoDbAttribute("kn_fo", Format = "o")] public DateTime KnFo { get; set; }
            [DynamoDbAttribute("ku_fnone", DateTimeKind = System.DateTimeKind.Utc)] public DateTime KuFnone { get; set; }
            [DynamoDbAttribute("ku_fo", DateTimeKind = System.DateTimeKind.Utc, Format = "o")] public DateTime KuFo { get; set; }
            [DynamoDbAttribute("kl_fnone", DateTimeKind = System.DateTimeKind.Local)] public DateTime KlFnone { get; set; }
            [DynamoDbAttribute("kl_fo", DateTimeKind = System.DateTimeKind.Local, Format = "o")] public DateTime KlFo { get; set; }
            [DynamoDbAttribute("ks_fnone", DateTimeKind = System.DateTimeKind.Unspecified)] public DateTime KsFnone { get; set; }
            [DynamoDbAttribute("ks_fo", DateTimeKind = System.DateTimeKind.Unspecified, Format = "o")] public DateTime KsFo { get; set; }
        }
        public partial class StreamAttrTable { }

        public static class Driver
        {
            private static readonly IAmazonDynamoDB Client = new AmazonDynamoDBClient(new BasicAWSCredentials("x", "y"), new AmazonDynamoDBConfig { ServiceURL = "http://localhost:1" });

            private static string Av(AttributeValue? v)
            {
                if (v is null) return "<missing>";
                if (v.S is not null) return "S:" + v.S;
                if (v.N is not null) return "N:" + v.N;
                return "<other>";
            }

            private static string Clock(DateTime d) => d.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", CultureInfo.InvariantCulture);
            private static string Describe(DateTime d) => Clock(d) + "[" + d.Kind + "]";

            private static string Err(Exception ex)
            {
                while (ex.InnerException is not null && ex is not FormatException) ex = ex.InnerException;
                var m = ex.Message.Replace("\n", " ").Replace("\r", " ");
                return "THROWS " + ex.GetType().Name + ": " + (m.Length > 110 ? m[..110] : m);
            }

            private static string Try(Func<string> f)
            {
                try { return f(); }
                catch (Exception ex) { return Err(ex); }
            }

            public static string K2(DateTime v)
            {
                var kgsi = new KGsiTable(Client, "probe_kgsi");
                var item = KGsi.ToDynamoDb(new KGsi { Day = v, Marker = "m", G1Pk = "g", GDay = v, GMarker = "m" });
                return string.Join("\t", Av(item["pk"]), Av(item["g1sk"]), Try(() => KGsi.Keys.Pk(v, "m")), Try(() => KGsi.Keys.Gsi1.Sk(v, "m")),
                    Try(() => kgsi.KGsis.Get(v, "m").ToGetItemRequest().Key["pk"].S));
            }

            public static string B1Gsi(DateTime v)
            {
                var bk = new BareKeyTable(Client, "probe_barekey");
                var item = BareKey.ToDynamoDb(new BareKey { Pk = v, Sk = "s", G1Pk = "g", G1Sk = v });
                return string.Join("\t", "mapper g1sk " + Av(item["g1sk"]),
                    Try(() => "GSI Query " + string.Join(",", bk.Gsi1.Query<BareKey>(x => x.G1Pk == "g" && x.G1Sk > v).ToQueryRequest().ExpressionAttributeValues.Select(kv => Av(kv.Value)))));
            }

            private static string G1Line(Dictionary<string, AttributeValue> item, Func<Dictionary<string, AttributeValue>, string> entityPk,
                Func<Dictionary<string, AttributeValue>, string> recStaticPk, Func<Dictionary<string, AttributeValue>, (string Pk, string Sk, string Read)> rec) =>
                string.Join("\t", "stored pk " + Av(item["pk"]),
                    "entity GetPartitionKey(item) " + Try(() => entityPk(item)),
                    "record static GetPartitionKey(item) " + Try(() => recStaticPk(item)),
                    Try(() => { var r = rec(item); return "record Pk " + r.Read + " | instance GetPartitionKey() " + r.Pk + " | GetSortKey() " + r.Sk; }));

            public static string G1(string declared, DateTime w) => declared switch
            {
                "(none)" => G1Line(KoNone.ToDynamoDb(new KoNone { Pk = w, Sk = w, G1Pk = "g" }), KoNone.GetPartitionKey, KoNoneTable.Gsi1KeysProjection.GetPartitionKey,
                    i => { var r = KoNoneTable.Gsi1KeysProjection.FromDynamoDb(i); return (r.GetPartitionKey(), r.GetSortKey()!, Describe(r.Pk)); }),
                "Utc" => G1Line(KoUtc.ToDynamoDb(new KoUtc { Pk = w, Sk = w, G1Pk = "g" }), KoUtc.GetPartitionKey, KoUtcTable.Gsi1KeysProjection.GetPartitionKey,
                    i => { var r = KoUtcTable.Gsi1KeysProjection.FromDynamoDb(i); return (r.GetPartitionKey(), r.GetSortKey()!, Describe(r.Pk)); }),
                "Local" => G1Line(KoLocal.ToDynamoDb(new KoLocal { Pk = w, Sk = w, G1Pk = "g" }), KoLocal.GetPartitionKey, KoLocalTable.Gsi1KeysProjection.GetPartitionKey,
                    i => { var r = KoLocalTable.Gsi1KeysProjection.FromDynamoDb(i); return (r.GetPartitionKey(), r.GetSortKey()!, Describe(r.Pk)); }),
                "Unspecified" => G1Line(KoUnspec.ToDynamoDb(new KoUnspec { Pk = w, Sk = w, G1Pk = "g" }), KoUnspec.GetPartitionKey, KoUnspecTable.Gsi1KeysProjection.GetPartitionKey,
                    i => { var r = KoUnspecTable.Gsi1KeysProjection.FromDynamoDb(i); return (r.GetPartitionKey(), r.GetSortKey()!, Describe(r.Pk)); }),
                _ => throw new InvalidOperationException(declared),
            };

            // kname is "(none)", "Utc", "Local" or "Unspecified"; fname is "(none)" or "o"
            public static string T1(string kname, string fname, string text)
            {
                var kc = kname switch { "(none)" => "n", "Utc" => "u", "Local" => "l", _ => "s" };
                var fc = fname == "o" ? "o" : "none";
                var img = new Dictionary<string, Amazon.Lambda.DynamoDBEvents.DynamoDBEvent.AttributeValue> { ["pk"] = new() { S = "p" }, [$"k{kc}_f{fc}"] = new() { S = text } };
                return Try(() =>
                {
                    var e = StreamAttr.FromDynamoDbStream(img)!;
                    var d = (DateTime)typeof(StreamAttr).GetProperty($"K{kc}F{fc}")!.GetValue(e)!;
                    return Describe(d);
                });
            }
        }
        """;
}
