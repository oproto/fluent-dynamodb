using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Requests;

namespace Oproto.FluentDynamoDb.IntegrationTests.RealWorld;

/// <summary>
/// GitHub issue #384: the PartiQL statement of <c>ExecutePartiQL</c> takes the <c>{0}</c>, <c>{1}</c> placeholders
/// that the builder turns into <c>?</c> parameters. A statement that already contains <c>?</c> sends no parameter.
/// Runs against DynamoDB Local with a throwaway table (unique name).
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Issue", "384")]
public class PartiQLPlaceholderIntegrationTests : IntegrationTestBase
{
    private readonly string _tableName;
    private AsyncReadPlainTable _table = null!;

    public PartiQLPlaceholderIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
        _tableName = TableName + "_q";
    }

    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        await AsyncReadPlainTable.CreateTableAsync(DynamoDb, _tableName, new TableCreationOptions { WaitForActive = true });
        _table = new AsyncReadPlainTable(DynamoDb, _tableName, new FluentDynamoDbOptions());
        await _table.AsyncReadPlainItems.Put(new AsyncReadPlainItem { Pk = "p1", Label = "one" }).PutAsync();
    }

    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(_tableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    [Fact]
    public async Task Select_WithBracePlaceholder_ReturnsTheItem()
    {
        var items = await _table.ExecutePartiQL<AsyncReadPlainItem>($"SELECT * FROM \"{_tableName}\" WHERE pk = {{0}}", "p1").ToListAsync();

        items.Should().ContainSingle().Which.Label.Should().Be("one");
    }

    [Fact]
    public async Task InsertUpdateDelete_WithBracePlaceholders_ChangeTheItem()
    {
        await _table.ExecutePartiQL($"INSERT INTO \"{_tableName}\" VALUE {{'pk': {{0}}, 'label': {{1}}}}", "p2", "two").ExecuteAsync();
        (await _table.AsyncReadPlainItems.GetAsync("p2"))!.Label.Should().Be("two");

        await _table.ExecutePartiQL($"UPDATE \"{_tableName}\" SET label = {{0}} WHERE pk = {{1}}", "renamed", "p2").ExecuteAsync();
        (await _table.AsyncReadPlainItems.GetAsync("p2"))!.Label.Should().Be("renamed");

        await _table.ExecutePartiQL($"DELETE FROM \"{_tableName}\" WHERE pk = {{0}}", "p2").ExecuteAsync();
        (await _table.AsyncReadPlainItems.GetAsync("p2")).Should().BeNull();
    }

    [Fact]
    public async Task BatchPartiQL_WithBracePlaceholders_ReadsBothItems()
    {
        await _table.AsyncReadPlainItems.Put(new AsyncReadPlainItem { Pk = "p2", Label = "two" }).PutAsync();
        var statement = $"SELECT * FROM \"{_tableName}\" WHERE pk = {{0}}";

        var (first, second) = await DynamoDbBatch.PartiQL
            .Add(_table.ExecutePartiQL<AsyncReadPlainItem>(statement, "p1"))
            .Add(_table.ExecutePartiQL<AsyncReadPlainItem>(statement, "p2"))
            .ExecuteAndMapAsync<AsyncReadPlainItem, AsyncReadPlainItem>();

        first!.Label.Should().Be("one");
        second!.Label.Should().Be("two");
    }

    [Fact]
    public async Task Select_WithQuestionMarkAndParameter_SendsNoParameterAndTheServerRejectsIt()
    {
        var builder = _table.ExecutePartiQL<AsyncReadPlainItem>($"SELECT * FROM \"{_tableName}\" WHERE pk = ?", "p1");

        builder.ToRequest().Parameters.Should().BeEmpty();
        var act = () => builder.ToListAsync();
        (await act.Should().ThrowAsync<DynamoDbMappingException>())
            .Which.InnerException.Should().BeOfType<AmazonDynamoDBException>()
            .Which.Message.Should().Contain("Number of parameters");
    }
}
