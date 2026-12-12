using System.Text;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using Xunit;
using static Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat.StoredText;

namespace Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat;

/// <summary>
/// Characterization (GitHub issue #306, spec of #330, PR 1) of what the generated mapper returns for a stored
/// <see cref="DateTime"/> text: the kind of the result and the clock, for each declared kind, <c>Format</c> and text shape (a
/// text that ends in <c>Z</c>, one with an offset, one with no zone, a date only, and the text of other writers such as
/// JavaScript's <c>toISOString()</c>), in three process time zones and under en-US and de-DE. Since #381 a property with no
/// declared kind returns the clock of the text with <see cref="DateTimeKind.Unspecified"/> in every zone; only a declared
/// <see cref="DateTimeKind.Local"/> depends on the zone, by design. No validation happens on read.
/// </summary>
[Collection(StoredFormatEnvironment.CollectionName)]
[Trait("Category", "Unit")]
[Trait("Category", "TimeZone")]
public class AttributeValueReadTests
{
    public static IEnumerable<object[]> R1Rows() => ExpectedRows.Load("R1", 3);
    public static IEnumerable<object[]> S2Rows() => ExpectedRows.Load("S2", 1);
    public static IEnumerable<object[]> E2Rows() => ExpectedRows.Load("E2", 2);
    public static IEnumerable<object[]> X1GetRows() => ExpectedRows.Load("X1get", 2);
    public static IEnumerable<object[]> ZonesOnly() => StoredFormatEnvironment.Zones.Select(z => new object[] { z });

    [ZoneTheory]
    [MemberData(nameof(R1Rows))]
    public void R1_ScalarRead_KindAndClockPerDeclaredKindFormatAndText(string zone, string key, string expected)
    {
        var k = ExpectedRows.Key(key);
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var combo = SfAttrCombos.All.Single(c => (c.Kind ?? "(none)") == k[0] && (c.Format ?? "(none)") == k[1]);
            var item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p" }, [combo.Attr] = new() { S = k[2] } };
            var result = Try(() =>
            {
                var e = SfAttr.FromDynamoDb<SfAttr>(item);
                var d = (DateTime)typeof(SfAttr).GetProperty(combo.Prop)!.GetValue(e)!;
                return Describe(d) + " instant=" + (d.Kind == DateTimeKind.Unspecified ? "n/a" : Clock(d.ToUniversalTime()) + "Z");
            });
            result.Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // S2: the elements of a List<DateTime> declared Utc and the values of a Dictionary<string, DateTime> with no declared kind are read
    // like a scalar property with the same declaration (#380).
    [ZoneTheory]
    [MemberData(nameof(S2Rows))]
    public void S2_CollectionRead_ElementsAreReadLikeAScalar(string zone, string key, string expected)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var item = new Dictionary<string, AttributeValue>
            {
                ["pk"] = new() { S = "p" },
                ["list_utc"] = new() { L = new() { new() { S = "2025-03-04T09:30:00.1230000Z" }, new() { S = "2025-03-04T09:30:00.1230000+01:00" }, new() { S = "2025-03-04T09:30:00.1230000" } } },
            };
            var e = SfShapes.FromDynamoDb<SfShapes>(item);
            var map = SfMapHost.FromDynamoDb<SfMapHost>(new Dictionary<string, AttributeValue>
            {
                ["pk"] = new() { S = "p" },
                ["map_dt"] = new() { M = new() { ["z"] = new() { S = "2025-03-04T09:30:00.1230000Z" }, ["off"] = new() { S = "2025-03-04T09:30:00.1230000+01:00" }, ["none"] = new() { S = "2025-03-04T09:30:00.1230000" } } },
            });
            var actual = key switch
            {
                "list_utc (Utc declared)" => string.Join("\t", e.ListUtc.Select(Describe)),
                "map_none (z)" => Describe(map.MapDt["z"]),
                "map_none (off)" => Describe(map.MapDt["off"]),
                "map_none (none)" => Describe(map.MapDt["none"]),
                _ => throw new InvalidOperationException(key),
            };
            actual.Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }

    // E2: an [Encrypted] DateTime is read from the decrypted "O" text and labelled with the declared kind (an offset text is converted to the instant).
    [ZoneTheory]
    [MemberData(nameof(E2Rows))]
    public async Task E2_EncryptedRead_ParsesOTextAndLabelsWithTheDeclaredKind(string zone, string key, string expected)
    {
        var k = ExpectedRows.Key(key);
        await StoredFormatEnvironment.RunAsync(zone, async culture =>
        {
            var item = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "p" }, ["secret_utc"] = new() { B = new MemoryStream(Encoding.UTF8.GetBytes(k[1])) } };
            string result;
            try
            {
                var e = await SfEnc.FromDynamoDbAsync<SfEnc>(item, null, new AttributeValueWriteTests.IdentityEncryptor()).ConfigureAwait(false);
                result = Describe(e.SecretUtc);
            }
            catch (Exception ex)
            {
                result = Err(ex);
            }
            result.Should().Be(expected, $"{key} in {zone} under {culture}");
        }).ConfigureAwait(false);
    }

    // Q1 (read): default(DateTime) and DateTime.MinValue with a zone-bearing Format (zzz) and no declared kind are written with the offset that the zone has in the
    // year 1 (+09:18 in Tokyo). The read applies that offset to the clock, and in a zone ahead of UTC the instant lies before 0001-01-01, so the read of the item
    // throws DynamoDbMappingException. The library cannot read back what it wrote there (draft issue 03 of the #330 preparation, not filed; the cause is the #381 read).
    [ZoneTheory]
    [MemberData(nameof(ZonesOnly))]
    public void Q1_MinValueWithAZoneFormatAndNoDeclaredKind_ReadsBackOnlyWhenTheYearOneOffsetIsBehindUtc(string zone)
    {
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var item = SfAttr.ToDynamoDb(SfAttrCombos.Make(DateTime.MinValue));
            var yearOneOffset = TimeZoneInfo.Local.GetUtcOffset(DateTime.MinValue);
            var stored = item["kn_fzzz"].S;
            stored.Should().StartWith("0001-01-01T00:00:00" + (yearOneOffset < TimeSpan.Zero ? "-" : "+"), $"the offset of the year 1 in {zone}");
            var read = () => SfAttr.FromDynamoDb<SfAttr>(item);
            if (yearOneOffset > TimeSpan.Zero)
            {
                read.Should().Throw<Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException>($"{stored} cannot be read in {zone} under {culture}");
            }
            else
            {
                read.Should().NotThrow($"{stored} can be read in {zone} under {culture}");
                read().KnFzzz.Should().Be(DateTime.MinValue);
            }
        });
    }

    // X1 (read): DynamicFields.GetDateTime parses with RoundtripKind: Z gives Utc, an offset gives Local (converted to the zone of the machine),
    // no zone gives Unspecified. It is the one DateTime reader that depends on the machine zone for an offset text with no declared kind
    // (draft issue 01 of the #330 preparation, not filed).
    [ZoneTheory]
    [MemberData(nameof(X1GetRows))]
    public void X1_DynamicFieldsGetDateTime_ReadsWithRoundtripKind(string zone, string key, string expected)
    {
        var k = ExpectedRows.Key(key);
        StoredFormatEnvironment.Run(zone, culture =>
        {
            var f = new Oproto.FluentDynamoDb.Entities.DynamicFieldCollection(new Dictionary<string, AttributeValue> { ["when"] = new() { S = k[1] } });
            Try(() => Describe(f.GetDateTime("when")!.Value)).Should().Be(expected, $"{key} in {zone} under {culture}");
        });
    }
}
