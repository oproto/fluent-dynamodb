using System.Globalization;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// GitHub issue #299 against DynamoDB Local: every DateTime kind (Utc, Local, Unspecified, none), with and without a
/// format, is read back unchanged through the entity query and through a projection, whatever the machine's time zone.
/// The zone is set in process through <c>TZ</c>, which works on Linux and macOS. On Windows the tests run in the
/// machine's zone.
/// </summary>
[Collection("DynamoDB Local TimeZone")]
[Trait("Category", "Integration")]
[Trait("Feature", "DateTimeKind")]
public class DateTimeKindFormatRoundTripE2eTests : IntegrationTestBase
{
    private DateTimeKindFormatE2eTable _table = null!;
    public DateTimeKindFormatRoundTripE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await DateTimeKindFormatE2eTable.CreateTableAsync(DynamoDb, TableName,
            new TableCreationOptions { WaitForActive = true });
        _table = new DateTimeKindFormatE2eTable(DynamoDb, TableName, options: null);
    }
    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    public static IEnumerable<object[]> Zones() =>
        new[] { "UTC", "America/Chicago", "Asia/Tokyo" }.Select(zone => new object[] { zone });
    private static DateTimeKindFormatE2eItem Create(string pk)
    {
        var utc = new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc);
        var local = utc.ToLocalTime();
        var unspecified = new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Unspecified);
        return new DateTimeKindFormatE2eItem
        {
            Pk = pk,
            UtcO = utc,
            UtcONullable = utc,
            UtcPlain = utc,
            UtcNoFormat = utc,
            UtcList = new List<DateTime> { utc, utc.AddHours(1) },
            LocalO = local,
            LocalPlain = local,
            LocalNoFormat = local,
            UnspecifiedO = unspecified,
            UnspecifiedNoFormat = unspecified,
            NoKindO = unspecified,
            NoKindNoFormat = unspecified,
            LocalONullable = local,
            LocalNoFormatNullable = local,
            UnspecifiedPlain = unspecified,
            UnspecifiedONullable = unspecified,
            UnspecifiedNoFormatNullable = unspecified,
        };
    }
    // Proves: each combination of kind and format is read back with the same ticks and kind through the entity query
    // and through the projection query, and the stored text of the UTC round-trip format does not change.
    [Theory]
    [MemberData(nameof(Zones))]
    public async Task EveryKindAndFormat_RoundTripsUnchanged_ThroughEntityAndProjection(string zone)
    {
        await WithTimeZoneAsync(zone, async () =>
        {
            var created = Create("round-trip");
            await _table.DateTimeKindFormatE2eItems.Put(created).PutAsync().ConfigureAwait(false);
            var entity = (await _table.DateTimeKindFormatE2eItems.Query(x => x.Pk == "round-trip").ToListAsync().ConfigureAwait(false)).Single();
            var view = (await _table.DateTimeKindFormatE2eItems.Query(x => x.Pk == "round-trip")
                .ToListAsync<DateTimeKindFormatE2eItem, DateTimeKindFormatE2eView>().ConfigureAwait(false)).Single();
            var stored = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "round-trip" } }).ConfigureAwait(false)).Item;
            stored["utcO"].S.Should().Be("2025-03-04T09:30:00.0000000Z", "the stored format does not change");
            entity.Should().BeEquivalentTo(created, options => options.WithStrictOrdering(), $"entity read under {zone}");
            AssertSameTicksAndKind(entity.UtcO, created.UtcO, $"entity UtcO under {zone}");
            AssertSameTicksAndKind(entity.UtcONullable!.Value, created.UtcONullable!.Value, $"entity UtcONullable under {zone}");
            AssertSameTicksAndKind(entity.UtcPlain, created.UtcPlain, $"entity UtcPlain under {zone}");
            AssertSameTicksAndKind(entity.UtcNoFormat, created.UtcNoFormat, $"entity UtcNoFormat under {zone}");
            for (var i = 0; i < created.UtcList.Count; i++)
                AssertSameTicksAndKind(entity.UtcList[i], created.UtcList[i], $"entity UtcList[{i}] under {zone}");
            AssertSameTicksAndKind(entity.LocalO, created.LocalO, $"entity LocalO under {zone}");
            AssertSameTicksAndKind(entity.LocalPlain, created.LocalPlain, $"entity LocalPlain under {zone}");
            AssertSameTicksAndKind(entity.LocalNoFormat, created.LocalNoFormat, $"entity LocalNoFormat under {zone}");
            AssertSameTicksAndKind(entity.UnspecifiedO, created.UnspecifiedO, $"entity UnspecifiedO under {zone}");
            AssertSameTicksAndKind(entity.UnspecifiedNoFormat, created.UnspecifiedNoFormat, $"entity UnspecifiedNoFormat under {zone}");
            AssertSameTicksAndKind(entity.NoKindO, created.NoKindO, $"entity NoKindO under {zone}");
            AssertSameTicksAndKind(entity.NoKindNoFormat, created.NoKindNoFormat, $"entity NoKindNoFormat under {zone}");
            AssertSameTicksAndKind(view.UtcO, created.UtcO, $"projection UtcO under {zone}");
            AssertSameTicksAndKind(view.UtcONullable!.Value, created.UtcONullable!.Value, $"projection UtcONullable under {zone}");
            AssertSameTicksAndKind(view.UtcPlain, created.UtcPlain, $"projection UtcPlain under {zone}");
            AssertSameTicksAndKind(view.UtcNoFormat, created.UtcNoFormat, $"projection UtcNoFormat under {zone}");
            for (var i = 0; i < created.UtcList.Count; i++)
                AssertSameTicksAndKind(view.UtcList[i], created.UtcList[i], $"projection UtcList[{i}] under {zone}");
            AssertSameTicksAndKind(view.LocalO, created.LocalO, $"projection LocalO under {zone}");
            AssertSameTicksAndKind(view.LocalPlain, created.LocalPlain, $"projection LocalPlain under {zone}");
            AssertSameTicksAndKind(view.LocalNoFormat, created.LocalNoFormat, $"projection LocalNoFormat under {zone}");
            AssertSameTicksAndKind(view.UnspecifiedO, created.UnspecifiedO, $"projection UnspecifiedO under {zone}");
            AssertSameTicksAndKind(view.UnspecifiedNoFormat, created.UnspecifiedNoFormat, $"projection UnspecifiedNoFormat under {zone}");
            AssertSameTicksAndKind(view.NoKindO, created.NoKindO, $"projection NoKindO under {zone}");
            AssertSameTicksAndKind(view.NoKindNoFormat, created.NoKindNoFormat, $"projection NoKindNoFormat under {zone}");
            foreach (var (label, read) in new (string, (DateTime? LocalO, DateTime? LocalNoFormat, DateTime UnspecifiedPlain, DateTime? UnspecifiedO, DateTime? UnspecifiedNoFormat))[]
            {
                ("entity", (entity.LocalONullable, entity.LocalNoFormatNullable, entity.UnspecifiedPlain, entity.UnspecifiedONullable, entity.UnspecifiedNoFormatNullable)),
                ("projection", (view.LocalONullable, view.LocalNoFormatNullable, view.UnspecifiedPlain, view.UnspecifiedONullable, view.UnspecifiedNoFormatNullable)),
            })
            {
                AssertSameTicksAndKind(read.LocalO!.Value, created.LocalONullable!.Value, $"{label} LocalONullable under {zone}");
                AssertSameTicksAndKind(read.LocalNoFormat!.Value, created.LocalNoFormatNullable!.Value, $"{label} LocalNoFormatNullable under {zone}");
                AssertSameTicksAndKind(read.UnspecifiedPlain, created.UnspecifiedPlain, $"{label} UnspecifiedPlain under {zone}");
                AssertSameTicksAndKind(read.UnspecifiedO!.Value, created.UnspecifiedONullable!.Value, $"{label} UnspecifiedONullable under {zone}");
                AssertSameTicksAndKind(read.UnspecifiedNoFormat!.Value, created.UnspecifiedNoFormatNullable!.Value, $"{label} UnspecifiedNoFormatNullable under {zone}");
            }
        });
    }

    // Proves: an item stored with a zone (Z, +00:00, +02:00) or without one reads on a Local property as the same
    // instant in local time (a clock time stays as it is), and on an Unspecified property as the UTC clock time with
    // no kind, in every zone.
    [Theory]
    [MemberData(nameof(Zones))]
    public async Task LocalAndUnspecifiedProperties_ReadItemsStoredWithAnyZone_AsTheDeclaredKind(string zone)
    {
        await WithTimeZoneAsync(zone, async () =>
        {
            var utc = new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc);
            var clock = new DateTime(2025, 3, 4, 9, 30, 0);
            foreach (var (pk, text, zoned) in new[]
            {
                ("z", "2025-03-04T09:30:00.0000000Z", true),
                ("zero-offset", "2025-03-04T09:30:00.0000000+00:00", true),
                ("plus-two", "2025-03-04T11:30:00.0000000+02:00", true),
                ("zone-less", "2025-03-04T09:30:00.0000000", false),
            })
            {
                var item = DateTimeKindFormatE2eItem.ToDynamoDb(Create(pk));
                foreach (var name in new[] { "localO", "localONullable", "localNoFormat", "localNoFormatNullable",
                                             "unspecifiedO", "unspecifiedONullable", "unspecifiedNoFormat", "unspecifiedNoFormatNullable" })
                    item[name] = new AttributeValue { S = text };
                await DynamoDb.PutItemAsync(TableName, item).ConfigureAwait(false);
                var entity = (await _table.DateTimeKindFormatE2eItems.Query(x => x.Pk == pk).ToListAsync().ConfigureAwait(false)).Single();
                var view = (await _table.DateTimeKindFormatE2eItems.Query(x => x.Pk == pk)
                    .ToListAsync<DateTimeKindFormatE2eItem, DateTimeKindFormatE2eView>().ConfigureAwait(false)).Single();
                var expectedLocal = zoned ? utc.ToLocalTime() : DateTime.SpecifyKind(clock, DateTimeKind.Local);
                var expectedUnspecified = clock;
                foreach (var value in new[] { entity.LocalO, entity.LocalONullable!.Value, entity.LocalNoFormat, entity.LocalNoFormatNullable!.Value,
                                              view.LocalO, view.LocalONullable!.Value, view.LocalNoFormat, view.LocalNoFormatNullable!.Value })
                    AssertSameTicksAndKind(value, expectedLocal, $"Local from '{text}' under {zone}");
                foreach (var value in new[] { entity.UnspecifiedO, entity.UnspecifiedONullable!.Value, entity.UnspecifiedNoFormat, entity.UnspecifiedNoFormatNullable!.Value,
                                              view.UnspecifiedO, view.UnspecifiedONullable!.Value, view.UnspecifiedNoFormat, view.UnspecifiedNoFormatNullable!.Value })
                    AssertSameTicksAndKind(value, expectedUnspecified, $"Unspecified from '{text}' under {zone}");
            }
        });
    }
    // Proves: an item stored by another writer or an older version (a Z, a +00:00 or a +02:00 offset) reads as the
    // same UTC instant on a UTC property in every zone.
    [Theory]
    [MemberData(nameof(Zones))]
    public async Task UtcProperties_ReadItemsStoredWithAnyOffset_AsTheSameInstant(string zone)
    {
        await WithTimeZoneAsync(zone, async () =>
        {
            var expected = new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc);
            foreach (var (pk, text) in new[]
            {
                ("z", "2025-03-04T09:30:00.0000000Z"),
                ("zero-offset", "2025-03-04T09:30:00.0000000+00:00"),
                ("plus-two", "2025-03-04T11:30:00.0000000+02:00"),
            })
            {
                var item = DateTimeKindFormatE2eItem.ToDynamoDb(Create(pk));
                foreach (var name in new[] { "utcO", "utcONullable", "utcNoFormat" })
                    item[name] = new AttributeValue { S = text };
                item["utcPlain"] = new AttributeValue { S = "2025-03-04 09:30:00" };
                await DynamoDb.PutItemAsync(TableName, item).ConfigureAwait(false);
                var entity = (await _table.DateTimeKindFormatE2eItems.Query(x => x.Pk == pk).ToListAsync().ConfigureAwait(false)).Single();
                var view = (await _table.DateTimeKindFormatE2eItems.Query(x => x.Pk == pk)
                    .ToListAsync<DateTimeKindFormatE2eItem, DateTimeKindFormatE2eView>().ConfigureAwait(false)).Single();
                foreach (var value in new[] { entity.UtcO, entity.UtcONullable!.Value, entity.UtcNoFormat, entity.UtcPlain,
                                              view.UtcO, view.UtcONullable!.Value, view.UtcNoFormat, view.UtcPlain })
                    AssertSameTicksAndKind(value, expected, $"'{text}' under {zone}");
            }
        });
    }
    private static void AssertSameTicksAndKind(DateTime actual, DateTime expected, string because)
    {
        actual.Ticks.Should().Be(expected.Ticks, because);
        actual.Kind.Should().Be(expected.Kind, because);
    }
    /// <summary>
    /// Runs the code under a process time zone (Unix: <c>TZ</c> plus <see cref="TimeZoneInfo.ClearCachedData"/>) and
    /// restores it afterwards. On Windows the zone cannot be changed in process.
    /// </summary>
    private static async Task WithTimeZoneAsync(string zone, Func<Task> action)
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
}
