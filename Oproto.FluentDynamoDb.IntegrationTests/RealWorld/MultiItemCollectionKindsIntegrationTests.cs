using System.Collections;
using System.Reflection;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.SystemTextJson;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// End-to-end proof of GitHub issue #477 for every collection kind: an entity with a <c>[RelatedEntity]</c> list and one
/// attribute-mapped collection property of each list, set, map and JSON blob kind is written with <c>Put</c>, read with
/// <c>ToCompositeEntityAsync</c> and compared with the read of the primary item alone (<c>Get</c>), and then written again
/// with <c>Put</c>. The stored forms are a value, an empty value, an empty <c>L: []</c> or <c>M: {}</c>, a <c>NULL</c> attribute
/// and an absent attribute. Runs against DynamoDB Local.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "MultiItemCollectionKinds")]
public class MultiItemCollectionKindsIntegrationTests : IntegrationTestBase
{
    private CollectionKindsTable _table = null!;
    public MultiItemCollectionKindsIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await CreateTableAsync<CollectionKindsVehicle>();
        _table = new CollectionKindsTable(DynamoDb, TableName, new FluentDynamoDbOptions().WithSystemTextJson());
    }
    private static CollectionKindsVehicle Full(string pk) => new()
    {
        Pk = pk,
        Sk = "VEHICLE#1",
        ListString = new List<string> { "x" },
        ListInt = new List<int> { 1, 2 },
        ListLong = new List<long> { 10000000000L, 2L },
        ListDecimal = new List<decimal> { 1.5m, 2m },
        ListDouble = new List<double> { 1.5, 2.25 },
        ListFloat = new List<float> { 1.5f, 2.25f },
        ListBool = new List<bool> { true, false },
        ListShort = new List<short> { 1, -2 },
        ListByte = new List<byte> { 1, 200 },
        ListSByte = new List<sbyte> { 1, -2 },
        ListUShort = new List<ushort> { 1, 60000 },
        ListUInt = new List<uint> { 1u, 4000000000u },
        ListULong = new List<ulong> { 1ul, 18000000000000000000ul },
        ListChar = new List<char> { 'a', 'b' },
        ListTimeSpan = new List<TimeSpan> { TimeSpan.FromSeconds(5) },
        ListUlid = new List<Ulid> { Ulid.Parse("01ARZ3NDEKTSV4RRFFQ69G5FAV") },
        ListGuid = new List<Guid> { new("11111111-1111-1111-1111-111111111111") },
        ListDateTime = new List<DateTime> { new(2024, 12, 25, 1, 2, 3, DateTimeKind.Utc) },
        ListDateTimeOffset = new List<DateTimeOffset> { new(2024, 12, 25, 1, 2, 3, TimeSpan.Zero) },
        ListDateOnly = new List<DateOnly> { new(2024, 12, 25) },
        ListTimeOnly = new List<TimeOnly> { new(1, 2, 3) },
        ListBytes = new List<byte[]> { new byte[] { 1, 2 } },
        ListEnum = new List<CollectionKindColor> { CollectionKindColor.Green, CollectionKindColor.Red },
        ListMaps = new List<CollectionKindsStop> { new() { City = "Oslo" }, new() { City = "Bergen" } },
        NullableListString = new List<string> { "n1" },
        NullableListInt = new List<int> { 7 },
        IList = new List<string> { "b", "a", "b" },
        ICollection = new List<int> { 3, 1, 2 },
        IEnumerable = new List<Guid> { new("11111111-2222-3333-4444-555555555555") },
        IReadOnlyList = new List<DateTime> { new(2024, 12, 25, 14, 30, 45, DateTimeKind.Utc) },
        IReadOnlyCollection = new List<CollectionKindColor> { CollectionKindColor.Green },
        IReadOnlyListMaps = new List<CollectionKindsStop> { new() { City = "Side" } },
        SetString = new HashSet<string> { "x", "y" },
        SetInt = new HashSet<int> { 1, 2 },
        SetLong = new HashSet<long> { 10000000000L, 2L },
        SetDecimal = new HashSet<decimal> { 1.5m, 2m },
        SetDouble = new HashSet<double> { 1.5, 2.25 },
        SetFloat = new HashSet<float> { 1.5f },
        SetBytes = new HashSet<byte[]> { new byte[] { 1, 2 } },
        ISet = new HashSet<string> { "p", "q" },
        IReadOnlySet = new HashSet<decimal> { 1.5m, 2.25m },
        IReadOnlySetBytes = new HashSet<byte[]> { new byte[] { 3 } },
        DictString = new Dictionary<string, string> { ["a"] = "1", ["b"] = "2" },
        DictInt = new Dictionary<string, int> { ["a"] = 1, ["b"] = 2 },
        DictDecimal = new Dictionary<string, decimal> { ["a"] = 1.5m },
        NullableDictString = new Dictionary<string, string> { ["k"] = "v" },
        JsonList = new List<CollectionKindsJsonStop> { new() { City = "Oslo" }, new() { City = "Bergen" } },
        JsonStrings = new List<string> { "x", "y" },
        JsonDict = new Dictionary<string, CollectionKindsJsonStop> { ["a"] = new() { City = "Oslo" } },
    };
    // Every list, set and map is empty, every nullable one is an empty collection (not null)
    private static CollectionKindsVehicle Empty(string pk) => new()
    {
        Pk = pk,
        Sk = "VEHICLE#1",
        NullableListString = new List<string>(),
        NullableListInt = new List<int>(),
        IList = new List<string>(),
        ICollection = new List<int>(),
        IEnumerable = new List<Guid>(),
        IReadOnlyList = new List<DateTime>(),
        IReadOnlyCollection = new List<CollectionKindColor>(),
        IReadOnlyListMaps = new List<CollectionKindsStop>(),
        ISet = new HashSet<string>(),
        IReadOnlySet = new HashSet<decimal>(),
        IReadOnlySetBytes = new HashSet<byte[]>(),
        NullableDictString = new Dictionary<string, string>(),
    };
    private async Task PutRemindersAsync(string pk)
    {
        await _table.Reminders.Put(new CollectionKindsReminder { Pk = pk, Sk = "VEHICLE#1#REMINDER#1", What = "oil" }).PutAsync();
        await _table.Reminders.Put(new CollectionKindsReminder { Pk = pk, Sk = "VEHICLE#1#REMINDER#2", What = "tires" }).PutAsync();
    }
    private async Task<CollectionKindsVehicle?> CompositeAsync(string pk) =>
        await _table.Vehicles.Query(x => x.Pk == pk && x.Sk.StartsWith("VEHICLE#1")).ToCompositeEntityAsync<CollectionKindsVehicle>();
    private async Task<CollectionKindsVehicle?> SingleAsync(string pk) =>
        await _table.Vehicles.Get(pk, "VEHICLE#1").GetItemAsync();
    // The collection properties of the entity as text; a read that throws is its exception type
    private static async Task<string> OutcomeAsync(Func<Task<CollectionKindsVehicle?>> read)
    {
        try
        {
            var entity = await read();
            return entity == null ? "no entity" : Describe(entity);
        }
        catch (Exception ex)
        {
            return "throws " + ex.GetType().Name;
        }
    }
    private static string Describe(CollectionKindsVehicle entity) => string.Join("\n", typeof(CollectionKindsVehicle).GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.Name is not ("Pk" or "Sk" or "Reminders"))
        .Select(p => $"{p.Name} = {Text(p.GetValue(entity))}"));
    private static string Text(object? value)
    {
        switch (value)
        {
            case null: return "null";
            case string s: return "\"" + s + "\"";
            case byte[] b: return "bytes(" + Convert.ToHexString(b) + ")";
            case DateTime dt: return "dt(" + dt.Ticks + ")";
            case DateTimeOffset dto: return "dto(" + dto.UtcTicks + ")";
            case IDictionary d:
            {
                var entries = new List<string>();
                foreach (DictionaryEntry e in d) entries.Add(Text(e.Key) + "=" + Text(e.Value));
                entries.Sort(StringComparer.Ordinal);
                return "{" + string.Join(",", entries) + "}";
            }
            case IEnumerable en:
            {
                var items = en.Cast<object?>().Select(Text).ToList();
                var isSet = value.GetType().GetInterfaces().Any(i => i.IsGenericType && (i.GetGenericTypeDefinition() == typeof(ISet<>) || i.GetGenericTypeDefinition() == typeof(IReadOnlySet<>)));
                if (isSet) items.Sort(StringComparer.Ordinal);
                return (isSet ? "set[" : "[") + string.Join(",", items) + "]";
            }
            default: return value.ToString() ?? "";
        }
    }
    private async Task<Dictionary<string, AttributeValue>> RawAsync(string pk) =>
        (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = pk },
            ["sk"] = new AttributeValue { S = "VEHICLE#1" },
        })).Item;
    // Proves: a vehicle that is written with every collection kind is read by ToCompositeEntityAsync with every collection
    // property equal to what was written and to the read of the primary item alone, and it can be written again.
    [Fact]
    public async Task EveryCollectionKind_IsReadFromThePrimaryItem_AndTheCompositeEntityCanBePutAgain()
    {
        var pk = $"c-{Guid.NewGuid():N}";
        var vehicle = Full(pk);
        await _table.Vehicles.Put(vehicle).PutAsync();
        await PutRemindersAsync(pk);
        var expected = Describe(vehicle);
        var single = await OutcomeAsync(() => SingleAsync(pk));
        single.Should().Be(expected, "the read of the primary item alone gives what was written");
        var loaded = await CompositeAsync(pk);
        loaded.Should().NotBeNull();
        Describe(loaded!).Should().Be(expected, "the composite read gives what was written");
        loaded!.Reminders.Select(r => r.What).Should().BeEquivalentTo(new[] { "oil", "tires" });
        await _table.Vehicles.Put(loaded).PutAsync();
        Describe((await CompositeAsync(pk))!).Should().Be(expected, "the composite entity is written again and read again unchanged");
    }
    // Proves: empty collections that Put writes (L: [] and M: {}; an empty set is not written) read the same through the composite
    // read as through the read of the primary item alone, and the entity can be written again.
    [Fact]
    public async Task EmptyCollections_ReadLikeThePrimaryItemAlone_AndTheCompositeEntityCanBePutAgain()
    {
        var pk = $"c-{Guid.NewGuid():N}";
        await _table.Vehicles.Put(Empty(pk)).PutAsync();
        await PutRemindersAsync(pk);
        await AssertCompositeEqualsSingleAsync(pk, "empty values written by Put");
    }
    // Proves: a hand-built L: [] and M: {} (and an empty JSON text), a NULL attribute and an absent attribute read like the
    // primary item alone for every kind, and the entity can be written again.
    [Theory]
    [InlineData("empty list and map")]
    [InlineData("NULL")]
    [InlineData("absent")]
    public async Task StoredForms_ReadLikeThePrimaryItemAlone_AndTheCompositeEntityCanBePutAgain(string form)
    {
        var pk = $"c-{Guid.NewGuid():N}";
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = pk },
            ["sk"] = new AttributeValue { S = "VEHICLE#1" },
        };
        if (form != "absent")
        {
            await _table.Vehicles.Put(Full(pk)).PutAsync();
            foreach (var (name, value) in await RawAsync(pk))
            {
                if (name is "pk" or "sk") continue;
                if (form == "NULL")
                {
                    item[name] = new AttributeValue { NULL = true };
                }
                else if (value.IsLSet)
                {
                    item[name] = new AttributeValue { L = new List<AttributeValue>(), IsLSet = true };
                }
                else if (value.IsMSet)
                {
                    item[name] = new AttributeValue { M = new Dictionary<string, AttributeValue>(), IsMSet = true };
                }
                else if (name == "j_dict")
                {
                    item[name] = new AttributeValue { S = "{}" };
                }
                else if (name.StartsWith("j_", StringComparison.Ordinal))
                {
                    item[name] = new AttributeValue { S = "[]" };
                }
                // A set cannot be empty: the attribute is left out
            }
        }
        await DynamoDb.PutItemAsync(TableName, item);
        await PutRemindersAsync(pk);
        await AssertCompositeEqualsSingleAsync(pk, form);
    }
    private async Task AssertCompositeEqualsSingleAsync(string pk, string label)
    {
        var single = await OutcomeAsync(() => SingleAsync(pk));
        var composite = await OutcomeAsync(() => CompositeAsync(pk));
        composite.Should().Be(single, $"{label}: the composite read equals the read of the primary item alone");
        single.Should().NotStartWith("throws", $"{label}: the read of the primary item alone succeeds");
        var loaded = await CompositeAsync(pk);
        loaded!.Reminders.Should().HaveCount(2);
        // The put that failed with "Supplied AttributeValue is empty, must contain exactly one of the supported datatypes"
        await _table.Vehicles.Put(loaded).PutAsync();
        var again = await OutcomeAsync(() => CompositeAsync(pk));
        again.Should().Be(composite, $"{label}: the composite entity is written again and read again unchanged");
    }
}
