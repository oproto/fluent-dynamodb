using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// GitHub issue #330, PR 6: the <c>DateTime</c> components of a computed key of a <c>DateTimeEnforcement.Strict</c> entity on
/// DynamoDB Local, in three process time zones. A component with the declared kind round-trips through <c>Put</c>, a batch write, a
/// transaction write and the typed <c>Get</c>. A component with another kind is rejected before any request exists. An item that a
/// <c>Lenient</c> application wrote from a <c>Local</c> clock is not found by the <c>Strict</c> lookup with the UTC instant of the same
/// moment (the migration hazard that the adoption guide describes).
/// </summary>
[Collection("DynamoDB Local TimeZone")]
[Trait("Category", "Integration")]
[Trait("Feature", "DateTimeKind")]
[Trait("Category", "TimeZone")]
public class DateTimeStrictKeyE2eTests : IntegrationTestBase
{
    private DateTimeStrictKeyE2eTable _strict = null!;
    private DateTimeLenientKeyE2eTable _lenient = null!;

    public DateTimeStrictKeyE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await DateTimeStrictKeyE2eTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        _strict = new DateTimeStrictKeyE2eTable(DynamoDb, TableName);
        _lenient = new DateTimeLenientKeyE2eTable(DynamoDb, TableName);
    }

    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    public static IEnumerable<object[]> Zones() => ProcessTimeZone.Zones();

    private static DateTimeStrictKeyE2eItem NewItem(string marker, DateTimeKind day = DateTimeKind.Utc, DateTimeKind stamp = DateTimeKind.Local) => new()
    {
        Day = ProcessTimeZone.ClockValue(day),
        Marker = marker,
        Stamp = ProcessTimeZone.ClockValue(stamp),
        Zone = "z",
        Note = "n",
    };

    private async Task<int> CountAsync() =>
        (await DynamoDb.ScanAsync(new ScanRequest { TableName = TableName }).ConfigureAwait(false)).Items.Count;

    [Theory]
    [MemberData(nameof(Zones))]
    public async Task AComponentWithTheDeclaredKind_RoundTrips_ThroughPutBatchTransactionAndTheTypedGet(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            await _strict.DateTimeStrictKeyE2eItems.Put(NewItem("put")).PutAsync().ConfigureAwait(false);
            await DynamoDbBatch.Write.Add(_strict.DateTimeStrictKeyE2eItems.Put(NewItem("batch"))).ExecuteAsync().ConfigureAwait(false);
            await DynamoDbTransactions.Write.Add(_strict.DateTimeStrictKeyE2eItems.Put(NewItem("tx"))).ExecuteAsync().ConfigureAwait(false);
            foreach (var marker in new[] { "put", "batch", "tx" })
            {
                var expected = NewItem(marker);
                var read = await _strict.DateTimeStrictKeyE2eItems.GetAsync(expected.Day, marker, expected.Stamp, "z").ConfigureAwait(false);
                read.Should().NotBeNull(marker);
                read!.Day.Kind.Should().Be(DateTimeKind.Utc, marker);
                read.Day.Should().Be(expected.Day, marker);
                read.Stamp.Kind.Should().Be(DateTimeKind.Local, marker);
                // The specifier of the sort key has second precision, so the read value has no fraction
                var seconds = expected.Stamp.AddTicks(-(expected.Stamp.Ticks % TimeSpan.TicksPerSecond));
                read.Stamp.ToUniversalTime().Should().Be(seconds.ToUniversalTime(), "the same instant, " + marker);
                read.Marker.Should().Be(marker);
            }
            // The key text of a Utc component is its clock and a literal Z in every zone: nothing is converted
            var stored = (await DynamoDb.ScanAsync(new ScanRequest { TableName = TableName }).ConfigureAwait(false)).Items;
            stored.Select(i => i["pk"].S).Should().Contain("2025-03-04T09:30:00.123Z#put");
        });
    }

    [Theory]
    [MemberData(nameof(Zones))]
    public async Task AComponentWithAnotherKind_IsRejectedBeforeAnyRequest_ByPutAndByTheTypedLookups(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            foreach (var wrong in new[] { DateTimeKind.Local, DateTimeKind.Unspecified })
            {
                // The partition component declares Utc
                var badDay = NewItem($"day-{wrong}", day: wrong);
                var putFailure = await Assert.ThrowsAnyAsync<DynamoDbMappingException>(() => _strict.DateTimeStrictKeyE2eItems.Put(badDay).PutAsync()).ConfigureAwait(false);
                putFailure.PropertyName.Should().Be("Day");
                // The sort component declares Local
                var badStamp = NewItem($"stamp-{wrong}", stamp: wrong == DateTimeKind.Local ? DateTimeKind.Utc : wrong);
                var stampFailure = await Assert.ThrowsAnyAsync<DynamoDbMappingException>(() => _strict.DateTimeStrictKeyE2eItems.Put(badStamp).PutAsync()).ConfigureAwait(false);
                stampFailure.PropertyName.Should().Be("Stamp");

                var good = ProcessTimeZone.ClockValue(DateTimeKind.Utc);
                var goodStamp = ProcessTimeZone.ClockValue(DateTimeKind.Local);
                var wrongDay = ProcessTimeZone.ClockValue(wrong);
                var typedGet = await Assert.ThrowsAnyAsync<ArgumentException>(() => _strict.DateTimeStrictKeyE2eItems.GetAsync(wrongDay, "m", goodStamp, "z")).ConfigureAwait(false);
                typedGet.ParamName.Should().Be("day");
                Assert.Throws<ArgumentException>(() => _strict.DateTimeStrictKeyE2eItems.Delete(wrongDay, "m", goodStamp, "z")).ParamName.Should().Be("day");
                Assert.Throws<ArgumentException>(() => _strict.DateTimeStrictKeyE2eItems.Update(good, "m", wrong == DateTimeKind.Local ? good : ProcessTimeZone.ClockValue(wrong), "z")).ParamName.Should().Be("stamp");
            }
            (await CountAsync().ConfigureAwait(false)).Should().Be(0, "no item is written for a rejected component");
        });
    }

    [Theory]
    [MemberData(nameof(Zones))]
    public async Task ARejectedPut_InABatchOrATransaction_WritesNothing(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var good = NewItem("good");
            var bad = NewItem("bad", day: DateTimeKind.Local);
            await Assert.ThrowsAnyAsync<Exception>(() => DynamoDbBatch.Write
                .Add(_strict.DateTimeStrictKeyE2eItems.Put(good))
                .Add(_strict.DateTimeStrictKeyE2eItems.Put(bad))
                .ExecuteAsync()).ConfigureAwait(false);
            await Assert.ThrowsAnyAsync<Exception>(() => DynamoDbTransactions.Write
                .Add(_strict.DateTimeStrictKeyE2eItems.Put(good))
                .Add(_strict.DateTimeStrictKeyE2eItems.Put(bad))
                .ExecuteAsync()).ConfigureAwait(false);
            (await CountAsync().ConfigureAwait(false)).Should().Be(0);
        });
    }

    [Theory]
    [MemberData(nameof(Zones))]
    public async Task AnItemThatLenientWroteFromALocalClock_IsNotFoundByTheStrictLookup_InAZoneThatIsNotUtc(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            // A Lenient application keys an item by a Local clock: the key text is that clock and a literal Z
            var local = ProcessTimeZone.ClockValue(DateTimeKind.Local);
            await _lenient.DateTimeLenientKeyE2eItems.Put(new DateTimeLenientKeyE2eItem
            {
                Day = local, Marker = "old", Stamp = local, Zone = "z", Note = "legacy",
            }).PutAsync().ConfigureAwait(false);

            // After adopting Strict the caller must pass the UTC instant of the same moment, which has another clock outside UTC
            var found = await _strict.DateTimeStrictKeyE2eItems.GetAsync(local.ToUniversalTime(), "old", local, "z").ConfigureAwait(false);
            if (zone == "UTC" || OperatingSystem.IsWindows())
            {
                found.Should().NotBeNull("in UTC (and on Windows, where the process zone is the machine zone) the local clock and the UTC clock are the same, so the hazard is invisible");
            }
            else
            {
                found.Should().BeNull("the Strict lookup builds the key text of the UTC clock, and the old item has the key text of the local clock");
            }
        });
    }
}
