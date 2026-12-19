using System.Globalization;
using System.Text;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using Xunit;

namespace Oproto.FluentDynamoDb.UnitTests.DateTimeStoredFormat;

/// <summary>
/// The tests of this folder change the process time zone (and the current culture), so no other test may run beside them.
/// xUnit runs a collection with <c>DisableParallelization</c> after all parallel collections have finished.
/// </summary>
[CollectionDefinition(StoredFormatEnvironment.CollectionName, DisableParallelization = true)]
public class StoredFormatEnvironmentCollection;

/// <summary>
/// A theory that needs a process time zone other than the one of the machine. The zone is set through the <c>TZ</c>
/// environment variable, which .NET reads on Linux and macOS only, so on Windows the theory is skipped (the stored text
/// of a <see cref="DateTimeKind.Local"/> value depends on the zone, and no literal text could hold on every machine).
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

/// <summary>A fact that needs a process time zone other than the one of the machine; skipped on Windows like <see cref="ZoneTheoryAttribute"/>.</summary>
public sealed class ZoneFactAttribute : FactAttribute
{
    public ZoneFactAttribute()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip = "The process time zone can only be changed through TZ on Linux and macOS.";
        }
    }
}
/// <summary>
/// Runs a piece of code under a process time zone and under each of two cultures, and checks that both really changed,
/// so a test cannot pass by running in the wrong zone or culture.
/// </summary>
internal static class StoredFormatEnvironment
{
    public const string CollectionName = "Stored format process time zone";

    /// <summary>The zones of the characterization: UTC hides the defects, the other two show them.</summary>
    public static readonly string[] Zones = { "UTC", "America/Chicago", "Asia/Tokyo" };

    /// <summary>The cultures of the characterization. The text of a write must not depend on either.</summary>
    public static readonly string[] Cultures = { "en-US", "de-DE" };

    private static readonly Dictionary<string, TimeSpan> OffsetOn4March2025 = new()
    {
        ["UTC"] = TimeSpan.Zero,
        ["America/Chicago"] = TimeSpan.FromHours(-6),
        ["Asia/Tokyo"] = TimeSpan.FromHours(9),
    };

    /// <summary>Runs <paramref name="action"/> once for each culture, with the process time zone set to <paramref name="zone"/>.</summary>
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

    /// <summary>The same async code, under the same zone and cultures.</summary>
    public static async Task RunAsync(string zone, Func<string, Task> action)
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
                await action(culture).ConfigureAwait(false);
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

    /// <summary>The clock time 2025-03-04 09:30:00.123 as a value of the given kind (the same clock, not the same instant).</summary>
    public static DateTime ClockValue(string kind) => new(2025, 3, 4, 9, 30, 0, 123, Enum.Parse<DateTimeKind>(kind));

    public static readonly string[] ValueKinds = { "Utc", "Local", "Unspecified" };
}

/// <summary>
/// The expected text of the characterization, one row per zone and case, copied from the output of the probe that ran
/// the same code on <c>develop</c> (one line per case, tab separated). A row is <c>zone, key columns, expected columns</c>.
/// </summary>
internal static class ExpectedRows
{
    /// <summary>Rows of <paramref name="section"/> as theory data: zone, key (columns joined by " | "), expected (columns joined by a tab).</summary>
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

/// <summary>The probe's way of writing an <see cref="AttributeValue"/> and an exception as one short text.</summary>
internal static class StoredText
{
    public static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Clock(DateTime d) => d.ToString("yyyy-MM-ddTHH:mm:ss.fffffff", Inv);

    public static string Describe(DateTime d) => Clock(d) + "[" + d.Kind + "]";

    public static string Av(AttributeValue? v)
    {
        if (v is null) return "<missing>";
        if (v.S is not null) return "S:" + v.S;
        if (v.N is not null) return "N:" + v.N;
        if (v.L is { Count: > 0 } && v.IsLSet) return "L:[" + string.Join(",", v.L.Select(Av)) + "]";
        if (v.M is { Count: > 0 } && v.IsMSet) return "M:{" + string.Join(",", v.M.Select(kv => kv.Key + "=" + Av(kv.Value))) + "}";
        if (v.B is not null) return "B:" + Encoding.UTF8.GetString(v.B.ToArray());
        return "<other>";
    }

    public static string Err(Exception ex)
    {
        while (ex.InnerException is not null && ex is not FormatException) ex = ex.InnerException;
        // The text of a framework FormatException differs between operating systems (macOS names no input, Linux does), so only its type is part of a row.
        if (ex is FormatException) return "THROWS FormatException";
        var m = ex.Message.Replace("\n", " ").Replace("\r", " ");
        return "THROWS " + ex.GetType().Name + ": " + (m.Length > 110 ? m[..110] : m);
    }

    public static string Try(Func<string> f)
    {
        try { return f(); }
        catch (Exception ex) { return Err(ex); }
    }

    /// <summary>The value texts of an update request, in the order of the request.</summary>
    public static string UvAv(UpdateItemRequest r) => string.Join(",", r.ExpressionAttributeValues.Select(kv => Av(kv.Value)));
}
