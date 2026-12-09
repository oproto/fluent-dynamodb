using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// GitHub issue #385 against DynamoDB Local: an update that assigns a whole <c>Dictionary&lt;string, T&gt;</c> stores a map
/// with the same shape and value text as a Put, so the entity mapper reads it back. Before, the update stored an <c>L</c>
/// of the strings <c>[key, value.ToString()]</c>, which the mapper read as an empty dictionary. The zone is set in process
/// through <c>TZ</c> (Unix) because the declared kind converts a value of another kind.
/// </summary>
[Collection("DynamoDB Local TimeZone")]
[Trait("Category", "Integration")]
[Trait("Feature", "MapUpdate")]
[Trait("Category", "TimeZone")]
public class MapUpdateIntegrationTests : IntegrationTestBase
{
    private readonly string _kindTableName;
    private readonly string _formatTableName;
    private MapUpdateE2eTable _table = null!;
    private MapUpdateKindE2eTable _kindTable = null!;
    private MapUpdateFormatE2eTable _formatTable = null!;

    public MapUpdateIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
        _kindTableName = TableName + "_k";
        _formatTableName = TableName + "_f";
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        var options = new TableCreationOptions { WaitForActive = true };
        await MapUpdateE2eTable.CreateTableAsync(DynamoDb, TableName, options);
        await MapUpdateKindE2eTable.CreateTableAsync(DynamoDb, _kindTableName, options);
        await MapUpdateFormatE2eTable.CreateTableAsync(DynamoDb, _formatTableName, options);
        _table = new MapUpdateE2eTable(DynamoDb, TableName, options: null);
        _kindTable = new MapUpdateKindE2eTable(DynamoDb, _kindTableName, options: null);
        _formatTable = new MapUpdateFormatE2eTable(DynamoDb, _formatTableName, options: null);
    }

    public override async Task DisposeAsync()
    {
        foreach (var name in new[] { TableName, _kindTableName, _formatTableName })
        {
            try { await DynamoDb.DeleteTableAsync(name); }
            catch (ResourceNotFoundException) { }
        }
        await base.DisposeAsync();
    }

    public static IEnumerable<object[]> Zones() =>
        new[] { "UTC", "America/Chicago", "Asia/Tokyo" }.Select(zone => new object[] { zone });

    private async Task<Dictionary<string, AttributeValue>> RawAsync(string tableName, string pk) =>
        (await DynamoDb.GetItemAsync(tableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } })).Item;

    private static async Task WithTimeZone(string zone, Func<Task> action)
    {
        var original = Environment.GetEnvironmentVariable("TZ");
        try
        {
            if (!OperatingSystem.IsWindows())
            {
                Environment.SetEnvironmentVariable("TZ", zone);
                TimeZoneInfo.ClearCachedData();
            }
            await action();
        }
        finally
        {
            if (!OperatingSystem.IsWindows())
            {
                Environment.SetEnvironmentVariable("TZ", original);
                TimeZoneInfo.ClearCachedData();
            }
        }
    }

    /// <summary>The attribute of an item that an update wrote has the shape and the text of the attribute that a Put wrote.</summary>
    private static void AssertSameAttributes(
        Dictionary<string, AttributeValue> put, Dictionary<string, AttributeValue> updated, string zone, params string[] attributes)
    {
        foreach (var attribute in attributes)
        {
            updated[attribute].IsMSet.Should().Be(put[attribute].IsMSet, $"{attribute} must keep the shape that a Put writes ({zone})");
            updated[attribute].IsLSet.Should().Be(put[attribute].IsLSet, attribute);
            if (put[attribute].IsMSet)
            {
                updated[attribute].M.Keys.Should().BeEquivalentTo(put[attribute].M.Keys, attribute);
                foreach (var key in put[attribute].M.Keys)
                {
                    var expected = put[attribute].M[key];
                    var actual = updated[attribute].M[key];
                    actual.S.Should().Be(expected.S, $"{attribute}[{key}] ({zone})");
                    actual.N.Should().Be(expected.N, $"{attribute}[{key}] ({zone})");
                }
            }
            else
            {
                updated[attribute].L.Select(a => a.S).Should().Equal(put[attribute].L.Select(a => a.S), attribute);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Zones))]
    public async Task WholeDictionaryUpdate_StoresWhatAPutStores_AndReadsBack(string zone)
    {
        await WithTimeZone(zone, async () =>
        {
            var local = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Local);
            var utc = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc);
            var names = new Dictionary<string, string> { ["k"] = "s" };
            var counts = new Dictionary<string, int> { ["a"] = 1, ["b"] = -20 };
            var slots = new List<DateTime> { utc, local };

            await _table.MapUpdateE2eItems.Put(new MapUpdateE2eItem { Pk = "put", Names = names, Counts = counts, SlotsUtc = slots }).PutAsync();
            await _table.MapUpdateE2eItems.Put(new MapUpdateE2eItem { Pk = "update" }).PutAsync();
            await _table.MapUpdateE2eItems.Update("update")
                .Set(x => new MapUpdateE2eItemUpdateModel { Names = names, Counts = counts, SlotsUtc = slots })
                .UpdateAsync();

            AssertSameAttributes(await RawAsync(TableName, "put"), await RawAsync(TableName, "update"), zone, "names", "counts", "slots_utc");
            var read = (await _table.MapUpdateE2eItems.Get("update").GetItemAsync())!;
            read.Names.Should().BeEquivalentTo(names);
            read.Counts.Should().BeEquivalentTo(counts);
            read.SlotsUtc.Select(d => d.Ticks).Should().Equal(utc.Ticks, local.ToUniversalTime().Ticks);
            read.SlotsUtc.Should().OnlyContain(d => d.Kind == DateTimeKind.Utc);
        });
    }

    [Theory]
    [MemberData(nameof(Zones))]
    public async Task WholeDictionaryUpdate_OfDates_AppliesTheDeclaredKind(string zone)
    {
        await WithTimeZone(zone, async () =>
        {
            var local = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Local);
            var utc = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc);
            var moments = new Dictionary<string, DateTime> { ["utc"] = utc, ["local"] = local };

            await _kindTable.MapUpdateKindE2eItems.Put(new MapUpdateKindE2eItem { Pk = "put", Moments = moments, MomentsUtc = moments }).PutAsync();
            await _kindTable.MapUpdateKindE2eItems.Put(new MapUpdateKindE2eItem { Pk = "update" }).PutAsync();
            await _kindTable.MapUpdateKindE2eItems.Update("update")
                .Set(x => new MapUpdateKindE2eItemUpdateModel { Moments = moments, MomentsUtc = moments })
                .UpdateAsync();

            AssertSameAttributes(await RawAsync(_kindTableName, "put"), await RawAsync(_kindTableName, "update"), zone, "moments", "moments_utc");
            var read = (await _kindTable.MapUpdateKindE2eItems.Get("update").GetItemAsync())!;
            read.MomentsUtc["utc"].Should().Be(utc);
            read.MomentsUtc["local"].Should().Be(local.ToUniversalTime());
            read.MomentsUtc["local"].Kind.Should().Be(DateTimeKind.Utc);
        });
    }

    [Theory]
    [MemberData(nameof(Zones))]
    public async Task WholeDictionaryUpdate_OfDates_AppliesTheDeclaredLocalKindAndFormat(string zone)
    {
        await WithTimeZone(zone, async () =>
        {
            var local = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Local);
            var utc = new DateTime(2025, 3, 4, 9, 30, 0, 123, DateTimeKind.Utc);
            var moments = new Dictionary<string, DateTime> { ["utc"] = utc, ["local"] = local };

            await _formatTable.MapUpdateFormatE2eItems.Put(new MapUpdateFormatE2eItem { Pk = "put", MomentsLocal = moments, MomentsFormat = moments }).PutAsync();
            await _formatTable.MapUpdateFormatE2eItems.Put(new MapUpdateFormatE2eItem { Pk = "update" }).PutAsync();
            await _formatTable.MapUpdateFormatE2eItems.Update("update")
                .Set(x => new MapUpdateFormatE2eItemUpdateModel { MomentsLocal = moments, MomentsFormat = moments })
                .UpdateAsync();

            AssertSameAttributes(await RawAsync(_formatTableName, "put"), await RawAsync(_formatTableName, "update"), zone, "moments_local", "moments_fmt");
            var read = (await _formatTable.MapUpdateFormatE2eItems.Get("update").GetItemAsync())!;
            read.MomentsLocal["utc"].ToUniversalTime().Should().Be(utc);
            read.MomentsLocal["utc"].Kind.Should().Be(DateTimeKind.Local);
            read.MomentsFormat["local"].Should().Be(new DateTime(local.ToUniversalTime().Ticks - local.ToUniversalTime().Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc));
        });
    }

    [Fact]
    public async Task WholeDictionaryUpdate_ReplacesAnOldListOfStrings()
    {
        // The item that the old update wrote: an L of "[key, value]" strings
        await DynamoDb.PutItemAsync(TableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "old" },
            ["names"] = new() { L = new List<AttributeValue> { new() { S = "[k, s]" } } },
        });
        (await _table.MapUpdateE2eItems.Get("old").GetItemAsync())!.Names.Should().BeEmpty("the mapper never read the L as a dictionary");

        var names = new Dictionary<string, string> { ["k"] = "s" };
        await _table.MapUpdateE2eItems.Update("old").Set(x => new MapUpdateE2eItemUpdateModel { Names = names }).UpdateAsync();

        (await RawAsync(TableName, "old"))["names"].M["k"].S.Should().Be("s");
        (await _table.MapUpdateE2eItems.Get("old").GetItemAsync())!.Names.Should().BeEquivalentTo(new Dictionary<string, string> { ["k"] = "s" });
    }
}
