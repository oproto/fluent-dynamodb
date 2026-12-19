using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
namespace Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
/// <summary>
/// Shared setup for the projection end-to-end tests. Creates the table from the generated
/// <see cref="ProjectionE2eTable"/> (so the GSI comes from the entity attributes), seeds three
/// items and deletes the table afterwards. Each test class instance gets its own table name.
/// </summary>
public abstract class ProjectionE2eTestBase : IntegrationTestBase
{
    protected ProjectionE2eTable Table { get; private set; } = null!;
    protected ProjectionE2eTestBase(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task InitializeAsync()
    {
        await CreateAndSeedAsync();
    }
    /// <summary>
    /// Creates the table and seeds it. Derived classes that test other entities override this.
    /// </summary>
    protected virtual async Task CreateAndSeedAsync()
    {
        await ProjectionE2eTable.CreateTableAsync(DynamoDb, TableName,
            new TableCreationOptions { WaitForActive = true });
        Table = new ProjectionE2eTable(DynamoDb, TableName, options: null);
        await Table.ProjectionE2eItems.Put(Item("p1", "s1", "books", 10, "Dune", "active", "n1")).PutAsync();
        await Table.ProjectionE2eItems.Put(Item("p1", "s2", "books", 20, "Emma", "inactive", "n2")).PutAsync();
        await Table.ProjectionE2eItems.Put(Item("p2", "s1", "toys", 5, "Lego", "active", "n3")).PutAsync();
    }
    public override async Task DisposeAsync()
    {
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    private static ProjectionE2eItem Item(
        string pk, string sk, string category, int price, string title, string status, string name) => new()
    {
        Pk = pk, Sk = sk, Category = category, Price = price, Title = title, Status = status, Name = name
    };
}
