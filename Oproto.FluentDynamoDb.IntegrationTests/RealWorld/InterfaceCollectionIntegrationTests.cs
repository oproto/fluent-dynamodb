using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// End-to-end proof of GitHub issue #339: <c>IList&lt;T&gt;</c>, <c>ICollection&lt;T&gt;</c>, <c>IEnumerable&lt;T&gt;</c>,
/// <c>IReadOnlyList&lt;T&gt;</c>, <c>IReadOnlyCollection&lt;T&gt;</c>, <c>ISet&lt;T&gt;</c> and <c>IReadOnlySet&lt;T&gt;</c>
/// properties are stored as DynamoDB lists and sets and read back. Runs against DynamoDB Local.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "InterfaceCollections")]
public class InterfaceCollectionIntegrationTests : IntegrationTestBase
{
    private InterfaceCollectionE2eTable _table = null!;
    public InterfaceCollectionIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await InterfaceCollectionE2eTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        _table = new InterfaceCollectionE2eTable(DynamoDb, TableName, options: null);
    }
    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    private async Task<Dictionary<string, AttributeValue>> RawItemAsync(string pk) =>
        (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } })).Item;
    private static InterfaceCollectionE2eItem Sample(string pk) => new()
    {
        Pk = pk,
        IList = new List<string> { "b", "a", "b" },
        ICollection = new List<int> { 3, 1, 2 },
        IEnumerable = new List<Guid> { Guid.Parse("11111111-2222-3333-4444-555555555555") },
        IReadOnlyList = new List<DateTime> { new(2024, 12, 25, 14, 30, 45, DateTimeKind.Utc) },
        IReadOnlyCollection = new List<InterfaceCollectionColor> { InterfaceCollectionColor.Green, InterfaceCollectionColor.Red },
        ISet = new HashSet<string> { "x", "y" },
        ISetNumbers = new HashSet<int> { 5, 6 },
        IReadOnlySet = new HashSet<decimal> { 1.5m, 2.25m },
        IReadOnlySetBytes = new HashSet<byte[]> { new byte[] { 1, 2 } },
        Addresses = new List<InterfaceCollectionAddress> { new() { Street = "Main" }, new() { Street = "Side" } },
    };
    [Fact]
    public async Task EveryInterfaceCollection_IsStoredAsAListOrSet_AndReadBack()
    {
        await _table.InterfaceCollectionE2eItems.Put(Sample("all")).PutAsync();
        var raw = await RawItemAsync("all");
        raw["ilist"].L.Select(v => v.S).Should().Equal("b", "a", "b");
        raw["icollection"].L.Select(v => v.N).Should().Equal("3", "1", "2");
        raw["ienumerable"].L.Should().ContainSingle().Which.S.Should().Be("11111111-2222-3333-4444-555555555555");
        raw["ireadonlylist"].L.Should().ContainSingle();
        raw["ireadonlycollection"].L.Select(v => v.S).Should().Equal("Green", "Red");
        raw["iset"].SS.Should().BeEquivalentTo(new[] { "x", "y" });
        raw["isetnum"].NS.Should().BeEquivalentTo(new[] { "5", "6" });
        raw["ireadonlyset"].NS.Should().BeEquivalentTo(new[] { "1.5", "2.25" });
        raw["ireadonlysetbytes"].BS.Should().ContainSingle();
        raw["addresses"].L.Select(v => v.M["street"].S).Should().Equal("Main", "Side");
        var read = await _table.InterfaceCollectionE2eItems.Get("all").GetItemAsync();
        read!.IList.Should().Equal("b", "a", "b");
        read.ICollection.Should().Equal(3, 1, 2);
        read.IEnumerable.Should().Equal(Guid.Parse("11111111-2222-3333-4444-555555555555"));
        read.IReadOnlyList.Should().Equal(new DateTime(2024, 12, 25, 14, 30, 45, DateTimeKind.Utc));
        read.IReadOnlyCollection.Should().Equal(InterfaceCollectionColor.Green, InterfaceCollectionColor.Red);
        read.ISet.Should().BeEquivalentTo(new[] { "x", "y" });
        read.ISetNumbers.Should().BeEquivalentTo(new[] { 5, 6 });
        read.IReadOnlySet.Should().BeEquivalentTo(new[] { 1.5m, 2.25m });
        read.IReadOnlySetBytes.Should().ContainSingle().Which.Should().Equal(1, 2);
        read.Addresses!.Select(a => a.Street).Should().Equal("Main", "Side");
    }
    [Fact]
    public async Task NullCollections_AreNotStored_AndReadBackAsNull()
    {
        await _table.InterfaceCollectionE2eItems.Put(new InterfaceCollectionE2eItem { Pk = "nul" }).PutAsync();
        var raw = await RawItemAsync("nul");
        raw.Keys.Should().BeEquivalentTo(new[] { "pk" });
        var read = await _table.InterfaceCollectionE2eItems.Get("nul").GetItemAsync();
        read!.IList.Should().BeNull();
        read.ISet.Should().BeNull();
        read.Addresses.Should().BeNull();
    }
    [Fact]
    public async Task UpdateModel_AssignsAWholeInterfaceCollection()
    {
        await _table.InterfaceCollectionE2eItems.Put(Sample("upd")).PutAsync();
        await _table.InterfaceCollectionE2eItems.Update("upd")
            .Set(x => new InterfaceCollectionE2eItemUpdateModel { IList = new List<string> { "z" }, ISetNumbers = new HashSet<int> { 9 } })
            .UpdateAsync();
        var raw = await RawItemAsync("upd");
        raw["ilist"].L.Should().ContainSingle().Which.S.Should().Be("z");
        raw["isetnum"].NS.Should().Equal("9");
    }
    [Fact]
    public async Task Projection_ReadsInterfaceCollections()
    {
        await _table.InterfaceCollectionE2eItems.Put(Sample("proj")).PutAsync();
        var views = await _table.InterfaceCollectionE2eItems.Query(x => x.Pk == "proj").ToListAsync<InterfaceCollectionE2eItem, InterfaceCollectionE2eView>();
        var view = views.Should().ContainSingle().Subject;
        view.IList.Should().Equal("b", "a", "b");
        view.ISetNumbers.Should().BeEquivalentTo(new[] { 5, 6 });
        view.Addresses!.Select(a => a.Street).Should().Equal("Main", "Side");
    }

    /// <summary>One element of every type that a list supports, in the same order as the properties of the entity.</summary>
    private static InterfaceCollectionE2eItem WithEveryElementType(InterfaceCollectionE2eItem item)
    {
        item.ListString = new List<string> { "a", "b" };
        item.ListInt = new List<int> { 7, -1 };
        item.ListLong = new List<long> { 9000000000L };
        item.ListDecimal = new List<decimal> { 1.25m };
        item.ListDouble = new List<double> { 2.5 };
        item.ListFloat = new List<float> { 3.5f };
        item.ListBool = new List<bool> { true, false };
        item.ListShort = new List<short> { -7 };
        item.ListByte = new List<byte> { 200 };
        item.ListSByte = new List<sbyte> { -5 };
        item.ListUShort = new List<ushort> { 65000 };
        item.ListUInt = new List<uint> { 4000000000u };
        item.ListULong = new List<ulong> { 18000000000000000000ul };
        item.ListChar = new List<char> { 'x' };
        item.ListTimeSpan = new List<TimeSpan> { TimeSpan.FromTicks(54001234567L) };
        item.ListUlid = new List<Ulid> { Ulid.Parse("01ARZ3NDEKTSV4RRFFQ69G5FAV") };
        item.ListGuid = new List<Guid> { Guid.Parse("11111111-2222-3333-4444-555555555555") };
        item.ListDateTime = new List<DateTime> { new(2024, 12, 25, 14, 30, 45, DateTimeKind.Utc) };
        item.ListDateTimeOffset = new List<DateTimeOffset> { new(2024, 12, 25, 14, 30, 45, TimeSpan.Zero) };
        item.ListDateOnly = new List<DateOnly> { new(2024, 12, 25) };
        item.ListTimeOnly = new List<TimeOnly> { new(14, 30, 45) };
        item.ListBytes = new List<byte[]> { new byte[] { 1, 2, 3 } };
        item.ListEnum = new List<InterfaceCollectionColor> { InterfaceCollectionColor.Green };
        item.SetString = new HashSet<string> { "a", "b" };
        item.SetInt = new HashSet<int> { 7, -1 };
        item.SetLong = new HashSet<long> { 9000000000L };
        item.SetDecimal = new HashSet<decimal> { 1.25m };
        item.SetDouble = new HashSet<double> { 2.5 };
        item.SetFloat = new HashSet<float> { 3.5f };
        item.SetBytes = new HashSet<byte[]> { new byte[] { 1, 2, 3 } };
        return item;
    }

    [Fact]
    public async Task EveryListAndSetElementType_IsStoredAsTheNativeType_AndReadBack()
    {
        await _table.InterfaceCollectionE2eItems.Put(WithEveryElementType(new InterfaceCollectionE2eItem { Pk = "types" })).PutAsync();
        var raw = await RawItemAsync("types");
        foreach (var name in new[] { "int", "long", "decimal", "double", "float", "short", "byte", "sbyte", "ushort", "uint", "ulong", "timespan" })
        {
            raw[$"l_{name}"].L.Should().OnlyContain(v => v.N != null, $"a list of {name} holds numbers");
        }
        foreach (var name in new[] { "string", "char", "ulid", "guid", "datetime", "datetimeoffset", "dateonly", "timeonly", "enum" })
        {
            raw[$"l_{name}"].L.Should().OnlyContain(v => v.S != null, $"a list of {name} holds text");
        }
        raw["l_bool"].L.Select(v => v.BOOL).Should().Equal(true, false);
        raw["l_bytes"].L.Should().ContainSingle().Which.B.Should().NotBeNull();
        raw["l_sbyte"].L.Should().ContainSingle().Which.N.Should().Be("-5");
        raw["l_ulong"].L.Should().ContainSingle().Which.N.Should().Be("18000000000000000000");
        raw["l_timespan"].L.Should().ContainSingle().Which.N.Should().Be("54001234567");
        raw["l_char"].L.Should().ContainSingle().Which.S.Should().Be("x");
        raw["l_ulid"].L.Should().ContainSingle().Which.S.Should().Be("01ARZ3NDEKTSV4RRFFQ69G5FAV");
        foreach (var name in new[] { "int", "long", "decimal", "double", "float" })
        {
            raw[$"s_{name}"].NS.Should().NotBeEmpty($"a set of {name} is a number set");
        }
        raw["s_string"].SS.Should().BeEquivalentTo(new[] { "a", "b" });
        raw["s_bytes"].BS.Should().ContainSingle();
        var read = (await _table.InterfaceCollectionE2eItems.Get("types").GetItemAsync())!;
        read.ListString.Should().Equal("a", "b");
        read.ListInt.Should().Equal(7, -1);
        read.ListLong.Should().Equal(9000000000L);
        read.ListDecimal.Should().Equal(1.25m);
        read.ListDouble.Should().Equal(2.5);
        read.ListFloat.Should().Equal(3.5f);
        read.ListBool.Should().Equal(true, false);
        read.ListShort.Should().Equal((short)-7);
        read.ListByte.Should().Equal((byte)200);
        read.ListSByte.Should().Equal((sbyte)-5);
        read.ListUShort.Should().Equal((ushort)65000);
        read.ListUInt.Should().Equal(4000000000u);
        read.ListULong.Should().Equal(18000000000000000000ul);
        read.ListChar.Should().Equal('x');
        read.ListTimeSpan.Should().Equal(TimeSpan.FromTicks(54001234567L));
        read.ListUlid.Should().Equal(Ulid.Parse("01ARZ3NDEKTSV4RRFFQ69G5FAV"));
        read.ListGuid.Should().Equal(Guid.Parse("11111111-2222-3333-4444-555555555555"));
        read.ListDateTime.Should().Equal(new DateTime(2024, 12, 25, 14, 30, 45, DateTimeKind.Utc));
        read.ListDateTimeOffset.Should().Equal(new DateTimeOffset(2024, 12, 25, 14, 30, 45, TimeSpan.Zero));
        read.ListDateOnly.Should().Equal(new DateOnly(2024, 12, 25));
        read.ListTimeOnly.Should().Equal(new TimeOnly(14, 30, 45));
        read.ListBytes.Should().ContainSingle().Which.Should().Equal(1, 2, 3);
        read.ListEnum.Should().Equal(InterfaceCollectionColor.Green);
        read.SetString.Should().BeEquivalentTo(new[] { "a", "b" });
        read.SetInt.Should().BeEquivalentTo(new[] { 7, -1 });
        read.SetLong.Should().BeEquivalentTo(new[] { 9000000000L });
        read.SetDecimal.Should().BeEquivalentTo(new[] { 1.25m });
        read.SetDouble.Should().BeEquivalentTo(new[] { 2.5 });
        read.SetFloat.Should().BeEquivalentTo(new[] { 3.5f });
        read.SetBytes.Should().ContainSingle().Which.Should().Equal(1, 2, 3);
    }

    /// <summary>A sequence that can be enumerated once, like a stream or a data reader.</summary>
    private static IEnumerable<T> OneShot<T>(params T[] items)
    {
        var used = false;
        IEnumerable<T> Generate()
        {
            if (used)
            {
                yield break;
            }
            used = true;
            foreach (var item in items)
            {
                yield return item;
            }
        }
        return Generate();
    }

    [Fact]
    public async Task IEnumerable_ThatCanBeEnumeratedOnce_IsStoredWithAllItsElements()
    {
        var item = new InterfaceCollectionE2eItem
        {
            Pk = "once",
            OnceNames = OneShot("a", "b"),
            OnceAddresses = OneShot(new InterfaceCollectionAddress { Street = "Main" }, new InterfaceCollectionAddress { Street = "Side" }),
        };
        await _table.InterfaceCollectionE2eItems.Put(item).PutAsync();
        var raw = await RawItemAsync("once");
        raw["once"].L.Select(v => v.S).Should().Equal("a", "b");
        raw["once_maps"].L.Select(v => v.M["street"].S).Should().Equal("Main", "Side");
        var read = (await _table.InterfaceCollectionE2eItems.Get("once").GetItemAsync())!;
        read.OnceNames.Should().Equal("a", "b");
        read.OnceAddresses!.Select(a => a.Street).Should().Equal("Main", "Side");
    }
}
