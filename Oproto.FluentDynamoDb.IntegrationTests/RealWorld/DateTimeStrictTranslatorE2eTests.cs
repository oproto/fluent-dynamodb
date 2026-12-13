using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// GitHub issue #330, PR 5: <c>DateTimeEnforcement.Strict</c> in lambda conditions, filters and updates on DynamoDB Local, in three process
/// time zones. A value with the declared kind finds the item, updates it and conditions on it, with the text that a Put wrote. A value with
/// another kind is rejected when the lambda is translated, before any request is sent, so a rejected update leaves the item as it was.
/// </summary>
[Collection("DynamoDB Local TimeZone")]
[Trait("Category", "Integration")]
[Trait("Feature", "DateTimeKind")]
[Trait("Category", "TimeZone")]
public class DateTimeStrictTranslatorE2eTests : IntegrationTestBase
{
    private DateTimeStrictE2eTable _table = null!;

    public DateTimeStrictTranslatorE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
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

    public static IEnumerable<object[]> Zones() => ProcessTimeZone.Zones();

    private static DateTimeStrictE2eItem NewItem(string pk) => new()
    {
        Pk = pk,
        AtUtc = ProcessTimeZone.ClockValue(DateTimeKind.Utc),
        AtLocal = ProcessTimeZone.ClockValue(DateTimeKind.Local),
        AtWall = ProcessTimeZone.ClockValue(DateTimeKind.Unspecified),
        Dates = new List<DateTime> { ProcessTimeZone.ClockValue(DateTimeKind.Utc) },
        Meta = new Dictionary<string, DateTime> { ["opened"] = ProcessTimeZone.ClockValue(DateTimeKind.Utc, hour: 12) },
        SecretUtc = ProcessTimeZone.ClockValue(DateTimeKind.Utc, hour: 13),
        Note = "n",
    };

