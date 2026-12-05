using AWS.Cryptography.EncryptionSDK;
using AWS.Cryptography.MaterialProviders;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.Encryption.Kms.UnitTests;

/// <summary>
/// Tests that <see cref="AwsEncryptionSdkOptions.Algorithm"/> selects the algorithm suite.
/// The KMS keyring is replaced by a local raw AES keyring (internal test seam), so no KMS call is made.
/// The suite is read back from the header of the encrypted message.
/// </summary>
public class AwsEncryptionSdkFieldEncryptorAlgorithmTests
{
    private const string KeyArn = "arn:aws:kms:us-east-1:123456789012:key/test-key";
    private const string FieldName = "Ssn";
    private const string ContextId = "tenant-1";

    private const string SignedSuite = "ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384";
    private const string UnsignedSuite = "ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY";

    private static readonly FieldEncryptionContext Context = new() { ContextId = ContextId };

    private readonly MaterialProviders _mpl = new(new MaterialProvidersConfig());
    private readonly ESDK _esdk = new(new AwsEncryptionSdkConfig());
    private readonly IKeyring _keyring;

    public AwsEncryptionSdkFieldEncryptorAlgorithmTests()
    {
        _keyring = _mpl.CreateRawAesKeyring(new CreateRawAesKeyringInput
        {
            KeyNamespace = "oproto-tests",
            KeyName = "aes-256",
            WrappingKey = new MemoryStream(new byte[32].Select((_, i) => (byte)(i + 1)).ToArray()),
            WrappingAlg = AesWrappingAlg.ALG_AES256_GCM_IV12_TAG16
        });
    }

    private AwsEncryptionSdkFieldEncryptor CreateEncryptor(string? algorithm)
    {
        var resolver = Substitute.For<IKmsKeyResolver>();
        resolver.ResolveKeyIdAsync(Arg.Any<string?>(), Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(KeyArn));

        var options = new AwsEncryptionSdkOptions();
        if (algorithm != null)
        {
            options.Algorithm = algorithm;
        }

        return new AwsEncryptionSdkFieldEncryptor(resolver, options, (_, _) => _keyring);
    }

    private ESDKAlgorithmSuiteId ReadSuite(byte[] ciphertext) =>
        _esdk.Decrypt(new DecryptInput { Ciphertext = new MemoryStream(ciphertext), Keyring = _keyring }).AlgorithmSuiteId;

