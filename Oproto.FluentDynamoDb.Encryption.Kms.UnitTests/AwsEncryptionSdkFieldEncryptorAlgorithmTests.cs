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

    private const string SignedSuite = "AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384";
    private const string UnsignedSuite = "AES_256_GCM_HKDF_SHA512_COMMIT_KEY";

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

    private static byte[] ToBytes(Stream stream)
    {
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }
}
