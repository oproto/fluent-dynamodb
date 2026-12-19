using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Amazon.KeyManagementService;
using NSubstitute;
using Oproto.FluentDynamoDb.ApiConsistencyTests.Entities;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Encryption.Kms;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.FluentResults;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.ApiConsistencyTests.BlindIndex;
/// <summary>
/// Compile-time validation of every pattern of the blind index guide (docs/core-features/searchable-encryption.md): the
/// setup, the writes, the searches, the backfill, the key rotation and the failures. The reference pages are covered by
/// <see cref="BlindIndexApiSurface"/> and <see cref="KmsBlindIndexApiSurface"/>.
/// </summary>
public class BlindIndexGuideApiSurface
{
    private static FluentDynamoDbOptions GuideOptions(IFieldEncryptor fieldEncryptor, byte[] masterKey) =>
        new FluentDynamoDbOptions()
            .WithEncryption(fieldEncryptor)
            .WithBlindIndex(new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = masterKey }));
    [Fact(Skip = "API Surface Validation")]
    public async Task Setup_OptionsAndTenant_ShouldCompile()
    {
        IAmazonDynamoDB client = Substitute.For<IAmazonDynamoDB>();
        IFieldEncryptor fieldEncryptor = Substitute.For<IFieldEncryptor>();
        var masterKey = new byte[32];
        // === Quick start: the encryptor, the hasher of the default provider, and the table ===
        var options = GuideOptions(fieldEncryptor, masterKey);
        var employees = new GuideEmployeesTable(client, "guide-employees", options);
        // === The tenant of the hash: the ambient context id, read when the write or the search runs ===
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        string? tenant = DynamoDbOperationContext.EncryptionContextId;
        // === A hasher that refuses to run without a tenant ===
        var strict = new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = masterKey }, requireContextId: true);
        options = options.WithBlindIndex(strict);
        // === Named providers, selected by [BlindIndex(Provider = "local")] ===
        options = new FluentDynamoDbOptions()
            .WithEncryption(fieldEncryptor)
            .WithBlindIndex(new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = masterKey }))
            .WithBlindIndex("local", new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [2] = masterKey }));
        // === KMS as the default provider: a key id or key ARN, never an alias ===
        const string ssnKeyArn = "arn:aws:kms:us-east-1:123456789012:key/1234abcd-12ab-34cd-56ef-1234567890ab";
        options = new FluentDynamoDbOptions()
            .WithEncryption(fieldEncryptor)
            .WithBlindIndex(new KmsBlindIndexHasher(
                Substitute.For<IAmazonKeyManagementService>(),
                new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = ssnKeyArn }),
                keyVersions: new[] { 1 }));
        await Task.CompletedTask;
    }
    [Fact(Skip = "API Surface Validation")]
    public async Task Writes_PutUpdateBatchAndTransaction_ShouldCompile()
    {
        IAmazonDynamoDB client = Substitute.For<IAmazonDynamoDB>();
        var employees = new GuideEmployeesTable(client, "guide-employees", GuideOptions(Substitute.For<IFieldEncryptor>(), new byte[32]));
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        // === Put: the index is written from the source, the caller never assigns it ===
        var employee = new GuideEmployee { TenantId = "tenant-a", EmployeeId = "e1", Ssn = "123-45-6789", Email = "Ana@Example.com" };
        await employees.GuideEmployees.Put(employee).PutAsync();
        await employees.GuideEmployees.PutAsync(employee);
        // === The index property reads back null ===
        GuideEmployee? read = await employees.GuideEmployees.Get("tenant-a", "e1").GetItemAsync();
        string? ssn = read?.Ssn;
        string? index = read?.SsnIndex;
        // === Batch and transaction puts ===
        await DynamoDbBatch.Write.Add(employees.GuideEmployees.Put(employee)).ExecuteAsync();
        await DynamoDbTransactions.Write.Add(employees.GuideEmployees.Put(employee)).ExecuteAsync();
        // === Update: every assignment form of the source keeps the index in the same request ===
        await employees.GuideEmployees.Update("tenant-a", "e1").Set(x => new GuideEmployeeUpdateModel { Ssn = "987-65-4321" }).UpdateAsync();
        await employees.GuideEmployees.Update("tenant-a", "e1").Set(x => new GuideEmployeeUpdateModel { Ssn = null }).UpdateAsync();
        await employees.GuideEmployees.Update("tenant-a", "e1").Set(x => new GuideEmployeeUpdateModel { Ssn = x.Ssn.Remove() }).UpdateAsync();
        await employees.GuideEmployees.Update("tenant-a", "e1").Set(x => new GuideEmployeeUpdateModel { Ssn = x.Ssn.NoUpdate() }).UpdateAsync();
        // === An update inside a transaction ===
        await DynamoDbTransactions.Write
            .Add(employees.GuideEmployees.Update("tenant-a", "e1").Set(x => new GuideEmployeeUpdateModel { Ssn = "987-65-4321" }))
            .ExecuteAsync();
        // === The update model has no member for the index property; the other properties are unchanged ===
        await employees.GuideEmployees.Update("tenant-a", "e1")
            .Set(x => new GuideEmployeeUpdateModel { Department = "sales", Email = "ana@example.com" })
            .UpdateAsync();
    }
    [Fact(Skip = "API Surface Validation")]
    public async Task Searches_KeyConditionFilterScanAndProjection_ShouldCompile()
    {
        IAmazonDynamoDB client = Substitute.For<IAmazonDynamoDB>();
        var employees = new GuideEmployeesTable(client, "guide-employees", GuideOptions(Substitute.For<IFieldEncryptor>(), new byte[32]));
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        // === A key condition of the GSI, by the source property or by the index property (the plain value, never a hash) ===
        List<GuideEmployee> bySource = await employees.SsnIndex.Query<GuideEmployee>(x => x.Ssn == "123-45-6789").ToListAsync();
        List<GuideEmployee> byIndexProperty = await employees.SsnIndex.Query<GuideEmployee>(x => x.SsnIndex == "123 45 6789").ToListAsync();
        // === A filter of a query: it reads everything that the key condition covers ===
        List<GuideEmployee> byFilter = await employees.GuideEmployees.Query(x => x.TenantId == "tenant-a")
            .WithFilter(x => x.Email == "ana@example.com")
            .ToListAsync();
        // === A filter of a scan (the entity is [Scannable]), with other conditions joined by && ===
        List<GuideEmployee> byScan = await employees.GuideEmployees.Scan()
            .WithFilter(x => x.Ssn == "123-45-6789" && x.Department == "sales")
            .ToListAsync();
        // === A projection that lists the source answers the same search ===
        List<GuideEmployeeSummary> summaries = await employees.GuideEmployees.Query(x => x.TenantId == "tenant-a")
            .WithFilter(x => x.Ssn == "123-45-6789")
            .ToListAsync<GuideEmployee, GuideEmployeeSummary>();
        List<GuideEmployeeSummary> viaIndex = await employees.SsnIndex.Query<GuideEmployeeSummary>(x => x.Ssn == "123-45-6789").ToListAsync();
        // === A search is a search of the null checks too: these test the encrypted attribute itself and hash nothing ===
        List<GuideEmployee> withSsn = await employees.GuideEmployees.Scan().WithFilter(x => x.Ssn.AttributeExists()).ToListAsync();
        List<GuideEmployee> withoutIndex = await employees.GuideEmployees.Scan().WithFilter(x => x.SsnIndex.AttributeNotExists()).ToListAsync();
        // === FluentResults terminals inherit the rows of the terminals they call ===
        var result = await employees.GuideEmployees.Query(x => x.TenantId == "tenant-a")
            .WithFilter(x => x.Ssn == "123-45-6789")
            .ToListAsyncResult();
        bool failed = result.IsFailed;
    }
    [Fact(Skip = "API Surface Validation")]
    public async Task Paging_ShortPageAndContinuation_ShouldCompile()
    {
        IAmazonDynamoDB client = Substitute.For<IAmazonDynamoDB>();
        var employees = new GuideEmployeesTable(client, "guide-employees", GuideOptions(Substitute.For<IFieldEncryptor>(), new byte[32]));
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        // === A page can be short, or empty, while DynamoDB has more: continue with the key that DynamoDB returned ===
        var matches = new List<GuideEmployee>();
        Dictionary<string, AttributeValue>? startKey = null;
        do
        {
            var query = employees.SsnIndex.Query<GuideEmployee>(x => x.Ssn == "123-45-6789").Take(50);
            if (startKey != null)
            {
                query = query.StartAt(startKey);
            }
            matches.AddRange(await query.ToListAsync());
            startKey = query.Response?.LastEvaluatedKey is { Count: > 0 } key ? key : null;
        }
        while (startKey != null);
        // === The response numbers are DynamoDB's ===
        var one = employees.SsnIndex.Query<GuideEmployee>(x => x.Ssn == "123-45-6789");
        await one.ToListAsync();
        int? resultCount = one.Response?.ResultCount;
        int? scannedCount = one.Response?.ScannedCount;
        bool hasMore = one.Response?.HasMorePages ?? false;
    }
    [Fact(Skip = "API Surface Validation")]
    public async Task Failures_ExceptionsOfTheGuide_ShouldCompile()
    {
        IAmazonDynamoDB client = Substitute.For<IAmazonDynamoDB>();
        var employees = new GuideEmployeesTable(client, "guide-employees", GuideOptions(Substitute.For<IFieldEncryptor>(), new byte[32]));
        // A shape that cannot be searched, a hasher that fails, a terminal that cannot check the items
        try
        {
            await employees.GuideEmployees.Scan().WithFilter(x => x.Ssn != "123-45-6789").ToListAsync();
        }
        catch (UnsupportedExpressionException ex)
        {
            _ = ex.Message;
        }
        catch (BlindIndexException ex)
        {
            _ = ex.Message;
        }
        catch (InvalidOperationException ex)
        {
            _ = ex.Message;
        }
        // The terminals that are rejected for a search
        try
        {
            await employees.GuideEmployees.Scan().WithFilter(x => x.Ssn == "123-45-6789").Count().ToDynamoDbResponseAsync();
            await employees.GuideEmployees.Scan().WithFilter(x => x.Ssn == "123-45-6789").ToCompositeEntityListAsync<GuideEmployee>();
        }
        catch (InvalidOperationException ex)
        {
            _ = ex.Message;
        }
    }
    [Fact(Skip = "API Surface Validation")]
    public async Task WritesThatDoNotMaintainTheIndex_ComputeItYourself_ShouldCompile()
    {
        IAmazonDynamoDB client = Substitute.For<IAmazonDynamoDB>();
        var options = GuideOptions(Substitute.For<IFieldEncryptor>(), new byte[32]);
        var employees = new GuideEmployeesTable(client, "guide-employees", options);
        IBlindIndexHasher hasher = options.GetBlindIndexHasher(null)!;
        // === The text a blind index stores for a value, with the label, normalizer, bits and key version of the declaration ===
        string? stored = await BlindIndexAlgorithm.ComputeStoredValueAsync(
            hasher, DynamoDbOperationContext.EncryptionContextId, "ssn_idx", BlindIndexNormalization.DigitsOnly, 256, 1, "123-45-6789");
        // === A raw item: the caller writes the encrypted source and the index in the same request ===
        var item = new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = "tenant-a" },
            ["sk"] = new AttributeValue { S = "e2" },
            ["ssn"] = new AttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) },
        };
        if (stored != null)
        {
            item["ssn_idx"] = new AttributeValue { S = stored };
        }
        await employees.GuideEmployees.Put(new GuideEmployee()).WithItem(item).PutAsync();
    }
    [Fact(Skip = "API Surface Validation")]
    public async Task Backfill_ScanPutBackAndConditionedIndexWrite_ShouldCompile()
    {
        IAmazonDynamoDB client = Substitute.For<IAmazonDynamoDB>();
        var options = GuideOptions(Substitute.For<IFieldEncryptor>(), new byte[32]);
        var employees = new GuideEmployeesTable(client, "guide-employees", options);
        // === One tenant at a time: the ambient context id is the tenant of the decryption and of the hash ===
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        // === The items of the tenant that have an encrypted source (a binary attribute) and no index attribute yet ===
        Dictionary<string, AttributeValue>? startKey = null;
        do
        {
            var query = employees.GuideEmployees.Query(x => x.TenantId == "tenant-a")
                .WithFilter("attribute_type(#src, {0}) AND attribute_not_exists(#idx)", "B")
                .WithAttribute("#src", "ssn")
                .WithAttribute("#idx", "ssn_idx")
                .Take(100);
            if (startKey != null)
            {
                query = query.StartAt(startKey);
            }
            // The raw response of a query that holds no search: the items as stored, with the encrypted source as binary
            QueryResponse response = await query.ToDynamoDbResponseAsync();
            foreach (Dictionary<string, AttributeValue> raw in response.Items)
            {
                // The entity, decrypted with the options of the table and the ambient tenant
                GuideEmployee employee = await GuideEmployee.FromDynamoDbAsync<GuideEmployee>(raw, options.BlobStorageProvider, options.FieldEncryptor, options);
                // === Put the item back: the mapper recomputes every declared index (only without concurrent writers) ===
                await employees.GuideEmployees.Put(employee).PutAsync();
                // === Or write the index attribute alone, only while the raw source is unchanged ===
                string? stored = await BlindIndexAlgorithm.ComputeStoredValueAsync(
                    options.GetBlindIndexHasher(null)!, "tenant-a", "ssn_idx", BlindIndexNormalization.DigitsOnly, 256, 1, employee.Ssn);
                try
                {
                    await employees.GuideEmployees.Update(raw["pk"].S, raw["sk"].S)
                        .Set("SET #idx = :idx")
                        .Where("#src = :src AND attribute_not_exists(#idx)")
                        .WithAttribute("#src", "ssn")
                        .WithAttribute("#idx", "ssn_idx")
                        .WithValue(":idx", stored)
                        .WithValues(values => values[":src"] = raw["ssn"])
                        .ToDynamoDbResponseAsync();
                }
                catch (ConditionalCheckFailedException)
                {
                    // another writer changed the item: skip it and find it again on the next pass
                }
            }
            startKey = response.LastEvaluatedKey is { Count: > 0 } key ? key : null;
        }
        while (startKey != null);
    }
    [Fact(Skip = "API Surface Validation")]
    public async Task Rotation_TwoIndexesOneSource_ShouldCompile()
    {
        IAmazonDynamoDB client = Substitute.For<IAmazonDynamoDB>();
        var masterKey = new byte[32];
        // === Step 2: the hasher offers both key versions ===
        var options = new FluentDynamoDbOptions()
            .WithEncryption(Substitute.For<IFieldEncryptor>())
            .WithBlindIndex(new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = masterKey, [2] = masterKey }));
        var employees = new GuideRotatingEmployeesTable(client, "guide-rotating-employees", options);
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        // === While both are declared, a write computes both hashes ===
        await employees.GuideRotatingEmployees.Put(new GuideRotatingEmployee { TenantId = "tenant-a", EmployeeId = "e1", Ssn = "123-45-6789" }).PutAsync();
        await employees.GuideRotatingEmployees.Update("tenant-a", "e1")
            .Set(x => new GuideRotatingEmployeeUpdateModel { Ssn = "987-65-4321" })
            .UpdateAsync();
        // === A search names one index property: one hash, one request ===
        List<GuideRotatingEmployee> old = await employees.SsnIndex.Query<GuideRotatingEmployee>(x => x.SsnIndex == "123-45-6789").ToListAsync();
        List<GuideRotatingEmployee> current = await employees.SsnIndexV2.Query<GuideRotatingEmployee>(x => x.SsnIndexV2 == "123-45-6789").ToListAsync();
        // === During the backfill window the application merges its own two searches ===
        List<GuideRotatingEmployee> merged = old.Concat(current)
            .GroupBy(e => (e.TenantId, e.EmployeeId))
            .Select(g => g.First())
            .ToList();
        // === Step 3: the items that lack the new index ===
        var missing = await employees.GuideRotatingEmployees.Scan()
            .WithFilter("attribute_type(#src, {0}) AND attribute_not_exists(#idx)", "B")
            .WithAttribute("#src", "ssn")
            .WithAttribute("#idx", "ssn_idx_v2")
            .ToListAsync();
        // === Step 4: put each item back; the old index is rewritten with the same text ===
        foreach (var employee in missing)
        {
            await employees.GuideRotatingEmployees.Put(employee).PutAsync();
        }
        // === The source of two bound indexes is ambiguous: this throws UnsupportedExpressionException ===
        try
        {
            employees.SsnIndexV2.Query<GuideRotatingEmployee>(x => x.Ssn == "123-45-6789");
        }
        catch (UnsupportedExpressionException ex)
        {
            _ = ex.Message;
        }
        // === The ambient tenant is restored after a loop over tenants ===
        string? previous = DynamoDbOperationContext.EncryptionContextId;
        try
        {
            foreach (var tenantId in new[] { "tenant-a", "tenant-b" })
            {
                DynamoDbOperationContext.EncryptionContextId = tenantId;
                var tenantItems = await employees.GuideRotatingEmployees.Query(x => x.TenantId == tenantId).ToListAsync();
            }
        }
        finally
        {
            DynamoDbOperationContext.EncryptionContextId = previous;
        }
    }
    [Fact(Skip = "API Surface Validation")]
    public async Task Rotation_SwitchFromKmsToLocal_ShouldCompile()
    {
        IAmazonDynamoDB client = Substitute.For<IAmazonDynamoDB>();
        const string ssnKeyArn = "arn:aws:kms:us-east-1:123456789012:key/1234abcd-12ab-34cd-56ef-1234567890ab";
        var masterKeyV2 = new byte[32];
        // The default provider is the old one (KMS, version 1); the provider "local" has version 2
        var options = new FluentDynamoDbOptions()
            .WithEncryption(Substitute.For<IFieldEncryptor>())
            .WithBlindIndex(new KmsBlindIndexHasher(
                Substitute.For<IAmazonKeyManagementService>(),
                new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = ssnKeyArn }),
                new[] { 1 }))
            .WithBlindIndex("local", new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [2] = masterKeyV2 }));
        var employees = new GuideSwitchingEmployeesTable(client, "guide-switching-employees", options);
        await employees.GuideSwitchingEmployees
            .Put(new GuideSwitchingEmployee { TenantId = "tenant-a", EmployeeId = "e1", Ssn = "123-45-6789" })
            .PutAsync();
        // After the switch the search uses the local provider only
        List<GuideSwitchingEmployee> found = await employees.SsnIndexV2.Query<GuideSwitchingEmployee>(x => x.SsnIndexV2 == "123-45-6789").ToListAsync();
    }
    [Fact(Skip = "API Surface Validation")]
    public async Task CreateTable_TheGsiOfTheIndexIsCreated_ShouldCompile()
    {
        IAmazonDynamoDB client = Substitute.For<IAmazonDynamoDB>();
        // The GSI of the index property is declared with [GsiPartitionKey]; CreateTableAsync builds it with the other indexes
        var result = await GuideEmployeesTable.CreateTableAsync(client, "test-guide-employees");
        // The metadata of the generated entity carries the declaration of each index
        var metadata = GuideEmployee.GetEntityMetadata();
        var declared = metadata.Properties.Where(p => p.BlindIndex != null).Select(p => p.BlindIndex!.Label).ToList();
    }
}
