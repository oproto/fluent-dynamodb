using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using NSubstitute;
using Xunit;
using static Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat.StoredText;

namespace Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat;

/// <summary>
/// Characterization (GitHub issue #306, spec of #330, PR 1) of a <see cref="DateTime"/> that is part of a key: a component of a
/// <c>[Computed]</c> key (the mapper, <c>Keys.Pk/Sk</c> and the typed <c>Get</c>, <c>Delete</c> and <c>Update</c> overloads), a
/// specifier in the placeholder of a key, the read of the key text, and a <c>DateTime</c> that is the key attribute itself.
/// The key text of a component is the clock of the value as it is, with a literal <c>Z</c>, whatever the kind of the value
/// and whatever the declared kind of any column: a key never converts.
/// </summary>
[Collection(StoredFormatEnvironment.CollectionName)]
[Trait("Category", "Unit")]
[Trait("Category", "TimeZone")]
public class KeyTextTests
{
    private static readonly IAmazonDynamoDB Client = Substitute.For<IAmazonDynamoDB>();

    public static IEnumerable<object[]> K1Rows() => ExpectedRows.Load("K1", 2);
    public static IEnumerable<object[]> K3Rows() => ExpectedRows.Load("K3", 1);
    public static IEnumerable<object[]> K4Rows() => ExpectedRows.Load("K4", 1);
    public static IEnumerable<object[]> K5Rows() => ExpectedRows.Load("K5", 1);
    public static IEnumerable<object[]> K6Rows() => ExpectedRows.Load("K6", 1);
    public static IEnumerable<object[]> K7Rows() => ExpectedRows.Load("K7", 2);
    public static IEnumerable<object[]> B1Rows() => ExpectedRows.Load("B1", 1);

