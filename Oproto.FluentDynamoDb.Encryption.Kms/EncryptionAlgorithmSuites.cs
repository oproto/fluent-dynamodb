using AWS.Cryptography.MaterialProviders;
namespace Oproto.FluentDynamoDb.Encryption.Kms;
/// <summary>
/// Maps the <see cref="AwsEncryptionSdkOptions.Algorithm"/> names to AWS Encryption SDK algorithm suites.
/// The names are the member names of <see cref="ESDKAlgorithmSuiteId"/>, with the <c>ALG_</c> prefix.
/// </summary>
/// <remarks>
/// Only committing suites are accepted. The encryptor uses the SDK default commitment policy
/// (<c>REQUIRE_ENCRYPT_REQUIRE_DECRYPT</c>), which refuses to encrypt with a suite that has no key commitment.
/// The lookup is a static table, so it needs no reflection and is safe for trimming and native AOT.
/// </remarks>
internal static class EncryptionAlgorithmSuites
{
    /// <summary>
    /// Accepted names and their suites. The names in validation errors come from the keys of this table.
    /// </summary>
    private static readonly Dictionary<string, ESDKAlgorithmSuiteId> Suites = new(StringComparer.Ordinal)
    {
        ["ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384"] = ESDKAlgorithmSuiteId.ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384,
        ["ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY"] = ESDKAlgorithmSuiteId.ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY,
    };

    /// <summary>
    /// Resolves an <see cref="AwsEncryptionSdkOptions.Algorithm"/> value to a suite.
    /// </summary>
    /// <exception cref="ArgumentException">The value is null, empty or not an accepted name.</exception>
    internal static ESDKAlgorithmSuiteId Resolve(string? algorithm)
    {
        if (algorithm is not null && Suites.TryGetValue(algorithm, out var suite))
        {
            return suite;
        }

        throw new ArgumentException(
            $"Unsupported encryption algorithm '{algorithm}'. Accepted values are: {string.Join(", ", Suites.Keys)}.",
            nameof(algorithm));
    }
}
