using Amazon.KeyManagementService;
using Oproto.FluentDynamoDb.Encryption.Kms;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.ApiConsistencyTests.BlindIndex;

/// <summary>
/// Compile-time validation of the KMS profile of the blind index (Oproto.FluentDynamoDb.Encryption.Kms/README.md and
/// docs/reference/BlindIndexSpecification.md): the hasher, the two shipped resolvers and the resolver interface.
/// </summary>
public class KmsBlindIndexApiSurface
{
    [Fact(Skip = "API Surface Validation")]
    public async Task AllKmsBlindIndexPatterns_ShouldCompile()
    {
        IAmazonKeyManagementService kmsClient = new AmazonKeyManagementServiceClient();
        const string ssnKeyArn = "arn:aws:kms:us-east-1:123456789012:key/1234abcd-12ab-34cd-56ef-1234567890ab";

        // === One KMS key per key version (the default): a key id or key ARN of a fixed key, never an alias ===
        IKmsBlindIndexKeyResolver perVersion = new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = ssnKeyArn });
        IBlindIndexHasher hasher = new KmsBlindIndexHasher(kmsClient, perVersion, keyVersions: new[] { 1 });

        // === One KMS key per tenant, with a shared key for a tenant that has none ===
        IKmsBlindIndexKeyResolver perTenant = new KmsKeyPerTenantResolver(
            (keyVersion, tenantId) => tenantId == "tenant-a" ? ssnKeyArn : null,
            fallbackByVersion: new Dictionary<int, string> { [1] = ssnKeyArn });
        hasher = new KmsBlindIndexHasher(kmsClient, perTenant, new[] { 1 }, requireContextId: true);

        // === A resolver of your own ===
        string keyId = await perVersion.ResolveKeyIdAsync(1, null, CancellationToken.None);
        keyId = await perTenant.ResolveKeyIdAsync(1, "tenant-a");

        // === The hasher is an IBlindIndexHasher: key versions and the MAC ===
        IReadOnlyList<int> keyVersions = hasher.KeyVersions;
        byte[] message = BlindIndexAlgorithm.BuildMessage("tenant-a", "ssn_idx", "123456789");
        byte[] mac = await hasher.ComputeMacAsync(message, 1, "tenant-a", CancellationToken.None);

        // === Registered as a named provider, selected by [BlindIndex(Provider = "kms")] on a later declaration ===
        var options = new FluentDynamoDbOptions()
            .WithBlindIndex("kms", new KmsBlindIndexHasher(kmsClient, perVersion, new[] { 1 }));
        IBlindIndexHasher? named = options.GetBlindIndexHasher("kms");

        // === Failures are sanitized ===
        try
        {
            await BlindIndexAlgorithm.ComputeStoredValueAsync(
                hasher, "tenant-a", "ssn_idx", BlindIndexNormalization.None, 256, 1, "123456789");
        }
        catch (BlindIndexException ex)
        {
            _ = ex.Message;
        }
    }
}
