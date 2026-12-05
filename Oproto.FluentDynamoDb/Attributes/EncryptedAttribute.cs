namespace Oproto.FluentDynamoDb.Attributes;

/// <summary>
/// Marks a property to be encrypted at rest using AWS KMS before storing in DynamoDB.
/// Requires the Oproto.FluentDynamoDb.Encryption.Kms package and proper KMS configuration.
/// Encrypted data is stored as binary (B) attribute type using AWS Encryption SDK message format.
/// Can be combined with SensitiveAttribute to also exclude the value from logging.
/// Do not combine with BlobStorageAttribute on the same property: the generated code does not compile (issue #280).
/// </summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false)]
public sealed class EncryptedAttribute : Attribute
{
    /// <summary>
    /// Gets or sets the cache TTL (in seconds) for data keys used to encrypt this field.
    /// Higher values reduce KMS API calls but increase the window for key reuse.
    /// Default is 300 seconds (5 minutes).
    /// </summary>
    public int CacheTtlSeconds { get; set; } = 300;

    /// <summary>
    /// Gets or sets the key alias used for per-property KMS key selection.
    /// When specified, the key resolver will use this alias to select a specific KMS key
    /// based on data classification (e.g., "pii", "financial").
    /// Default is null, meaning the resolver will use context-based or default key selection.
    /// </summary>
    public string? KeyAlias { get; set; }
}
