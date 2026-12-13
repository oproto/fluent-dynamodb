using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// GitHub issue #330, PR 4: a <c>DateTimeEnforcement.Strict</c> entity on DynamoDB Local, in three process time zones. A value with the
/// declared kind round-trips: it reads back with the declared kind and the same instant, through <c>Put</c>, a batch write and a
/// transaction write. A value with another kind is rejected before any request exists, so no item is written: not by <c>Put</c>, not
/// when a rejected put is one of several operations of a batch or a transaction.
/// </summary>
[Collection("DynamoDB Local TimeZone")]
[Trait("Category", "Integration")]
[Trait("Feature", "DateTimeKind")]
[Trait("Category", "TimeZone")]
public class DateTimeStrictE2eTests : IntegrationTestBase
{
    private DateTimeStrictE2eTable _table = null!;

    public DateTimeStrictE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await DateTimeStrictE2eTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        _table = new DateTimeStrictE2eTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithEncryption(new MockFieldEncryptor()));
    }

    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    private static DateTimeStrictE2eItem NewItem(string pk) => new()
    {
        Pk = pk,
        AtUtc = ProcessTimeZone.ClockValue(DateTimeKind.Utc),
        AtUtcNullable = ProcessTimeZone.ClockValue(DateTimeKind.Utc, hour: 10),
        AtLocal = ProcessTimeZone.ClockValue(DateTimeKind.Local),
        AtWall = ProcessTimeZone.ClockValue(DateTimeKind.Unspecified),
        Dates = new List<DateTime> { ProcessTimeZone.ClockValue(DateTimeKind.Utc), ProcessTimeZone.ClockValue(DateTimeKind.Utc, hour: 11) },
        Meta = new Dictionary<string, DateTime> { ["opened"] = ProcessTimeZone.ClockValue(DateTimeKind.Utc, hour: 12) },
        SecretUtc = ProcessTimeZone.ClockValue(DateTimeKind.Utc, hour: 13),
        Note = "n",
    };

    private async Task<bool> ExistsAsync(string pk) =>
        (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } }).ConfigureAwait(false)).Item is { Count: > 0 };

    public static IEnumerable<object[]> Zones() => ProcessTimeZone.Zones();

    // An entity with an [Encrypted] property is serialized when the request runs, and PutAsync and the batch and transaction builders
    // wrap what the serializer throws (as they always did): the exception of the guard is the first DynamoDbMappingException of the
    // chain that names a property
    private static DynamoDbMappingException GuardException(Exception caught)
    {
        for (var ex = caught; ex != null; ex = ex.InnerException!)
        {
            if (ex is DynamoDbMappingException { PropertyName: not null } mapping)
            {
                return mapping;
            }
            if (ex.InnerException == null)
            {
                break;
            }
        }
        throw new InvalidOperationException("No exception of the guard in the chain: " + caught);
    }

    [Theory]
    [MemberData(nameof(Zones))]
    public async Task AValueWithTheDeclaredKind_RoundTrips_ThroughPutBatchAndTransaction(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            await _table.DateTimeStrictE2eItems.Put(NewItem("put")).PutAsync().ConfigureAwait(false);
            await DynamoDbBatch.Write.Add(_table.DateTimeStrictE2eItems.Put(NewItem("batch"))).ExecuteAsync().ConfigureAwait(false);
            await DynamoDbTransactions.Write.Add(_table.DateTimeStrictE2eItems.Put(NewItem("tx"))).ExecuteAsync().ConfigureAwait(false);

            foreach (var pk in new[] { "put", "batch", "tx" })
            {
                var read = await _table.DateTimeStrictE2eItems.GetAsync(pk).ConfigureAwait(false);
                read.Should().NotBeNull(pk);
                var expected = NewItem(pk);
                read!.AtUtc.Kind.Should().Be(DateTimeKind.Utc, pk);
                read.AtUtc.Should().Be(expected.AtUtc, pk);
                read.AtUtcNullable.Should().Be(expected.AtUtcNullable, pk);
                read.AtLocal.Kind.Should().Be(DateTimeKind.Local, pk);
                read.AtLocal.ToUniversalTime().Should().Be(expected.AtLocal.ToUniversalTime(), "the same instant, " + pk);
                read.AtWall.Kind.Should().Be(DateTimeKind.Unspecified, pk);
                read.AtWall.Should().Be(expected.AtWall, pk);
                read.Dates.Should().Equal(expected.Dates);
                read.Dates.Should().OnlyContain(d => d.Kind == DateTimeKind.Utc);
                read.Meta["opened"].Should().Be(expected.Meta["opened"]);
                read.SecretUtc.Kind.Should().Be(DateTimeKind.Utc);
                read.SecretUtc.Should().Be(expected.SecretUtc);
            }

            // A value that passes is stored as the text of Lenient: the stored UTC text ends in Z, in every zone
            var stored = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "put" } }).ConfigureAwait(false)).Item;
            stored["at_utc"].S.Should().Be("2025-03-04T09:30:00.1230000Z", "the same text in every zone: the value has the declared kind, so nothing is converted");
            stored["dates"].L.Should().OnlyContain(v => v.S.EndsWith("Z"));
        }).ConfigureAwait(false);
    }

    [Theory]
    [MemberData(nameof(Zones))]
    public async Task ARejectedValue_WritesNoItem_ByPut(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            foreach (var wrong in new[] { DateTimeKind.Local, DateTimeKind.Unspecified })
            {
                var item = NewItem($"put-{wrong}");
                item.AtUtc = ProcessTimeZone.ClockValue(wrong);
                var ex = await Assert.ThrowsAsync<DynamoDbMappingException>(() => _table.DateTimeStrictE2eItems.Put(item).PutAsync()).ConfigureAwait(false);
                GuardException(ex).PropertyName.Should().Be("AtUtc");
                GuardException(ex).Message.Should().Contain($"has Kind {wrong}");
                (await ExistsAsync(item.Pk).ConfigureAwait(false)).Should().BeFalse("no item is written for a rejected value");

                var inList = NewItem($"list-{wrong}");
                inList.Dates = new List<DateTime> { ProcessTimeZone.ClockValue(DateTimeKind.Utc), ProcessTimeZone.ClockValue(wrong) };
                ex = await Assert.ThrowsAsync<DynamoDbMappingException>(() => _table.DateTimeStrictE2eItems.Put(inList).PutAsync()).ConfigureAwait(false);
                GuardException(ex).Message.Should().Contain("element 1");
                (await ExistsAsync(inList.Pk).ConfigureAwait(false)).Should().BeFalse();

                var inMap = NewItem($"map-{wrong}");
                inMap.Meta = new Dictionary<string, DateTime> { ["closed"] = ProcessTimeZone.ClockValue(wrong) };
                ex = await Assert.ThrowsAsync<DynamoDbMappingException>(() => _table.DateTimeStrictE2eItems.Put(inMap).PutAsync()).ConfigureAwait(false);
                GuardException(ex).Message.Should().Contain("key 'closed'");
                (await ExistsAsync(inMap.Pk).ConfigureAwait(false)).Should().BeFalse();

                var encrypted = NewItem($"enc-{wrong}");
                encrypted.SecretUtc = ProcessTimeZone.ClockValue(wrong);
                ex = await Assert.ThrowsAsync<DynamoDbMappingException>(() => _table.DateTimeStrictE2eItems.Put(encrypted).PutAsync()).ConfigureAwait(false);
                GuardException(ex).PropertyName.Should().Be("SecretUtc");
                (await ExistsAsync(encrypted.Pk).ConfigureAwait(false)).Should().BeFalse();
            }
        }).ConfigureAwait(false);
    }

    [Theory]
    [MemberData(nameof(Zones))]
    public async Task ARejectedPut_InABatchOrATransaction_WritesNothing_NotEvenTheValidOperations(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var good = NewItem("good");
            var bad = NewItem("bad");
            bad.AtLocal = ProcessTimeZone.ClockValue(DateTimeKind.Utc);

            // The entity has an [Encrypted] property, so the items are serialized when the request runs: the rejected value stops the whole
            // batch or transaction before the first request, and the valid item is not written either
            var batchFailure = await Assert.ThrowsAnyAsync<Exception>(() => DynamoDbBatch.Write
                .Add(_table.DateTimeStrictE2eItems.Put(good))
                .Add(_table.DateTimeStrictE2eItems.Put(bad))
                .ExecuteAsync()).ConfigureAwait(false);
            GuardException(batchFailure).PropertyName.Should().Be("AtLocal");
            (await ExistsAsync("good").ConfigureAwait(false)).Should().BeFalse("the batch sent nothing");
            (await ExistsAsync("bad").ConfigureAwait(false)).Should().BeFalse();

            var transactionFailure = await Assert.ThrowsAnyAsync<Exception>(() => DynamoDbTransactions.Write
                .Add(_table.DateTimeStrictE2eItems.Put(good))
                .Add(_table.DateTimeStrictE2eItems.Put(bad))
                .ExecuteAsync()).ConfigureAwait(false);
            GuardException(transactionFailure).PropertyName.Should().Be("AtLocal");
            (await ExistsAsync("good").ConfigureAwait(false)).Should().BeFalse("the transaction sent nothing");
            (await ExistsAsync("bad").ConfigureAwait(false)).Should().BeFalse();
        }).ConfigureAwait(false);
    }
}
