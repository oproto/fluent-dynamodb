using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.IntegrationTests.BlindIndex;
/// <summary>
/// The recipes of docs/core-features/searchable-encryption.md as the page writes them (DynamoDB Local): the quick start, the scan
/// that finds items without an index, the put-back loop and the conditioned write of the index attribute alone. Every stored
/// text is compared with <see cref="SpecVector"/>.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "BlindIndex")]
public class BlindIndexGuideRecipesTests : IntegrationTestBase
{
    private const string Ssn = "123-45-6789";
    private readonly BiE2eXorEncryptor _encryptor = new();
    private BiE2eGuideEmployeeTable _employees = null!;
    public BlindIndexGuideRecipesTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    private string GuideTableName => TableName + "_g";
    public override async Task InitializeAsync()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = null;
        await BiE2eGuideEmployeeTable.CreateTableAsync(DynamoDb, GuideTableName, new TableCreationOptions { WaitForActive = true });
        var options = new FluentDynamoDbOptions()
            .WithEncryption(_encryptor)
            .WithBlindIndex(new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = SpecVector.Mk1 }));
        _employees = new BiE2eGuideEmployeeTable(DynamoDb, GuideTableName, options);
    }
    public override async Task DisposeAsync()
    {
        DynamoDbOperationContext.Clear();
        try { await DynamoDb.DeleteTableAsync(GuideTableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    private static string? Stored(string? tenant, string label, string normalizer, string? input) =>
        SpecVector.Stored(SpecVector.Mk1, tenant, label, normalizer, 256, input);
    private async Task<Dictionary<string, AttributeValue>> RawAsync(string tenant, string employee) =>
        (await DynamoDb.GetItemAsync(new GetItemRequest
        {
            TableName = GuideTableName,
            Key = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = tenant }, ["sk"] = new() { S = employee } },
            ConsistentRead = true,
        })).Item;
    /// <summary>An item as a writer that does not maintain the index leaves it: the encrypted source, no index attribute.</summary>
    private async Task RemoveIndexAsync(string tenant, string employee)
    {
        await DynamoDb.UpdateItemAsync(new UpdateItemRequest
        {
            TableName = GuideTableName,
            Key = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = tenant }, ["sk"] = new() { S = employee } },
            UpdateExpression = "REMOVE ssn_idx",
        });
    }
    [Fact]
    public async Task TheQuickStart_PutSearchAndUpdate_StoreAndFindTheItem()
    {
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        await _employees.BiE2eGuideEmployees.Put(new BiE2eGuideEmployee { TenantId = "tenant-a", EmployeeId = "e1", Ssn = Ssn, Email = "  Ana@Example.COM ", Department = "sales" }).PutAsync();
        var raw = await RawAsync("tenant-a", "e1");
        raw["ssn_idx"].S.Should().Be(Stored("tenant-a", "ssn_idx", "DigitsOnly", Ssn));
        raw["email_idx"].S.Should().Be(Stored("tenant-a", "email_idx", "Email", "  Ana@Example.COM "));
        raw["ssn"].B.Should().NotBeNull("the source is stored encrypted");
        // a key condition of the GSI, by the source property and by the index property (the plain value)
        var bySource = await _employees.SsnIndex.Query<BiE2eGuideEmployee>(x => x.Ssn == "123-45-6789").ToListAsync();
        var byIndexProperty = await _employees.SsnIndex.Query<BiE2eGuideEmployee>(x => x.SsnIndex == "123 45 6789").ToListAsync();
        bySource.Should().ContainSingle().Which.EmployeeId.Should().Be("e1");
        byIndexProperty.Should().ContainSingle().Which.EmployeeId.Should().Be("e1");
        bySource[0].Ssn.Should().Be(Ssn);
        bySource[0].SsnIndex.Should().BeNull("the index property reads back null");
        // a filter of a query, and of a scan with another condition
        var byFilter = await _employees.BiE2eGuideEmployees.Query(x => x.TenantId == "tenant-a").WithFilter(x => x.Email == "ana@example.com").ToListAsync();
        var byScan = await _employees.BiE2eGuideEmployees.Scan().WithFilter(x => x.Ssn == "123-45-6789" && x.Department == "sales").ToListAsync();
        byFilter.Should().ContainSingle().Which.EmployeeId.Should().Be("e1");
        byScan.Should().ContainSingle().Which.EmployeeId.Should().Be("e1");
        // another tenant does not find it
        DynamoDbOperationContext.EncryptionContextId = "tenant-b";
        (await _employees.SsnIndex.Query<BiE2eGuideEmployee>(x => x.Ssn == "123-45-6789").ToListAsync()).Should().BeEmpty();
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        // an update of the source keeps the index in the same request
        await _employees.BiE2eGuideEmployees.Update("tenant-a", "e1").Set(x => new BiE2eGuideEmployeeUpdateModel { Ssn = "987-65-4321" }).UpdateAsync();
        (await RawAsync("tenant-a", "e1"))["ssn_idx"].S.Should().Be(Stored("tenant-a", "ssn_idx", "DigitsOnly", "987-65-4321"));
        await _employees.BiE2eGuideEmployees.Update("tenant-a", "e1").Set(x => new BiE2eGuideEmployeeUpdateModel { Ssn = null }).UpdateAsync();
        var afterNull = await RawAsync("tenant-a", "e1");
        afterNull["ssn"].NULL.Should().BeTrue();
        afterNull.Should().NotContainKey("ssn_idx");
    }
    [Fact]
    public async Task TheBackfillQuery_FindsItemsWithoutTheIndex_AndThePutBackLoopWritesThem_PerTenant()
    {
        var expected = new Dictionary<(string Tenant, string Employee), string>();
        foreach (var tenant in new[] { "tenant-a", "tenant-b" })
        {
            DynamoDbOperationContext.EncryptionContextId = tenant;
            for (var i = 0; i < 3; i++)
            {
                var ssn = $"100-00-000{i}";
                await _employees.BiE2eGuideEmployees.Put(new BiE2eGuideEmployee { TenantId = tenant, EmployeeId = $"e{i}", Ssn = ssn }).PutAsync();
                await RemoveIndexAsync(tenant, $"e{i}");
                expected[(tenant, $"e{i}")] = ssn;
            }
        }
        // an item without a source has no index by design and is not found by the scan
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        await _employees.BiE2eGuideEmployees.Put(new BiE2eGuideEmployee { TenantId = "tenant-a", EmployeeId = "nosource" }).PutAsync();
        // a source that normalizes to nothing has no index by design, and the filter finds it on every pass: the recipe counts and skips it
        await _employees.BiE2eGuideEmployees.Put(new BiE2eGuideEmployee { TenantId = "tenant-a", EmployeeId = "nodigits", Ssn = "n/a" }).PutAsync();
        var skippedNoIndexByDesign = 0;
        var putBack = 0;
        // the recipe, one tenant at a time: a query of the tenant's partition (the page's code)
        foreach (var tenantId in new[] { "tenant-a", "tenant-b" })
        {
            DynamoDbOperationContext.EncryptionContextId = tenantId;
            Dictionary<string, AttributeValue>? startKey = null;
            do
            {
                var query = _employees.BiE2eGuideEmployees.Query(x => x.TenantId == tenantId)
                    .WithFilter("attribute_type(#src, {0}) AND attribute_not_exists(#idx)", "B")
                    .WithAttribute("#src", "ssn")
                    .WithAttribute("#idx", "ssn_idx")
                    .Take(2);
                if (startKey != null)
                {
                    query = query.StartAt(startKey);
                }
                var response = await query.ToDynamoDbResponseAsync();
                foreach (var raw in response.Items)
                {
                    var employee = await BiE2eGuideEmployee.FromDynamoDbAsync<BiE2eGuideEmployee>(
                        raw, _employees.GetOptions()!.BlobStorageProvider, _employees.GetOptions()!.FieldEncryptor, _employees.GetOptions());
                    if (BlindIndexAlgorithm.Normalize(employee.Ssn, BlindIndexNormalization.DigitsOnly) is null)
                    {
                        skippedNoIndexByDesign++;
                        continue;
                    }
                    await _employees.BiE2eGuideEmployees.Put(employee).PutAsync();
                    putBack++;
                }
                startKey = response.LastEvaluatedKey is { Count: > 0 } key ? key : null;
            }
            while (startKey != null);
        }
        foreach (var ((tenant, employee), ssn) in expected)
        {
            (await RawAsync(tenant, employee))["ssn_idx"].S.Should().Be(Stored(tenant, "ssn_idx", "DigitsOnly", ssn), $"{tenant}/{employee}");
        }
        (await RawAsync("tenant-a", "nosource")).Should().NotContainKey("ssn_idx");
        (await RawAsync("tenant-a", "nodigits")).Should().NotContainKey("ssn_idx");
        putBack.Should().Be(6);
        skippedNoIndexByDesign.Should().Be(1);
        // a second pass finds only the item that has no index by design
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        var again = await _employees.BiE2eGuideEmployees.Query(x => x.TenantId == "tenant-a")
            .WithFilter("attribute_type(#src, {0}) AND attribute_not_exists(#idx)", "B")
            .WithAttribute("#src", "ssn").WithAttribute("#idx", "ssn_idx")
            .ToListAsync();
        again.Should().ContainSingle().Which.EmployeeId.Should().Be("nodigits");
    }
    [Fact]
    public async Task TheConditionedIndexWrite_SucceedsWhileTheSourceIsUnchanged_AndFailsAfterAnotherWriterChangedIt()
    {
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        await _employees.BiE2eGuideEmployees.Put(new BiE2eGuideEmployee { TenantId = "tenant-a", EmployeeId = "ok", Ssn = Ssn }).PutAsync();
        await _employees.BiE2eGuideEmployees.Put(new BiE2eGuideEmployee { TenantId = "tenant-a", EmployeeId = "raced", Ssn = Ssn }).PutAsync();
        await RemoveIndexAsync("tenant-a", "ok");
        await RemoveIndexAsync("tenant-a", "raced");
        // a source that normalizes to nothing: no index by design, the recipe counts and skips it
        await _employees.BiE2eGuideEmployees.Put(new BiE2eGuideEmployee { TenantId = "tenant-a", EmployeeId = "nodigits", Ssn = "n/a" }).PutAsync();
        var skippedNoIndexByDesign = 0;
        var hasher = new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = SpecVector.Mk1 });
        // read the items with their raw source (the page's code): the raw response of a scan that holds no search
        var response = await _employees.BiE2eGuideEmployees.Scan()
            .WithFilter("attribute_type(#src, {0}) AND attribute_not_exists(#idx)", "B")
            .WithAttribute("#src", "ssn").WithAttribute("#idx", "ssn_idx")
            .ToDynamoDbResponseAsync();
        response.Items.Should().HaveCount(3);
        // another writer replaces the source of one item between the read and the write
        await DynamoDb.UpdateItemAsync(new UpdateItemRequest
        {
            TableName = GuideTableName,
            Key = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = "tenant-a" }, ["sk"] = new() { S = "raced" } },
            UpdateExpression = "SET ssn = :other",
            ExpressionAttributeValues = new() { [":other"] = new AttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) } },
        });
        var written = 0;
        var skipped = 0;
        foreach (var raw in response.Items)
        {
            var employee = await BiE2eGuideEmployee.FromDynamoDbAsync<BiE2eGuideEmployee>(raw, _employees.GetOptions()!.BlobStorageProvider, _employees.GetOptions()!.FieldEncryptor, _employees.GetOptions());
            var stored = await BlindIndexAlgorithm.ComputeStoredValueAsync(
                hasher, "tenant-a", "ssn_idx", BlindIndexNormalization.DigitsOnly, 256, 1, employee.Ssn);
            if (stored is null)
            {
                skippedNoIndexByDesign++;
                continue;
            }
            try
            {
                await _employees.BiE2eGuideEmployees.Update(raw["pk"].S, raw["sk"].S)
                    .Set("SET #idx = :idx")
                    .Where("#src = :src AND attribute_not_exists(#idx)")
                    .WithAttribute("#src", "ssn")
                    .WithAttribute("#idx", "ssn_idx")
                    .WithValue(":idx", stored)
                    .WithValues(values => values[":src"] = raw["ssn"])
                    .ToDynamoDbResponseAsync();
                written++;
            }
            catch (ConditionalCheckFailedException)
            {
                skipped++;
            }
        }
        written.Should().Be(1);
        skipped.Should().Be(1);
        skippedNoIndexByDesign.Should().Be(1);
        (await RawAsync("tenant-a", "nodigits")).Should().NotContainKey("ssn_idx");
        (await RawAsync("tenant-a", "ok"))["ssn_idx"].S.Should().Be(Stored("tenant-a", "ssn_idx", "DigitsOnly", Ssn));
        (await RawAsync("tenant-a", "raced")).Should().NotContainKey("ssn_idx", "the condition held the raw source, so no stale hash was stored");
    }
}
