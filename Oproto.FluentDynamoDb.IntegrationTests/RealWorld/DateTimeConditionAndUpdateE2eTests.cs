using System.Linq.Expressions;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// GitHub issue #378: a lambda condition, filter, key condition or update value applies the declared
/// <c>DateTimeKind</c> and then the <c>Format</c> of the property, the same conversion a Put applies, so a Put and a
/// condition on the same value agree whatever the machine's time zone. The request tests compare the text of every
/// path with the text the generated mapper writes for the same value; the DynamoDB Local tests store with a Put and
/// then find, update and range-query the item with the same <c>Local</c>, <c>Utc</c> and <c>Unspecified</c> values.
/// The zone is set in process through <c>TZ</c> (see <see cref="ProcessTimeZone"/>).
/// </summary>
[Collection("DynamoDB Local TimeZone")]
[Trait("Category", "Integration")]
[Trait("Feature", "DateTimeKind")]
[Trait("Category", "TimeZone")]
public class DateTimeConditionAndUpdateE2eTests : IntegrationTestBase
{
    private DateTimeConditionE2eTable _table = null!;

    public DateTimeConditionAndUpdateE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await DateTimeConditionE2eTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        _table = new DateTimeConditionE2eTable(DynamoDb, TableName, options: null);
    }

    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    /// <summary>One <c>DateTime</c> column: how to write it on the entity, and the lambdas that refer to it.</summary>
    private sealed record Column(
        string Name,
        string Attribute,
        Action<DateTimeConditionE2eItem, DateTime> Assign,
        Func<DateTime, Expression<Func<DateTimeConditionE2eItem, bool>>> Equal,
        Func<DateTime, Expression<Func<DateTimeConditionE2eItem, bool>>> GreaterOrEqual,
        Func<DateTime, Expression<Func<DateTimeConditionE2eItem, bool>>> Less,
        Func<DateTime, Expression<Func<DateTimeConditionE2eItem, bool>>> NotEqual,
        Func<DateTime, DateTime, Expression<Func<DateTimeConditionE2eItem, bool>>> Between,
        Func<DateTime, Expression<Func<DateTimeConditionE2eItemUpdateExpressions, DateTimeConditionE2eItemUpdateModel>>> Set);

    private static readonly Column[] Columns =
    {
        new("AtUtc", "at_utc", (e, v) => e.AtUtc = v,
            v => x => x.AtUtc == v, v => x => x.AtUtc >= v, v => x => x.AtUtc < v, v => x => x.AtUtc != v, (a, b) => x => x.AtUtc.Between(a, b),
            v => x => new DateTimeConditionE2eItemUpdateModel { AtUtc = v }),
        new("AtUtcNullable", "at_utc_nullable", (e, v) => e.AtUtcNullable = v,
            v => x => x.AtUtcNullable == v, v => x => x.AtUtcNullable >= v, v => x => x.AtUtcNullable < v, v => x => x.AtUtcNullable != v, (a, b) => x => x.AtUtcNullable >= a && x.AtUtcNullable <= b,
            v => x => new DateTimeConditionE2eItemUpdateModel { AtUtcNullable = v }),
        new("AtUtcDate", "at_utc_date", (e, v) => e.AtUtcDate = v,
            v => x => x.AtUtcDate == v, v => x => x.AtUtcDate >= v, v => x => x.AtUtcDate < v, v => x => x.AtUtcDate != v, (a, b) => x => x.AtUtcDate.Between(a, b),
            v => x => new DateTimeConditionE2eItemUpdateModel { AtUtcDate = v }),
        new("AtUtcSeconds", "at_utc_seconds", (e, v) => e.AtUtcSeconds = v,
            v => x => x.AtUtcSeconds == v, v => x => x.AtUtcSeconds >= v, v => x => x.AtUtcSeconds < v, v => x => x.AtUtcSeconds != v, (a, b) => x => x.AtUtcSeconds.Between(a, b),
            v => x => new DateTimeConditionE2eItemUpdateModel { AtUtcSeconds = v }),
        new("AtLocal", "at_local", (e, v) => e.AtLocal = v,
            v => x => x.AtLocal == v, v => x => x.AtLocal >= v, v => x => x.AtLocal < v, v => x => x.AtLocal != v, (a, b) => x => x.AtLocal.Between(a, b),
            v => x => new DateTimeConditionE2eItemUpdateModel { AtLocal = v }),
        new("AtUnspecified", "at_unspecified", (e, v) => e.AtUnspecified = v,
            v => x => x.AtUnspecified == v, v => x => x.AtUnspecified >= v, v => x => x.AtUnspecified < v, v => x => x.AtUnspecified != v, (a, b) => x => x.AtUnspecified.Between(a, b),
            v => x => new DateTimeConditionE2eItemUpdateModel { AtUnspecified = v }),
        new("AtNone", "at_none", (e, v) => e.AtNone = v,
            v => x => x.AtNone == v, v => x => x.AtNone >= v, v => x => x.AtNone < v, v => x => x.AtNone != v, (a, b) => x => x.AtNone.Between(a, b),
            v => x => new DateTimeConditionE2eItemUpdateModel { AtNone = v }),
    };

    public static IEnumerable<object[]> ColumnsZonesAndKinds() =>
        Columns.SelectMany(column => ProcessTimeZone.ZonesAndKinds().Select(row => new object[] { column.Name, row[0], row[1] }));

    private static Column ColumnNamed(string name) => Columns.Single(c => c.Name == name);

    private static DateTimeConditionE2eItem NewItem(string pk, DateTime? sk = null, Action<DateTimeConditionE2eItem>? configure = null)
    {
        var item = new DateTimeConditionE2eItem
        {
            Pk = pk,
            Sk = sk ?? new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        };
        configure?.Invoke(item);
        return item;
    }

    /// <summary>The text that the generated mapper writes for one column, for the same value: the rule a Put applies.</summary>
    private static string PutText(Column column, DateTime value)
    {
        var item = NewItem("p");
        column.Assign(item, value);
        return DateTimeConditionE2eItem.ToDynamoDb(item)[column.Attribute].S;
    }

    private static string OnlyValueText(IDictionary<string, AttributeValue> values, string except = "p")
        => values.Values.Single(v => v.S != except).S;

    // Proves: a filter value (==, !=, >=, <) is the text a Put writes for the same value, for every column and every Kind
    // of the value, in each zone. Before the fix the filter wrote the value's own zone designator.
    [Theory]
    [MemberData(nameof(ColumnsZonesAndKinds))]
    public async Task FilterValue_IsTheTextAPutWrites(string columnName, string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, () =>
        {
            var column = ColumnNamed(columnName);
            var value = ProcessTimeZone.ClockValue(kind);
            var expected = PutText(column, value);
            foreach (var filter in new[] { column.Equal(value), column.NotEqual(value), column.GreaterOrEqual(value), column.Less(value) })
            {
                var request = _table.DateTimeConditionE2eItems.Query(x => x.Pk == "p").WithFilter(filter).ToQueryRequest();
                OnlyValueText(request.ExpressionAttributeValues).Should().Be(expected, $"{columnName} filter under {zone} with a {kind} value");
            }
            return Task.CompletedTask;
        });
    }

    // Proves: both bounds of Between are converted like a Put value.
    [Theory]
    [MemberData(nameof(ColumnsZonesAndKinds))]
    public async Task BetweenBounds_AreTheTextAPutWrites(string columnName, string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, () =>
        {
            var column = ColumnNamed(columnName);
            var low = ProcessTimeZone.ClockValue(kind, hour: 9);
            var high = ProcessTimeZone.ClockValue(kind, hour: 11);
            var request = _table.DateTimeConditionE2eItems.Query(x => x.Pk == "p").WithFilter(column.Between(low, high)).ToQueryRequest();
            var texts = request.ExpressionAttributeValues.Where(kv => kv.Value.S != "p").OrderBy(kv => int.Parse(kv.Key.TrimStart(':').Replace("p", ""))).Select(kv => kv.Value.S).ToArray();
            texts.Should().Equal(new[] { PutText(column, low), PutText(column, high) }, $"{columnName} bounds under {zone} with {kind} values");
            return Task.CompletedTask;
        });
    }

    // Proves: the value of a Put condition and of an Update condition is the text a Put writes.
    [Theory]
    [MemberData(nameof(ColumnsZonesAndKinds))]
    public async Task WhereValueOfPutAndUpdate_IsTheTextAPutWrites(string columnName, string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, () =>
        {
            var column = ColumnNamed(columnName);
            var value = ProcessTimeZone.ClockValue(kind);
            var expected = PutText(column, value);
            var put = _table.DateTimeConditionE2eItems.Put(NewItem("p")).Where(column.Equal(value)).ToPutItemRequest();
            OnlyValueText(put.ExpressionAttributeValues).Should().Be(expected, $"{columnName} put condition under {zone} with a {kind} value");
            var update = _table.DateTimeConditionE2eItems.Update("p", NewItem("p").Sk).Set(x => new DateTimeConditionE2eItemUpdateModel { Note = "n" })
                .Where(column.Equal(value)).ToUpdateItemRequest();
            update.ExpressionAttributeValues.Values.Where(v => v.S != "n").Single().S.Should().Be(expected, $"{columnName} update condition under {zone} with a {kind} value");
            return Task.CompletedTask;
        });
    }

    // Proves: an update value (Set) is the text a Put writes for the same value, so one column holds one form.
    [Theory]
    [MemberData(nameof(ColumnsZonesAndKinds))]
    public async Task UpdateSetValue_IsTheTextAPutWrites(string columnName, string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, () =>
        {
            var column = ColumnNamed(columnName);
            var value = ProcessTimeZone.ClockValue(kind);
            var request = _table.DateTimeConditionE2eItems.Update("p", NewItem("p").Sk).Set(column.Set(value)).ToUpdateItemRequest();
            request.ExpressionAttributeValues.Values.Single().S.Should().Be(PutText(column, value), $"{columnName} update under {zone} with a {kind} value");
            return Task.CompletedTask;
        });
    }

    // Proves: IfNotExists writes the Put text.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.ZonesAndKinds), MemberType = typeof(ProcessTimeZone))]
    public async Task IfNotExistsValue_IsTheTextAPutWrites(string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, () =>
        {
            var value = ProcessTimeZone.ClockValue(kind);
            var request = _table.DateTimeConditionE2eItems.Update("p", NewItem("p").Sk)
                .Set(x => new DateTimeConditionE2eItemUpdateModel { AtUtc = x.AtUtc.IfNotExists(value) }).ToUpdateItemRequest();
            request.ExpressionAttributeValues.Values.Single().S.Should().Be(PutText(ColumnNamed("AtUtc"), value), $"under {zone} with a {kind} value");
            return Task.CompletedTask;
        });
    }

    // Proves: a key condition on the DateTime sort key is the text a Put writes, for >= and Between.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.ZonesAndKinds), MemberType = typeof(ProcessTimeZone))]
    public async Task KeyConditionValues_AreTheTextAPutWrites(string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, () =>
        {
            var low = ProcessTimeZone.ClockValue(kind, hour: 9);
            var high = ProcessTimeZone.ClockValue(kind, hour: 11);
            string Text(DateTime value)
            {
                var item = NewItem("p", sk: value);
                return DateTimeConditionE2eItem.ToDynamoDb(item)["sk"].S;
            }
            string[] Bounds(QueryRequest request) => request.ExpressionAttributeValues
                .Where(kv => kv.Value.S != "p").OrderBy(kv => int.Parse(kv.Key.TrimStart(':').Replace("p", ""))).Select(kv => kv.Value.S).ToArray();

            var sk = _table.DateTimeConditionE2eItems.Query(x => x.Pk == "p" && x.Sk >= low).ToQueryRequest();
            Bounds(sk).Should().Equal(new[] { Text(low) }, $"sort key >= under {zone} with a {kind} value");
            var skBetween = _table.DateTimeConditionE2eItems.Query(x => x.Pk == "p" && x.Sk.Between(low, high)).ToQueryRequest();
            Bounds(skBetween).Should().Equal(new[] { Text(low), Text(high) }, $"sort key Between under {zone} with {kind} values");
            return Task.CompletedTask;
        });
    }

    // Proves (DynamoDB Local): an item written with a Put is found by a filter with the same value, whatever the Kind of
    // the value and the zone. Before the fix a value whose Kind is not the declared kind matched nothing.
    [Theory]
    [MemberData(nameof(ColumnsZonesAndKinds))]
    public async Task PutThenFilter_FindsTheItem(string columnName, string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var column = ColumnNamed(columnName);
            var value = ProcessTimeZone.ClockValue(kind);
            await _table.DateTimeConditionE2eItems.Put(NewItem("find", configure: item => column.Assign(item, value))).PutAsync().ConfigureAwait(false);
            var found = await _table.DateTimeConditionE2eItems.Query(x => x.Pk == "find").WithFilter(column.Equal(value)).ToListAsync().ConfigureAwait(false);
            found.Should().HaveCount(1, $"{columnName} filter == under {zone} with a {kind} value");
            var notEqual = await _table.DateTimeConditionE2eItems.Query(x => x.Pk == "find").WithFilter(column.NotEqual(value)).ToListAsync().ConfigureAwait(false);
            notEqual.Should().BeEmpty($"{columnName} filter != under {zone} with a {kind} value");
            var greaterOrEqual = await _table.DateTimeConditionE2eItems.Query(x => x.Pk == "find").WithFilter(column.GreaterOrEqual(value)).ToListAsync().ConfigureAwait(false);
            greaterOrEqual.Should().HaveCount(1, $"{columnName} filter >= under {zone} with a {kind} value");
            var less = await _table.DateTimeConditionE2eItems.Query(x => x.Pk == "find").WithFilter(column.Less(value)).ToListAsync().ConfigureAwait(false);
            less.Should().BeEmpty($"{columnName} filter < under {zone} with a {kind} value");
        });
    }

    // Proves (DynamoDB Local): a Between filter finds the items whose stored instant lies in the range given as values of any Kind.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.ZonesAndKinds), MemberType = typeof(ProcessTimeZone))]
    public async Task PutThenBetweenFilter_FindsTheItemsInTheRange(string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            foreach (var hour in new[] { 8, 10, 12 })
            {
                await _table.DateTimeConditionE2eItems.Put(NewItem("range", sk: new DateTime(2025, 3, 4, hour, 0, 0, DateTimeKind.Utc), configure: item => item.AtUtc = ProcessTimeZone.ClockValue(kind, hour)))
                    .PutAsync().ConfigureAwait(false);
            }
            var low = ProcessTimeZone.ClockValue(kind, hour: 9);
            var high = ProcessTimeZone.ClockValue(kind, hour: 11);
            var found = await _table.DateTimeConditionE2eItems.Query(x => x.Pk == "range").WithFilter(x => x.AtUtc.Between(low, high)).ToListAsync().ConfigureAwait(false);
            found.Should().HaveCount(1, $"the 10:30 item lies between 09:30 and 11:30 under {zone} with {kind} values");
        });
    }

    // Proves (DynamoDB Local): a key condition on the DateTime sort key finds the item written by Put, with a value of any Kind.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.ZonesAndKinds), MemberType = typeof(ProcessTimeZone))]
    public async Task PutThenKeyCondition_FindsTheItems(string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var sk = ProcessTimeZone.ClockValue(kind, hour: 10);
            await _table.DateTimeConditionE2eItems.Put(NewItem("keys", sk: sk)).PutAsync().ConfigureAwait(false);
            var low = ProcessTimeZone.ClockValue(kind, hour: 9);
            var high = ProcessTimeZone.ClockValue(kind, hour: 11);
            (await _table.DateTimeConditionE2eItems.Query(x => x.Pk == "keys" && x.Sk == sk).ToListAsync().ConfigureAwait(false)).Should().HaveCount(1, $"sort key == under {zone} with a {kind} value");
            (await _table.DateTimeConditionE2eItems.Query(x => x.Pk == "keys" && x.Sk.Between(low, high)).ToListAsync().ConfigureAwait(false)).Should().HaveCount(1, $"sort key Between under {zone} with {kind} values");
            (await _table.DateTimeConditionE2eItems.Query(x => x.Pk == "keys" && x.Sk >= low).ToListAsync().ConfigureAwait(false)).Should().HaveCount(1, $"sort key >= under {zone} with a {kind} value");
        });
    }

    // Proves (DynamoDB Local): an update writes the text a Put writes, so the stored attribute is the same text, and a
    // condition on the updated value matches (Put and Update with Where).
    [Theory]
    [MemberData(nameof(ColumnsZonesAndKinds))]
    public async Task UpdateThenCondition_WritesAndMatchesThePutText(string columnName, string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var column = ColumnNamed(columnName);
            var value = ProcessTimeZone.ClockValue(kind);
            var sk = NewItem("p").Sk;
            await _table.DateTimeConditionE2eItems.Put(NewItem("upd")).PutAsync().ConfigureAwait(false);
            await _table.DateTimeConditionE2eItems.Update("upd", sk).Set(column.Set(value)).UpdateAsync().ConfigureAwait(false);
            var stored = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue>
            {
                ["pk"] = new() { S = "upd" },
                ["sk"] = new() { S = DateTimeConditionE2eItem.ToDynamoDb(NewItem("upd"))["sk"].S },
            }).ConfigureAwait(false)).Item;
            stored[column.Attribute].S.Should().Be(PutText(column, value), $"{columnName} stored by an update under {zone} with a {kind} value");

            // The updated value is found by the condition of an update and of a put.
            await _table.DateTimeConditionE2eItems.Update("upd", sk).Set(x => new DateTimeConditionE2eItemUpdateModel { Note = "checked" }).Where(column.Equal(value)).UpdateAsync().ConfigureAwait(false);
            var viaPut = NewItem("upd", configure: item => column.Assign(item, value));
            viaPut.Note = "put";
            await _table.DateTimeConditionE2eItems.Put(viaPut).Where(column.Equal(value)).PutAsync().ConfigureAwait(false);
            var read = await _table.DateTimeConditionE2eItems.Query(x => x.Pk == "upd").ToListAsync().ConfigureAwait(false);
            read.Single().Note.Should().Be("put", $"{columnName} put condition under {zone} with a {kind} value");
        });
    }

    // Proves (DynamoDB Local): a column updated with values of different Kinds holds one form (Z text), so a range filter on it
    // orders by instant. The probe of issue #378 (O1): a -06:00 text sorts before a later Z text.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.Zones), MemberType = typeof(ProcessTimeZone))]
    public async Task UpdateWithMixedKinds_StoresOneZoneForm(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var utc = new DateTime(2025, 3, 4, 22, 0, 0, DateTimeKind.Utc);
            var local = new DateTime(2025, 3, 4, 20, 30, 0, DateTimeKind.Utc).ToLocalTime();
            foreach (var (pk, value) in new[] { ("a", utc), ("b", local) })
            {
                await _table.DateTimeConditionE2eItems.Put(NewItem(pk)).PutAsync().ConfigureAwait(false);
                await _table.DateTimeConditionE2eItems.Update(pk, NewItem(pk).Sk).Set(x => new DateTimeConditionE2eItemUpdateModel { AtUtc = value }).UpdateAsync().ConfigureAwait(false);
            }
            foreach (var pk in new[] { "a", "b" })
            {
                var stored = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue>
                {
                    ["pk"] = new() { S = pk },
                    ["sk"] = new() { S = DateTimeConditionE2eItem.ToDynamoDb(NewItem(pk))["sk"].S },
                }).ConfigureAwait(false)).Item;
                stored["at_utc"].S.Should().EndWith("Z", $"item {pk} under {zone}");
            }
            // 20:30Z is earlier than 22:00Z: a range filter up to 21:00Z finds only item "b".
            var upTo = new DateTime(2025, 3, 4, 21, 0, 0, DateTimeKind.Utc);
            var found = new List<string>();
            foreach (var pk in new[] { "a", "b" })
            {
                var rows = await _table.DateTimeConditionE2eItems.Query(x => x.Pk == pk).WithFilter(x => x.AtUtc <= upTo).ToListAsync().ConfigureAwait(false);
                found.AddRange(rows.Select(r => r.Pk));
            }
            found.Should().Equal(new[] { "b" }, $"under {zone}");
        });
    }

    // Proves (DynamoDB Local): the Format of the issue's probe C3: a Local value of 22:30 on 3 March with Format yyyy-MM-dd and
    // a declared Utc kind is stored as the UTC date, and the filter and the update use the UTC date as well.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.Zones), MemberType = typeof(ProcessTimeZone))]
    public async Task FormattedDate_UsesTheUtcDateForFilterAndUpdate(string zone)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            // The same UTC instants as local clock times late in the day (Chicago) and early in the day (Tokyo).
            foreach (var instantUtc in new[] { new DateTime(2025, 3, 4, 4, 30, 0, DateTimeKind.Utc), new DateTime(2025, 3, 3, 17, 30, 0, DateTimeKind.Utc) })
            {
                var local = instantUtc.ToLocalTime();
                var pk = $"date-{instantUtc:HH}";
                await _table.DateTimeConditionE2eItems.Put(NewItem(pk, configure: item => item.AtUtcDate = local)).PutAsync().ConfigureAwait(false);
                var expectedText = instantUtc.ToString("yyyy-MM-dd");
                (await _table.DateTimeConditionE2eItems.Query(x => x.Pk == pk).WithFilter(x => x.AtUtcDate == local).ToListAsync().ConfigureAwait(false))
                    .Should().HaveCount(1, $"filter on the formatted date of {local:o} under {zone}");
                await _table.DateTimeConditionE2eItems.Update(pk, NewItem(pk).Sk).Set(x => new DateTimeConditionE2eItemUpdateModel { AtUtcDate = local }).UpdateAsync().ConfigureAwait(false);
                var stored = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue>
                {
                    ["pk"] = new() { S = pk },
                    ["sk"] = new() { S = DateTimeConditionE2eItem.ToDynamoDb(NewItem(pk))["sk"].S },
                }).ConfigureAwait(false)).Item;
                stored["at_utc_date"].S.Should().Be(expectedText, $"update of {local:o} under {zone}");
            }
        });
    }

    // A DateTime? value compared with a DateTime property: the compiler lifts the property operand to a nullable Convert node.
    // The review of PR C1 found that this shape skipped the declared kind and the Format.
    // Proves: the filter, put condition and update condition values of a DateTime? value are the text a Put writes, for == != >= <
    // and with the property on either side, for a column with a kind and for one with a kind and a Format.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.ZonesAndKinds), MemberType = typeof(ProcessTimeZone))]
    public async Task NullableValueAgainstDateTimeProperty_IsTheTextAPutWrites(string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, () =>
        {
            DateTime? maybe = ProcessTimeZone.ClockValue(kind);
            var utc = ColumnNamed("AtUtc");
            var date = ColumnNamed("AtUtcDate");
            var expectedUtc = PutText(utc, maybe.Value);
            var expectedDate = PutText(date, maybe.Value);
            foreach (var filter in new Expression<Func<DateTimeConditionE2eItem, bool>>[]
                     { x => x.AtUtc == maybe, x => x.AtUtc != maybe, x => x.AtUtc >= maybe, x => x.AtUtc < maybe, x => maybe <= x.AtUtc, x => maybe > x.AtUtc })
            {
                var request = _table.DateTimeConditionE2eItems.Query(x => x.Pk == "p").WithFilter(filter).ToQueryRequest();
                OnlyValueText(request.ExpressionAttributeValues).Should().Be(expectedUtc, $"{filter} under {zone} with a {kind} value");
            }
            foreach (var filter in new Expression<Func<DateTimeConditionE2eItem, bool>>[] { x => x.AtUtcDate == maybe, x => x.AtUtcDate >= maybe })
            {
                var request = _table.DateTimeConditionE2eItems.Query(x => x.Pk == "p").WithFilter(filter).ToQueryRequest();
                OnlyValueText(request.ExpressionAttributeValues).Should().Be(expectedDate, $"{filter} under {zone} with a {kind} value");
            }
            var put = _table.DateTimeConditionE2eItems.Put(NewItem("p")).Where(x => x.AtUtc == maybe).ToPutItemRequest();
            OnlyValueText(put.ExpressionAttributeValues).Should().Be(expectedUtc, $"put condition under {zone} with a {kind} value");
            var update = _table.DateTimeConditionE2eItems.Update("p", NewItem("p").Sk).Set(x => new DateTimeConditionE2eItemUpdateModel { Note = "n" })
                .Where(x => x.AtUtc == maybe).ToUpdateItemRequest();
            update.ExpressionAttributeValues.Values.Where(v => v.S != "n").Single().S.Should().Be(expectedUtc, $"update condition under {zone} with a {kind} value");
            return Task.CompletedTask;
        });
    }

    // Proves: a key condition on the DateTime sort key with a DateTime? value is the text a Put writes.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.ZonesAndKinds), MemberType = typeof(ProcessTimeZone))]
    public async Task NullableValueKeyCondition_IsTheTextAPutWrites(string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, () =>
        {
            DateTime? maybe = ProcessTimeZone.ClockValue(kind, hour: 9);
            var expected = DateTimeConditionE2eItem.ToDynamoDb(NewItem("p", sk: maybe))["sk"].S;
            foreach (var request in new[]
                     {
                         _table.DateTimeConditionE2eItems.Query(x => x.Pk == "p" && x.Sk >= maybe).ToQueryRequest(),
                         _table.DateTimeConditionE2eItems.Query(x => x.Pk == "p" && x.Sk == maybe).ToQueryRequest(),
                     })
            {
                OnlyValueText(request.ExpressionAttributeValues).Should().Be(expected, $"sort key under {zone} with a {kind} value");
            }
            return Task.CompletedTask;
        });
    }

    // Proves (DynamoDB Local): an item written with a Put is found by a filter and by a key condition with a DateTime? value of any
    // Kind. Before the fix the value was sent with its own zone designator and matched nothing outside UTC.
    [Theory]
    [MemberData(nameof(ProcessTimeZone.ZonesAndKinds), MemberType = typeof(ProcessTimeZone))]
    public async Task PutThenNullableValue_FindsTheItem(string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            DateTime? maybe = ProcessTimeZone.ClockValue(kind);
            var sk = ProcessTimeZone.ClockValue(kind, hour: 10);
            await _table.DateTimeConditionE2eItems.Put(NewItem("nullable", sk: sk, configure: item => { item.AtUtc = maybe.Value; item.AtUtcDate = maybe.Value; })).PutAsync().ConfigureAwait(false);
            DateTime? skValue = sk;
            (await _table.DateTimeConditionE2eItems.Query(x => x.Pk == "nullable").WithFilter(x => x.AtUtc == maybe).ToListAsync().ConfigureAwait(false))
                .Should().HaveCount(1, $"filter == under {zone} with a {kind} value");
            (await _table.DateTimeConditionE2eItems.Query(x => x.Pk == "nullable").WithFilter(x => x.AtUtc >= maybe).ToListAsync().ConfigureAwait(false))
                .Should().HaveCount(1, $"filter >= under {zone} with a {kind} value");
            (await _table.DateTimeConditionE2eItems.Query(x => x.Pk == "nullable").WithFilter(x => x.AtUtc < maybe).ToListAsync().ConfigureAwait(false))
                .Should().BeEmpty($"filter < under {zone} with a {kind} value");
            (await _table.DateTimeConditionE2eItems.Query(x => x.Pk == "nullable").WithFilter(x => x.AtUtcDate == maybe).ToListAsync().ConfigureAwait(false))
                .Should().HaveCount(1, $"formatted filter under {zone} with a {kind} value");
            (await _table.DateTimeConditionE2eItems.Query(x => x.Pk == "nullable" && x.Sk == skValue).ToListAsync().ConfigureAwait(false))
                .Should().HaveCount(1, $"sort key == under {zone} with a {kind} value");
            (await _table.DateTimeConditionE2eItems.Query(x => x.Pk == "nullable" && x.Sk >= skValue).ToListAsync().ConfigureAwait(false))
                .Should().HaveCount(1, $"sort key >= under {zone} with a {kind} value");
            var again = NewItem("nullable", sk: sk, configure: item => item.AtUtc = maybe.Value);
            again.Note = "again";
            await _table.DateTimeConditionE2eItems.Put(again).Where(x => x.AtUtc == maybe).PutAsync().ConfigureAwait(false);
        });
    }
}
