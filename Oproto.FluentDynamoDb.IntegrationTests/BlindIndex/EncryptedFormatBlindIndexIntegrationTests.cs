using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;
using Oproto.FluentDynamoDb.IntegrationTests.TestEntities;
using Oproto.FluentDynamoDb.Provisioning;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;
namespace Oproto.FluentDynamoDb.IntegrationTests.BlindIndex;
/// <summary>
/// GitHub issue #425, blind index: the source of a blind index is an <c>[Encrypted]</c> <c>string</c>, and a <c>string</c> ignores a
/// <c>Format</c> (it has no text of a Format), so the plaintext of the source, the hashed text, the text of the query re-check and the search
/// value are the plain string, as without a <c>Format</c>. A Put and an Update of the same value store the same index, equal to the
/// specification vector V01, and a search by the source or by the index property finds the item and keeps it in the re-check.
/// </summary>
[Collection("DynamoDB Local")]
[Trait("Category", "Integration")]
[Trait("Feature", "BlindIndex")]
public class EncryptedFormatBlindIndexIntegrationTests : IntegrationTestBase
{
    // Vector V01 of docs/reference/BlindIndexSpecification.md: label ssn_idx, no normalization, 256 bits, key version 1, no tenant
    private const string Ssn = "123-45-6789";
    private const string V01 = "a3663c16c499ac0c3e314feaf55331c80b86c4e1638e39115d960a89d73c6860";
    private static readonly byte[] MasterKey1 = Convert.FromHexString("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f");
    private MockFieldEncryptor _encryptor = null!;
    private BiE2eFormatTable _table = null!;
    public EncryptedFormatBlindIndexIntegrationTests(DynamoDbLocalFixture fixture) : base(fixture)
    {
    }
    public override async Task InitializeAsync()
    {
        await base.InitializeAsync();
        DynamoDbOperationContext.Clear();
        DynamoDbOperationContext.EncryptionContextId = null;
        await BiE2eFormatTable.CreateTableAsync(DynamoDb, TableName, new TableCreationOptions { WaitForActive = true });
        _encryptor = new MockFieldEncryptor();
        _table = new BiE2eFormatTable(DynamoDb, TableName, new FluentDynamoDbOptions()
            .WithEncryption(_encryptor)
            .WithBlindIndex(new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = MasterKey1 })));
    }
    public override async Task DisposeAsync()
    {
        DynamoDbOperationContext.Clear();
        try { await DynamoDb.DeleteTableAsync(TableName); }
        catch (ResourceNotFoundException) { }
        await base.DisposeAsync();
    }
    private async Task<Dictionary<string, AttributeValue>> RawAsync(string pk) =>
        (await DynamoDb.GetItemAsync(new GetItemRequest
        {
            TableName = TableName,
            Key = new Dictionary<string, AttributeValue> { ["pk"] = new() { S = pk } },
            ConsistentRead = true,
        })).Item;
    private string PlaintextOfSsn() =>
        System.Text.Encoding.UTF8.GetString(_encryptor.EncryptCalls.Last(e => e.FieldName == "Ssn").Plaintext);
    // Proves: a source that declares a Format has the plain string as plaintext and the same stored index as the vector, in a Put and in an
    // Update of the same value, so the hash does not depend on the Format.
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public async Task PutAndUpdate_StoreTheSameIndex_AndTheSourceIsThePlainString(string culture)
    {
        using var _ = new CurrentCultureScope(culture);
        await _table.BiE2eFormatItems.Put(new BiE2eFormatItem { Pk = "put", Ssn = Ssn }).PutAsync();
        PlaintextOfSsn().Should().Be(Ssn, "a string ignores its Format: the Put encrypts the plain text");
        (await RawAsync("put"))["ssn_idx"].S.Should().Be(V01);
        await _table.BiE2eFormatItems.Update("upd").Set(x => new BiE2eFormatItemUpdateModel { Ssn = Ssn }).UpdateAsync();
        PlaintextOfSsn().Should().Be(Ssn, "the update encrypts the same plain text");
        (await RawAsync("upd"))["ssn_idx"].S.Should().Be(V01, "the update stores the index that the Put stores");
        var computed = await BlindIndexAlgorithm.ComputeStoredValueAsync(
            new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = MasterKey1 }),
            null, "ssn_idx", BlindIndexNormalization.None, 256, 1, Ssn);
        computed.Should().Be(V01, "the stored index is the algorithm applied to the plain string");
    }
    // Proves: a search by the source property and one by the index property find the item through the GSI, the item survives the
    // re-check (the decrypted source is the plain string), and the source decrypts in the result.
    [Fact]
    public async Task ASearch_FindsTheItem_AndKeepsItInTheRecheck()
    {
        await _table.BiE2eFormatItems.Put(new BiE2eFormatItem { Pk = "p1", Ssn = Ssn }).PutAsync();
        await _table.BiE2eFormatItems.Update("p2").Set(x => new BiE2eFormatItemUpdateModel { Ssn = Ssn }).UpdateAsync();
        await _table.BiE2eFormatItems.Put(new BiE2eFormatItem { Pk = "p3", Ssn = "987-65-4321" }).PutAsync();
        var bySource = await _table.SsnIndex.Query<BiE2eFormatItem>(x => x.Ssn == Ssn).ToListAsync();
        var byIndex = await _table.SsnIndex.Query<BiE2eFormatItem>(x => x.SsnIndex == Ssn).ToListAsync();
        var byScan = await _table.BiE2eFormatItems.Scan().WithFilter(x => x.Ssn == Ssn).ToListAsync();
        foreach (var found in new[] { bySource, byIndex, byScan })
        {
            found.Select(i => i.Pk).OrderBy(p => p).Should().Equal("p1", "p2");
            found.Should().OnlyContain(i => i.Ssn == Ssn);
        }
    }
}
