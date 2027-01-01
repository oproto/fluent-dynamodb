using System.Globalization;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// End-to-end proof of GitHub issue #248: a <c>Dictionary&lt;string, T&gt;</c> property is a DynamoDB map for number,
/// bool, Guid, date and time, enum, <c>byte[]</c> and <c>AttributeValue</c> values, a <c>List&lt;enum&gt;</c> is a list of
/// names, and an enum with <c>Format = "D"</c> is stored as its number and read back (also as a sort key). The stored
/// shapes are asserted on the raw item. Runs against DynamoDB Local.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "MapsAndEnums")]
public class MapAndEnumIntegrationTests : IntegrationTestBase
{
    private static readonly Guid SampleGuid = Guid.Parse("3f2504e0-4f89-41d3-9a0c-0305e82c3301");
    private static readonly DateTime SampleDateTime = new(2024, 12, 25, 14, 30, 45, 123, DateTimeKind.Utc);
    private static readonly DateTimeOffset SampleOffset = new(2024, 12, 25, 14, 30, 45, TimeSpan.FromHours(2));
    private readonly string _keyTableName;
    private MapAndEnumE2eTable _table = null!;
    private MapAndEnumKeyE2eTable _keyTable = null!;
    public MapAndEnumIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
        _keyTableName = TableName + "_k";
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await MapAndEnumE2eTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        await MapAndEnumKeyE2eTable.CreateTableAsync(DynamoDb, _keyTableName, new TableCreationOptions { WaitForActive = true });
        _table = new MapAndEnumE2eTable(DynamoDb, TableName, options: null);
        _keyTable = new MapAndEnumKeyE2eTable(DynamoDb, _keyTableName, options: null);
    }
    public override async Task DisposeAsync()
    {
        foreach (var name in new[] { TableName, _keyTableName })
        {
            try { await DynamoDb.DeleteTableAsync(name); }
            catch (ResourceNotFoundException) { }
        }
        await base.DisposeAsync();
    }
    private static MapAndEnumE2eItem Sample(string pk) => new()
    {
        Pk = pk,
        IntMap = new() { ["a"] = -7, ["b"] = int.MaxValue },
        LongMap = new() { ["a"] = long.MinValue },
        DecimalMap = new() { ["price"] = 1234.5m, ["tax"] = 0.075m },
        DoubleMap = new() { ["ratio"] = 2.5 },
        BoolMap = new() { ["on"] = true, ["off"] = false },
        GuidMap = new() { ["id"] = SampleGuid },
        DateTimeMap = new() { ["at"] = SampleDateTime },
        OffsetMap = new() { ["at"] = SampleOffset },
        ShadeMap = new() { ["x"] = MapShade.Blue },
        BytesMap = new() { ["raw"] = new byte[] { 0, 1, 255 } },
        RawMap = new() { ["s"] = new AttributeValue { S = "text" }, ["n"] = new AttributeValue { N = "42" } },
        OptionalMap = null,
        Shades = new() { MapShade.Blue, MapShade.Red },
        ShadeNumber = MapShade.Green,
        ShadeOptional = null,
    };
    private async Task<Dictionary<string, AttributeValue>> RawAsync(string pk) =>
        (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } })).Item;
    [Fact]
    public async Task EveryMapShape_IsStoredAsAMapOfTheDynamoDbType_AndReadsBack()
    {
        await _table.MapAndEnumE2eItems.Put(Sample("all")).PutAsync();

        var raw = await RawAsync("all");
        raw["m_int"].M["a"].N.Should().Be("-7");
        raw["m_long"].M["a"].N.Should().Be("-9223372036854775808");
        raw["m_decimal"].M["price"].N.Should().Be("1234.5");
        raw["m_double"].M["ratio"].N.Should().Be("2.5");
        raw["m_bool"].M["on"].BOOL.Should().BeTrue();
        raw["m_bool"].M["off"].BOOL.Should().BeFalse();
        raw["m_guid"].M["id"].S.Should().Be(SampleGuid.ToString());
        raw["m_datetime"].M["at"].S.Should().NotBeNullOrEmpty();
        raw["m_dto"].M["at"].S.Should().Be("2024-12-25T14:30:45.0000000+02:00");
        raw["m_shade"].M["x"].S.Should().Be("Blue");
        raw["m_bytes"].M["raw"].B.ToArray().Should().Equal(0, 1, 255);
        raw["m_raw"].M["s"].S.Should().Be("text");
        raw["m_raw"].M["n"].N.Should().Be("42");
        raw.Should().NotContainKey("m_opt");

        var read = (await _table.MapAndEnumE2eItems.Get("all").GetItemAsync())!;
        read.IntMap.Should().BeEquivalentTo(new Dictionary<string, int> { ["a"] = -7, ["b"] = int.MaxValue });
        read.LongMap["a"].Should().Be(long.MinValue);
        read.DecimalMap.Should().BeEquivalentTo(new Dictionary<string, decimal> { ["price"] = 1234.5m, ["tax"] = 0.075m });
        read.DoubleMap["ratio"].Should().Be(2.5);
        read.BoolMap.Should().BeEquivalentTo(new Dictionary<string, bool> { ["on"] = true, ["off"] = false });
        read.GuidMap["id"].Should().Be(SampleGuid);
        read.DateTimeMap["at"].Should().Be(SampleDateTime);
        read.OffsetMap["at"].Should().Be(SampleOffset);
        read.ShadeMap["x"].Should().Be(MapShade.Blue);
        read.BytesMap["raw"].Should().Equal(0, 1, 255);
        read.RawMap["s"].S.Should().Be("text");
        read.RawMap["n"].N.Should().Be("42");
        read.OptionalMap.Should().BeNull();
    }

    [Fact]
    public async Task Decimals_AreInvariant_UnderAGermanCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            await _table.MapAndEnumE2eItems.Put(Sample("de")).PutAsync();
            (await RawAsync("de"))["m_decimal"].M["price"].N.Should().Be("1234.5");
            var read = (await _table.MapAndEnumE2eItems.Get("de").GetItemAsync())!;
            read.DecimalMap["price"].Should().Be(1234.5m);
            read.DoubleMap["ratio"].Should().Be(2.5);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public async Task EmptyMaps_AreStoredAsAnEmptyMap_AndNullMapsAreNotStored()
    {
        var item = Sample("empty");
        item.IntMap = new();
        item.OptionalMap = null;
        await _table.MapAndEnumE2eItems.Put(item).PutAsync();

        var raw = await RawAsync("empty");
        // Issue #471: an empty map is stored as M {}, a null map drops the attribute
        raw["m_int"].M.Should().NotBeNull().And.BeEmpty();
        raw.Should().NotContainKey("m_opt");
        var read = (await _table.MapAndEnumE2eItems.Get("empty").GetItemAsync())!;
        read.IntMap.Should().BeEmpty();
        read.OptionalMap.Should().BeNull();
    }

    [Fact]
    public async Task ListOfEnums_IsAListOfNames()
    {
        await _table.MapAndEnumE2eItems.Put(Sample("list")).PutAsync();

        (await RawAsync("list"))["shades"].L.Select(v => v.S).Should().Equal("Blue", "Red");
        (await _table.MapAndEnumE2eItems.Get("list").GetItemAsync())!.Shades.Should().Equal(MapShade.Blue, MapShade.Red);
    }

    [Fact]
    public async Task EnumWithFormatD_IsStoredAsItsNumber_AndReadBack()
    {
        var item = Sample("fmt");
        item.ShadeOptional = MapShade.Blue;
        await _table.MapAndEnumE2eItems.Put(item).PutAsync();

        var raw = await RawAsync("fmt");
        raw["shade_d"].S.Should().Be("2");
        raw["shade_opt"].S.Should().Be("3");
        var read = (await _table.MapAndEnumE2eItems.Get("fmt").GetItemAsync())!;
        read.ShadeNumber.Should().Be(MapShade.Green);
        read.ShadeOptional.Should().Be(MapShade.Blue);
    }

    [Fact]
    public async Task NullableEnumWithFormat_NullIsNotStored_AndReadsAsNull()
    {
        await _table.MapAndEnumE2eItems.Put(Sample("fmtnull")).PutAsync();

        (await RawAsync("fmtnull")).Should().NotContainKey("shade_opt");
        (await _table.MapAndEnumE2eItems.Get("fmtnull").GetItemAsync())!.ShadeOptional.Should().BeNull();
    }

    [Fact]
    public async Task EnumSortKeyWithFormatD_IsStoredAsItsNumber_AndReadBack()
    {
        foreach (var shade in new[] { MapShade.Blue, MapShade.Red, MapShade.Green })
        {
            await _keyTable.MapAndEnumKeyE2eItems.Put(new MapAndEnumKeyE2eItem { Pk = "k", Shade = shade, Note = shade.ToString() }).PutAsync();
        }

        var raw = (await DynamoDb.GetItemAsync(_keyTableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "k" },
            ["sk"] = new() { S = "3" },
        })).Item;
        raw["note"].S.Should().Be("Blue");
        var items = await _keyTable.MapAndEnumKeyE2eItems.Query(x => x.Pk == "k").ToListAsync();
        items.Select(i => i.Shade).Should().Equal(MapShade.Red, MapShade.Green, MapShade.Blue);
    }
}
