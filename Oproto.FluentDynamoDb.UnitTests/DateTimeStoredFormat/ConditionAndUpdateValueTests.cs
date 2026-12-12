using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Xunit;
using static Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat.StoredText;

namespace Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat;

/// <summary>
/// Characterization (GitHub issue #306, spec of #330, PR 1) of the values that a lambda condition, filter, key condition or update
/// expression writes for a <see cref="DateTime"/>: the request is built (<c>ToQueryRequest()</c>, <c>ToUpdateItemRequest()</c>,
/// <c>ToPutItemRequest()</c>) and nothing is sent. Since #378 a value is written like a Put writes the property: the declared kind
/// converts it first, then the <c>Format</c> is applied, so a <c>Where</c> built from the value that was written finds it. Since #382
/// an update that assigns into a nested map uses the <c>[DynamoDbAttribute]</c> name and the declaration of the nested property, and
/// since #385 a whole dictionary is stored as an <c>M</c>. The untyped paths (a format string, <c>WithValue</c>, PartiQL parameters)
/// have no property and write the value as it is. A <c>[TimeToLive]</c> property is not covered here: since #391 a lambda writes the Unix
/// seconds in an <c>N</c>, like a Put (<c>ExpressionTranslatorTimeToLiveTests</c> pins it).
/// </summary>
[Collection(StoredFormatEnvironment.CollectionName)]
[Trait("Category", "Unit")]
[Trait("Category", "TimeZone")]
public class ConditionAndUpdateValueTests
{
    private static readonly IAmazonDynamoDB Client = Substitute.For<IAmazonDynamoDB>();

    public static IEnumerable<object[]> C1Rows() => ExpectedRows.Load("C1", 2);
    public static IEnumerable<object[]> C2Rows() => ExpectedRows.Load("C2", 1);
    public static IEnumerable<object[]> C3Rows() => ExpectedRows.Load("C3", 1);
    public static IEnumerable<object[]> C4Rows() => ExpectedRows.Load("C4", 1);
    public static IEnumerable<object[]> U2Rows() => ExpectedRows.Load("U2", 1);
    public static IEnumerable<object[]> U3Rows() => ExpectedRows.Load("U3", 1);
    public static IEnumerable<object[]> U3PutRows() => ExpectedRows.Load("U3put", 1);

    private static string Cv(QueryRequest r) =>
        string.Join(",", r.ExpressionAttributeValues.Where(kv => kv.Key != ":p0" || kv.Value.S != "p").Select(kv => kv.Value.S ?? kv.Value.N ?? "?"));

    // The PartiQL builder is a code path of its own: its parameter is the text that the format-string path writes for the same value.
    private static string PartiQlParameter(DateTime v)
    {
        var builder = new PartiQLRequestBuilder<SfAttr>(Client);
        builder.WithStatement("SELECT * FROM probe_attr WHERE ts = {0}", v);
        return builder.ToRequest().Parameters[0].S;
    }

    private static (Func<string>, Func<string>, Func<string>) Fns(Func<string> filter, Func<string> update, Func<string> put) => (filter, update, put);

    private static string Uv(UpdateItemRequest r) => string.Join(",", r.ExpressionAttributeValues.Select(kv => kv.Value.S ?? kv.Value.N ?? "?"));

    private static string Pv(PutItemRequest r) => string.Join(",", (r.ExpressionAttributeValues ?? new()).Select(kv => kv.Value.S ?? kv.Value.N ?? "?"));