    // K1: the same key text for the three kinds. A Local value claims Z for a clock that is not UTC.
    [ZoneTheory]
    [MemberData(nameof(K1Rows))]
    public void K1_ComputedKeyComponent_SameTextInTheMapperTheKeysClassAndTheTypedOverloads(string zone, string key, string expected)
    {
        var k = ExpectedRows.Key(key);
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var v = StoredFormatEnvironment.ClockValue(k[0]);
            string actual;
            switch (k[1])
            {
                case "KSep Separator":
                    var ksep = new SfKSepTable(Client, "probe_ksep");
                    actual = string.Join("\t",
                        Try(() => SfKSep.ToDynamoDb(new SfKSep { Pk = "p", Day = v, Marker = "m" })["sk"].S),
                        Try(() => SfKSep.Keys.Sk(v, "m")),
                        Try(() => ksep.SfKSeps.Get("p", v, "m").ToGetItemRequest().Key["sk"].S),
                        Try(() => ksep.SfKSeps.Delete("p", v, "m").ToDeleteItemRequest().Key["sk"].S),
                        Try(() => ksep.SfKSeps.Update("p", v, "m").ToUpdateItemRequest().Key["sk"].S));
                    break;
                case "KFmt Format {Day}":
                    var kfmt = new SfKFmtTable(Client, "probe_kfmt");
                    actual = string.Join("\t",
                        Try(() => SfKFmt.ToDynamoDb(new SfKFmt { Pk = "p", Day = v, Marker = "m" })["sk"].S),
                        Try(() => SfKFmt.Keys.Sk(v, "m")),
                        Try(() => kfmt.SfKFmts.Get("p", v, "m").ToGetItemRequest().Key["sk"].S), "", "");
                    break;
                case "KSpecDate {Day:yyyy-MM-dd}":
                    var kspecd = new SfKSpecDateTable(Client, "probe_kspecd");
                    actual = string.Join("\t",
                        Try(() => SfKSpecDate.ToDynamoDb(new SfKSpecDate { Pk = "p", Day = v, Marker = "m" })["sk"].S),
                        Try(() => SfKSpecDate.Keys.Sk(v, "m")),
                        Try(() => kspecd.SfKSpecDates.Get("p", v, "m").ToGetItemRequest().Key["sk"].S), "", "");
                    break;
                case "KSpecO {Day:O}":
                    var kspeco = new SfKSpecOTable(Client, "probe_kspeco");
                    actual = string.Join("\t",
                        Try(() => SfKSpecO.ToDynamoDb(new SfKSpecO { Pk = "p", Day = v, Marker = "m" })["sk"].S),
                        Try(() => SfKSpecO.Keys.Sk(v, "m")),
                        Try(() => kspeco.SfKSpecOs.Get("p", v, "m").ToGetItemRequest().Key["sk"].S), "", "");
                    break;
                default:
                    throw new InvalidOperationException(key);
            }
            actual.Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // K3: the read of key text. Only yyyy-MM-ddTHH:mm:ss.fffZ is accepted, by Keys.Extract*Components and by [Extracted]; the result has Kind Utc.
    [ZoneTheory]
    [MemberData(nameof(K3Rows))]
    public void K3_KeyTextRead_AcceptsOnlyTheCanonicalText(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var text = key;
            var actual = string.Join("\t",
                Try(() => { var c = SfKSep.Keys.ExtractSkComponents(text); return "Extract " + Describe(c.Day); }),
                Try(() => { var e = SfKSep.FromDynamoDb<SfKSep>(new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p" }, ["sk"] = new() { S = text } }); return "Extracted " + Describe(e.Day); }));
            actual.Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // K4: the key text of a Local value claims Z. The instant that the text denotes differs from the real instant of the value by the zone offset.
    [ZoneTheory]
    [MemberData(nameof(K4Rows))]
    public void K4_KeyTextOfALocalValue_ClaimsZForANonUtcClock(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var v = StoredFormatEnvironment.ClockValue(key);
            var keyText = SfKSep.Keys.Sk(v, "m").Split('#')[0];
            var claimed = DateTimeOffset.Parse(keyText, Inv, System.Globalization.DateTimeStyles.RoundtripKind);
            var realUtc = v.Kind == DateTimeKind.Unspecified ? (DateTime?)null : v.ToUniversalTime();
            var actual = string.Join("\t", keyText, "claimed instant " + claimed.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fff", Inv) + "Z",
                realUtc is null ? "real instant: not defined (Unspecified)" : "real instant " + realUtc.Value.ToString("yyyy-MM-ddTHH:mm:ss.fff", Inv) + "Z",
                realUtc is null ? "" : (claimed.UtcDateTime == realUtc.Value ? "same" : "DIFFERENT by " + (claimed.UtcDateTime - realUtc.Value)));
            actual.Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // K5: a source property that is also a column with DateTimeKind.Utc converts in the column and not in the key text of the same item.
    [ZoneTheory]
    [MemberData(nameof(K5Rows))]
    public void K5_SourcePropertyThatIsAlsoAColumn_ConvertsInTheColumnAndNotInTheKey(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var item = SfKOwn.ToDynamoDb(new SfKOwn { Pk = "p", Day = StoredFormatEnvironment.ClockValue(key), Marker = "m" });
            string.Join("\t", Av(item["day_col"]), Av(item["sk"])).Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // K6: an update that assigns both source properties of a non-key [Computed] attribute recomputes it with the same key text.
    [ZoneTheory]
    [MemberData(nameof(K6Rows))]
    public void K6_UpdateThatRecomputesAComputedAttribute_WritesTheSameKeyText(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var v = StoredFormatEnvironment.ClockValue(key);
            var table = new SfKNonKeyTable(Client, "probe_knk");
            Try(() =>
            {
                var req = table.SfKNonKeys.Update("p").Set(x => new SfKNonKeyUpdateModel { Day = v, Marker = "m" }).ToUpdateItemRequest();
                return string.Join(" ; ", req.ExpressionAttributeValues.Select(kv => kv.Key + "=" + Av(kv.Value))) + "  [" + req.UpdateExpression + "]";
            }).Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // K7: a placeholder with a format specifier writes value.ToString(specifier, InvariantCulture) of the value as it is.
    // u, r, R, a literal Z and a literal GMT claim a zone that a Local or Unspecified value does not have; U converts by the zone of the machine.
    [ZoneTheory]
    [MemberData(nameof(K7Rows))]
    public void K7_KeyPlaceholderSpecifier_MapperAndKeysClassWriteTheSameText(string zone, string key, string expected)
    {
        var k = ExpectedRows.Key(key);
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var v = StoredFormatEnvironment.ClockValue(k[0]);
            var combo = SfKsCombos.All.Single(c => c.Spec == k[1]);
            var text = Try(() => combo.Keys(v));
            string.Join("\t", Try(() => combo.Map(v)), text, Try(() => combo.Read(text))).Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // B1: a DateTime that is the key attribute itself (not key text) is written with the rules of an attribute value: the mapper, the
    // typed Get overload and a lambda key condition agree (the key condition applies the declared kind since #378).
    [ZoneTheory]
    [MemberData(nameof(B1Rows))]
    public void B1_BareDateTimeKey_IsAnAttributeValueAndTheConditionAgreesWithThePut(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var v = StoredFormatEnvironment.ClockValue(key);
            var table = new SfBareKeyTable(Client, "probe_barekey");
            var item = SfBareKey.ToDynamoDb(new SfBareKey { Pk = v, Sk = "s" });
            var actual = string.Join("\t",
                "mapper pk " + Av(item["pk"]),
                Try(() => "typed Get " + Av(table.SfBareKeys.Get(v, "s").ToGetItemRequest().Key["pk"])),
                Try(() => "lambda Query " + string.Join(",", table.SfBareKeys.Query(x => x.Pk == v).ToQueryRequest().ExpressionAttributeValues.Select(kv => Av(kv.Value)))));
            actual.Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }
}
