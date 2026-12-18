using System.Globalization;
using System.Text;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Xunit;
using static Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat.StoredText;

namespace Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat;

/// <summary>
/// Characterization (GitHub issue #306, spec of #330, PR 1): the text that the generated mapper writes for a
/// <see cref="DateTime"/> attribute on <c>develop</c>, for each declared <c>DateTimeKind</c>, each <c>Format</c> and each
/// kind of the value, in three process time zones and under en-US and de-DE. The expected text of every row was captured
/// from a probe that runs the same code (rows in <c>Expected/*.tsv</c>). A row that changes is a behavior change: change it
/// only together with the <c>CHANGELOG.md</c> entry that says so. No library code is touched by these tests.
/// </summary>
[Collection(StoredFormatEnvironment.CollectionName)]
[Trait("Category", "Unit")]
[Trait("Category", "TimeZone")]
public class AttributeValueWriteTests
{
    public static IEnumerable<object[]> W1Rows() => ExpectedRows.Load("W1", 3);
    public static IEnumerable<object[]> W2Rows() => ExpectedRows.Load("W2", 3);
    public static IEnumerable<object[]> W3Rows() => ExpectedRows.Load("W3", 1);
    public static IEnumerable<object[]> S1Rows() => ExpectedRows.Load("S1", 2);
    public static IEnumerable<object[]> N1Rows() => ExpectedRows.Load("N1", 1);
    public static IEnumerable<object[]> E1Rows() => ExpectedRows.Load("E1", 1);
    public static IEnumerable<object[]> M1Rows() => ExpectedRows.Load("M1", 1);
    public static IEnumerable<object[]> X1Rows() => ExpectedRows.Load("X1", 1);

    // W1: a scalar DateTime with every combination of declared kind (none, Utc, Local, Unspecified) and Format.
    // The declared kind converts the value first (Utc: ToUniversalTime, Local: ToLocalTime, a declared Unspecified converts
    // nothing), then the Format or "o" is applied with the invariant culture.
    [ZoneTheory]
    [MemberData(nameof(W1Rows))]
    public void W1_ScalarWrite_TextPerDeclaredKindFormatAndValueKind(string zone, string key, string expected)
    {
        var k = ExpectedRows.Key(key);
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var combo = SfAttrCombos.All.Single(c => (c.Kind ?? "(none)") == k[1] && (c.Format ?? "(none)") == k[2]);
            var item = SfAttr.ToDynamoDb(SfAttrCombos.Make(StoredFormatEnvironment.ClockValue(k[0])));
            Try(() => Av(item[combo.Attr])).Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // W2 (spec 3.3.1): a Format that writes or converts a zone: u, r, R, U, K, zzz, a bare Z, a quoted Z, a quoted GMT, a date only.
    // The row's last column is the text read back through the same property (clock[Kind] and the instant).
    [ZoneTheory]
    [MemberData(nameof(W2Rows))]
    public void W2_ZoneClaimingFormats_StoredTextAndReadBack(string zone, string key, string expected)
    {
        var k = ExpectedRows.Key(key);
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var combo = SfFmtCombos.All.Single(c => c.Kind == k[1] && c.Format == k[2]);
            var item = SfFmt.ToDynamoDb(SfFmtCombos.Make(StoredFormatEnvironment.ClockValue(k[0])));
            var stored = Try(() => Av(item[combo.Attr]));
            var back = Try(() =>
            {
                var one = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p" }, [combo.Attr] = item[combo.Attr] };
                var e = SfFmt.FromDynamoDb<SfFmt>(one);
                var d = (DateTime)typeof(SfFmt).GetProperty(combo.Prop)!.GetValue(e)!;
                return Describe(d) + (d.Kind == DateTimeKind.Unspecified ? "" : " = " + Clock(d.ToUniversalTime()) + "Z");
            });
            (stored + "\t" + back).Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // W3: the .NET standard format specifiers on the three kinds, no library involved. This is what the zone claims of W2 rest on:
    // u and r write a literal Z or GMT and convert nothing, U converts to UTC and then writes no zone.
    [ZoneTheory]
    [MemberData(nameof(W3Rows))]
    public void W3_StandardSpecifiers_OfDotNetItself(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var spec = key;
            var u = StoredFormatEnvironment.ClockValue("Utc");
            var l = StoredFormatEnvironment.ClockValue("Local");
            var x = StoredFormatEnvironment.ClockValue("Unspecified");
            string.Join("\t", "Utc " + u.ToString(spec, Inv), "Local " + l.ToString(spec, Inv), "Unspecified " + x.ToString(spec, Inv))
                .Should().Be(expected, $"{spec} in {zone} under {culture}");
        });
    }

