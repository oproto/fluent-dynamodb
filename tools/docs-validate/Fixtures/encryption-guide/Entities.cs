// Fixture "encryption-guide": the User entity with [Encrypted] fields that the usage blocks of
// docs/core-features/encryption-guide.md update and scan, in its own single-entity table (generated class
// UsersTable: table.Users) with its projection UserContact, plus minimal copies of the page's own KmsFieldEncryptor and
// AesFieldEncryptor for the blocks that only use them. A snippet that declares the same type shadows the copy.
// Entities follow .kiro/steering/entity-patterns.md.
//
// Rule for edits: add domain entities and properties that docs use for ordinary user-domain things.
// Never add members, methods or attributes just to make a nonexistent LIBRARY API compile.
using Amazon.KeyManagementService;
using Amazon.KeyManagementService.Model;
using System.Security.Cryptography;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace DocsHarness;

[DynamoDbTable("users")]
[Scannable]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;

    [DynamoDbAttribute("ssn")]
    [Encrypted]
    public string SocialSecurityNumber { get; set; } = string.Empty;

    [DynamoDbAttribute("credit_card")]
    [Encrypted]
    public string CreditCardNumber { get; set; } = string.Empty;

    [DynamoDbAttribute("passport")]
    [Encrypted]
    public string PassportNumber { get; set; } = string.Empty;

    [DynamoDbAttribute("ssn_encrypted")]
    public bool SsnEncrypted { get; set; }
}

[DynamoDbProjection(typeof(User))]
public partial class UserContact
{
    public string UserId { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string SocialSecurityNumber { get; set; } = string.Empty;
}

public class KmsFieldEncryptor : IFieldEncryptor
{
    private readonly IAmazonKeyManagementService _kmsClient;
    private readonly string _keyId;

    public KmsFieldEncryptor(IAmazonKeyManagementService kmsClient, string keyId)
    {
        _kmsClient = kmsClient;
        _keyId = keyId;
    }

    public async Task<byte[]> EncryptAsync(
        byte[] plaintext,
        string fieldName,
        FieldEncryptionContext context,
        CancellationToken cancellationToken = default)
    {
        var request = new EncryptRequest
        {
            KeyId = _keyId,
            Plaintext = new MemoryStream(plaintext),
            EncryptionContext = new Dictionary<string, string>
            {
                ["field"] = fieldName,
                ["context"] = context.ContextId ?? "default"
            }
        };

        var response = await _kmsClient.EncryptAsync(request, cancellationToken);
        return response.CiphertextBlob.ToArray();
    }

    public async Task<byte[]> DecryptAsync(
        byte[] ciphertext,
        string fieldName,
        FieldEncryptionContext context,
        CancellationToken cancellationToken = default)
    {
        var request = new DecryptRequest
        {
            CiphertextBlob = new MemoryStream(ciphertext),
            EncryptionContext = new Dictionary<string, string>
            {
                ["field"] = fieldName,
                ["context"] = context.ContextId ?? "default"
            }
        };

        var response = await _kmsClient.DecryptAsync(request, cancellationToken);
        return response.Plaintext.ToArray();
    }
}

public class AesFieldEncryptor : IFieldEncryptor
{
    private readonly byte[] _key;
    private readonly byte[] _iv;

    public AesFieldEncryptor(byte[] key, byte[] iv)
    {
        _key = key;
        _iv = iv;
    }

    public async Task<byte[]> EncryptAsync(
        byte[] plaintext,
        string fieldName,
        FieldEncryptionContext context,
        CancellationToken cancellationToken = default)
    {
        using var aes = Aes.Create();
        aes.Key = _key;
        aes.IV = _iv;

        using var encryptor = aes.CreateEncryptor();
        return await Task.FromResult(
            encryptor.TransformFinalBlock(plaintext, 0, plaintext.Length));
    }

    public async Task<byte[]> DecryptAsync(
        byte[] ciphertext,
        string fieldName,
        FieldEncryptionContext context,
        CancellationToken cancellationToken = default)
    {
        using var aes = Aes.Create();
        aes.Key = _key;
        aes.IV = _iv;

        using var decryptor = aes.CreateDecryptor();
        return await Task.FromResult(
            decryptor.TransformFinalBlock(ciphertext, 0, ciphertext.Length));
    }
}