    [Theory]
    [MemberData(nameof(Zones))]
    public async Task AValueWithTheDeclaredKind_FindsUpdatesAndConditionsOnTheItem(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            await _table.DateTimeStrictE2eItems.Put(NewItem("a")).PutAsync().ConfigureAwait(false);
            var utc = ProcessTimeZone.ClockValue(DateTimeKind.Utc);
            var local = ProcessTimeZone.ClockValue(DateTimeKind.Local);
            var wall = ProcessTimeZone.ClockValue(DateTimeKind.Unspecified);

            (await _table.DateTimeStrictE2eItems.Query(x => x.Pk == "a").WithFilter(x => x.AtUtc == utc).ToListAsync().ConfigureAwait(false))
                .Should().ContainSingle();
            (await _table.DateTimeStrictE2eItems.Query(x => x.Pk == "a").WithFilter(x => x.AtUtc.Between(utc.AddHours(-1), utc.AddHours(1))).ToListAsync().ConfigureAwait(false))
                .Should().ContainSingle();
            (await _table.DateTimeStrictE2eItems.Query(x => x.Pk == "a").WithFilter(x => x.AtLocal == local && x.AtWall == wall).ToListAsync().ConfigureAwait(false))
                .Should().ContainSingle();
            (await _table.DateTimeStrictE2eItems.Query(x => x.Pk == "a").WithFilter(x => x.AtUtc > utc.AddHours(1)).ToListAsync().ConfigureAwait(false))
                .Should().BeEmpty();

            var later = utc.AddDays(1);
            await _table.DateTimeStrictE2eItems.Update("a")
                .Set(x => new DateTimeStrictE2eItemUpdateModel { AtUtc = later, AtUtcNullable = later })
                .Where(x => x.AtUtc == utc)
                .UpdateAsync().ConfigureAwait(false);
            await _table.DateTimeStrictE2eItems.Update("a").Set(x => x.Dates.Append(later)).UpdateAsync().ConfigureAwait(false);
            var wholeMap = new Dictionary<string, DateTime> { ["closed"] = later };
            await _table.DateTimeStrictE2eItems.Update("a").Set(x => new DateTimeStrictE2eItemUpdateModel { Meta = wholeMap }).UpdateAsync().ConfigureAwait(false);

            var read = await _table.DateTimeStrictE2eItems.GetAsync("a").ConfigureAwait(false);
            read!.AtUtc.Should().Be(later);
            read.AtUtc.Kind.Should().Be(DateTimeKind.Utc);
            read.Dates.Should().Equal(utc, later);
            read.Meta.Should().ContainKey("closed").WhoseValue.Should().Be(later);
            var stored = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "a" } }).ConfigureAwait(false)).Item;
            stored["at_utc"].S.Should().EndWith("Z", "a value with the declared kind is written with the text of Lenient, in every zone");

            // The condition no longer holds: the update is rejected by DynamoDB, not by the check
            var failure = await Assert.ThrowsAsync<Mapping.DynamoDbMappingException>(() => _table.DateTimeStrictE2eItems.Update("a")
                .Set(x => new DateTimeStrictE2eItemUpdateModel { AtUtc = utc })
                .Where(x => x.AtUtc == utc)
                .UpdateAsync()).ConfigureAwait(false);
            failure.InnerException.Should().BeOfType<ConditionalCheckFailedException>();
        });
    }

    [Theory]
    [MemberData(nameof(Zones))]
    public async Task AValueWithAnotherKind_IsRejectedBeforeAnyRequest_AndTheItemIsUnchanged(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            await _table.DateTimeStrictE2eItems.Put(NewItem("b")).PutAsync().ConfigureAwait(false);
            var before = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "b" } }).ConfigureAwait(false)).Item;
            foreach (var wrong in new[] { DateTimeKind.Local, DateTimeKind.Unspecified })
            {
                var value = ProcessTimeZone.ClockValue(wrong);
                var list = new List<DateTime> { value };

                // A filter, a Between bound, a key-adjacent condition: each throws when the lambda is translated, before ToListAsync
                var filter = _table.DateTimeStrictE2eItems.Query(x => x.Pk == "b");
                var filterFailure = Assert.Throws<ExpressionTranslationException>(() => filter.WithFilter(x => x.AtUtc == value));
                filterFailure.Message.Should().Contain("Property 'AtUtc' of DateTimeStrictE2eItem").And.Contain($"has Kind {wrong}");
                Assert.Throws<ExpressionTranslationException>(() => _table.DateTimeStrictE2eItems.Query(x => x.Pk == "b").WithFilter(x => x.AtUtc.Between(value, value)));

                // An update that holds a rejected value in any assignment is not sent: the item keeps every column
                Assert.Throws<ExpressionTranslationException>(() => _table.DateTimeStrictE2eItems.Update("b")
                    .Set(x => new DateTimeStrictE2eItemUpdateModel { Note = "changed", AtUtc = value }));
                Assert.Throws<ExpressionTranslationException>(() => _table.DateTimeStrictE2eItems.Update("b").Set(x => x.Dates.Append(value)));
                Assert.Throws<ExpressionTranslationException>(() => _table.DateTimeStrictE2eItems.Update("b")
                    .Set(x => new DateTimeStrictE2eItemUpdateModel { Dates = list }));
                Assert.Throws<ExpressionTranslationException>(() => _table.DateTimeStrictE2eItems.Update("b")
                    .Set(x => new DateTimeStrictE2eItemUpdateModel { Note = "changed" }).Where(x => x.AtUtc == value));
            }

            var after = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "b" } }).ConfigureAwait(false)).Item;
            after.Keys.Should().BeEquivalentTo(before.Keys);
            after["note"].S.Should().Be("n");
            after["at_utc"].S.Should().Be(before["at_utc"].S);
            after["dates"].L.Select(v => v.S).Should().Equal(before["dates"].L.Select(v => v.S));
        });
    }
}
