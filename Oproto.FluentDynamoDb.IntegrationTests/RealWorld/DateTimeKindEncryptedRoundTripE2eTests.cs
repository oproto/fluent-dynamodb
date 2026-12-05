using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// GitHub issue #299 for <c>[Encrypted]</c> DateTime properties against DynamoDB Local with an in-memory encryptor.
/// A put stores <c>ToString()</c> (no zone). An update stores an ISO 8601 text that ends in <c>Z</c> for a UTC value.
/// Both must read back as the declared kind and the same instant, in every machine time zone.
/// </summary>
[Collection("DynamoDB Local TimeZone")]
[Trait("Category", "Integration")]
[Trait("Feature", "DateTimeKind")]
public class DateTimeKindEncryptedRoundTripE2eTests : IntegrationTestBase
{
    private DateTimeKindEncryptedE2eTable _table = null!;
    public DateTimeKindEncryptedRoundTripE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await DateTimeKindEncryptedE2eTable.CreateTableAsync(DynamoDb, TableName,
            new TableCreationOptions { WaitForActive = true });
        _table = new DateTimeKindEncryptedE2eTable(DynamoDb, TableName,
            new FluentDynamoDbOptions().WithEncryption(new MockFieldEncryptor()));
    }
    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    public static IEnumerable<object[]> Zones() =>
        new[] { "UTC", "America/Chicago", "Asia/Tokyo" }.Select(zone => new object[] { zone });
    // Proves: a put and an update of a UTC instant read back as the same UTC instant, a Local property as the same
    // instant in local time, in every zone, through the entity and the projection.
    [Theory]
    [MemberData(nameof(Zones))]
    public async Task EncryptedDateTime_PutAndUpdate_ReadBackTheDeclaredKindAndInstant(string zone)
    {
        await WithTimeZoneAsync(zone, async () =>
        {
            var utc = new DateTime(2025, 3, 4, 9, 30, 0, DateTimeKind.Utc);
            await _table.DateTimeKindEncryptedE2eItems.Put(new DateTimeKindEncryptedE2eItem
            {
                Pk = "put",
                EncUtc = utc,
                EncUtcNullable = utc,
                EncLocal = utc.ToLocalTime(),
                EncUnspecified = new DateTime(2025, 3, 4, 9, 30, 0),
            }).PutAsync().ConfigureAwait(false);
            await _table.DateTimeKindEncryptedE2eItems.Update("upd")
                .Set(x => new DateTimeKindEncryptedE2eItemUpdateModel
                {
                    EncUtc = utc,
                    EncUtcNullable = utc,
                    EncLocal = utc.ToLocalTime(),
                    EncUnspecified = new DateTime(2025, 3, 4, 9, 30, 0),
                }).UpdateAsync().ConfigureAwait(false);
            foreach (var pk in new[] { "put", "upd" })
            {
                var entity = (await _table.DateTimeKindEncryptedE2eItems.Query(x => x.Pk == pk).ToListAsync().ConfigureAwait(false)).Single();
                var view = (await _table.DateTimeKindEncryptedE2eItems.Query(x => x.Pk == pk)
                    .ToListAsync<DateTimeKindEncryptedE2eItem, DateTimeKindEncryptedE2eView>().ConfigureAwait(false)).Single();
                foreach (var (label, utcValue, utcNullable, local, unspecified) in new[]
                {
                    ("entity", entity.EncUtc, entity.EncUtcNullable!.Value, entity.EncLocal, entity.EncUnspecified),
                    ("projection", view.EncUtc, view.EncUtcNullable!.Value, view.EncLocal, view.EncUnspecified),
                })
                {
                    var because = $"{label} of '{pk}' under {zone}";
                    AssertSameTicksAndKind(utcValue, utc, $"EncUtc, {because}");
                    AssertSameTicksAndKind(utcNullable, utc, $"EncUtcNullable, {because}");
                    AssertSameTicksAndKind(local, utc.ToLocalTime(), $"EncLocal, {because}");
                    AssertSameTicksAndKind(unspecified, new DateTime(2025, 3, 4, 9, 30, 0), $"EncUnspecified, {because}");
                }
            }
        });
    }
    private static void AssertSameTicksAndKind(DateTime actual, DateTime expected, string because)
    {
        actual.Ticks.Should().Be(expected.Ticks, because);
        actual.Kind.Should().Be(expected.Kind, because);
    }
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
