using System.Globalization;
using System.Linq.Expressions;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// GitHub issue #382: an update that assigns into a nested map resolves the attribute name, the declared
/// <c>DateTimeKind</c> and the <c>Format</c> of the nested property from the generated nested metadata, so it writes what a
/// Put of the same value writes. Conditions on a nested path use the same metadata (issue #378). Zones are set in process.
/// </summary>
[Collection("DynamoDB Local TimeZone")]
[Trait("Category", "Integration")]
[Trait("Feature", "DateTimeKind")]
[Trait("Category", "TimeZone")]
public class DateTimeNestedUpdateE2eTests : IntegrationTestBase
{
    private DateTimeNestedE2eTable _table = null!;

    public DateTimeNestedUpdateE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await DateTimeNestedE2eTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        _table = new DateTimeNestedE2eTable(DynamoDb, TableName, options: null);
    }

    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    private sealed record Field(
        string Name,
        string Attribute,
        Action<DateTimeNestedInner, DateTime> Assign,
        Func<DateTime, Expression<Func<DateTimeNestedHostUpdateExpressions, DateTimeNestedHostUpdateModel>>> Set,
        Func<DateTime, Expression<Func<DateTimeNestedHost, bool>>> Equal);

    private static readonly Field[] Fields =
    {
        new("AtUtc", "at_utc", (i, v) => i.AtUtc = v,
            v => x => new DateTimeNestedHostUpdateModel { Inner = new DateTimeNestedInnerUpdateModel { AtUtc = v } },
            v => x => x.Inner.AtUtc == v),
        new("AtUtcNullable", "at_utc_nullable", (i, v) => i.AtUtcNullable = v,
            v => x => new DateTimeNestedHostUpdateModel { Inner = new DateTimeNestedInnerUpdateModel { AtUtcNullable = v } },
            v => x => x.Inner.AtUtcNullable == v),
        new("AtUtcDate", "at_utc_date", (i, v) => i.AtUtcDate = v,
            v => x => new DateTimeNestedHostUpdateModel { Inner = new DateTimeNestedInnerUpdateModel { AtUtcDate = v } },
            v => x => x.Inner.AtUtcDate == v),
        new("AtLocal", "at_local", (i, v) => i.AtLocal = v,
            v => x => new DateTimeNestedHostUpdateModel { Inner = new DateTimeNestedInnerUpdateModel { AtLocal = v } },
            v => x => x.Inner.AtLocal == v),
        new("AtNone", "at_none", (i, v) => i.AtNone = v,
            v => x => new DateTimeNestedHostUpdateModel { Inner = new DateTimeNestedInnerUpdateModel { AtNone = v } },
            v => x => x.Inner.AtNone == v),
    };

    public static IEnumerable<object[]> FieldsZonesAndKinds() =>
        Fields.SelectMany(field => ProcessTimeZone.ZonesAndKinds().Select(row => new object[] { field.Name, row[0], row[1] }));

    private static Field FieldNamed(string name) => Fields.Single(f => f.Name == name);

    /// <summary>The text that the generated mapper of the nested type writes for the value (what a Put writes).</summary>
    private static string PutText(Field field, DateTime value)
    {
        var inner = new DateTimeNestedInner();
        field.Assign(inner, value);
        return DateTimeNestedInner.ToDynamoDb(inner)[field.Attribute].S;
    }

    private static Dictionary<string, AttributeValue> Key(string pk) => new() { ["pk"] = new() { S = pk } };

    // Proves: the update names the nested attribute like the Put does (at_utc, not atUtc) and writes the Put text, under each zone
    // and value kind. Before the fix the name was the camel-case C# name and the value was not converted.
    [Theory]
    [MemberData(nameof(FieldsZonesAndKinds))]
    public async Task NestedUpdate_UsesThePutNameAndText(string fieldName, string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, () =>
        {
            var field = FieldNamed(fieldName);
            var value = ProcessTimeZone.ClockValue(kind);
            var request = _table.DateTimeNestedHosts.Update("p").Set(field.Set(value)).ToUpdateItemRequest();
            request.ExpressionAttributeNames.Values.Should().BeEquivalentTo(new[] { "inner_map", field.Attribute }, $"{fieldName} under {zone}");
            request.ExpressionAttributeValues.Values.Single().S.Should().Be(PutText(field, value), $"{fieldName} under {zone} with a {kind} value");
            return Task.CompletedTask;
        });
    }

    // Proves (DynamoDB Local): an update writes into the attribute that the Put wrote, so no second attribute appears and a read
    // of the entity sees the update.
    [Theory]
    [MemberData(nameof(FieldsZonesAndKinds))]
    public async Task NestedUpdate_ReplacesThePutAttributeInPlace(string fieldName, string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var field = FieldNamed(fieldName);
            var first = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var value = ProcessTimeZone.ClockValue(kind);
            var host = new DateTimeNestedHost { Pk = "upd" };
            field.Assign(host.Inner, first);
            await _table.DateTimeNestedHosts.Put(host).PutAsync().ConfigureAwait(false);
            await _table.DateTimeNestedHosts.Update("upd").Set(field.Set(value)).UpdateAsync().ConfigureAwait(false);

            var stored = (await DynamoDb.GetItemAsync(TableName, Key("upd")).ConfigureAwait(false)).Item["inner_map"].M;
            stored.Keys.Should().NotContain(new[] { "atUtc", "atUtcNullable", "atUtcDate", "atLocal", "atNone" }, "no second attribute is written");
            stored[field.Attribute].S.Should().Be(PutText(field, value), $"{fieldName} under {zone} with a {kind} value");

            var read = await _table.DateTimeNestedHosts.Get("upd").GetItemAsync().ConfigureAwait(false);
            read.Should().NotBeNull();
            var expected = DateTimeNestedInner.FromDynamoDb<DateTimeNestedInner>(stored);
            read!.Inner.Should().BeEquivalentTo(expected);
        });
    }

    // Proves (DynamoDB Local): a filter and a put condition on the nested path find the item that a Put wrote, with a value of any kind.
    [Theory]
    [MemberData(nameof(FieldsZonesAndKinds))]
    public async Task NestedCondition_FindsTheItemThatAPutWrote(string fieldName, string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            var field = FieldNamed(fieldName);
            var value = ProcessTimeZone.ClockValue(kind);
            var host = new DateTimeNestedHost { Pk = "cond" };
            field.Assign(host.Inner, value);
            await _table.DateTimeNestedHosts.Put(host).PutAsync().ConfigureAwait(false);
            var found = await _table.DateTimeNestedHosts.Query(x => x.Pk == "cond").WithFilter(field.Equal(value)).ToListAsync().ConfigureAwait(false);
            found.Should().HaveCount(1, $"{fieldName} filter under {zone} with a {kind} value");
            host.HostName = "again";
            await _table.DateTimeNestedHosts.Put(host).Where(field.Equal(value)).PutAsync().ConfigureAwait(false);
        });
    }

    // Proves: a second-level nested path, a plain string and a counter use their attribute names (inner_map.deep_map.seen_at,
    // inner_map.display_name, inner_map.hit_count) in SET, ADD and arithmetic.
    [Fact]
    public async Task NestedUpdate_ResolvesEveryLevelAndEveryOperation()
    {
        var local = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Local);
        var host = new DateTimeNestedHost { Pk = "deep" };
        host.Inner.HitCount = 5;
        await _table.DateTimeNestedHosts.Put(host).PutAsync();
        await _table.DateTimeNestedHosts.Update("deep").Set(x => new DateTimeNestedHostUpdateModel
        {
            Inner = new DateTimeNestedInnerUpdateModel
            {
                DisplayName = "renamed",
                City = "Seattle",
                HitCount = x.Inner.HitCount + 2,
                Deep = new DateTimeNestedDeepUpdateModel { SeenAt = local }
            }
        }).UpdateAsync();
        await _table.DateTimeNestedHosts.Update("deep").Set(x => x.Inner.HitCount.Add(10)).UpdateAsync();

        var stored = (await DynamoDb.GetItemAsync(TableName, Key("deep"))).Item["inner_map"].M;
        stored["display_name"].S.Should().Be("renamed");
        stored["city"].S.Should().Be("Seattle");
        stored["hit_count"].N.Should().Be("17");
        stored["deep_map"].M["seen_at"].S.Should().Be(local.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        stored.Keys.Should().NotContain(new[] { "displayName", "hitCount", "deep" });
    }

    // Proves: the generated metadata of the host reaches the nested metadata, so the translators need no reflection.
    [Fact]
    public void GeneratedMetadata_ReachesTheNestedProperties()
    {
        var inner = DateTimeNestedHost.GetEntityMetadata().Properties.Single(p => p.PropertyName == "Inner");
        inner.NestedMetadata.Should().NotBeNull();
        var nested = inner.NestedMetadata!().Properties.ToDictionary(p => p.PropertyName);
        nested["AtUtc"].AttributeName.Should().Be("at_utc");
        nested["AtUtc"].DateTimeKind.Should().Be(DateTimeKind.Utc);
        nested["AtUtcDate"].Format.Should().Be("yyyy-MM-dd");
        nested["Deep"].NestedMetadata!().Properties.Single().AttributeName.Should().Be("seen_at");
    }

    // Proves (DynamoDB Local): a filter and a put condition on a nested path with a DateTime? value find the item that a Put wrote,
    // with a value of any kind (the lifted comparison of a DateTime property with a DateTime? value).
    [Theory]
    [MemberData(nameof(ProcessTimeZone.ZonesAndKinds), MemberType = typeof(ProcessTimeZone))]
    public async Task NestedConditionWithNullableValue_FindsTheItemThatAPutWrote(string zone, DateTimeKind kind)
    {
        await ProcessTimeZone.RunAsync(zone, async () =>
        {
            DateTime? maybe = ProcessTimeZone.ClockValue(kind);
            var host = new DateTimeNestedHost { Pk = "nullable" };
            host.Inner.AtUtc = maybe.Value;
            host.Inner.AtUtcDate = maybe.Value;
            await _table.DateTimeNestedHosts.Put(host).PutAsync().ConfigureAwait(false);
            (await _table.DateTimeNestedHosts.Query(x => x.Pk == "nullable").WithFilter(x => x.Inner.AtUtc == maybe).ToListAsync().ConfigureAwait(false))
                .Should().HaveCount(1, $"filter on a kind under {zone} with a {kind} value");
            (await _table.DateTimeNestedHosts.Query(x => x.Pk == "nullable").WithFilter(x => x.Inner.AtUtcDate == maybe).ToListAsync().ConfigureAwait(false))
                .Should().HaveCount(1, $"filter on a format under {zone} with a {kind} value");
            host.HostName = "again";
            await _table.DateTimeNestedHosts.Put(host).Where(x => x.Inner.AtUtc == maybe).PutAsync().ConfigureAwait(false);
        });
    }
}