    private byte[] EncryptWithSuite(ESDKAlgorithmSuiteId suite, string plaintext) =>
        _esdk.Encrypt(new EncryptInput
        {
            Plaintext = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(plaintext)),
            Keyring = _keyring,
            EncryptionContext = new Dictionary<string, string> { ["field"] = FieldName, ["context"] = ContextId },
            AlgorithmSuiteId = suite
        }).Ciphertext is { } stream ? ToBytes(stream) : Array.Empty<byte>();

    private static ESDKAlgorithmSuiteId SuiteFor(string algorithm) => algorithm switch
    {
        SignedSuite => ESDKAlgorithmSuiteId.ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384,
        UnsignedSuite => ESDKAlgorithmSuiteId.ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY,
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm))
    };

    [Theory]
    [InlineData(SignedSuite)]
    [InlineData(UnsignedSuite)]
    public async Task EncryptAsync_UsesSuiteNamedByAlgorithmOption(string algorithm)
    {
        var encryptor = CreateEncryptor(algorithm);

        var ciphertext = await encryptor.EncryptAsync(new byte[] { 1, 2, 3 }, FieldName, Context);

        ReadSuite(ciphertext).Value.Should().Be(SuiteFor(algorithm).Value);
    }

    [Fact]
    public async Task EncryptAsync_DefaultOptions_UsesSignedCommittingSuite()
    {
        var encryptor = CreateEncryptor(null);

        var ciphertext = await encryptor.EncryptAsync(new byte[] { 1, 2, 3 }, FieldName, Context);

        ReadSuite(ciphertext).Value.Should().Be(SuiteFor(SignedSuite).Value);
    }

    [Theory]
    [InlineData(SignedSuite)]
    [InlineData(UnsignedSuite)]
    public async Task EncryptAsync_ThenDecryptAsync_RoundTripsWithEachAcceptedSuite(string algorithm)
    {
        var encryptor = CreateEncryptor(algorithm);
        var plaintext = new byte[] { 9, 8, 7, 6 };

        var ciphertext = await encryptor.EncryptAsync(plaintext, FieldName, Context);
        var decrypted = await encryptor.DecryptAsync(ciphertext, FieldName, Context);

        decrypted.Should().Equal(plaintext);
    }

    [Theory]
    [InlineData(SignedSuite, UnsignedSuite)]
    [InlineData(UnsignedSuite, SignedSuite)]
    [InlineData(SignedSuite, SignedSuite)]
    [InlineData(UnsignedSuite, UnsignedSuite)]
    public async Task DecryptAsync_AcceptsMessageWrittenWithEitherSuite_WhateverAlgorithmIsConfigured(
        string writtenWith, string configured)
    {
        var message = EncryptWithSuite(SuiteFor(writtenWith), "stored-value");
        var encryptor = CreateEncryptor(configured);

        var decrypted = await encryptor.DecryptAsync(message, FieldName, Context);

        System.Text.Encoding.UTF8.GetString(decrypted).Should().Be("stored-value");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384")]
    [InlineData("AES_256_GCM_HKDF_SHA512_COMMIT_KEY")]
    [InlineData("alg_aes_256_gcm_hkdf_sha512_commit_key")]
    [InlineData("AES_192_GCM_HKDF_SHA384_ECDSA_P384")]
    [InlineData("NotASuite")]
    public void Constructor_UnknownUnprefixedOrUnsupportedAlgorithm_ThrowsArgumentExceptionListingAcceptedNames(string algorithm)
    {
        var act = () => CreateEncryptor(algorithm);

        act.Should().Throw<ArgumentException>()
            .Which.Message.Should().Contain(SignedSuite).And.Contain(UnsignedSuite);
    }

    [Fact]
    public void Constructor_NullAlgorithm_ThrowsArgumentException()
    {
        var options = new AwsEncryptionSdkOptions { Algorithm = null! };

        var act = () => new AwsEncryptionSdkFieldEncryptor(
            Substitute.For<IKmsKeyResolver>(), options, (_, _) => _keyring);

        act.Should().Throw<ArgumentException>();
    }

    /// <summary>
    /// Evidence for the accepted set. The encryptor uses the SDK default commitment policy
    /// (REQUIRE_ENCRYPT_REQUIRE_DECRYPT), which refuses to encrypt with a suite that has no key commitment.
    /// Every suite below lacks key commitment, including the AES_192 suite that the old documentation listed,
    /// so none of them can be offered.
    /// </summary>
    public static TheoryData<string> NonCommittingSuiteNames => new()
    {
        "ALG_AES_128_GCM_IV12_TAG16_NO_KDF",
        "ALG_AES_192_GCM_IV12_TAG16_NO_KDF",
        "ALG_AES_256_GCM_IV12_TAG16_NO_KDF",
        "ALG_AES_128_GCM_IV12_TAG16_HKDF_SHA256",
        "ALG_AES_192_GCM_IV12_TAG16_HKDF_SHA256",
        "ALG_AES_256_GCM_IV12_TAG16_HKDF_SHA256",
        "ALG_AES_128_GCM_IV12_TAG16_HKDF_SHA256_ECDSA_P256",
        "ALG_AES_192_GCM_IV12_TAG16_HKDF_SHA384_ECDSA_P384",
        "ALG_AES_256_GCM_IV12_TAG16_HKDF_SHA384_ECDSA_P384",
    };

    private static ESDKAlgorithmSuiteId NonCommittingSuite(string name) => name switch
    {
        "ALG_AES_128_GCM_IV12_TAG16_NO_KDF" => ESDKAlgorithmSuiteId.ALG_AES_128_GCM_IV12_TAG16_NO_KDF,
        "ALG_AES_192_GCM_IV12_TAG16_NO_KDF" => ESDKAlgorithmSuiteId.ALG_AES_192_GCM_IV12_TAG16_NO_KDF,
        "ALG_AES_256_GCM_IV12_TAG16_NO_KDF" => ESDKAlgorithmSuiteId.ALG_AES_256_GCM_IV12_TAG16_NO_KDF,
        "ALG_AES_128_GCM_IV12_TAG16_HKDF_SHA256" => ESDKAlgorithmSuiteId.ALG_AES_128_GCM_IV12_TAG16_HKDF_SHA256,
        "ALG_AES_192_GCM_IV12_TAG16_HKDF_SHA256" => ESDKAlgorithmSuiteId.ALG_AES_192_GCM_IV12_TAG16_HKDF_SHA256,
        "ALG_AES_256_GCM_IV12_TAG16_HKDF_SHA256" => ESDKAlgorithmSuiteId.ALG_AES_256_GCM_IV12_TAG16_HKDF_SHA256,
        "ALG_AES_128_GCM_IV12_TAG16_HKDF_SHA256_ECDSA_P256" => ESDKAlgorithmSuiteId.ALG_AES_128_GCM_IV12_TAG16_HKDF_SHA256_ECDSA_P256,
        "ALG_AES_192_GCM_IV12_TAG16_HKDF_SHA384_ECDSA_P384" => ESDKAlgorithmSuiteId.ALG_AES_192_GCM_IV12_TAG16_HKDF_SHA384_ECDSA_P384,
        "ALG_AES_256_GCM_IV12_TAG16_HKDF_SHA384_ECDSA_P384" => ESDKAlgorithmSuiteId.ALG_AES_256_GCM_IV12_TAG16_HKDF_SHA384_ECDSA_P384,
        _ => throw new ArgumentOutOfRangeException(nameof(name))
    };

    [Theory]
    [MemberData(nameof(NonCommittingSuiteNames))]
    public void DefaultCommitmentPolicy_RefusesToEncryptWithNonCommittingSuite(string suiteName)
    {
        var act = () => EncryptWithSuite(NonCommittingSuite(suiteName), "x");

        act.Should().Throw<Exception>().Which.Message.Should().Contain("Commitment policy requires only committing algorithm suites");
    }

    private static byte[] ToBytes(Stream stream)
    {
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }
}
