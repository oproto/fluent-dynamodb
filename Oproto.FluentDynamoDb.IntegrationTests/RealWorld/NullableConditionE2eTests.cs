using System.Linq.Expressions;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// GitHub issues #393 and #394 with DynamoDB Local. #394: a formatted property compared with a nullable value of its own type matches
/// what a Put wrote (before the fix the comparison sent the unformatted value and matched nothing). #393: <c>Between</c> on a nullable
/// property (<c>int?</c>, <c>decimal?</c>, <c>DateTime?</c>) is one <c>BETWEEN</c> and finds the items in the range. The tests run under
/// UTC, America/Chicago and Asia/Tokyo (see <see cref="ProcessTimeZone"/>).
/// </summary>
[Collection("DynamoDB Local TimeZone")]
[Trait("Category", "Integration")]
[Trait("Feature", "NullableCondition")]
[Trait("Category", "TimeZone")]
public class NullableConditionE2eTests : IntegrationTestBase
{
    private NullableConditionE2eTable _table = null!;
    private FormattedConditionE2eTable _formatted = null!;
    private EnumConditionE2eTable _enums = null!;
    private NullableEnumConditionE2eTable _nullableEnums = null!;
    private readonly List<string> _tables = new();

    public NullableConditionE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        var options = new TableCreationOptions { WaitForActive = true };
        await NullableConditionE2eTable.CreateTableAsync(DynamoDb, TableName, options);
        _table = new NullableConditionE2eTable(DynamoDb, TableName, options: null);
        await FormattedConditionE2eTable.CreateTableAsync(DynamoDb, TableName + "_f", options);
        _tables.Add(TableName + "_f");
        _formatted = new FormattedConditionE2eTable(DynamoDb, TableName + "_f", options: null);
        await EnumConditionE2eTable.CreateTableAsync(DynamoDb, TableName + "_e", options);
        _tables.Add(TableName + "_e");
        _enums = new EnumConditionE2eTable(DynamoDb, TableName + "_e", options: null);
        await NullableEnumConditionE2eTable.CreateTableAsync(DynamoDb, TableName + "_n", options);
        _tables.Add(TableName + "_n");
        _nullableEnums = new NullableEnumConditionE2eTable(DynamoDb, TableName + "_n", options: null);
    }

    public override async Task DisposeAsync()
    {
        foreach (var name in _tables.Concat(new[] { TableName }))
        {
            try { await DynamoDb.DeleteTableAsync(name); }
            catch (ResourceNotFoundException) { }
        }
        await base.DisposeAsync();
    }

    private async Task<int> CountAsync(string pk, Expression<Func<NullableConditionE2eItem, bool>> filter) =>
        (await _table.NullableConditionE2eItems.Query(x => x.Pk == pk).WithFilter(filter).ToListAsync().ConfigureAwait(false)).Count;

    private async Task<int> CountFormattedAsync(Expression<Func<FormattedConditionE2eItem, bool>> filter) =>
        (await _formatted.FormattedConditionE2eItems.Query(x => x.Pk == "fmt").WithFilter(filter).ToListAsync().ConfigureAwait(false)).Count;

    private async Task<int> CountEnumAsync(Expression<Func<EnumConditionE2eItem, bool>> filter) =>
        (await _enums.EnumConditionE2eItems.Query(x => x.Pk == "enum").WithFilter(filter).ToListAsync().ConfigureAwait(false)).Count;

    private async Task<Dictionary<string, AttributeValue>> StoredAsync(string table, string pk) =>
        (await DynamoDb.GetItemAsync(table, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } }).ConfigureAwait(false)).Item;

    // Proves (DynamoDB Local, #394): every formatted column is found by a comparison with a nullable value of its own type, as it is
    // with a value that is not nullable. Before the fix the nullable comparison sent the unformatted value and matched nothing.
    [Fact]
    public async Task FormattedColumns_AreFoundByANullableValue()
    {
        var at = new DateTimeOffset(2025, 3, 4, 22, 30, 0, TimeSpan.FromHours(-6));
        await _formatted.FormattedConditionE2eItems.Put(new FormattedConditionE2eItem
        {
            Pk = "fmt", Count = 7, Big = 42, Amount = 3.5m, At = at, Day = new DateOnly(2025, 3, 4),
        }).PutAsync();
        var stored = await StoredAsync(TableName + "_f", "fmt");
        stored["count"].S.Should().Be("00007");
        stored["big"].S.Should().Be("00000042");
        stored["amount"].S.Should().Be("3.50");

        int? count = 7;
        long? big = 42;
        decimal? amount = 3.5m;
        DateTimeOffset? atMaybe = at;
        DateOnly? day = new DateOnly(2025, 3, 4);
        int plainCount = 7;

        (await CountFormattedAsync(x => x.Count == plainCount)).Should().Be(1, "a value that is not nullable");
        (await CountFormattedAsync(x => x.Count == count)).Should().Be(1, "int?");
        (await CountFormattedAsync(x => x.Count != count)).Should().Be(0);
        (await CountFormattedAsync(x => count <= x.Count)).Should().Be(1, "int? on the left");
        (await CountFormattedAsync(x => x.Big == big)).Should().Be(1, "long?");
        (await CountFormattedAsync(x => x.Amount == amount)).Should().Be(1, "decimal?");
        (await CountFormattedAsync(x => x.At == atMaybe)).Should().Be(1, "DateTimeOffset?");
        (await CountFormattedAsync(x => x.Day == day)).Should().Be(1, "DateOnly?");

        // The condition of an Update uses the same translation
        await _formatted.FormattedConditionE2eItems.Update("fmt").Set(x => new FormattedConditionE2eItemUpdateModel { Amount = 4.5m }).Where(x => x.Count == count).UpdateAsync();
        (await StoredAsync(TableName + "_f", "fmt"))["amount"].S.Should().Be("4.50");
    }

    // Proves (DynamoDB Local, #394): an enum column with Format D (stored as the number text) is found by an enum? value.
    [Fact]
    public async Task EnumColumns_AreFoundByANullableValue()
    {
        await _enums.EnumConditionE2eItems.Put(new EnumConditionE2eItem
        {
            Pk = "enum", Status = NullableConditionE2eStatus.Shipped, StatusName = NullableConditionE2eStatus.Shipped,
        }).PutAsync();
        var stored = await StoredAsync(TableName + "_e", "enum");
        stored["status"].S.Should().Be("1");
        stored["status_name"].S.Should().Be("Shipped");

        NullableConditionE2eStatus? shipped = NullableConditionE2eStatus.Shipped;
        NullableConditionE2eStatus? delivered = NullableConditionE2eStatus.Delivered;
        (await CountEnumAsync(x => x.Status == shipped)).Should().Be(1, "an enum with Format D and an enum? value");
        (await CountEnumAsync(x => x.Status != shipped)).Should().Be(0);
        (await CountEnumAsync(x => x.Status == delivered)).Should().Be(0);
        (await CountEnumAsync(x => x.Status != delivered)).Should().Be(1);
        (await CountEnumAsync(x => x.StatusName == shipped)).Should().Be(1, "an enum without a Format and an enum? value");
    }

    // Proves (DynamoDB Local, #394): a nullable enum column with Format D is found by an enum? value, an enum local and an enum constant.
    // On develop the E local and the E constant sent the member name ("Shipped"), which matched nothing, and != matched the item.
    [Fact]
    public async Task NullableEnumColumn_WithFormat_IsFoundByAnEnumLocalAndConstant()
    {
        await _nullableEnums.NullableEnumConditionE2eItems.Put(new NullableEnumConditionE2eItem
        {
            Pk = "enum", StatusMaybe = NullableConditionE2eStatus.Shipped,
        }).PutAsync();
        (await StoredAsync(TableName + "_n", "enum"))["status_maybe"].S.Should().Be("1");
        var shipped = NullableConditionE2eStatus.Shipped;
        var delivered = NullableConditionE2eStatus.Delivered;
        NullableConditionE2eStatus? shippedMaybe = NullableConditionE2eStatus.Shipped;
        async Task<int> CountAsync(Expression<Func<NullableEnumConditionE2eItem, bool>> filter) =>
            (await _nullableEnums.NullableEnumConditionE2eItems.Query(x => x.Pk == "enum").WithFilter(filter).ToListAsync().ConfigureAwait(false)).Count;
        (await CountAsync(x => x.StatusMaybe == shipped)).Should().Be(1, "an enum local");
        (await CountAsync(x => x.StatusMaybe != shipped)).Should().Be(0, "!= an enum local");
        (await CountAsync(x => x.StatusMaybe == NullableConditionE2eStatus.Shipped)).Should().Be(1, "an enum constant");
        (await CountAsync(x => x.StatusMaybe != NullableConditionE2eStatus.Shipped)).Should().Be(0, "!= an enum constant");
        (await CountAsync(x => x.StatusMaybe == shippedMaybe)).Should().Be(1, "an enum? value");
        (await CountAsync(x => x.StatusMaybe == delivered)).Should().Be(0);
        (await CountAsync(x => x.StatusMaybe != delivered)).Should().Be(1);
    }

    // Proves (DynamoDB Local, #393): Between on an int? and a decimal? property is one BETWEEN that finds the items in the range.
    [Fact]
    public async Task Between_OnNullableNumbers_FindsTheItemsInTheRange()
    {
        foreach (var (pk, age, price) in new[] { ("a", 10, 1.5m), ("b", 20, 5.5m), ("c", 30, 9.5m) })
        {
            await _table.NullableConditionE2eItems.Put(new NullableConditionE2eItem { Pk = pk, AgeMaybe = age, PriceMaybe = price }).PutAsync();
        }
        await _table.NullableConditionE2eItems.Put(new NullableConditionE2eItem { Pk = "none" }).PutAsync();

        async Task<string[]> FindAsync(Expression<Func<NullableConditionE2eItem, bool>> filter)
        {
            var found = new List<string>();
            foreach (var pk in new[] { "a", "b", "c", "none" })
            {
                if (await CountAsync(pk, filter).ConfigureAwait(false) > 0) found.Add(pk);
            }
            return found.ToArray();
        }

        decimal low = 2m;
        decimal high = 6m;
        (await FindAsync(x => x.AgeMaybe.Between(15, 25))).Should().Equal("b");
        (await FindAsync(x => x.AgeMaybe.Between(10, 30))).Should().Equal("a", "b", "c");
        (await FindAsync(x => x.PriceMaybe.Between(low, high))).Should().Equal("b");
        (await FindAsync(x => x.AgeMaybe.Between(100, 200))).Should().BeEmpty();
        var request = _table.NullableConditionE2eItems.Query(x => x.Pk == "a").WithFilter(x => x.AgeMaybe.Between(15, 25)).ToQueryRequest();
        request.FilterExpression.Should().Be("#attr1 BETWEEN :p1 AND :p2", "one BETWEEN, not two conditions");
    }

    // Proves (DynamoDB Local, #393): Between on a DateTime? property converts both bounds like a Put, whatever the Kind of the bounds.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.ZonesAndKinds), MemberType = typeof(ProcessTimeZone))]
    public async Task Between_OnNullableDateTime_FindsTheItemsInTheRange(string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            foreach (var hour in new[] { 8, 10, 12 })
            {
                await _table.NullableConditionE2eItems.Put(new NullableConditionE2eItem { Pk = $"seen{hour}", SeenMaybe = ProcessTimeZone.ClockValue(kind, hour), SeenDateMaybe = ProcessTimeZone.ClockValue(kind, 9, day: hour) })
                    .PutAsync().ConfigureAwait(false);
            }
            var low = ProcessTimeZone.ClockValue(kind, hour: 9);
            var high = ProcessTimeZone.ClockValue(kind, hour: 11);
            var found = new List<int>();
            foreach (var hour in new[] { 8, 10, 12 })
            {
                if (await CountAsync($"seen{hour}", x => x.SeenMaybe.Between(low, high)).ConfigureAwait(false) > 0) found.Add(hour);
            }
            found.Should().Equal(new[] { 10 }, $"the 10:30 item lies between 09:30 and 11:30 under {zone} with {kind} values");

            // a Format applies to both bounds: the item of day 10 lies between the days 9 and 11
            var lowDay = ProcessTimeZone.ClockValue(kind, hour: 9, day: 9);
            var highDay = ProcessTimeZone.ClockValue(kind, hour: 9, day: 11);
            var foundDays = new List<int>();
            foreach (var hour in new[] { 8, 10, 12 })
            {
                if (await CountAsync($"seen{hour}", x => x.SeenDateMaybe.Between(lowDay, highDay)).ConfigureAwait(false) > 0) foundDays.Add(hour);
            }
            foundDays.Should().Equal(new[] { 10 }, $"the formatted date of the day-10 item lies in the range under {zone} with {kind} values");
        });
    }
}
