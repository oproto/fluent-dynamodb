using System.Globalization;
using System.Text;
using AwesomeAssertions;
using Xunit;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.DateTimeStoredFormat;

/// <summary>
/// A theory that needs a process time zone other than the one of the machine. The zone is set through the <c>TZ</c>
/// environment variable, which .NET reads on Linux and macOS only, so on Windows the theory is skipped.
/// </summary>
public sealed class ZoneTheoryAttribute : TheoryAttribute
{
    public ZoneTheoryAttribute()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip = "The process time zone can only be changed through TZ on Linux and macOS.";
        }
    }
}

/// <summary>
/// Runs a piece of code under a process time zone and under each of two cultures, and checks that both really changed,
/// so a test cannot pass by running in the wrong zone or culture. The tests that use it belong to the "LocalTimeZone"
/// collection, which runs after the parallel collections.
/// </summary>
internal static class StoredFormatEnvironment
{
    public static readonly string[] Cultures = { "en-US", "de-DE" };

    private static readonly Dictionary<string, TimeSpan> OffsetOn4March2025 = new()
    {
        ["UTC"] = TimeSpan.Zero,
        ["America/Chicago"] = TimeSpan.FromHours(-6),
        ["Asia/Tokyo"] = TimeSpan.FromHours(9),
    };

    public static void Run(string zone, Action<string> action)
    {
        var originalTz = Environment.GetEnvironmentVariable("TZ");
        var originalCulture = CultureInfo.CurrentCulture;
        var originalUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            Environment.SetEnvironmentVariable("TZ", zone);
            TimeZoneInfo.ClearCachedData();
            TimeZoneInfo.Local.GetUtcOffset(new DateTime(2025, 3, 4, 12, 0, 0, DateTimeKind.Unspecified))
                .Should().Be(OffsetOn4March2025[zone], $"the process time zone must really be {zone} for this test to prove anything");
            foreach (var culture in Cultures)
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                CultureInfo.CurrentUICulture = new CultureInfo(culture);
                (1234.5).ToString(CultureInfo.CurrentCulture).Should().Be(culture == "de-DE" ? "1234,5" : "1234.5",
                    $"the current culture must really be {culture} for this test to prove anything");
                action(culture);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
            Environment.SetEnvironmentVariable("TZ", originalTz);
            TimeZoneInfo.ClearCachedData();
        }
    }

    public static DateTime ClockValue(string kind) => new(2025, 3, 4, 9, 30, 0, 123, Enum.Parse<DateTimeKind>(kind));
}

/// <summary>
/// The expected text of the characterization, one row per zone and case, copied from the output of the probe that ran
/// the same code on <c>develop</c>. A row is <c>zone, key columns, expected columns</c>, tab separated.
/// </summary>
internal static class ExpectedRows
{
    public static IEnumerable<object[]> Load(string section, int keyColumns)
    {
        var assembly = typeof(ExpectedRows).Assembly;
        var name = assembly.GetManifestResourceNames().Single(n => n.EndsWith("." + section + ".tsv", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (reader.ReadLine() is { Length: > 0 } line)
        {
            var columns = line.Split('\t');
            yield return new object[]
            {
                columns[0],
                string.Join(" | ", columns.Skip(1).Take(keyColumns)),
                string.Join("\t", columns.Skip(1 + keyColumns)),
            };
        }
    }

    public static string[] Key(string key) => key.Split(" | ");
}
