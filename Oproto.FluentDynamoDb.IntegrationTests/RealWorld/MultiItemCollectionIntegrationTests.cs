using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// End-to-end proof of GitHub issue #477: an entity with a <c>[RelatedEntity]</c> list that is read with
/// <c>ToCompositeEntityAsync</c> or <c>ToCompositeEntityListAsync</c> gets every attribute-mapped collection property from the
/// primary item (a stored <c>List&lt;string&gt;</c> of one element no longer reads as <c>[null]</c>), and the entity can be
/// written again. Runs against DynamoDB Local.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "RelatedEntity")]
public class MultiItemCollectionIntegrationTests : IntegrationTestBase
{
    private CollectionVehicleTable _table = null!;
    public MultiItemCollectionIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await CreateTableAsync<CollectionVehicle>();
        _table = new CollectionVehicleTable(DynamoDb, TableName);
    }
    private static CollectionVehicle NewVehicle(string pk, string id) => new()
    {
        Pk = pk,
        Sk = $"VEHICLE#{id}",
        SharedCompanyIds = new List<string> { "x" },
        Mileage = new List<int> { 10, 20 },
        Checks = new List<bool> { true, false },
        Serviced = new List<DateTime> { new DateTime(2024, 12, 25, 1, 2, 3, DateTimeKind.Utc) },
        Labels = new HashSet<string> { "red", "fast" },
        Specs = new Dictionary<string, string> { ["engine"] = "v8" },
        Stops = new List<CollectionStop> { new() { City = "Oslo" }, new() { City = "Bergen" } },
        Notes = new List<string> { "n1" },
    };
    private async Task PutRemindersAsync(string pk, string id)
    {
        await _table.Reminders.Put(new CollectionReminder { Pk = pk, Sk = $"VEHICLE#{id}#REMINDER#1", What = "oil" }).PutAsync();
        await _table.Reminders.Put(new CollectionReminder { Pk = pk, Sk = $"VEHICLE#{id}#REMINDER#2", What = "tires" }).PutAsync();
    }
    private async Task<CollectionVehicle?> LoadAsync(string pk, string id) =>
        await _table.Vehicles.Query(x => x.Pk == pk && x.Sk.StartsWith($"VEHICLE#{id}")).ToCompositeEntityAsync<CollectionVehicle>();
    private static void AssertCollections(CollectionVehicle loaded, CollectionVehicle expected)
    {
        loaded.SharedCompanyIds.Should().Equal(expected.SharedCompanyIds);
        loaded.Mileage.Should().Equal(expected.Mileage);
        loaded.Checks.Should().Equal(expected.Checks);
        loaded.Serviced.Should().Equal(expected.Serviced);
        loaded.Labels.Should().BeEquivalentTo(expected.Labels);
        loaded.Specs.Should().BeEquivalentTo(expected.Specs);
        loaded.Stops.Select(s => s.City).Should().Equal(expected.Stops.Select(s => s.City));
        loaded.Notes.Should().Equal(expected.Notes);
    }
    // The reproduction of the issue: a vehicle with SharedCompanyIds = ["x"] and two reminders
    [Fact]
    public async Task ToCompositeEntity_ReadsAListOfOneElementFromThePrimaryItem_AndTheEntityCanBePutAgain()
    {
        var pk = $"c-{Guid.NewGuid():N}";
        var vehicle = NewVehicle(pk, "1");
        await _table.Vehicles.Put(vehicle).PutAsync();
        await PutRemindersAsync(pk, "1");
        var loaded = await LoadAsync(pk, "1");
        loaded.Should().NotBeNull();
        loaded!.SharedCompanyIds.Should().Equal("x");
        loaded.Reminders.Select(r => r.What).Should().BeEquivalentTo(new[] { "oil", "tires" });
        // The put that failed with "Supplied AttributeValue is empty, must contain exactly one of the supported datatypes"
        await _table.Vehicles.Put(loaded).PutAsync();
        var again = await LoadAsync(pk, "1");
        again!.SharedCompanyIds.Should().Equal("x");
    }
    [Fact]
    public async Task ToCompositeEntity_ReadsEveryCollectionKindFromThePrimaryItem()
    {
        var pk = $"c-{Guid.NewGuid():N}";
        var vehicle = NewVehicle(pk, "1");
        await _table.Vehicles.Put(vehicle).PutAsync();
        await PutRemindersAsync(pk, "1");
        var loaded = await LoadAsync(pk, "1");
        loaded.Should().NotBeNull();
        AssertCollections(loaded!, vehicle);
        loaded.Reminders.Should().HaveCount(2);
        // The same read as the plain Get, which reads the primary item alone
        var single = await _table.Vehicles.Get(pk, $"VEHICLE#1").GetItemAsync();
        AssertCollections(single!, vehicle);
        // And the composite entity is written again and read again unchanged
        await _table.Vehicles.Put(loaded).PutAsync();
        AssertCollections((await LoadAsync(pk, "1"))!, vehicle);
    }
    [Fact]
    public async Task ToCompositeEntity_VehicleWithoutReminders_ReadsTheCollections()
    {
        var pk = $"c-{Guid.NewGuid():N}";
        var vehicle = NewVehicle(pk, "1");
        await _table.Vehicles.Put(vehicle).PutAsync();
        var loaded = await LoadAsync(pk, "1");
        AssertCollections(loaded!, vehicle);
        loaded!.Reminders.Should().BeEmpty();
    }
    [Fact]
    public async Task ToCompositeEntity_EmptyAndNullCollections_ReadLikeThePlainGet()
    {
        var pk = $"c-{Guid.NewGuid():N}";
        // Empty lists and maps are written as L: [] and M: {} (an empty set and a null list write no attribute)
        var vehicle = new CollectionVehicle { Pk = pk, Sk = "VEHICLE#1", Notes = null };
        await _table.Vehicles.Put(vehicle).PutAsync();
        await PutRemindersAsync(pk, "1");
        var stored = (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = pk },
            ["sk"] = new AttributeValue { S = "VEHICLE#1" },
        })).Item;
        stored["shared"].IsLSet.Should().BeTrue();
        stored["specs"].IsMSet.Should().BeTrue();
        stored.Should().NotContainKey("notes");
        stored.Should().NotContainKey("labels");
        var loaded = await LoadAsync(pk, "1");
        var single = await _table.Vehicles.Get(pk, "VEHICLE#1").GetItemAsync();
        foreach (var read in new[] { loaded!, single! })
        {
            read.SharedCompanyIds.Should().BeEmpty();
            read.Mileage.Should().BeEmpty();
            read.Specs.Should().BeEmpty();
            read.Stops.Should().BeEmpty();
            read.Labels.Should().BeEmpty();
            read.Notes.Should().BeNull();
        }
        loaded!.Reminders.Should().HaveCount(2);
        await _table.Vehicles.Put(loaded).PutAsync();
    }
    [Fact]
    public async Task ToCompositeEntityList_EachVehicleGetsItsOwnCollections()
    {
        // The list read assembles one entity per partition key
        var pk1 = $"c-{Guid.NewGuid():N}";
        var pk2 = $"c-{Guid.NewGuid():N}";
        var first = NewVehicle(pk1, "1");
        var second = NewVehicle(pk2, "2");
        second.SharedCompanyIds = new List<string> { "a", "b", "c" };
        second.Labels = new HashSet<string> { "blue" };
        await _table.Vehicles.Put(first).PutAsync();
        await _table.Vehicles.Put(second).PutAsync();
        await PutRemindersAsync(pk1, "1");
        await _table.Reminders.Put(new CollectionReminder { Pk = pk2, Sk = "VEHICLE#2#REMINDER#1", What = "brakes" }).PutAsync();
        var loadedFirst = (await _table.Vehicles.Query(x => x.Pk == pk1).ToCompositeEntityListAsync<CollectionVehicle>()).Should().ContainSingle().Subject;
        var loadedSecond = (await _table.Vehicles.Query(x => x.Pk == pk2).ToCompositeEntityListAsync<CollectionVehicle>()).Should().ContainSingle().Subject;
        AssertCollections(loadedFirst, first);
        AssertCollections(loadedSecond, second);
        loadedFirst.Reminders.Should().HaveCount(2);
        loadedSecond.Reminders.Select(r => r.What).Should().Equal("brakes");
    }
}
