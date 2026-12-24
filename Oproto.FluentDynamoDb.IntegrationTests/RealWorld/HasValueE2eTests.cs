using System.Linq.Expressions;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// GitHub issue #443 with DynamoDB Local. <c>x.Age.HasValue</c> of a nullable property is <c>attribute_exists</c> and <c>!x.Age.HasValue</c> is
/// <c>attribute_not_exists</c>, and <c>x.Age.Value</c> is the property itself. Before the fix both were built as the child path <c>age.HasValue</c> or
/// <c>age.Value</c> of a number, so a filter matched no item and a condition never held, without an error. The items are written by the generated
/// mapper, which leaves a null property out of the item: "has a value" is "the attribute is in the item". An attribute that holds an explicit
/// DynamoDB NULL (written by <c>= null</c> in an update or by another writer) is in the item, so <c>HasValue</c> is true for it.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "HasValue")]
public class HasValueE2eTests : IntegrationTestBase
{
    private HasValueE2eTable _table = null!;
    public HasValueE2eTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        var options = new TableCreationOptions { WaitForActive = true };
        await HasValueE2eTable.CreateTableAsync(DynamoDb, TableName, options);
        _table = new HasValueE2eTable(DynamoDb, TableName, options: null);
        // a-absent has no Age (the mapper leaves a null property out), the others have 5, 9 and 0
        await PutAsync("a-absent", null);
        await PutAsync("b-five", 5);
        await PutAsync("c-nine", 9);
        await PutAsync("d-zero", 0);
    }
    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    private async Task PutAsync(string pk, int? age) =>
        await _table.HasValueE2eItems.Put(new HasValueE2eItem
        {
            Pk = pk,
            Name = "n",
            Age = age,
            AgeD5 = age,
            Level = (short?)age,
            Tier = age is null ? null : age > 5 ? HasValueE2eTier.Gold : HasValueE2eTier.Basic,
            Address = new HasValueE2eAddress { Zip = age },
        }).PutAsync();
    private async Task<string[]> ScanAsync(Expression<Func<HasValueE2eItem, bool>> filter) =>
        (await _table.HasValueE2eItems.Scan().WithFilter(filter).ToListAsync().ConfigureAwait(false)).Select(i => i.Pk).OrderBy(p => p, StringComparer.Ordinal).ToArray();
    private async Task<Dictionary<string, AttributeValue>> StoredAsync(string pk) =>
        (await DynamoDb.GetItemAsync(TableName, new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } }).ConfigureAwait(false)).Item ?? new();
    private static async Task ShouldFailTheConditionAsync(Func<Task> act) =>
        (await act.Should().ThrowAsync<Exception>()).Which.ToString().Should().Contain("ConditionalCheckFailed");
    // Proves (DynamoDB Local): the mapper stores no attribute for a null property, and a scan with HasValue finds exactly the items that have it.
    [Fact]
    public async Task HasValue_FindsTheItemsThatHaveTheAttribute()
    {
        (await StoredAsync("a-absent")).Should().NotContainKey("age", "the mapper leaves a null property out of the item");
        (await StoredAsync("d-zero"))["age"].N.Should().Be("0");
        (await ScanAsync(x => x.Age.HasValue)).Should().Equal("b-five", "c-nine", "d-zero");
        (await ScanAsync(x => x.Age.HasValue == true)).Should().Equal("b-five", "c-nine", "d-zero");
        (await ScanAsync(x => x.Age.HasValue != false)).Should().Equal("b-five", "c-nine", "d-zero");
        (await ScanAsync(x => !x.Age.HasValue)).Should().Equal("a-absent");
        (await ScanAsync(x => x.Age.HasValue == false)).Should().Equal("a-absent");
        (await ScanAsync(x => x.Age.HasValue != true)).Should().Equal("a-absent");
        (await ScanAsync(x => x.Age.HasValue && x.Name == "n")).Should().Equal("b-five", "c-nine", "d-zero");
        (await ScanAsync(x => !x.Age.HasValue || x.Pk == "c-nine")).Should().Equal("a-absent", "c-nine");
        (await ScanAsync(x => !(x.Age.HasValue && x.Pk == "b-five"))).Should().Equal("a-absent", "c-nine", "d-zero");
    }
    [Fact]
    public async Task HasValue_IsTheSameAsAttributeExists()
    {
        (await ScanAsync(x => x.Age.HasValue)).Should().Equal(await ScanAsync(x => x.Age.AttributeExists()));
        (await ScanAsync(x => !x.Age.HasValue)).Should().Equal(await ScanAsync(x => x.Age.AttributeNotExists()));
    }
    // Proves (DynamoDB Local): .Value is the property, so a comparison matches what a Put stored (the formatted text of a number with a Format).
    [Fact]
    public async Task Value_FiltersOnTheValue_WithTheConversionOfTheProperty()
    {
        (await ScanAsync(x => x.Age.Value > 5)).Should().Equal("c-nine");
        (await ScanAsync(x => x.Age.Value == 5)).Should().Equal("b-five");
        (await ScanAsync(x => x.Age.Value == 0)).Should().Equal("d-zero");
        (await ScanAsync(x => x.Age.Value.Between(1, 9))).Should().Equal("b-five", "c-nine");
        (await ScanAsync(x => x.Age.HasValue && x.Age.Value > 0)).Should().Equal("b-five", "c-nine");
        (await ScanAsync(x => x.AgeD5.Value > 5)).Should().Equal("c-nine");
        (await ScanAsync(x => x.AgeD5.Value == 5)).Should().Equal("b-five");
        (await ScanAsync(x => x.Level.Value == 9)).Should().Equal("c-nine");
        (await ScanAsync(x => x.Level.HasValue && x.Level.Value >= 5)).Should().Equal("b-five", "c-nine");
        (await ScanAsync(x => x.Tier == HasValueE2eTier.Gold)).Should().Equal("c-nine");
        (await ScanAsync(x => x.Tier.HasValue && x.Tier == HasValueE2eTier.Basic)).Should().Equal("b-five", "d-zero");
    }
    [Fact]
    public async Task NestedMapMember_HasValueAndValue()
    {
        (await ScanAsync(x => x.Address.Zip.HasValue)).Should().Equal("b-five", "c-nine", "d-zero");
        (await ScanAsync(x => !x.Address.Zip.HasValue)).Should().Equal("a-absent");
        (await ScanAsync(x => x.Address.Zip.Value > 5)).Should().Equal("c-nine");
        (await ScanAsync(x => x.Address.Zip.HasValue && x.Address.Zip.Value == 5)).Should().Equal("b-five");
    }
    [Fact]
    public async Task QueryFilter_NextToAKeyCondition_UsesHasValue()
    {
        (await _table.HasValueE2eItems.Query(x => x.Pk == "b-five", x => x.Age.HasValue).ToListAsync()).Should().HaveCount(1);
        (await _table.HasValueE2eItems.Query(x => x.Pk == "a-absent", x => x.Age.HasValue).ToListAsync()).Should().BeEmpty();
        (await _table.HasValueE2eItems.Query(x => x.Pk == "a-absent", x => !x.Age.HasValue).ToListAsync()).Should().HaveCount(1);
        (await _table.HasValueE2eItems.Query(x => x.Pk == "c-nine").WithFilter(x => x.Age.Value > 5).ToListAsync()).Should().HaveCount(1);
        (await _table.HasValueE2eItems.Query(x => x.Pk == "b-five").WithFilter(x => x.Age.Value > 5).ToListAsync()).Should().BeEmpty();
    }
    // Proves (DynamoDB Local): a condition on HasValue holds for an item that has the attribute and fails for one that has not.
    [Fact]
    public async Task PutCondition_NotHasValue_CreatesTheAttributeOnlyOnce()
    {
        var onAbsent = new HasValueE2eItem { Pk = "a-absent", Name = "second", Age = 1 };
        await _table.HasValueE2eItems.Put(onAbsent).Where(x => !x.Age.HasValue).PutAsync();
        (await StoredAsync("a-absent"))["age"].N.Should().Be("1");
        var onExisting = new HasValueE2eItem { Pk = "b-five", Name = "second", Age = 1 };
        await ShouldFailTheConditionAsync(() => _table.HasValueE2eItems.Put(onExisting).Where(x => !x.Age.HasValue).PutAsync());
        (await StoredAsync("b-five"))["age"].N.Should().Be("5", "the failed condition left the item as it was");
        (await StoredAsync("b-five"))["name"].S.Should().Be("n");
    }
    [Fact]
    public async Task UpdateAndDeleteCondition_HasValue()
    {
        await _table.HasValueE2eItems.Update("b-five").Set(x => new HasValueE2eItemUpdateModel { Name = "updated" }).Where(x => x.Age.HasValue).UpdateAsync();
        (await StoredAsync("b-five"))["name"].S.Should().Be("updated");
        await ShouldFailTheConditionAsync(() => _table.HasValueE2eItems.Update("a-absent").Set(x => new HasValueE2eItemUpdateModel { Name = "updated" }).Where(x => x.Age.HasValue).UpdateAsync());
        (await StoredAsync("a-absent"))["name"].S.Should().Be("n");
        await _table.HasValueE2eItems.Update("c-nine").Set(x => new HasValueE2eItemUpdateModel { Name = "gt" }).Where(x => x.Age.Value > 5).UpdateAsync();
        await ShouldFailTheConditionAsync(() => _table.HasValueE2eItems.Update("b-five").Set(x => new HasValueE2eItemUpdateModel { Name = "gt" }).Where(x => x.Age.Value > 5).UpdateAsync());
        await ShouldFailTheConditionAsync(() => _table.HasValueE2eItems.Delete("b-five").Where(x => !x.Age.HasValue).DeleteAsync());
        (await StoredAsync("b-five")).Should().NotBeEmpty();
        await _table.HasValueE2eItems.Delete("b-five").Where(x => x.Age.HasValue).DeleteAsync();
        (await StoredAsync("b-five")).Should().BeEmpty();
    }
    [Fact]
    public async Task TransactionConditionCheck_HasValue()
    {
        var holds = _table.HasValueE2eItems.ConditionCheck("c-nine").Where(x => x.Age.HasValue && x.Age.Value > 5);
        await DynamoDbTransactions.Write.Add(holds).Add(_table.HasValueE2eItems.Put(new HasValueE2eItem { Pk = "t-1", Age = 1 })).ExecuteAsync();
        (await StoredAsync("t-1"))["age"].N.Should().Be("1");
        var fails = _table.HasValueE2eItems.ConditionCheck("a-absent").Where(x => x.Age.HasValue);
        await ShouldFailTheConditionAsync(() => DynamoDbTransactions.Write.Add(fails).Add(_table.HasValueE2eItems.Put(new HasValueE2eItem { Pk = "t-2", Age = 1 })).ExecuteAsync());
        (await StoredAsync("t-2")).Should().BeEmpty("the transaction was cancelled");
    }
    // The documented caveat (DynamoDB Local): HasValue is "the attribute is in the item". An attribute that holds an explicit NULL is in the item.
    // The mapper never writes NULL for a null property. A NULL comes from `= null` in an update or from another writer; Remove() deletes the attribute.
    [Fact]
    public async Task ExplicitNullAttribute_Exists_AndRemoveDeletesIt()
    {
        await DynamoDb.PutItemAsync(TableName, new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "e-raw-null" },
            ["age"] = new() { NULL = true },
        });
        await PutAsync("f-update-null", 3);
        await _table.HasValueE2eItems.Update("f-update-null").Set(x => new HasValueE2eItemUpdateModel { Age = null }).UpdateAsync();
        await PutAsync("g-removed", 3);
        await _table.HasValueE2eItems.Update("g-removed").Set(x => new HasValueE2eItemUpdateModel { Age = x.Age.Remove() }).UpdateAsync();
        (await StoredAsync("f-update-null"))["age"].NULL.Should().BeTrue();
        (await StoredAsync("g-removed")).Should().NotContainKey("age");
        (await ScanAsync(x => x.Age.HasValue)).Should().Equal("b-five", "c-nine", "d-zero", "e-raw-null", "f-update-null");
        (await ScanAsync(x => !x.Age.HasValue)).Should().Equal("a-absent", "g-removed");
        // == null finds only the explicit NULL, never an absent attribute
        (await ScanAsync(x => x.Age == null)).Should().Equal("e-raw-null", "f-update-null");
    }
}