    // S1: nullable, List<DateTime>, Dictionary<string, DateTime>, DateTimeOffset, DateOnly, TimeOnly and [TimeToLive].
    // Since #380 the declared kind applies to the elements of a list (the declared-Utc list converts every element).
    [ZoneTheory]
    [MemberData(nameof(S1Rows))]
    public void S1_OtherShapes_TextPerValueKind(string zone, string key, string expected)
    {
        var k = ExpectedRows.Key(key);
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var dto = new DateTimeOffset(2025, 3, 4, 9, 30, 0, 123, TimeSpan.FromHours(-6));
            SfShapes shapes;
            if (Enum.TryParse<DateTimeKind>(k[0], out _))
            {
                var v = StoredFormatEnvironment.ClockValue(k[0]);
                shapes = new SfShapes
                {
                    NullableUtc = v,
                    ListUtc = new() { v },
                    ListNone = new() { v },
                    Ttl = new DateTime(2025, 3, 4, 9, 30, 0, v.Kind),
                };
            }
            else
            {
                k[0].Should().Be("(DateTimeOffset -06:00 / DateOnly / TimeOnly)");
                shapes = new SfShapes
                {
                    DtoUtc = dto,
                    DtoDate = dto,
                    DateOnlyValue = new DateOnly(2025, 3, 4),
                    TimeOnlyValue = new TimeOnly(9, 30, 0, 123),
                    Ttl = StoredFormatEnvironment.ClockValue("Utc"),
                };
            }
            var item = SfShapes.ToDynamoDb(shapes);
            Av(item[k[1]]).Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // S1 (other types, no zone dependence): a DateTimeOffset keeps its own offset, written as +00:00 and not Z for offset zero, and a declared DateTimeKind
    // on it does nothing. A TimeSpan is its tick count in an N.
    [ZoneTheory]
    [MemberData(nameof(ZonesOnly))]
    public void S1_DateTimeOffsetAndTimeSpan_AreWrittenWithTheirOwnOffsetAndAsTicks(string zone)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var item = SfShapes.ToDynamoDb(new SfShapes
            {
                DtoUtc = new DateTimeOffset(2025, 3, 4, 9, 30, 0, 123, TimeSpan.Zero),
                DtoDate = new DateTimeOffset(2025, 3, 4, 23, 30, 0, 123, TimeSpan.FromHours(5.5)),
                Span = TimeSpan.FromHours(2),
                Ttl = StoredFormatEnvironment.ClockValue("Utc"),
            });
            Av(item["dto_utc"]).Should().Be("S:2025-03-04T09:30:00.1230000+00:00", $"in {zone} under {culture}");
            Av(item["dto_date"]).Should().Be("S:2025-03-04", "Format yyyy-MM-dd drops the offset and keeps the date of the offset clock");
            Av(item["span"]).Should().Be("N:72000000000", $"in {zone} under {culture}");
        });
    }

    // A [TimeToLive] DateTime is Unix seconds in an N, and a value before 1970-01-01 (default(DateTime) included) is not written: the mapper throws.
    [ZoneTheory]
    [MemberData(nameof(ZonesOnly))]
    public void S1_TimeToLiveBeforeTheEpoch_ThrowsAMappingException(string zone)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var act = () => SfShapes.ToDynamoDb(new SfShapes());
            var thrown = act.Should().Throw<Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException>($"default(DateTime) is before the epoch, in {zone} under {culture}").Which;
            thrown.Message.Should().Contain("'Ttl'");
            var chain = new List<Exception>();
            for (Exception? e = thrown; e is not null; e = e.InnerException) chain.Add(e);
            chain.Should().Contain(e => e is ArgumentOutOfRangeException, "the cause is a value before the Unix epoch");
        });
    }

    // S1 (map): a Dictionary<string, DateTime> is stored as an M. Kept apart from SfShapes so that no entity has three complex properties.
    [ZoneTheory]
    [MemberData(nameof(ZonesOnly))]
    public void S1_DictionaryValues_AreWrittenLikeTheScalarWithTheSameDeclaration(string zone)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            foreach (var kind in StoredFormatEnvironment.ValueKinds)
            {
                var v = StoredFormatEnvironment.ClockValue(kind);
                var item = SfMapHost.ToDynamoDb(new SfMapHost { MapDt = new() { ["k"] = v }, MapDtUtc = new() { ["k"] = v } });
                // no declared kind: "O" text of the value as it is. Utc declared: converted to UTC first.
                Av(item["map_dt"]).Should().Be("M:{k=S:" + v.ToString("O", Inv) + "}", $"{kind} in {zone} under {culture}");
                Av(item["map_dt_utc"]).Should().Be("M:{k=S:" + v.ToUniversalTime().ToString("O", Inv) + "}", $"{kind} in {zone} under {culture}");
            }
        });
    }

    public static IEnumerable<object[]> ZonesOnly() => StoredFormatEnvironment.Zones.Select(z => new object[] { z });

    // Q1: default(DateTime) and DateTime.MinValue are Unspecified. With a declared Utc or Local they are shifted by the offset that
    // the zone had in the year 1, so the stored instant is made up. The offset comes from the zone data of the machine, so the
    // expectation is computed from it and not written as a literal.
    [ZoneTheory]
    [MemberData(nameof(ZonesOnly))]
    public void Q1_MinValueWithADeclaredKind_IsShiftedByTheOffsetOfYearOne(string zone)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var item = SfAttr.ToDynamoDb(SfAttrCombos.Make(DateTime.MinValue));
            Av(item["kn_fnone"]).Should().Be("S:0001-01-01T00:00:00.0000000", "no declared kind keeps the Unspecified clock");
            Av(item["ks_fnone"]).Should().Be("S:0001-01-01T00:00:00.0000000", "a declared Unspecified converts nothing");
            // ToUniversalTime() treats the Unspecified clock as local: it subtracts the offset that the zone had in the year 1
            // (and stops at MinValue when the offset is ahead of UTC, as in Tokyo)
            Av(item["ku_fnone"]).Should().Be("S:" + DateTime.MinValue.ToUniversalTime().ToString("O", Inv), $"in {zone}");
            if (zone == "UTC")
            {
                Av(item["ku_fnone"]).Should().Be("S:0001-01-01T00:00:00.0000000Z");
            }
        });
    }

    // N1: a DateTime in a [DynamoDbMap] nested type uses the DateTimeKind declaration of the nested type.
    [ZoneTheory]
    [MemberData(nameof(N1Rows))]
    public void N1_NestedMapType_UsesItsOwnDeclaration(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var v = StoredFormatEnvironment.ClockValue(key);
            var item = SfNestedHost.ToDynamoDb(new SfNestedHost { Inner = new SfInner { AtUtc = v, AtNone = v } });
            var m = item["inner"].M;
            ("at_utc(Utc declared) " + Av(m["at_utc"]) + "\t" + "at_none " + Av(m["at_none"])).Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // E1: an [Encrypted] DateTime encrypts ToString("O") of the value, with no conversion and no Format, whatever the declared kind
    // (an identity encryptor shows the plaintext).
    [ZoneTheory]
    [MemberData(nameof(E1Rows))]
    public async Task E1_EncryptedDateTime_PlaintextIsOTextOfTheValueAsItIs(string zone, string key, string expected)
    {
        await StoredFormatEnvironment.RunAsync(zone, async culture =>
        {
            var v = StoredFormatEnvironment.ClockValue(key);
            var item = await SfEnc.ToDynamoDbAsync(new SfEnc { SecretUtc = v, SecretNone = v }, null, new IdentityEncryptor()).ConfigureAwait(false);
            string.Join("\t", "secret_utc(Utc declared)", Av(item["secret_utc"]), "secret_none", Av(item["secret_none"]))
                .Should().Be(expected, $"{key} in {zone} under {culture}");
        }).ConfigureAwait(false);
    }

    // M1: the generated property metadata carries the declared kind and the Format.
    [ZoneTheory]
    [MemberData(nameof(M1Rows))]
    public void M1_PropertyMetadata_CarriesTheDeclaredKindAndFormat(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var p = SfAttr.GetEntityMetadata().Properties.Single(x => x.PropertyName == key);
            ("DateTimeKind=" + (p.DateTimeKind?.ToString() ?? "null") + "\t" + "Format=" + (p.Format ?? "null"))
                .Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // X1: dynamic fields write ToString("O") of the value as it is (no declared kind: they are schema-less), and SetMap<T> writes
    // the typed nested entity with the declaration of T.
    [ZoneTheory]
    [MemberData(nameof(X1Rows))]
    public void X1_DynamicFields_WriteOTextOfTheValueAsItIs(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var v = StoredFormatEnvironment.ClockValue(key);
            var f = new DynamicFieldCollection();
            f.SetDateTime("when", v);
            f.SetMap("m", new SfInner { AtUtc = v, AtNone = v });
            var raw = f.ToDictionary(kv => kv.Key, kv => kv.Value);
            string.Join("\t", "SetDateTime " + Av(raw["when"]), "SetMap at_utc " + Av(raw["m"].M["at_utc"]), "at_none " + Av(raw["m"].M["at_none"]))
                .Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // O1 (spec 3.5, 7.1): DynamoDB compares S values by their UTF-8 bytes. Text with different zone designators does not sort by instant.
    // 2025-03-04T20:30:00-06:00 is the later instant (02:30Z on 5 March) and sorts before 2025-03-04T22:00:00Z.
    [Fact]
    public void O1_TextWithDifferentZoneDesignators_DoesNotSortByInstant()
    {
        const string offsetText = "2025-03-04T20:30:00.0000000-06:00";
        const string zText = "2025-03-04T22:00:00.0000000Z";
        string.CompareOrdinal(offsetText, zText).Should().BeNegative("the byte order puts the offset text first");
        DateTimeOffset.Parse(offsetText, Inv).Should().BeAfter(DateTimeOffset.Parse(zText, Inv), "although it is the later instant");
        // the same instant as Z text and as offset text is two different strings
        string.CompareOrdinal("2025-03-04T15:30:00.1230000Z", "2025-03-04T09:30:00.1230000-06:00").Should().NotBe(0);
        DateTimeOffset.Parse("2025-03-04T15:30:00.1230000Z", Inv).Should().Be(DateTimeOffset.Parse("2025-03-04T09:30:00.1230000-06:00", Inv));
    }

    // Text with the same zone designator and the same number of fraction digits sorts by instant: the stored text of a property declared Utc.
    [ZoneTheory]
    [MemberData(nameof(ZonesOnly))]
    public void O1_TextOfADeclaredUtcProperty_SortsByInstant(string zone)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var values = new[]
            {
                new DateTime(2025, 12, 31, 23, 59, 59, 999, DateTimeKind.Utc),
                new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Local),
                new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Unspecified),
                new DateTime(2024, 3, 10, 2, 30, 0, 0, DateTimeKind.Utc),
                new DateTime(2025, 3, 4, 15, 30, 0, 124, DateTimeKind.Utc),
            };
            var byText = values.OrderBy(v => SfAttr.ToDynamoDb(new SfAttr { KuFnone = v })["ku_fnone"].S, StringComparer.Ordinal).Select(v => v.ToUniversalTime()).ToList();
            byText.Should().BeInAscendingOrder($"in {zone} under {culture}");
        });
    }

    internal sealed class IdentityEncryptor : IFieldEncryptor
    {
        public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default) => Task.FromResult(plaintext);
        public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default) => Task.FromResult(ciphertext);
    }
}
