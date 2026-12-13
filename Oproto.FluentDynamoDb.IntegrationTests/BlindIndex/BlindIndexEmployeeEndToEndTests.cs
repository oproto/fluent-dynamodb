using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Pagination;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

namespace Oproto.FluentDynamoDb.IntegrationTests.BlindIndex;

/// <summary>
/// The whole blind index feature the way a user meets it (DynamoDB Local): an employee with two encrypted sources, a bound index
/// for each (<c>Ssn</c> with <c>DigitsOnly</c>, <c>Email</c> with <c>Email</c>) and a GSI for each, created by the generated
/// <c>CreateTableAsync</c>. Every stored index text is read raw from the table and compared with <see cref="SpecVector"/>, an
/// independent recomputation from the published algorithm, and with the literals V08, V10 and V14 of the specification.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "BlindIndex")]
public class BlindIndexEmployeeEndToEndTests : IntegrationTestBase
{
    private const string Ssn = "123-45-6789";
    private const string Email = "  Alice@Example.COM ";
    // Vector V08 (label ssn_idx, DigitsOnly) for Ssn and V10 (label email_idx, Email) for Email, no tenant
    private const string V08 = "4dfd469eff1a42f1fc3b0dc9fdfe6a541537f6249720dc75d23f75002d5f21dd";
    private const string V10 = "bba61299360642416e2ad4ef87edf6c4282698c74b9c7a696a37d72403fc81bc";
    // Vector V14 (label email_idx, Email) for "ÄÖ@Example.COM"
    private const string V14 = "36e5dcdc6a2d1b5e723b0cbdb3cc85cd75ff4c1caca8c7600a350d6330141170";

    private readonly BiE2eXorEncryptor _encryptor = new();
    private BiE2eEmployeeTable _table = null!;

    public BlindIndexEmployeeEndToEndTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }

    private string EmployeeTableName => TableName + "_e";

    public override async Task InitializeAsync()
    {
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = null;
        await BiE2eEmployeeTable.CreateTableAsync(DynamoDb, EmployeeTableName, new TableCreationOptions { WaitForActive = true });
        var options = new FluentDynamoDbOptions()
            .WithEncryption(_encryptor)
            .WithBlindIndex(new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = SpecVector.Mk1 }));
        _table = new BiE2eEmployeeTable(DynamoDb, EmployeeTableName, options);
    }

    public override async Task DisposeAsync()
    {
        DynamoDbOperationContext.Clear();
        try { await DynamoDb.DeleteTableAsync(EmployeeTableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }

    private static BiE2eEmployee Emp(string pk, string? ssn = Ssn, string? email = Email, string? name = null) =>
        new() { Pk = pk, Ssn = ssn, Email = email, Name = name };

    private async Task<Dictionary<string, AttributeValue>> RawAsync(string pk) =>
        (await DynamoDb.GetItemAsync(new GetItemRequest
        {
            TableName = EmployeeTableName,
            Key = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } },
            ConsistentRead = true,
        })).Item;

    private async Task RawUpdateAsync(string pk, string expression, Dictionary<string, AttributeValue>? values = null) =>
        await DynamoDb.UpdateItemAsync(new UpdateItemRequest
        {
            TableName = EmployeeTableName,
            Key = new() { ["pk"] = new() { S = pk } },
            UpdateExpression = expression,
            ExpressionAttributeValues = values,
        });

    private async Task<List<string>> RawGsiAsync(string index, string attribute, string value) =>
        (await DynamoDb.QueryAsync(new QueryRequest
        {
            TableName = EmployeeTableName,
            IndexName = index,
            KeyConditionExpression = "#a = :v",
            ExpressionAttributeNames = new() { ["#a"] = attribute },
            ExpressionAttributeValues = new() { [":v"] = new() { S = value } },
        })).Items.Select(i => i["pk"].S).OrderBy(p => p, StringComparer.Ordinal).ToList();

    private async Task<List<string>> RawGsiScanAsync(string index) =>
        (await DynamoDb.ScanAsync(new ScanRequest { TableName = EmployeeTableName, IndexName = index }))
            .Items.Select(i => i["pk"].S).OrderBy(p => p, StringComparer.Ordinal).ToList();

    private static string? ExpectedSsn(string? input, string? tenant = null) =>
        SpecVector.Stored(SpecVector.Mk1, tenant, "ssn_idx", "DigitsOnly", 256, input);

    private static string? ExpectedEmail(string? input, string? tenant = null) =>
        SpecVector.Stored(SpecVector.Mk1, tenant, "email_idx", "Email", 256, input);

    /// <summary>Reads the raw item and compares both index attributes with the independent recomputation (absent when it gives no index).</summary>
    private async Task<Dictionary<string, AttributeValue>> AssertStoredAsync(string pk, string? ssn, string? email, string? tenant = null)
    {
        var raw = await RawAsync(pk);
        AssertAttribute(raw, "ssn_idx", ExpectedSsn(ssn, tenant));
        AssertAttribute(raw, "email_idx", ExpectedEmail(email, tenant));
        foreach (var (source, input) in new[] { ("ssn", ssn), ("email", email) })
        {
            if (input != null)
            {
                raw[source].B.Should().NotBeNull($"'{source}' is stored as ciphertext");
                raw[source].S.Should().BeNull($"'{source}' is never stored as plain text");
            }
        }
        return raw;
    }

    private static void AssertAttribute(Dictionary<string, AttributeValue> raw, string attribute, string? expected)
    {
        if (expected == null)
        {
            raw.Should().NotContainKey(attribute);
        }
        else
        {
            raw.Should().ContainKey(attribute);
            raw[attribute].S.Should().Be(expected, $"'{attribute}' equals the recomputation from the specification");
        }
    }

    private async Task<List<string>> PksAsync(IEnumerable<BiE2eEmployee> items) => await Task.FromResult(items.Select(i => i.Pk).OrderBy(p => p, StringComparer.Ordinal).ToList());

    // ----- the whole life of an item -----

    [Fact]
    public async Task ALifecycle_PutSearchUpdateSearchDelete_BehavesAsAUserExpects()
    {
        await _table.BiE2eEmployees.Put(Emp("alice", name: "Alice")).PutAsync();
        await _table.BiE2eEmployees.Put(Emp("bob", "987-65-4321", "bob@example.com", "Bob")).PutAsync();
        await AssertStoredAsync("alice", Ssn, Email);

        var bySsn = await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == "123456789").ToListAsync();
        var byEmail = await _table.EmailIndex.Query<BiE2eEmployee>(x => x.Email == "ALICE@example.com").ToListAsync();
        bySsn.Should().ContainSingle().Which.Name.Should().Be("Alice");
        byEmail.Should().ContainSingle().Which.Ssn.Should().Be(Ssn, "the encrypted source decrypts in a search result");

        await _table.BiE2eEmployees.Update("alice").Set(x => new BiE2eEmployeeUpdateModel { Ssn = "555-66-7777" }).UpdateAsync();
        await AssertStoredAsync("alice", "555-66-7777", Email);
        (await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == Ssn).ToListAsync()).Should().BeEmpty("the old value no longer matches");
        (await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == "555 66 7777").ToListAsync()).Should().ContainSingle().Which.Pk.Should().Be("alice");
        (await _table.EmailIndex.Query<BiE2eEmployee>(x => x.Email == "alice@example.com").ToListAsync()).Should().ContainSingle("the other index is untouched");

        await _table.BiE2eEmployees.Delete("alice").DeleteAsync();
        (await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == "555-66-7777").ToListAsync()).Should().BeEmpty();
        (await _table.EmailIndex.Query<BiE2eEmployee>(x => x.Email == "alice@example.com").ToListAsync()).Should().BeEmpty();
        (await _table.EmailIndex.Query<BiE2eEmployee>(x => x.Email == "bob@example.com").ToListAsync()).Should().ContainSingle().Which.Pk.Should().Be("bob");
    }

    // ----- Put -----

    [Fact]
    public async Task Put_StoresBothIndexesAsTheSpecVectors_AndTheItemDecryptsAndReadsNullIndexes()
    {
        await _table.BiE2eEmployees.Put(Emp("alice", name: "Alice")).PutAsync();

        var raw = await AssertStoredAsync("alice", Ssn, Email);
        raw["ssn_idx"].S.Should().Be(V08, "vector V08 of the specification");
        raw["email_idx"].S.Should().Be(V10, "vector V10 of the specification");
        var read = await _table.BiE2eEmployees.Get("alice").GetItemAsync();
        read!.Ssn.Should().Be(Ssn);
        read.Email.Should().Be(Email, "the stored source is not normalized, only the index is");
        read.SsnIndex.Should().BeNull("the hash is not the value");
        read.EmailIndex.Should().BeNull();
    }

    [Fact]
    public async Task Put_OfANullSourceAndOfASourceEmptyAfterNormalization_WritesNoIndexAttribute_AndTheItemIsNotInThatGsi()
    {
        await _table.BiE2eEmployees.Put(Emp("na", ssn: "n/a", email: null)).PutAsync();
        await _table.BiE2eEmployees.Put(Emp("alice")).PutAsync();

        var raw = await AssertStoredAsync("na", "n/a", null);
        raw.Should().ContainKey("ssn", "the source is stored, only its index is absent").And.NotContainKey("email");
        raw.Should().NotContainKey("ssn_idx").And.NotContainKey("email_idx");
        (await RawGsiScanAsync("ssn-index")).Should().Equal("alice");
        (await RawGsiScanAsync("email-index")).Should().Equal("alice");
    }

    // ----- Update: set, null, Remove, NoUpdate -----

    [Fact]
    public async Task Update_AssigningTheSource_RecomputesThatIndexOnly()
    {
        await _table.BiE2eEmployees.Put(Emp("alice")).PutAsync();
        var emailBefore = (await RawAsync("alice"))["email_idx"].S;

        await _table.BiE2eEmployees.Update("alice").Set(x => new BiE2eEmployeeUpdateModel { Email = "NEW@Example.com " }).UpdateAsync();

        var raw = await AssertStoredAsync("alice", Ssn, "NEW@Example.com ");
        raw["ssn_idx"].S.Should().Be(V08, "the index of the source that was not assigned is unchanged");
        raw["email_idx"].S.Should().NotBe(emailBefore);
        (await RawGsiAsync("email-index", "email_idx", emailBefore)).Should().BeEmpty();
    }

    [Fact]
    public async Task Update_AssigningNull_StoresNullAndRemovesOnlyThatIndex_AndTheItemLeavesThatGsi()
    {
        await _table.BiE2eEmployees.Put(Emp("alice")).PutAsync();

        await _table.BiE2eEmployees.Update("alice").Set(x => new BiE2eEmployeeUpdateModel { Ssn = null }).UpdateAsync();

        var raw = await AssertStoredAsync("alice", null, Email);
        raw["ssn"].NULL.Should().BeTrue("a null assignment stores DynamoDB NULL in the source");
        raw["email_idx"].S.Should().Be(V10);
        (await RawGsiScanAsync("ssn-index")).Should().BeEmpty();
        (await RawGsiScanAsync("email-index")).Should().Equal("alice");
    }

    [Fact]
    public async Task Update_Remove_RemovesTheSourceAndItsIndexOnly()
    {
        await _table.BiE2eEmployees.Put(Emp("alice", name: "Alice")).PutAsync();

        await _table.BiE2eEmployees.Update("alice").Set(x => new BiE2eEmployeeUpdateModel { Email = x.Email.Remove() }).UpdateAsync();

        var raw = await AssertStoredAsync("alice", Ssn, null);
        raw.Should().NotContainKey("email").And.NotContainKey("email_idx");
        raw["ssn_idx"].S.Should().Be(V08);
        raw["name"].S.Should().Be("Alice");
    }

    [Fact]
    public async Task Update_NoUpdate_AndAnUpdateOfTheName_LeaveBothIndexesUntouched()
    {
        await _table.BiE2eEmployees.Put(Emp("alice", name: "Alice")).PutAsync();
        var before = await RawAsync("alice");

        await _table.BiE2eEmployees.Update("alice").Set(x => new BiE2eEmployeeUpdateModel { Ssn = x.Ssn.NoUpdate(), Email = x.Email.NoUpdate(), Name = "Alicia" }).UpdateAsync();
        var afterNoUpdate = await AssertStoredAsync("alice", Ssn, Email);
        await _table.BiE2eEmployees.Update("alice").Set(x => new BiE2eEmployeeUpdateModel { Name = "Alice B" }).UpdateAsync();
        var afterName = await AssertStoredAsync("alice", Ssn, Email);

        afterNoUpdate["name"].S.Should().Be("Alicia");
        afterName["name"].S.Should().Be("Alice B");
        foreach (var raw in new[] { afterNoUpdate, afterName })
        {
            raw["ssn"].B.ToArray().Should().Equal(before["ssn"].B.ToArray(), "the ciphertext is not rewritten");
            raw["ssn_idx"].S.Should().Be(before["ssn_idx"].S);
            raw["email_idx"].S.Should().Be(before["email_idx"].S);
        }
    }

    // ----- batch and transaction -----

    [Fact]
    public async Task BatchPut_WritesTheSameTextAsPut()
    {
        await _table.BiE2eEmployees.Put(Emp("single")).PutAsync();

        await DynamoDbBatch.Write
            .Add(_table.BiE2eEmployees.Put(Emp("batch1")))
            .Add(_table.BiE2eEmployees.Put(Emp("batch2")))
            .ExecuteAsync();

        var single = await AssertStoredAsync("single", Ssn, Email);
        foreach (var pk in new[] { "batch1", "batch2" })
        {
            var raw = await AssertStoredAsync(pk, Ssn, Email);
            raw["ssn_idx"].S.Should().Be(single["ssn_idx"].S);
            raw["email_idx"].S.Should().Be(single["email_idx"].S);
        }
        (await RawGsiAsync("ssn-index", "ssn_idx", V08)).Should().Equal("batch1", "batch2", "single");
    }

    [Fact]
    public async Task TransactionPut_AndTransactionUpdate_WriteTheSameTextAsPut()
    {
        await _table.BiE2eEmployees.Put(Emp("old", ssn: "000-00-0000", email: "old@example.com")).PutAsync();

        await DynamoDbTransactions.Write
            .Add(_table.BiE2eEmployees.Put(Emp("tx-put")))
            .Add(_table.BiE2eEmployees.Update("old").Set(x => new BiE2eEmployeeUpdateModel { Ssn = Ssn, Email = Email }))
            .Add(_table.BiE2eEmployees.Update("tx-new").Set(x => new BiE2eEmployeeUpdateModel { Ssn = Ssn, Email = Email }))
            .ExecuteAsync();

        foreach (var pk in new[] { "tx-put", "old", "tx-new" })
        {
            var raw = await AssertStoredAsync(pk, Ssn, Email);
            raw["ssn_idx"].S.Should().Be(V08);
            raw["email_idx"].S.Should().Be(V10);
        }
        (await RawGsiAsync("email-index", "email_idx", V10)).Should().Equal("old", "tx-new", "tx-put");
        (await _table.BiE2eEmployees.Get("old").GetItemAsync())!.Ssn.Should().Be(Ssn);
    }

    // ----- read, modify, Put -----

    [Fact]
    public async Task ReadModifyPut_KeepsBothIndexes_AndHealsAStaleOne()
    {
        await _table.BiE2eEmployees.Put(Emp("alice", name: "Alice")).PutAsync();
        // a writer that does not know the indexes: one removed, one overwritten with a wrong text
        await RawUpdateAsync("alice", "REMOVE ssn_idx SET email_idx = :stale", new() { [":stale"] = new() { S = "0000" } });
        (await RawGsiAsync("ssn-index", "ssn_idx", V08)).Should().BeEmpty();

        var read = await _table.BiE2eEmployees.Get("alice").GetItemAsync();
        read!.SsnIndex.Should().BeNull();
        read.Name = "Alice B";
        await _table.BiE2eEmployees.Put(read).PutAsync();

        var raw = await AssertStoredAsync("alice", Ssn, Email);
        raw["name"].S.Should().Be("Alice B");
        (await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == Ssn).ToListAsync()).Should().ContainSingle().Which.Pk.Should().Be("alice");
    }

    // ----- search by source and by index property -----

    [Fact]
    public async Task SearchBySource_ThroughTheGsi_FindsTheItem_ForEachIndex()
    {
        await _table.BiE2eEmployees.Put(Emp("alice")).PutAsync();
        await _table.BiE2eEmployees.Put(Emp("bob", "987-65-4321", "bob@example.com")).PutAsync();

        var bySsn = await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == Ssn).ToListAsync();
        var byEmail = await _table.EmailIndex.Query<BiE2eEmployee>(x => x.Email == Email).ToListAsync();

        foreach (var found in new[] { bySsn, byEmail })
        {
            var item = found.Should().ContainSingle().Subject;
            item.Pk.Should().Be("alice");
            item.Ssn.Should().Be(Ssn);
            item.Email.Should().Be(Email);
            item.SsnIndex.Should().BeNull();
            item.EmailIndex.Should().BeNull();
        }
    }

    [Fact]
    public async Task SearchByIndexProperty_ThroughTheGsi_FindsTheItem()
    {
        await _table.BiE2eEmployees.Put(Emp("alice")).PutAsync();
        await _table.BiE2eEmployees.Put(Emp("bob", "987-65-4321", "bob@example.com")).PutAsync();

        var bySsn = await _table.SsnIndex.Query<BiE2eEmployee>(x => x.SsnIndex == Ssn).ToListAsync();
        var byEmail = await _table.EmailIndex.Query<BiE2eEmployee>(x => x.EmailIndex == "alice@example.com").ToListAsync();

        bySsn.Should().ContainSingle().Which.Pk.Should().Be("alice");
        byEmail.Should().ContainSingle().Which.Pk.Should().Be("alice");
    }

    [Fact]
    public async Task SearchByFilter_OfAQueryAndOfAScan_FindsTheItem_AlsoWithAnOrdinaryFilter()
    {
        await _table.BiE2eEmployees.Put(Emp("alice", name: "Alice")).PutAsync();
        await _table.BiE2eEmployees.Put(Emp("twin", name: "Twin")).PutAsync();
        await _table.BiE2eEmployees.Put(Emp("bob", "987-65-4321", "bob@example.com", "Bob")).PutAsync();

        var byQuery = await _table.BiE2eEmployees.Query(x => x.Pk == "alice").WithFilter(x => x.Ssn == Ssn).ToListAsync();
        var byScan = await _table.BiE2eEmployees.Scan().WithFilter(x => x.EmailIndex == "alice@example.com" && x.Name == "Alice").ToListAsync();
        var bySourceScan = await _table.BiE2eEmployees.Scan().WithFilter(x => x.Email == Email).ToListAsync();
        var wrongName = await _table.BiE2eEmployees.Query(x => x.Pk == "alice").WithFilter(x => x.Ssn == Ssn && x.Name == "Twin").ToListAsync();

        byQuery.Should().ContainSingle().Which.Pk.Should().Be("alice");
        byScan.Should().ContainSingle().Which.Pk.Should().Be("alice");
        (await PksAsync(bySourceScan)).Should().Equal("alice", "twin");
        wrongName.Should().BeEmpty();
    }

    // ----- normalization -----

    [Fact]
    public async Task Normalization_FormattingAndCaseDifferences_StoreTheSameText_AndFindTheSameItem()
    {
        await _table.BiE2eEmployees.Put(Emp("dashes", "123-45-6789", "alice@example.com")).PutAsync();
        await _table.BiE2eEmployees.Put(Emp("spaces", "123 45 6789", "ALICE@EXAMPLE.COM")).PutAsync();
        await _table.BiE2eEmployees.Put(Emp("padded", " (123)-45-6789 ", "\talice@Example.com\n")).PutAsync();

        foreach (var pk in new[] { "dashes", "spaces", "padded" })
        {
            var raw = (await RawAsync(pk));
            raw["ssn_idx"].S.Should().Be(V08);
            raw["email_idx"].S.Should().Be(V10);
        }
        foreach (var variant in new[] { "123456789", "123-45-6789", "123 45 6789", "(123)-45-6789", "ssn: 123456789" })
        {
            var found = await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == variant).ToListAsync();
            (await PksAsync(found)).Should().Equal(new[] { "dashes", "padded", "spaces" }, $"'{variant}' normalizes to the digits");
        }
        foreach (var variant in new[] { "alice@example.com", "ALICE@example.com", "  alice@EXAMPLE.com " })
        {
            var found = await _table.EmailIndex.Query<BiE2eEmployee>(x => x.Email == variant).ToListAsync();
            (await PksAsync(found)).Should().Equal(new[] { "dashes", "padded", "spaces" }, $"'{variant}' normalizes to lowercase without the padding");
        }
        // a different digit is another index value
        (await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == "123-45-6780").ToListAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Normalization_AsciiLowercaseLeavesNonAsciiAlone_V14()
    {
        await _table.BiE2eEmployees.Put(Emp("umlaut", email: "\u00C4\u00D6@Example.COM")).PutAsync();

        var raw = await AssertStoredAsync("umlaut", Ssn, "\u00C4\u00D6@Example.COM");
        raw["email_idx"].S.Should().Be(V14, "vector V14 of the specification");
        var found = await _table.EmailIndex.Query<BiE2eEmployee>(x => x.Email == "\u00C4\u00D6@example.com").ToListAsync();
        var otherCase = await _table.EmailIndex.Query<BiE2eEmployee>(x => x.Email == "\u00E4\u00F6@example.com").ToListAsync();

        found.Should().ContainSingle().Which.Pk.Should().Be("umlaut");
        otherCase.Should().BeEmpty("only A to Z are lowercased: the lowercase umlauts are another value");
    }

    // ----- tenants -----

    [Fact]
    public async Task Tenants_SameValue_StoreTheirOwnVectors_AndNeverCrossFind()
    {
        foreach (var (pk, tenant) in new[] { ("a", "tenant-a"), ("b", "tenant-b"), ("none", (string?)null) })
        {
            DynamoDbOperationContext.EncryptionContextId = tenant;
            await _table.BiE2eEmployees.Put(Emp(pk)).PutAsync();
        }

        (await AssertStoredAsync("a", Ssn, Email, "tenant-a"))["ssn_idx"].S.Should().NotBe(V08);
        (await AssertStoredAsync("b", Ssn, Email, "tenant-b"))["ssn_idx"].S.Should().NotBe(V08);
        (await AssertStoredAsync("none", Ssn, Email))["ssn_idx"].S.Should().Be(V08);
        // the reused builder, searched under each tenant in turn
        var builder = _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == Ssn);
        var found = new Dictionary<string, List<string>>();
        foreach (var tenant in new[] { "tenant-a", "tenant-b", null, "tenant-c" })
        {
            DynamoDbOperationContext.EncryptionContextId = tenant;
            found[tenant ?? "(none)"] = (await builder.ToListAsync()).Select(i => i.Pk).ToList();
        }

        found["tenant-a"].Should().Equal("a");
        found["tenant-b"].Should().Equal("b");
        found["(none)"].Should().Equal("none");
        found["tenant-c"].Should().BeEmpty();
    }

    [Fact]
    public async Task ATenantChangeBetweenWriteAndSearch_FindsNothing_UntilTheTenantIsRestored()
    {
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        await _table.BiE2eEmployees.Put(Emp("alice")).PutAsync();

        DynamoDbOperationContext.EncryptionContextId = "tenant-b";
        var wrongTenant = await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == Ssn).ToListAsync();
        DynamoDbOperationContext.EncryptionContextId = null;
        var noTenant = await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == Ssn).ToListAsync();
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        var restored = await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == Ssn).ToListAsync();

        wrongTenant.Should().BeEmpty();
        noTenant.Should().BeEmpty();
        restored.Should().ContainSingle().Which.Pk.Should().Be("alice");
    }

    [Fact]
    public async Task AWhitespaceOnlyTenant_IsTheSameAsNoTenant_V23()
    {
        DynamoDbOperationContext.EncryptionContextId = " \t\u00A0\u3000";
        await _table.BiE2eEmployees.Put(Emp("alice")).PutAsync();

        (await AssertStoredAsync("alice", Ssn, Email))["ssn_idx"].S.Should().Be(V08, "a white-space-only tenant id means no tenant");
        DynamoDbOperationContext.EncryptionContextId = null;
        var found = await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == Ssn).ToListAsync();
        found.Should().ContainSingle().Which.Pk.Should().Be("alice");
    }

    // ----- absent and stale indexes -----

    [Fact]
    public async Task AnItemWithoutTheIndex_IsMissedBySearch_AndFoundByTheDocumentedMissingIndexScan_AndAPutBackRepairsIt()
    {
        await _table.BiE2eEmployees.Put(Emp("fresh")).PutAsync();
        await _table.BiE2eEmployees.Put(Emp("legacy")).PutAsync();
        await _table.BiE2eEmployees.Put(Emp("cleared")).PutAsync();
        await _table.BiE2eEmployees.Put(Emp("nosource", ssn: null)).PutAsync();
        // "legacy" was written by a writer that did not know the index; "cleared" has a source that was set to NULL
        await RawUpdateAsync("legacy", "REMOVE ssn_idx");
        await _table.BiE2eEmployees.Update("cleared").Set(x => new BiE2eEmployeeUpdateModel { Ssn = null }).UpdateAsync();

        var viaGsi = await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == Ssn).ToListAsync();
        var viaScan = await _table.BiE2eEmployees.Scan().WithFilter(x => x.Ssn == Ssn).ToListAsync();
        var missing = await DynamoDb.ScanAsync(new ScanRequest
        {
            TableName = EmployeeTableName,
            FilterExpression = "attribute_type(#src, :b) AND attribute_not_exists(#idx)",
            ExpressionAttributeNames = new() { ["#src"] = "ssn", ["#idx"] = "ssn_idx" },
            ExpressionAttributeValues = new() { [":b"] = new() { S = "B" } },
        });

        (await PksAsync(viaGsi)).Should().Equal("fresh");
        (await PksAsync(viaScan)).Should().Equal("fresh");
        missing.Items.Select(i => i["pk"].S).Should().Equal(new[] { "legacy" }, "only an item with a stored (binary) source and no index is a backfill candidate: not a NULL source, not an absent one");

        // the backfill: read each item that the scan found and put it back
        foreach (var key in missing.Items.Select(i => i["pk"].S))
        {
            var item = await _table.BiE2eEmployees.Get(key).GetItemAsync();
            await _table.BiE2eEmployees.Put(item!).PutAsync();
        }

        await AssertStoredAsync("legacy", Ssn, Email);
        (await PksAsync(await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == Ssn).ToListAsync())).Should().Equal("fresh", "legacy");
    }

    [Fact]
    public async Task AStaleIndex_IsMissedByTheNewValue_DroppedByTheReCheckForTheOldValue_AndRepairedByAPutBack()
    {
        const string newValue = "987-65-4321";
        await _table.BiE2eEmployees.Put(Emp("stale")).PutAsync();
        await _table.BiE2eEmployees.Put(Emp("donor", newValue, "donor@example.com")).PutAsync();
        // another writer changes the source of "stale" and leaves the index of the old value
        var donorCiphertext = (await RawAsync("donor"))["ssn"].B.ToArray();
        await RawUpdateAsync("stale", "SET ssn = :s", new() { [":s"] = new() { B = new MemoryStream(donorCiphertext) } });
        (await RawGsiAsync("ssn-index", "ssn_idx", V08)).Should().Equal("stale");

        var oldValue = await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == Ssn).ToListAsync();
        var newByGsi = await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == newValue).ToListAsync();
        oldValue.Should().BeEmpty("DynamoDB returns 'stale' for the old value, the re-check drops it: its decrypted source is another value");
        (await PksAsync(newByGsi)).Should().Equal("donor");

        var read = await _table.BiE2eEmployees.Get("stale").GetItemAsync();
        read!.Ssn.Should().Be(newValue);
        await _table.BiE2eEmployees.Put(read).PutAsync();

        await AssertStoredAsync("stale", newValue, Email);
        (await PksAsync(await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == newValue).ToListAsync())).Should().Equal("donor", "stale");
        (await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == Ssn).ToListAsync()).Should().BeEmpty();
    }

    // ----- delete -----

    [Fact]
    public async Task Delete_RemovesTheItemFromBothGsis_AndASearchFindsNothing()
    {
        await _table.BiE2eEmployees.Put(Emp("alice")).PutAsync();
        await _table.BiE2eEmployees.Put(Emp("bob", "987-65-4321", "bob@example.com")).PutAsync();

        await _table.BiE2eEmployees.Delete("alice").DeleteAsync();

        (await RawGsiScanAsync("ssn-index")).Should().Equal("bob");
        (await RawGsiScanAsync("email-index")).Should().Equal("bob");
        (await _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == Ssn).ToListAsync()).Should().BeEmpty();
        (await _table.BiE2eEmployees.Scan().WithFilter(x => x.Email == Email).ToListAsync()).Should().BeEmpty();
        (await _table.BiE2eEmployees.Get("alice").GetItemAsync()).Should().BeNull();
    }

    // ----- paging -----

    private async Task SeedForPagingAsync()
    {
        var formats = new[] { "123-45-6789", "123 45 6789", "123456789", "(123) 45-6789", " 123-45-6789 ", "123.45.6789" };
        for (var i = 0; i < formats.Length; i++)
        {
            await _table.BiE2eEmployees.Put(Emp("match" + i, formats[i], "m" + i + "@example.com")).PutAsync();
        }
        for (var i = 0; i < 4; i++)
        {
            await _table.BiE2eEmployees.Put(Emp("other" + i, "900-00-000" + i, "o" + i + "@example.com")).PutAsync();
        }
    }

    [Fact]
    public async Task Paging_TakeAndStartAt_WalkEveryMatchExactlyOnce_WithTheServersContinuationKey()
    {
        await SeedForPagingAsync();

        var pks = new List<string>();
        var pages = 0;
        Dictionary<string, AttributeValue>? continuation = null;
        do
        {
            var builder = _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == Ssn).Take(2);
            if (continuation != null)
            {
                builder = builder.StartAt(continuation);
            }
            var page = await builder.ToListAsync();
            pages++;
            page.Count.Should().BeLessThanOrEqualTo(2);
            pks.AddRange(page.Select(i => i.Pk));
            continuation = builder.Response!.LastEvaluatedKey;
        }
        while (continuation is { Count: > 0 } && pages < 10);

        pks.Should().HaveCount(6).And.OnlyHaveUniqueItems();
        pks.OrderBy(p => p, StringComparer.Ordinal).Should().Equal("match0", "match1", "match2", "match3", "match4", "match5");
        pages.Should().BeGreaterThanOrEqualTo(3, "six matches at two per page");
    }

    [Fact]
    public async Task Paging_Paginate_WithTheEncodedToken_ContinuesWhereThePageEnded()
    {
        await SeedForPagingAsync();

        var pks = new List<string>();
        var pages = 0;
        var token = string.Empty;
        do
        {
            var query = _table.SsnIndex.Query<BiE2eEmployee>(x => x.Ssn == Ssn).Paginate(new PaginationRequest(2, token));
            var page = await query.ToListAsync();
            pages++;
            page.Count.Should().BeLessThanOrEqualTo(2);
            pks.AddRange(page.Select(i => i.Pk));
            token = query.Response?.GetEncodedPaginationToken() ?? string.Empty;
        }
        while (!string.IsNullOrEmpty(token) && pages < 10);

        pks.Should().HaveCount(6).And.OnlyHaveUniqueItems();
        pks.OrderBy(p => p, StringComparer.Ordinal).Should().Equal("match0", "match1", "match2", "match3", "match4", "match5");
    }
}
