using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;
using Amazon.DynamoDBv2.Model;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #299: a <see cref="DateTime"/> with <c>DateTimeKind = Utc</c> and a round-trip <c>Format = "o"</c>
/// was read back shifted by the machine's UTC offset, because the generated reader parsed with
/// <c>DateTimeStyles.None</c> (which converts a string that ends in <c>Z</c> to local time) and then relabelled
/// the local time as UTC. Entity and projection share the emitter, so both are covered here.
/// </summary>
/// <remarks>
/// The time zone tests change the process time zone through <c>TZ</c>, which works on Linux and macOS only.
/// On Windows they run in the machine's zone, so <see cref="UtcKindWithFormat_IsNotParsedWithTheLocalTimeZoneStyle"/>
/// checks the generated source on every operating system.
/// </remarks>
[Collection("LocalTimeZone")]
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class DateTimeKindFormatRoundTripTests
{
    private const string Utc = "new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc)";
    private const string Local = Utc + ".ToLocalTime()";
    private const string Unspecified = "new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Unspecified)";

    private static readonly string Ns = NextNamespace("DtFmt");

    private static readonly Lazy<CompiledSample> Sample = new(() => Compile(BuildMatrixSource(Ns, Properties), Ns));

    private static readonly MatrixProperty[] Properties =
    {
        new("DateTime", "UtcO", Utc, AttributeArgs: ", DateTimeKind = DateTimeKind.Utc, Format = \"o\""),
        new("DateTime?", "UtcONullable", Utc, AttributeArgs: ", DateTimeKind = DateTimeKind.Utc, Format = \"o\""),
        new("DateTime", "UtcPlain", Utc, AttributeArgs: ", DateTimeKind = DateTimeKind.Utc, Format = \"yyyy-MM-dd HH:mm:ss\""),
        new("DateTime", "UtcOffset", Utc, AttributeArgs: ", DateTimeKind = DateTimeKind.Utc, Format = \"yyyy-MM-dd HH:mm:sszzz\""),
        new("DateTime", "UtcNoFormat", Utc, AttributeArgs: ", DateTimeKind = DateTimeKind.Utc"),
        new("List<DateTime>", "UtcList", $"new List<DateTime> {{ {Utc}, {Utc}.AddHours(1) }}", Initializer: " = new();"),
        new("DateTime", "LocalO", Local, AttributeArgs: ", DateTimeKind = DateTimeKind.Local, Format = \"o\""),
        new("DateTime", "LocalPlain", Local, AttributeArgs: ", DateTimeKind = DateTimeKind.Local, Format = \"yyyy-MM-dd HH:mm:ss\""),
        new("DateTime", "LocalNoFormat", Local, AttributeArgs: ", DateTimeKind = DateTimeKind.Local"),
        new("DateTime", "UnspecifiedO", Unspecified, AttributeArgs: ", DateTimeKind = DateTimeKind.Unspecified, Format = \"o\""),
        new("DateTime", "UnspecifiedNoFormat", Unspecified, AttributeArgs: ", DateTimeKind = DateTimeKind.Unspecified"),
        new("DateTime?", "LocalONullable", Local, AttributeArgs: ", DateTimeKind = DateTimeKind.Local, Format = \"o\""),
        new("DateTime?", "LocalNoFormatNullable", Local, AttributeArgs: ", DateTimeKind = DateTimeKind.Local"),
        new("DateTime", "UnspecifiedPlain", Unspecified, AttributeArgs: ", DateTimeKind = DateTimeKind.Unspecified, Format = \"yyyy-MM-dd HH:mm:ss\""),
        new("DateTime?", "UnspecifiedONullable", Unspecified, AttributeArgs: ", DateTimeKind = DateTimeKind.Unspecified, Format = \"o\""),
        new("DateTime?", "UnspecifiedNoFormatNullable", Unspecified, AttributeArgs: ", DateTimeKind = DateTimeKind.Unspecified"),
        new("DateTime", "NoKindO", Unspecified, AttributeArgs: ", Format = \"o\""),
        new("DateTime", "NoKindNoFormat", Unspecified),
    };

    public static IEnumerable<object[]> Zones() =>
        new[] { "UTC", "America/Chicago", "Asia/Tokyo" }.Select(zone => new object[] { zone });

    [Theory]
    [MemberData(nameof(Zones))]
    public void EntityAndProjection_ReadBackTheValueTheyStored_InEveryTimeZone(string zone)
    {
        var sample = Sample.Value;
        WithTimeZone(zone, () =>
        {
            var created = sample.CreateEntity();
            var item = sample.ToItem(created);
            var entity = sample.ReadEntity(item);
            var projection = sample.ReadProjection(item);

            var mismatches = new List<string>();
            foreach (var property in Properties)
            {
                var expected = Describe(Get(created, property.Name));
                foreach (var (label, read) in new[] { ("entity", entity), ("projection", projection) })
                {
                    var actual = Describe(Get(read, property.Name));
                    if (actual != expected)
                        mismatches.Add($"{label} {property.Name}: stored {expected}, read {actual}");
                }
            }
            string.Join(" | ", mismatches).Should().BeEmpty($"every property must read back what it stored under {zone}");
        });
    }

    [Theory]
    [MemberData(nameof(Zones))]
    public void UtcKindWithFormat_StoresTheUtcInstant_AndReadsItWithoutShift(string zone)
    {
        var sample = Sample.Value;
        WithTimeZone(zone, () =>
        {
            var item = sample.ToItem(sample.CreateEntity());
            item["m_utco"].S.Should().Be("2025-03-04T09:30:00.0000000Z", "the stored format does not change");

            var expected = new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc);
            foreach (var read in new[] { sample.ReadEntity(item), sample.ReadProjection(item) })
            {
                var value = (DateTime)Get(read, "UtcO")!;
                value.Ticks.Should().Be(expected.Ticks, $"the stored 09:30Z must stay 09:30 under {zone}");
                value.Kind.Should().Be(DateTimeKind.Utc);
            }
        });
    }

    /// <summary>
    /// Items that other writers (or an older version of the application) stored: a string that ends in <c>Z</c>,
    /// carries a UTC offset, or has no zone at all. A UTC property must read the same instant in every zone.
    /// </summary>
    [Theory]
    [MemberData(nameof(StoredStringsByZone))]
    public void UtcKind_ReadsEveryStoredShapeOfTheSameInstant(string zone, string stored, string property)
    {
        var sample = Sample.Value;
        WithTimeZone(zone, () =>
        {
            var item = sample.ToItem(sample.CreateEntity());
            item[$"m_{property.ToLowerInvariant()}"] = new AttributeValue { S = stored };

            foreach (var read in new[] { sample.ReadEntity(item), sample.ReadProjection(item) })
            {
                var value = (DateTime)Get(read, property)!;
                value.Kind.Should().Be(DateTimeKind.Utc, $"{property} from '{stored}' under {zone}");
                value.Ticks.Should().Be(new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc).Ticks,
                    $"{property} from '{stored}' under {zone}");
            }
        });
    }

    public static IEnumerable<object[]> StoredStringsByZone()
    {
        foreach (var zone in new[] { "UTC", "America/Chicago", "Asia/Tokyo" })
        {
            yield return new object[] { zone, "2025-03-04T09:30:00.0000000Z", "UtcO" };
            yield return new object[] { zone, "2025-03-04T11:30:00.0000000+02:00", "UtcO" };
            yield return new object[] { zone, "2025-03-04T09:30:00.0000000+00:00", "UtcO" };
            yield return new object[] { zone, "2025-03-04 11:30:00+02:00", "UtcOffset" };
            yield return new object[] { zone, "2025-03-04 09:30:00", "UtcPlain" };
            yield return new object[] { zone, "2025-03-04T09:30:00.0000000Z", "UtcNoFormat" };
            yield return new object[] { zone, "2025-03-04T11:30:00.0000000+02:00", "UtcNoFormat" };
            yield return new object[] { zone, "2025-03-04T09:30:00.0000000+00:00", "UtcNoFormat" };
        }
    }

    private const string ZoneBearingZ = "2025-03-04T09:30:00.0000000Z";
    private const string ZoneBearingOffset = "2025-03-04T11:30:00.0000000+02:00";
    private const string ZoneBearingZeroOffset = "2025-03-04T09:30:00.0000000+00:00";
    private const string ZoneLess = "2025-03-04T09:30:00.0000000";
    private const string ZoneLessPlain = "2025-03-04 09:30:00";

    /// <summary>
    /// The declared kind decides what a stored text means. A string with a zone is an instant: a <c>Local</c>
    /// property converts it to local time and an <c>Unspecified</c> property returns its UTC clock time with no
    /// kind. A string without a zone is a clock time that keeps its clock and takes the declared kind.
    /// </summary>
    [Theory]
    [MemberData(nameof(DeclaredKindCases))]
    public void LocalAndUnspecifiedKind_ReadEveryStoredShapeAsTheDeclaredKind(string zone, string property, string stored, bool hasZone, DateTimeKind kind)
    {
        var sample = Sample.Value;
        WithTimeZone(zone, () =>
        {
            var item = sample.ToItem(sample.CreateEntity());
            item[$"m_{property.ToLowerInvariant()}"] = new AttributeValue { S = stored };
            var utc = new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc);
            var expected = kind == DateTimeKind.Local && hasZone ? utc.ToLocalTime()
                : DateTime.SpecifyKind(new DateTime(2025, 3, 4, 9, 30, 0), kind);
            foreach (var (label, read) in new[] { ("entity", sample.ReadEntity(item)), ("projection", sample.ReadProjection(item)) })
            {
                var value = (DateTime)Get(read, property)!;
                value.Kind.Should().Be(kind, $"{label} {property} from '{stored}' under {zone}");
                value.Ticks.Should().Be(expected.Ticks, $"{label} {property} from '{stored}' under {zone}");
            }
        });
    }
    public static IEnumerable<object[]> DeclaredKindCases()
    {
        foreach (var zone in new[] { "UTC", "America/Chicago", "Asia/Tokyo" })
        {
            foreach (var (property, kind, texts) in new (string, DateTimeKind, (string Text, bool Zoned)[])[]
            {
                ("LocalO", DateTimeKind.Local, new[] { (ZoneBearingZ, true), (ZoneBearingOffset, true), (ZoneBearingZeroOffset, true), (ZoneLess, false) }),
                ("LocalONullable", DateTimeKind.Local, new[] { (ZoneBearingZ, true), (ZoneLess, false) }),
                ("LocalPlain", DateTimeKind.Local, new[] { (ZoneLessPlain, false) }),
                ("LocalNoFormat", DateTimeKind.Local, new[] { (ZoneBearingZ, true), (ZoneBearingOffset, true), (ZoneBearingZeroOffset, true), (ZoneLess, false) }),
                ("LocalNoFormatNullable", DateTimeKind.Local, new[] { (ZoneBearingZ, true), (ZoneLess, false) }),
                ("UnspecifiedO", DateTimeKind.Unspecified, new[] { (ZoneBearingZ, true), (ZoneBearingOffset, true), (ZoneBearingZeroOffset, true), (ZoneLess, false) }),
                ("UnspecifiedONullable", DateTimeKind.Unspecified, new[] { (ZoneBearingZ, true), (ZoneLess, false) }),
                ("UnspecifiedPlain", DateTimeKind.Unspecified, new[] { (ZoneLessPlain, false) }),
                ("UnspecifiedNoFormat", DateTimeKind.Unspecified, new[] { (ZoneBearingZ, true), (ZoneBearingOffset, true), (ZoneBearingZeroOffset, true), (ZoneLess, false) }),
                ("UnspecifiedNoFormatNullable", DateTimeKind.Unspecified, new[] { (ZoneBearingZ, true), (ZoneLess, false) }),
            })
            {
                foreach (var (text, zoned) in texts)
                    yield return new object[] { zone, property, text, zoned, kind };
            }
        }
    }
    private const string KeySource = """
        using System;
        using Oproto.FluentDynamoDb.Attributes;
        namespace DtFmtKeys
        {
            [DynamoDbTable("keyed")]
            public partial class KeyedEvent
            {
                [PartitionKey]
                [DynamoDbAttribute("pk")]
                [Computed("When", "Sequence", Separator = "#")]
                public string Pk { get; set; } = string.Empty;
                [Extracted("Pk", 0)]
                public DateTime When { get; set; }
                [Extracted("Pk", 1)]
                public int Sequence { get; set; }
            }
            [DynamoDbProjection(typeof(KeyedEvent))]
            public partial class KeyedEventView
            {
                public string Pk { get; set; } = string.Empty;
                public DateTime When { get; set; }
                public int Sequence { get; set; }
            }
        }
        """;

    private static readonly Lazy<CompiledSample> KeySample = new(() =>
        CompileTypes(KeySource, "DtFmtKeys.KeyedEvent", "DtFmtKeys.KeyedEventView"));

    /// <summary>
    /// An <c>[Extracted]</c> DateTime is read back from the text of a computed key, which the generator writes as
    /// <c>yyyy-MM-ddTHH:mm:ss.fffZ</c>. The stored clock time must not be moved by the machine's zone.
    /// </summary>
    [Theory]
    [MemberData(nameof(Zones))]
    public void ExtractedDateTime_ReadsTheKeyClockTimeWithoutShift(string zone)
    {
        var sample = KeySample.Value;
        WithTimeZone(zone, () =>
        {
            var entity = Activator.CreateInstance(sample.EntityType)!;
            sample.EntityType.GetProperty("When")!.SetValue(entity, new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc));
            sample.EntityType.GetProperty("Sequence")!.SetValue(entity, 7);

            var item = sample.ToItem(entity);
            item["pk"].S.Should().Be("2025-03-04T09:30:00.000Z#7");

            foreach (var read in new[] { sample.ReadEntity(item), sample.ReadProjection(item) })
            {
                var value = (DateTime)Get(read, "When")!;
                value.Ticks.Should().Be(new DateTime(2025, 3, 4, 9, 30, 0).Ticks, $"the key clock time must not move under {zone}");
                value.Kind.Should().Be(DateTimeKind.Utc, "the key text ends in Z");
            }
        });
    }

    /// <summary>
    /// Runs on every operating system, including Windows where the process time zone cannot be changed: the
    /// generated reader of a UTC property must not parse with <c>DateTimeStyles.None</c>.
    /// </summary>
    [Fact]
    public void UtcKindWithFormat_IsNotParsedWithTheLocalTimeZoneStyle()
    {
        const string source = """
            using System;
            using Oproto.FluentDynamoDb.Attributes;
            namespace DtFmtText
            {
                [DynamoDbTable("appointments")]
                public partial class Appointment
                {
                    [PartitionKey] [DynamoDbAttribute("id")] public string Id { get; set; } = string.Empty;
                    [DynamoDbAttribute("a", DateTimeKind = DateTimeKind.Utc, Format = "o")] public DateTime A { get; set; }
                }
                [DynamoDbProjection(typeof(Appointment))]
                public partial class AppointmentView
                {
                    public string Id { get; set; } = string.Empty;
                    public DateTime A { get; set; }
                }
            }
            """;

        var (generated, _) = Generate(source);

        // "o" is parsed with TryParse since issue #381, any other format with TryParseExact; both end in out var parsed
        var mappers = generated.Where(g => g.Contains("out var parsed")).ToList();
        mappers.Should().NotBeEmpty("the entity and the projection both parse the formatted property");
        foreach (var text in mappers)
        {
            Regex.IsMatch(text, @"DateTimeStyles\.None[^\n]*out var parsed\)\)\s*\{\s*[^\n]*SpecifyKind\(parsed, DateTimeKind\.Utc\)")
                .Should().BeFalse("DateTimeStyles.None turns a string ending in Z into local time, and relabelling it as UTC shifts it");
            text.Should().Contain("DateTimeStyles.AdjustToUniversal");
        }
    }

    /// <summary>
    /// Runs the code under a time zone (Unix: <c>TZ</c> plus <see cref="TimeZoneInfo.ClearCachedData"/>) and
    /// restores it afterwards. On Windows the zone cannot be changed in process, so the code runs in the machine's
    /// zone and the "zone really changed" check is skipped.
    /// </summary>
    internal static void WithTimeZone(string zone, Action action)
    {
        var originalTz = Environment.GetEnvironmentVariable("TZ");
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                Environment.SetEnvironmentVariable("TZ", zone);
                TimeZoneInfo.ClearCachedData();
                var probe = new DateTime(2025, 3, 4, 12, 0, 0, DateTimeKind.Unspecified);
                var expectedOffset = zone == "UTC" ? TimeSpan.Zero : TimeZoneInfo.FindSystemTimeZoneById(zone).GetUtcOffset(probe);
                TimeZoneInfo.Local.GetUtcOffset(probe)
                    .Should().Be(expectedOffset, $"the process time zone must really be {zone} for this test to prove anything");
            }
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            if (!OperatingSystem.IsWindows())
            {
                Environment.SetEnvironmentVariable("TZ", originalTz);
                TimeZoneInfo.ClearCachedData();
            }
        }
    }
}
