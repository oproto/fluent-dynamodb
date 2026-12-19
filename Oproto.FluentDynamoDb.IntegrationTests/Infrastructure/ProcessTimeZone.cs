namespace Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;

/// <summary>
/// Runs code under a process time zone for the tests that depend on the machine zone (Unix: the <c>TZ</c>
/// environment variable plus <see cref="TimeZoneInfo.ClearCachedData"/>). On Windows the code runs in the machine's
/// zone. A test that uses it belongs to the "DynamoDB Local TimeZone" collection, which runs after the parallel
/// collections, so no other test sees the changed zone. It verifies that the zone really changed, so a test cannot pass
/// by running in the wrong zone.
/// </summary>
public static class ProcessTimeZone
{
    /// <summary>The zones that the time-zone tests run under: UTC hides the defects, the other two show them.</summary>
    public static IEnumerable<object[]> Zones() =>
        new[] { "UTC", "America/Chicago", "Asia/Tokyo" }.Select(zone => new object[] { zone });

    /// <summary>The three value kinds of a <see cref="DateTime"/>, as theory data.</summary>
    public static IEnumerable<object[]> ZonesAndKinds() =>
        new[] { "UTC", "America/Chicago", "Asia/Tokyo" }.SelectMany(zone =>
            new[] { DateTimeKind.Utc, DateTimeKind.Local, DateTimeKind.Unspecified }
                .Select(kind => new object[] { zone, kind }));

    public static async Task RunAsync(string zone, Func<Task> action)
    {
        var originalTz = Environment.GetEnvironmentVariable("TZ");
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
            await action().ConfigureAwait(false);
        }
        finally
        {
            if (!OperatingSystem.IsWindows())
            {
                Environment.SetEnvironmentVariable("TZ", originalTz);
                TimeZoneInfo.ClearCachedData();
            }
        }
    }

    /// <summary>The clock time 2025-03-04 09:30:00.123 as a value of the given kind (the same clock, not the same instant).</summary>
    public static DateTime ClockValue(DateTimeKind kind, int hour = 9, int day = 4) =>
        new DateTime(2025, 3, day, hour, 30, 0, 123, kind);
}
