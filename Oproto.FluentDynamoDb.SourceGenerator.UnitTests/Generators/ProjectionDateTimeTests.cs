using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Amazon.DynamoDBv2.Model;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Tests change the process time zone, so no other test may run beside them.
/// </summary>
[CollectionDefinition("LocalTimeZone", DisableParallelization = true)]
public class LocalTimeZoneCollection;

/// <summary>
/// GitHub issue #269: a projection read a <see cref="DateTime"/> with <c>DateTime.Parse(attr.S)</c>, which shifts
/// the value into the local zone and returns <see cref="DateTimeKind.Local"/>. The entity returns the stored
/// clock time with <see cref="DateTimeKind.Unspecified"/> (or the kind named on the attribute). The projection
/// must now equal the entity under every time zone and culture.
/// </summary>
[Collection("LocalTimeZone")]
[Trait("Category", "Unit")]
[SuppressMessage("Trimming", "IL2026:RequiresUnreferencedCode", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2070:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("Trimming", "IL2075:UnrecognizedReflectionPattern", Justification = "Source generator tests load generated code by reflection")]
[SuppressMessage("AOT", "IL3050:RequiresDynamicCode", Justification = "Source generator tests load generated code by reflection")]
public class ProjectionDateTimeTests
{
    private const string Stored = "2024-06-01T10:30:00.0000000Z";
    private static readonly DateTime ExpectedClockTime = new(2024, 6, 1, 10, 30, 0);

    private static readonly string Ns = NextNamespace("Dt");

    private static readonly Lazy<CompiledSample> Sample = new(() => Compile(
        BuildMatrixSource(Ns, new MatrixProperty[]
        {
            new("DateTime", "Default", "new DateTime(2024, 6, 1, 10, 30, 0)"),
            new("DateTime", "Utc", "new DateTime(2024, 6, 1, 10, 30, 0, DateTimeKind.Utc)", AttributeArgs: ", DateTimeKind = DateTimeKind.Utc"),
            new("DateTime", "Local", "new DateTime(2024, 6, 1, 10, 30, 0, DateTimeKind.Local)", AttributeArgs: ", DateTimeKind = DateTimeKind.Local"),
            new("DateTime", "Formatted", "new DateTime(2024, 6, 1, 10, 30, 0)", AttributeArgs: ", Format = \"yyyy-MM-dd HH:mm:ss\""),
            new("DateTime", "FormattedUtc", "new DateTime(2024, 6, 1, 10, 30, 0, DateTimeKind.Utc)", AttributeArgs: ", Format = \"yyyy-MM-dd HH:mm:ss\", DateTimeKind = DateTimeKind.Utc"),
            new("DateTime?", "Nullable", "new DateTime(2024, 6, 1, 10, 30, 0)"),
            new("DateTime?", "NullableUtc", "new DateTime(2024, 6, 1, 10, 30, 0, DateTimeKind.Utc)", AttributeArgs: ", DateTimeKind = DateTimeKind.Utc"),
        }),
        Ns));

    public static IEnumerable<object[]> ZonesAndCultures()
    {
        foreach (var zone in new[] { "UTC", "America/Los_Angeles" })
            foreach (var culture in new[] { "en-US", "de-DE" })
                yield return new object[] { zone, culture };
    }

    [Theory]
    [MemberData(nameof(ZonesAndCultures))]
    public void DateTime_ProjectionEqualsEntity_TicksAndKind(string zone, string culture)
    {
        var sample = Sample.Value;
        WithZoneAndCulture(zone, culture, () =>
        {
            var item = sample.ToItem(sample.CreateEntity());

            var entity = sample.ReadEntity(item);
            var projection = sample.ReadProjection(item);

            foreach (var name in sample.ProjectionPropertyNames().Where(n => n != "Pk"))
                Describe(Get(projection, name)).Should().Be(Describe(Get(entity, name)), $"{name} under {zone} / {culture}");
        });
    }

    [Theory]
    [MemberData(nameof(ZonesAndCultures))]
    public void DateTime_ProjectionReadsTheStoredClockTimeWithoutShiftAndWithTheDeclaredKind(string zone, string culture)
    {
        var sample = Sample.Value;
        WithZoneAndCulture(zone, culture, () =>
        {
            var item = new Dictionary<string, AttributeValue>
            {
                ["pk"] = new() { S = "p1" },
                ["m_default"] = new() { S = Stored },
                ["m_utc"] = new() { S = Stored },
                ["m_local"] = new() { S = Stored },
                ["m_formatted"] = new() { S = "2024-06-01 10:30:00" },
                ["m_formattedutc"] = new() { S = "2024-06-01 10:30:00" },
                ["m_nullable"] = new() { S = Stored },
                ["m_nullableutc"] = new() { S = Stored },
            };

            var projection = sample.ReadProjection(item);

            AssertValue(projection, "Default", DateTimeKind.Unspecified, zone, culture);
            AssertValue(projection, "Utc", DateTimeKind.Utc, zone, culture);
            // A stored instant (ends in Z) read into a Local property is converted to local time (#299), the same
            // instant. A clock time without a zone keeps its clock, see DateTimeKindFormatRoundTripTests.
            var local = (DateTime)Get(projection, "Local")!;
            local.Kind.Should().Be(DateTimeKind.Local, $"Local kind under {zone} / {culture}");
            local.Ticks.Should().Be(new DateTime(2024, 6, 1, 10, 30, 0, DateTimeKind.Utc).ToLocalTime().Ticks,
                $"Local must be the stored instant under {zone} / {culture}");
            AssertValue(projection, "Formatted", DateTimeKind.Unspecified, zone, culture);
            AssertValue(projection, "FormattedUtc", DateTimeKind.Utc, zone, culture);
            AssertValue(projection, "Nullable", DateTimeKind.Unspecified, zone, culture);
            AssertValue(projection, "NullableUtc", DateTimeKind.Utc, zone, culture);
        });
    }

    private static void AssertValue(object projection, string property, DateTimeKind kind, string zone, string culture)
    {
        var value = (DateTime)Get(projection, property)!;
        value.Ticks.Should().Be(ExpectedClockTime.Ticks, $"{property} must keep the stored clock time under {zone} / {culture}");
        value.Kind.Should().Be(kind, $"{property} kind under {zone} / {culture}");
    }

    /// <summary>
    /// Runs <paramref name="action"/> with the given process time zone (Unix: <c>TZ</c> plus
    /// <see cref="TimeZoneInfo.ClearCachedData"/>) and current culture, and restores both afterwards.
    /// On Windows the time zone cannot be changed in process, so only the culture varies and the
    /// "zone really changed" check is skipped.
    /// </summary>
    private static void WithZoneAndCulture(string zone, string culture, Action action)
    {
        var originalTz = Environment.GetEnvironmentVariable("TZ");
        var originalCulture = CultureInfo.CurrentCulture;
        var originalUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                Environment.SetEnvironmentVariable("TZ", zone);
                TimeZoneInfo.ClearCachedData();
                var expectedOffset = zone == "UTC" ? TimeSpan.Zero : TimeSpan.FromHours(-7);
                TimeZoneInfo.Local.GetUtcOffset(new DateTime(2024, 6, 1, 12, 0, 0, DateTimeKind.Unspecified))
                    .Should().Be(expectedOffset, $"the process time zone must really be {zone} for this test to prove anything");
            }

            CultureInfo.CurrentCulture = new CultureInfo(culture);
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
            if (!OperatingSystem.IsWindows())
            {
                Environment.SetEnvironmentVariable("TZ", originalTz);
                TimeZoneInfo.ClearCachedData();
            }
        }
    }
}