    // C1: six properties, three values. Every lambda path writes the text of a Put (kind converts, then Format).
    [ZoneTheory]
    [MemberData(nameof(C1Rows))]
    public void C1_FilterUpdateAndPutConditionValues_AreTheTextAPutWrites(string zone, string key, string expected)
    {
        var k = ExpectedRows.Key(key);
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var attr = new SfAttrTable(Client, "probe_attr");
            var v = StoredFormatEnvironment.ClockValue(k[1]);
            var (cond, upd, put) = k[0] switch
            {
                "KnFnone (no kind, no Format)" => Fns(
                    () => Cv(attr.SfAttrs.Query(x => x.Pk == "p").WithFilter(x => x.KnFnone == v).ToQueryRequest()),
                    () => Uv(attr.SfAttrs.Update("p").Set(x => new SfAttrUpdateModel { KnFnone = v }).ToUpdateItemRequest()),
                    () => Pv(attr.SfAttrs.Put(new SfAttr()).Where(x => x.KnFnone == v).ToPutItemRequest())),
                "KuFnone (Utc)" => Fns(
                    () => Cv(attr.SfAttrs.Query(x => x.Pk == "p").WithFilter(x => x.KuFnone == v).ToQueryRequest()),
                    () => Uv(attr.SfAttrs.Update("p").Set(x => new SfAttrUpdateModel { KuFnone = v }).ToUpdateItemRequest()),
                    () => Pv(attr.SfAttrs.Put(new SfAttr()).Where(x => x.KuFnone == v).ToPutItemRequest())),
                "KlFnone (Local)" => Fns(
                    () => Cv(attr.SfAttrs.Query(x => x.Pk == "p").WithFilter(x => x.KlFnone == v).ToQueryRequest()),
                    () => Uv(attr.SfAttrs.Update("p").Set(x => new SfAttrUpdateModel { KlFnone = v }).ToUpdateItemRequest()),
                    () => Pv(attr.SfAttrs.Put(new SfAttr()).Where(x => x.KlFnone == v).ToPutItemRequest())),
                "KsFnone (Unspecified declared)" => Fns(
                    () => Cv(attr.SfAttrs.Query(x => x.Pk == "p").WithFilter(x => x.KsFnone == v).ToQueryRequest()),
                    () => Uv(attr.SfAttrs.Update("p").Set(x => new SfAttrUpdateModel { KsFnone = v }).ToUpdateItemRequest()),
                    () => Pv(attr.SfAttrs.Put(new SfAttr()).Where(x => x.KsFnone == v).ToPutItemRequest())),
                "KuFdate (Utc, Format yyyy-MM-dd)" => Fns(
                    () => Cv(attr.SfAttrs.Query(x => x.Pk == "p").WithFilter(x => x.KuFdate == v).ToQueryRequest()),
                    () => Uv(attr.SfAttrs.Update("p").Set(x => new SfAttrUpdateModel { KuFdate = v }).ToUpdateItemRequest()),
                    () => Pv(attr.SfAttrs.Put(new SfAttr()).Where(x => x.KuFdate == v).ToPutItemRequest())),
                "KuFo (Utc, Format o)" => Fns(
                    () => Cv(attr.SfAttrs.Query(x => x.Pk == "p").WithFilter(x => x.KuFo == v).ToQueryRequest()),
                    () => Uv(attr.SfAttrs.Update("p").Set(x => new SfAttrUpdateModel { KuFo = v }).ToUpdateItemRequest()),
                    () => Pv(attr.SfAttrs.Put(new SfAttr()).Where(x => x.KuFo == v).ToPutItemRequest())),
                _ => throw new InvalidOperationException(k[0]),
            };
            string.Join("\t", "filter " + Try(cond), "update " + Try(upd), "put-condition " + Try(put)).Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // C2: the untyped path. A format string has no property, so it writes the value as it is ("o" text, or the {0:fmt} text).
    [ZoneTheory]
    [MemberData(nameof(C2Rows))]
    public void C2_FormatStringValue_HasNoPropertyAndIsWrittenAsItIs(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var attr = new SfAttrTable(Client, "probe_attr");
            var v = StoredFormatEnvironment.ClockValue(key);
            string.Join("\t",
                "format {0}: " + Try(() => Cv(attr.SfAttrs.Query(x => x.Pk == "p").WithFilter("ts = {0}", v).ToQueryRequest())),
                "format {0:yyyy-MM-dd}: " + Try(() => Cv(attr.SfAttrs.Query(x => x.Pk == "p").WithFilter("ts = {0:yyyy-MM-dd}", v).ToQueryRequest())),
                "partiql {0}: " + Try(() => PartiQlParameter(v)))
                .Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // C3: the midnight edge. A Local value of 22:30 on 3 March is 4 March in UTC when the zone is behind UTC; a property declared Utc with
    // Format yyyy-MM-dd stores the UTC date, and the condition and the update value now say the same (#378).
    [ZoneTheory]
    [MemberData(nameof(C3Rows))]
    public void C3_MidnightEdge_ConditionAndUpdateValueAgreeWithThePut(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var attr = new SfAttrTable(Client, "probe_attr");
            var late = new DateTime(2025, 3, 3, 22, 30, 0, DateTimeKind.Local);
            var actual = key switch
            {
                "value" => string.Join("\t", Describe(late), "UTC instant " + Clock(late.ToUniversalTime())),
                "write (ToDynamoDb)" => Av(SfAttr.ToDynamoDb(new SfAttr { KuFdate = late })["ku_fdate"]),
                "filter / update value" => string.Join("\t",
                    Cv(attr.SfAttrs.Query(x => x.Pk == "p").WithFilter(x => x.KuFdate == late).ToQueryRequest()),
                    Uv(attr.SfAttrs.Update("p").Set(x => new SfAttrUpdateModel { KuFdate = late }).ToUpdateItemRequest())),
                _ => throw new InvalidOperationException(key),
            };
            actual.Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // C4: more shapes on a Format-only property and a Utc property: ==, >=, Between (both bounds), and a constructor call that is rejected.
    [ZoneTheory]
    [MemberData(nameof(C4Rows))]
    public void C4_MoreConditionShapes_AppliesTheFormatAndTheKind(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var attr = new SfAttrTable(Client, "probe_attr");
            var w = StoredFormatEnvironment.ClockValue(key);
            var hi = w.AddDays(1);
            string.Join("\t",
                "== variable (KuFdate): " + Try(() => Cv(attr.SfAttrs.Query(x => x.Pk == "p").WithFilter(x => x.KuFdate == w).ToQueryRequest())),
                "== new DateTime(...) (KuFdate): " + Try(() => Cv(attr.SfAttrs.Query(x => x.Pk == "p").WithFilter(x => x.KuFdate == new DateTime(2025, 3, 4, 9, 30, 0, 123, w.Kind)).ToQueryRequest())),
                ">= variable (KuFdate): " + Try(() => Cv(attr.SfAttrs.Query(x => x.Pk == "p").WithFilter(x => x.KuFdate >= w).ToQueryRequest())),
                "Between (KuFdate): " + Try(() => Cv(attr.SfAttrs.Query(x => x.Pk == "p").WithFilter(x => x.KuFdate.Between(w, hi)).ToQueryRequest())),
                "Between (KuFnone): " + Try(() => Cv(attr.SfAttrs.Query(x => x.Pk == "p").WithFilter(x => x.KuFnone.Between(w, hi)).ToQueryRequest())))
                .Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // U2: IfNotExists, list Append and SetAt, a nullable assignment and a nested map path. A scalar assignment, IfNotExists and a nullable take the
    // declared kind. The elements of Append and SetAt are written as the "o" text of the value as it is (no declared kind is applied to one element
    // of a list in an update; draft issue 02 of the #330 preparation, not filed). The nested path uses the [DynamoDbAttribute] name (#382).
    [ZoneTheory]
    [MemberData(nameof(U2Rows))]
    public void U2_MoreUpdateShapes_ScalarAssignmentsTakeTheDeclaredKindListElementsDoNot(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var attr = new SfAttrTable(Client, "probe_attr");
            var shapesT = new SfShapesTable(Client, "probe_shapes");
            var nestedT = new SfNestedHostTable(Client, "probe_nested");
            var w = StoredFormatEnvironment.ClockValue(key);
            string.Join("\t",
                "IfNotExists (KuFnone): " + Try(() => UvAv(attr.SfAttrs.Update("p").Set(x => new SfAttrUpdateModel { KuFnone = x.KuFnone.IfNotExists(w) }).ToUpdateItemRequest())),
                "IfNotExists (KuFdate Format): " + Try(() => UvAv(attr.SfAttrs.Update("p").Set(x => new SfAttrUpdateModel { KuFdate = x.KuFdate.IfNotExists(w) }).ToUpdateItemRequest())),
                "Append (ListUtc): " + Try(() => UvAv(shapesT.SfShapess.Update("p").Set(x => x.ListUtc.Append(w)).ToUpdateItemRequest())),
                "SetAt (ListUtc): " + Try(() => UvAv(shapesT.SfShapess.Update("p").Set(x => x.ListUtc.SetAt(0, w)).ToUpdateItemRequest())),
                "nullable (NullableUtc): " + Try(() => UvAv(shapesT.SfShapess.Update("p").Set(x => new SfShapesUpdateModel { NullableUtc = w }).ToUpdateItemRequest())),
                "nested (Inner.AtUtc): " + Try(() =>
                {
                    var r = nestedT.SfNestedHosts.Update("p").Set(x => new SfNestedHostUpdateModel { Inner = new SfInnerUpdateModel { AtUtc = w } }).ToUpdateItemRequest();
                    return r.UpdateExpression + " | " + string.Join(",", r.ExpressionAttributeNames.Select(kv => kv.Key + "=" + kv.Value)) + " | " + UvAv(r);
                }))
                .Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // U3: a whole Dictionary<string, DateTime>, Dictionary<string, string> and List<DateTime> assigned in an update are stored as an M and an L
    // with the values converted like a Put converts them (#385), whatever the current culture.
    [ZoneTheory]
    [MemberData(nameof(U3Rows))]
    public void U3_WholeValueAssignment_StoresAnMapAndConvertsLikeAPut(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var mapHostT = new SfMapHostTable(Client, "probe_maphost");
            var v = StoredFormatEnvironment.ClockValue(key);
            var dm = new Dictionary<string, DateTime> { ["k"] = v };
            var sm = new Dictionary<string, string> { ["k"] = "s" };
            var lst = new List<DateTime> { v };
            string UpdDump(UpdateItemRequest r) => r.UpdateExpression + " | " + UvAv(r);
            string.Join("\t",
                "update MapDt (Dictionary<string,DateTime>, no kind): " + Try(() => UpdDump(mapHostT.SfMapHosts.Update("p").Set(x => new SfMapHostUpdateModel { MapDt = dm }).ToUpdateItemRequest())),
                "update MapDtUtc (declared Utc): " + Try(() => UpdDump(mapHostT.SfMapHosts.Update("p").Set(x => new SfMapHostUpdateModel { MapDtUtc = dm }).ToUpdateItemRequest())),
                "update MapStr (Dictionary<string,string>): " + Try(() => UpdDump(mapHostT.SfMapHosts.Update("p").Set(x => new SfMapHostUpdateModel { MapStr = sm }).ToUpdateItemRequest())),
                "update ListDtUtc (whole list, declared Utc): " + Try(() => UpdDump(mapHostT.SfMapHosts.Update("p").Set(x => new SfMapHostUpdateModel { ListDtUtc = lst }).ToUpdateItemRequest())))
                .Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // U3 (Put): the same values written by a Put, for comparison with the update above.
    [ZoneTheory]
    [MemberData(nameof(U3PutRows))]
    public void U3_Put_WritesTheSameValuesAsTheWholeValueUpdate(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var v = StoredFormatEnvironment.ClockValue(key);
            var dm = new Dictionary<string, DateTime> { ["k"] = v };
            var sm = new Dictionary<string, string> { ["k"] = "s" };
            var lst = new List<DateTime> { v };
            var item = SfMapHost.ToDynamoDb(new SfMapHost { MapDt = dm, MapDtUtc = dm, MapStr = sm, ListDtUtc = lst });
            string.Join("\t", "Put map_dt " + Av(item["map_dt"]), "map_dt_utc " + Av(item["map_dt_utc"]), "map_str " + Av(item["map_str"]), "list_dt_utc " + Av(item["list_dt_utc"]))
                .Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }
}
