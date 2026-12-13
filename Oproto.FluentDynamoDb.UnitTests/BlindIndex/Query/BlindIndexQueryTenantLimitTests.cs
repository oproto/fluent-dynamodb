using System.Text;
using Amazon.DynamoDBv2.Model;
using AwesomeAssertions;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;
namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Query;
/// <summary>
/// The re-check compares the value only (specification 5.7). It cannot tell the tenants of a table apart, so a truncated index
/// (<c>Bits &lt; 256</c>) on a table that several tenants share needs a search that is scoped to the tenant. These tests pin what
/// happens to an item of another tenant that DynamoDB returns for a collision of the truncated tag.
/// </summary>
[Collection("OperationContext")]
[Trait("Category", "BlindIndex")]
public class BlindIndexQueryTenantLimitTests : BlindIndexQueryTestBase
{
    private const string Collider = "987-65-4321";
    private static IBlindIndexHasher ConstantMacHasher() =>
        new DelegateBlindIndexHasher((_, _, _, _) => Task.FromResult(Enumerable.Repeat((byte)0x7E, 32).ToArray()));
    [Fact]
    public async Task ACollidingItemOfAnotherTenant_WithTheSameValue_IsReturned_WhenTheEncryptorIgnoresTheTenant()
    {
        var table = new BiqBits8Table(Client, "t", Options(ConstantMacHasher()));
        DynamoDbOperationContext.EncryptionContextId = "tenant-b";
        Stored.Add(await StoredItemAsync(() => table.BiqBits8s.Put(new BiqBits8 { Pk = "of-b", Ssn = Ssn }).PutAsync()));
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        var result = await table.BiqBits8s.Scan().WithFilter(x => x.Ssn == Ssn).ToListAsync();
        result.Should().ContainSingle().Which.Pk.Should().Be("of-b",
            "the re-check compares the value, and the value of the other tenant is equal: scope a truncated search to the tenant");
    }
    [Fact]
    public async Task ACollidingItemOfAnotherTenant_FailsTheSearch_WhenTheEncryptorBindsTheTenant()
    {
        var options = new FluentDynamoDbOptions().WithEncryption(new BiTenantBoundEncryptor()).WithBlindIndex(ConstantMacHasher());
        var table = new BiqBits8Table(Client, "t", options);
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        Stored.Add(await StoredItemAsync(() => table.BiqBits8s.Put(new BiqBits8 { Pk = "of-a", Ssn = Ssn }).PutAsync()));
        DynamoDbOperationContext.EncryptionContextId = "tenant-b";
        Stored.Add(await StoredItemAsync(() => table.BiqBits8s.Put(new BiqBits8 { Pk = "of-b", Ssn = Collider }).PutAsync()));
        DynamoDbOperationContext.EncryptionContextId = "tenant-a";
        var failure = await Capture(() => table.BiqBits8s.Scan().WithFilter(x => x.Ssn == Ssn).ToListAsync());
        failure.Should().BeOfType<DynamoDbMappingException>(
            "the item of tenant b does not decrypt under tenant a, and the search does not treat that as a non-match");
        failure.ToString().Should().NotContain(Ssn).And.NotContain(Collider);
        SearchCount.Should().Be(1);
    }
}
/// <summary>An in-memory encryptor that binds the ciphertext to the tenant id, as an encryptor with an encryption context does.</summary>
internal sealed class BiTenantBoundEncryptor : IFieldEncryptor
{
    public Task<byte[]> EncryptAsync(byte[] plaintext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(Encoding.UTF8.GetBytes(context.ContextId ?? string.Empty).Concat(new byte[] { 0 }).Concat(plaintext).ToArray());
    public Task<byte[]> DecryptAsync(byte[] ciphertext, string fieldName, FieldEncryptionContext context, CancellationToken cancellationToken = default)
    {
        var separator = Array.IndexOf(ciphertext, (byte)0);
        var tenant = Encoding.UTF8.GetString(ciphertext, 0, separator);
        if (tenant != (context.ContextId ?? string.Empty))
        {
            throw new InvalidOperationException("The encryption context does not match.");
        }
        return Task.FromResult(ciphertext[(separator + 1)..]);
    }
}
