using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;
/// <summary>
/// End-to-end proof of GitHub issues #354 and #355 on DynamoDB Local: <c>CreateTableAsync</c> declares each key
/// with the attribute type that the mapper writes (an <c>sbyte</c> is N, a number with a <c>Format</c> is S), so a
/// <c>PutAsync</c> after it succeeds and the item reads back. Before, DynamoDB rejected the item with "Type mismatch
/// for Index Key".
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "KeyAttributeType")]
public class KeyAttributeTypeIntegrationTests : IntegrationTestBase
{
    private static readonly TableCreationOptions Creation = new() { WaitForActive = true };
    public KeyAttributeTypeIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    private async Task<Dictionary<string, AttributeValue>> StoredItemAsync() =>
        (await DynamoDb.ScanAsync(new ScanRequest { TableName = TableName })).Items.Single();
    [Fact]
    public async Task SbyteKeys_AreDeclaredAsNumbers_AndPutSucceeds()
    {
        await SbyteKeyE2eTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var description = (await DynamoDb.DescribeTableAsync(TableName)).Table;
        description.AttributeDefinitions.Should().OnlyContain(a => a.AttributeType == ScalarAttributeType.N);
        var table = new SbyteKeyE2eTable(DynamoDb, TableName, options: null);
        await table.SbyteKeyE2eItems.Put(new SbyteKeyE2eItem { Pk = -5, Sk = 7, K = -1, K2 = 2, Note = "found" }).PutAsync();
        var stored = await StoredItemAsync();
        stored["pk"].N.Should().Be("-5");
        stored["k"].N.Should().Be("-1");
        var read = await table.SbyteKeyE2eItems.Get((sbyte)-5, (sbyte)7).GetItemAsync();
        read!.Note.Should().Be("found");
        var viaIndex = await table.SbyteIndex.Query<SbyteKeyE2eItem>(x => x.K == -1).ToListAsync();
        viaIndex.Should().ContainSingle().Which.Pk.Should().Be(-5);
    }
    [Fact]
    public async Task NumberKeysWithAFormat_AreDeclaredAsStrings_AndPutSucceeds()
    {
        await FormattedKeyE2eTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var description = (await DynamoDb.DescribeTableAsync(TableName)).Table;
        var types = description.AttributeDefinitions.ToDictionary(a => a.AttributeName, a => a.AttributeType.Value);
        types["pk"].Should().Be("S");
        types["sk"].Should().Be("S");
        types["k_fint"].Should().Be("S");
        types["k_fdec"].Should().Be("S");
        types["k_plain"].Should().Be("N", "an index key without a Format is still a number");
        var table = new FormattedKeyE2eTable(DynamoDb, TableName, options: null);
        await table.FormattedKeyE2eItems.Put(new FormattedKeyE2eItem
        {
            Pk = 42, Sk = 7, FormattedIntKey = 3, FormattedDecimalKey = 1.5m, PlainIntKey = 9, Note = "found"
        }).PutAsync();
        var stored = await StoredItemAsync();
        stored["pk"].S.Should().Be("00042");
        stored["sk"].S.Should().Be("00000007");
        stored["k_fint"].S.Should().Be("00003");
        stored["k_fdec"].S.Should().Be("1.50");
        stored["k_plain"].N.Should().Be("9");
        var viaFormatted = await table.FormattedIndex.Query<FormattedKeyE2eItem>(x => x.FormattedIntKey == 3).ToListAsync();
        viaFormatted.Should().ContainSingle().Which.Pk.Should().Be(42);
        var viaPlain = await table.PlainIndex.Query<FormattedKeyE2eItem>(x => x.PlainIntKey == 9).ToListAsync();
        viaPlain.Should().ContainSingle().Which.Note.Should().Be("found");
    }
}
/// <summary>
/// End-to-end proof of GitHub issue #379 for a <c>Format</c> that is spelled as a constant on a property that is not a
/// <c>DateTime</c>: the number is written as formatted text (S), an enum with <c>"D"</c> as its number text, a number key
/// is declared S by <c>CreateTableAsync</c>, and the item reads back. A literal gave the same result before 1.2.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "ConstantFormat")]
public class ConstantFormatIntegrationTests : IntegrationTestBase
{
    private static readonly TableCreationOptions Creation = new() { WaitForActive = true };
    public ConstantFormatIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task DisposeAsync()
    {
        foreach (var name in new[] { TableName, TableName + "_date" })
        {
            try { await DynamoDb.DeleteTableAsync(name); }
            catch (ResourceNotFoundException) { }
        }
        await base.DisposeAsync();
    }
    [Fact]
    public async Task ConstantFormat_OnNumbersEnumsAndDateTypes_IsAppliedLikeALiteral()
    {
        await ConstantFormatE2eTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var description = (await DynamoDb.DescribeTableAsync(TableName)).Table;
        var types = description.AttributeDefinitions.ToDictionary(a => a.AttributeName, a => a.AttributeType.Value);
        types["sk"].Should().Be("S", "a number key with a Format is stored as text");
        var table = new ConstantFormatE2eTable(DynamoDb, TableName, options: null);
        var offset = new DateTimeOffset(2025, 3, 4, 22, 30, 0, TimeSpan.FromHours(2));
        await table.ConstantFormatE2eItems.Put(new ConstantFormatE2eItem
        {
            Pk = "p", Sk = 3.5m, Amount = 12.345m, Count = 42, Weekday = DayOfWeek.Monday, Offset = offset, Note = "found"
        }).PutAsync();
        var dateTableName = TableName + "_date";
        await ConstantFormatDateE2eTable.CreateTableAsync(DynamoDb, dateTableName, Creation);
        var dateTable = new ConstantFormatDateE2eTable(DynamoDb, dateTableName, options: null);
        await dateTable.ConstantFormatDateE2eItems.Put(new ConstantFormatDateE2eItem
        {
            Pk = "p", Date = new DateOnly(2025, 3, 4), Time = new TimeOnly(14, 5)
        }).PutAsync();
        var stored = (await DynamoDb.ScanAsync(new ScanRequest { TableName = TableName })).Items.Single();
        stored["sk"].S.Should().Be("3.50");
        stored["amount"].S.Should().Be(12.345m.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
        stored["count"].S.Should().Be("00042");
        stored["day_of_week"].S.Should().Be("1", "Format \"D\" stores the number as text");
        stored["offset"].S.Should().Be(offset.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        var storedDates = (await DynamoDb.ScanAsync(new ScanRequest { TableName = dateTableName })).Items.Single();
        storedDates["date"].S.Should().Be("03/04/2025");
        storedDates["time"].S.Should().Be("14:05");
        var read = await table.ConstantFormatE2eItems.Get("p", 3.5m).GetItemAsync();
        read.Should().NotBeNull();
        read!.Sk.Should().Be(3.5m);
        read.Amount.Should().Be(12.35m, "the formatted text F2 is what was stored");
        read.Count.Should().Be(42);
        read.Weekday.Should().Be(DayOfWeek.Monday);
        read.Note.Should().Be("found");
        var readDates = await dateTable.ConstantFormatDateE2eItems.Get("p").GetItemAsync();
        readDates.Should().NotBeNull();
        readDates!.Date.Should().Be(new DateOnly(2025, 3, 4));
        readDates.Time.Should().Be(new TimeOnly(14, 5));
    }
    // An item that an application wrote with 1.1.1 (the constant was ignored) holds N and the enum name. The reader of a
    // formatted property reads text only, so such an item no longer reads until its values are rewritten.
    [Theory]
    [InlineData("amount", "3.5", "Amount")]
    [InlineData("count", "42", "Count")]
    public void ConstantFormat_ReadOfAnItemThatHoldsANumber_Throws(string attribute, string number, string property)
    {
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new() { S = "p" }, ["sk"] = new() { S = "3.50" }, [attribute] = new() { N = number }
        };
        var read = () => ConstantFormatE2eItem.FromDynamoDb<ConstantFormatE2eItem>(item);
        read.Should().Throw<DynamoDbMappingException>().Which.Message.Should().Contain($"'{property}'");
    }
}
/// <summary>
/// End-to-end proof of GitHub issue #356: the static <c>GetPartitionKey(item)</c> of an entity returned an empty string
/// for a key stored as N, so every item of a Scan or of an index query fell into one group and the mapper returned a
/// single entity instead of all of them.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "PartitionKeyText")]
public class PartitionKeyTextIntegrationTests : IntegrationTestBase
{
    private static readonly TableCreationOptions Creation = new() { WaitForActive = true };
    public PartitionKeyTextIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    [Fact]
    public async Task IntPartitionKey_CompositeScan_ReturnsOneEntityPerKey()
    {
        await NonStringPartitionKeyE2eTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var table = new NonStringPartitionKeyE2eTable(DynamoDb, TableName, options: null);
        foreach (var pk in new[] { 1, 2, 3 })
        {
            await table.IntPartitionKeyE2eItems.Put(new IntPartitionKeyE2eItem { Pk = pk, Sk = $"INV#{pk}", Note = $"n{pk}" }).PutAsync();
            await table.IntPartitionKeyE2eLines.Put(new IntPartitionKeyE2eLine { Pk = pk, Sk = $"INV#{pk}#LINE#1" }).PutAsync();
        }
        var composites = await table.IntPartitionKeyE2eItems.Scan().ToCompositeEntityListAsync();
        composites.Select(i => i.Pk).Should().BeEquivalentTo(new[] { 1, 2, 3 }, "one entity per partition key");
        composites.Should().OnlyContain(i => i.Lines.Count == 1 && i.Lines[0].Pk == i.Pk);
        IntPartitionKeyE2eItem.GetPartitionKey(new Dictionary<string, AttributeValue> { ["pk"] = new() { N = "42" } }).Should().Be("42");
    }
    [Fact]
    public async Task GuidPartitionKey_CompositeScan_ReturnsOneEntityPerKey_AndTheKeyTextIsTheCanonicalText()
    {
        await GuidPartitionKeyE2eTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var table = new GuidPartitionKeyE2eTable(DynamoDb, TableName, options: null);
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };
        foreach (var id in ids)
        {
            await table.GuidPartitionKeyE2eItems.Put(new GuidPartitionKeyE2eItem { Pk = id, Sk = "INV#1", Note = "n" }).PutAsync();
            await table.GuidPartitionKeyE2eLines.Put(new GuidPartitionKeyE2eLine { Pk = id, Sk = "INV#1#LINE#1" }).PutAsync();
        }
        var composites = await table.GuidPartitionKeyE2eItems.Scan().ToCompositeEntityListAsync();
        composites.Select(i => i.Pk).Should().BeEquivalentTo(ids);
        composites.Should().OnlyContain(i => i.Lines.Count == 1);
        GuidPartitionKeyE2eItem.GetPartitionKey(new Dictionary<string, AttributeValue> { ["pk"] = new() { S = ids[0].ToString("D") } })
            .Should().Be(ids[0].ToString());
    }
    [Fact]
    public async Task DateTimePartitionKeys_DifferingBelowAMillisecond_AreTwoCompositeEntities()
    {
        // The canonical key text of a DateTime has three fraction digits, so the two keys have the same
        // GetPartitionKey text, but they are two DynamoDB partitions. The composite grouping uses the stored key.
        await DateTimePartitionKeyE2eTable.CreateTableAsync(DynamoDb, TableName, Creation);
        var table = new DateTimePartitionKeyE2eTable(DynamoDb, TableName, options: null);
        var first = new DateTime(2024, 12, 25, 14, 30, 45, DateTimeKind.Utc).AddTicks(1230000);
        var second = first.AddTicks(4567);
        foreach (var key in new[] { first, second })
        {
            await table.DateTimePartitionKeyE2eItems.Put(new DateTimePartitionKeyE2eItem { Pk = key, Sk = "INV#1", Note = "n" }).PutAsync();
            await table.DateTimePartitionKeyE2eLines.Put(new DateTimePartitionKeyE2eLine { Pk = key, Sk = "INV#1#LINE#1" }).PutAsync();
        }
        var stored = (await DynamoDb.ScanAsync(new ScanRequest { TableName = TableName })).Items;
        stored.Select(i => i["pk"].S).Distinct().Should().HaveCount(2, "the stored partition keys differ");
        DateTimePartitionKeyE2eItem.GetPartitionKey(stored[0]).Should().Be(DateTimePartitionKeyE2eItem.GetPartitionKey(stored[1]),
            "the canonical text has three fraction digits");
        var composites = await table.DateTimePartitionKeyE2eItems.Scan().ToCompositeEntityListAsync();
        composites.Should().HaveCount(2, "one entity per stored partition key");
        composites.Should().OnlyContain(i => i.Lines.Count == 1 && i.Lines[0].Pk == i.Pk);
    }
}
