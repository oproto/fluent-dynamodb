using Oproto.FluentDynamoDb.Providers.Encryption;
namespace Oproto.FluentDynamoDb.ApiConsistencyTests.BlindIndex;
/// <summary>
/// Compile-time validation of the blind index API of the algorithm core (docs/reference/BlindIndexSpecification.md and
/// docs/core-features/encryption-guide.md): the hashers, the algorithm, the exception and the options registration.
/// </summary>
public class BlindIndexApiSurface
{
    [Fact(Skip = "API Surface Validation")]
    public async Task AllBlindIndexAlgorithmPatterns_ShouldCompile()
    {
        var masterKey = new byte[32];
        // === Hashers (profile L: HKDF-SHA-256 from a master key per key version) ===
        // Master keys held in memory, one per key version
        IBlindIndexHasher hasher = new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = masterKey, [2] = new byte[32] });
        // Tenant required: an operation without a tenant id fails
        hasher = new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = masterKey }, requireContextId: true);
        // Master keys fetched on use, for example from a key store
        hasher = new LocalBlindIndexHasher((keyVersion, ct) => Task.FromResult(masterKey), new[] { 1, 2 });
        IReadOnlyList<int> keyVersions = hasher.KeyVersions;
        byte[] mac = await hasher.ComputeMacAsync(new byte[] { 1, 2, 3 }, 1, "tenant-a", CancellationToken.None);
        // === The algorithm ===
        // Normalizers are named rules
        string? normalized = BlindIndexAlgorithm.Normalize(" Alice@Example.COM ", BlindIndexNormalization.Email);
        foreach (var normalization in new[]
                 {
                     BlindIndexNormalization.None, BlindIndexNormalization.Trim, BlindIndexNormalization.AsciiLowercase,
                     BlindIndexNormalization.Email, BlindIndexNormalization.DigitsOnly
                 })
        {
            _ = BlindIndexAlgorithm.Normalize("123-45-6789", normalization);
        }
        // The HMAC message: domain, tenant, index attribute name, normalized value
        byte[] message = BlindIndexAlgorithm.BuildMessage("tenant-a", "ssn_idx", "123456789");
        // Lowercase hex of the tag, truncated to 8 to 256 bits
        string text = BlindIndexAlgorithm.FormatStoredValue(mac, 256);
        // The stored text of a value; null when there is no index (null, or empty after normalization)
        string? stored = await BlindIndexAlgorithm.ComputeStoredValueAsync(
            hasher, "tenant-a", "ssn_idx", BlindIndexNormalization.DigitsOnly, 256, 1, "123-45-6789", CancellationToken.None);
        stored = await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, null, "ssn_idx", BlindIndexNormalization.None, 64, 2, "123456789");
        // === Failures are sanitized ===
        try
        {
            await BlindIndexAlgorithm.ComputeStoredValueAsync(hasher, "tenant-a", "ssn_idx", BlindIndexNormalization.None, 256, 1, "123456789");
        }
        catch (BlindIndexException ex)
        {
            _ = ex.Message;
        }
        // === Options: the default provider and named providers ===
        var options = new FluentDynamoDbOptions()
            .WithBlindIndex(hasher)
            .WithBlindIndex("local", new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = masterKey }));
        IBlindIndexHasher? defaultHasher = options.BlindIndexHasher;
        IBlindIndexHasher? named = options.GetBlindIndexHasher("local");
        IBlindIndexHasher? fromNull = options.GetBlindIndexHasher(null);
        // A null hasher clears the default provider
        options = options.WithBlindIndex((IBlindIndexHasher?)null);
    }
}
