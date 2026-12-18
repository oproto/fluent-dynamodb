namespace Oproto.FluentDynamoDb.Encryption.Kms;

/// <summary>
/// Configuration options for AWS Encryption SDK field-level encryption.
/// </summary>
/// <remarks>
/// <para>
/// These options control the behavior of the <see cref="AwsEncryptionSdkFieldEncryptor"/>,
/// including key resolution, caching policies, and algorithm selection.
/// </para>
/// <para>
/// <strong>Data Key Caching:</strong> The AWS Encryption SDK for .NET does not support
/// data key caching natively. Each encryption operation calls KMS to generate a new data key.
/// For applications requiring reduced KMS API calls, consider using the AWS KMS Hierarchical Keyring.
/// </para>
/// <para>
/// <strong>Security Best Practices:</strong>
/// </para>
/// <list type="bullet">
/// <item>Load KMS key ARNs from secure configuration (AWS Secrets Manager, Parameter Store, etc.)</item>
/// <item>Never hardcode KMS key ARNs in source code</item>
/// <item>Use key commitment algorithms (default) to prevent key substitution attacks</item>
/// <item>Use encryption context for audit trails in CloudTrail</item>
/// <item>Consider the AWS KMS Hierarchical Keyring for data key caching scenarios</item>
/// </list>
/// </remarks>
/// <example>
/// <strong>Example: Basic configuration</strong>
/// <code>
/// var options = new AwsEncryptionSdkOptions
/// {
///     DefaultKeyId = configuration["Kms:DefaultKeyArn"],
///     EnableCaching = true
/// };
/// </code>
/// </example>
/// <example>
/// <strong>Example: Multi-tenant configuration</strong>
/// <code>
/// var options = new AwsEncryptionSdkOptions
/// {
///     DefaultKeyId = configuration["Kms:DefaultKeyArn"],
///     ContextKeyMap = new Dictionary&lt;string, string&gt;
///     {
///         ["tenant-a"] = configuration["Kms:TenantA:KeyArn"],
///         ["tenant-b"] = configuration["Kms:TenantB:KeyArn"]
///     },
///     EnableCaching = true
/// };
/// </code>
/// </example>
public sealed class AwsEncryptionSdkOptions
{
    /// <summary>
    /// Gets or sets the default KMS key ARN or alias used when no context is provided
    /// or when the context doesn't match any mapped keys.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This should be a valid KMS key ARN (e.g., "arn:aws:kms:us-east-1:123456789012:key/12345678-1234-1234-1234-123456789012")
    /// or a KMS key alias (e.g., "alias/my-encryption-key").
    /// </para>
    /// <para>
    /// <strong>Security Note:</strong> Load this value from secure configuration, not hardcoded in source code.
    /// </para>
    /// </remarks>
    public string DefaultKeyId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the optional mapping of context identifiers to KMS key ARNs or aliases.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This allows different contexts (e.g., tenants, customers, regions) to use different KMS keys
    /// for data isolation and security. The context identifier is passed at runtime via
    /// <c>DynamoDbOperationContext.EncryptionContextId</c>.
    /// </para>
    /// <para>
    /// Example:
    /// <code>
    /// {
    ///     ["tenant-a"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-a-key-id",
    ///     ["tenant-b"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-b-key-id"
    /// }
    /// </code>
    /// </para>
    /// </remarks>
    public Dictionary<string, string>? ContextKeyMap { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether keyring caching is enabled.
    /// Default is <c>true</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>Important:</strong> The AWS Encryption SDK for .NET does not support data key caching.
    /// This option controls keyring object caching only, which reduces object creation overhead
    /// but does not cache data keys. Each encryption operation will call KMS.
    /// </para>
    /// <para>
    /// When enabled, keyrings are cached by a composite key of KMS key ARN and context ID.
    /// This provides tenant isolation - different contexts get different keyring instances.
    /// </para>
    /// <para>
    /// When disabled, a new keyring is created for each encryption/decryption operation.
    /// </para>
    /// </remarks>
    public bool EnableCaching { get; set; } = true;

    /// <summary>
    /// Gets or sets the name of the algorithm suite used to encrypt new values.
    /// Default is "ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384".
    /// The names are those of the AWS Encryption SDK <c>ESDKAlgorithmSuiteId</c> members, with the <c>ALG_</c> prefix.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Both accepted suites use AES-256-GCM, HKDF-SHA512 key derivation and key commitment,
    /// which prevents key substitution attacks:
    /// </para>
    /// <list type="bullet">
    /// <item>ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384 (default): signed. Each message also carries an ECDSA P-384 signature, a public-key algorithm.</item>
    /// <item>ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY: unsigned. The message has no signature.</item>
    /// </list>
    /// <para>
    /// The value is read when <see cref="AwsEncryptionSdkFieldEncryptor"/> is created. Any other value, including
    /// a null or empty one and the names above without the <c>ALG_</c> prefix, makes the constructor throw <see cref="ArgumentException"/>. Suites without key commitment
    /// are not accepted: the encryptor uses the AWS Encryption SDK default commitment policy, which refuses to
    /// encrypt with them.
    /// </para>
    /// <para>
    /// The setting applies to encryption only. The suite is stored in each message, so decryption reads values
    /// written with either suite, whichever is configured.
    /// </para>
    /// </remarks>
    public string Algorithm { get; set; } = "ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384";

}
