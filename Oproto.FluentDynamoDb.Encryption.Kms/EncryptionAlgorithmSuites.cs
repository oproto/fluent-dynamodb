using AWS.Cryptography.MaterialProviders;

namespace Oproto.FluentDynamoDb.Encryption.Kms;

/// <summary>
/// Maps the <see cref="AwsEncryptionSdkOptions.Algorithm"/> names to AWS Encryption SDK algorithm suites.
/// </summary>
/// <remarks>
/// Only committing suites are accepted. The encryptor uses the SDK default commitment policy
/// (<c>REQUIRE_ENCRYPT_REQUIRE_DECRYPT</c>), which refuses to encrypt with a suite that has no key commitment.
/// The lookup is a static table, so it needs no reflection and is safe for trimming and native AOT.
/// </remarks>
internal static class EncryptionAlgorithmSuites
{
    internal const string SignedName = "AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384";
    internal const string UnsignedName = "AES_256_GCM_HKDF_SHA512_COMMIT_KEY";

    /// <summary>Accepted names, in the order they are listed in error messages and documentation.</summary>
    internal static readonly IReadOnlyList<string> AcceptedNames = new[] { SignedName, UnsignedName };

    /// <summary>
    /// Resolves an <see cref="AwsEncryptionSdkOptions.Algorithm"/> value to a suite.
    /// </summary>
    /// <exception cref="ArgumentException">The value is null, empty or not an accepted name.</exception>
    internal static ESDKAlgorithmSuiteId Resolve(string? algorithm)
    {
        switch (algorithm)
        {
            case SignedName:
                return ESDKAlgorithmSuiteId.ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384;
            case UnsignedName:
                return ESDKAlgorithmSuiteId.ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY;
            default:
                throw new ArgumentException(
                    $"Unsupported encryption algorithm '{algorithm}'. Accepted values are: {string.Join(", ", AcceptedNames)}.",
                    nameof(algorithm));
        }
    }
}
