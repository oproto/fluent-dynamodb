# Oproto.FluentDynamoDb.Encryption.Kms

Field-level encryption for Oproto.FluentDynamoDb using AWS Key Management Service (KMS) and the AWS Encryption SDK.

## Overview

This package provides transparent field-level encryption for DynamoDB entities using AWS KMS. It integrates seamlessly with the Oproto.FluentDynamoDb source generator, allowing you to encrypt sensitive fields with a simple `[Encrypted]` attribute.

**Key Features:**
- 🔐 **AWS KMS Integration** - Industry-standard encryption using AWS Key Management Service
- 🔄 **Transparent Encryption/Decryption** - Automatic encryption on write, decryption on read
- 🏢 **Multi-Tenant Support** - Different encryption keys per tenant/customer/context
- ⚡ **Keyring Caching** - Reduce object creation overhead with cached keyrings
- 🛡️ **AWS Encryption SDK** - Battle-tested encryption library with key commitment
- 📊 **CloudTrail Integration** - Audit trail of encryption operations
- 🔗 **Blob Storage Support** - Integrate with external storage for large encrypted fields

## When to Use This Package

Use this package when you need to:
- Encrypt sensitive data at rest in DynamoDB
- Comply with data protection regulations (GDPR, HIPAA, PCI-DSS)
- Implement multi-tenant data isolation with separate encryption keys
- Provide customers with their own encryption keys
- Meet data residency requirements
- Create audit trails of data access

**Note:** If you only need to exclude sensitive fields from logs, use the built-in `[Sensitive]` attribute instead. This package is only required for encryption at rest.

## Installation

```bash
dotnet add package Oproto.FluentDynamoDb.Encryption.Kms
```

**Prerequisites:**
- Oproto.FluentDynamoDb (core library)
- Oproto.FluentDynamoDb.Attributes
- AWS account with KMS access
- IAM permissions for `kms:GenerateDataKey` and `kms:Decrypt`

**Package Dependencies:**
This package uses `AWS.Cryptography.EncryptionSDK` (v4.x) - the current AWS Encryption SDK for .NET. This package provides:
- Standardized encryption message format compatible with AWS Encryption SDK implementations in other languages
- Key commitment to prevent key substitution attacks
- A choice of two committing algorithm suites (`AwsEncryptionSdkOptions.Algorithm`)

## Quick Start

### 1. Mark Fields for Encryption

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbEntity]
public partial class CustomerData
{
    [PartitionKey]
    public string CustomerId { get; set; } = string.Empty;
    
    public string Name { get; set; } = string.Empty;
    
    [Encrypted]  // Encrypted at rest
    [Sensitive]  // Also redacted from logs
    public string SocialSecurityNumber { get; set; } = string.Empty;
    
    [Encrypted]
    [Sensitive]
    public string CreditCardNumber { get; set; } = string.Empty;
}
```

### 2. Configure Encryption

```csharp
using Oproto.FluentDynamoDb.Encryption.Kms;

// Load KMS key ARN from secure configuration
var keyResolver = new DefaultKmsKeyResolver(
    defaultKeyId: configuration["Kms:DefaultKeyArn"]);

var options = new AwsEncryptionSdkOptions
{
    DefaultKeyId = configuration["Kms:DefaultKeyArn"],
    EnableCaching = true
};

var encryptor = new AwsEncryptionSdkFieldEncryptor(keyResolver, options);
```

### 3. Use with Table

```csharp
var table = new CustomerDataTable(dynamoClient, "customers", encryptor);

// Encryption happens automatically
await table.PutItem(customerData).ExecuteAsync();

// Decryption happens automatically
var result = await table.GetItem("customer-123").ExecuteAsync();
```

## Configuration

### AwsEncryptionSdkOptions

Complete configuration options:

```csharp
var options = new AwsEncryptionSdkOptions
{
    // Required: Default KMS key ARN
    DefaultKeyId = "arn:aws:kms:us-east-1:123456789012:key/abc-123",
    
    // Optional: Context-specific keys for multi-tenancy
    ContextKeyMap = new Dictionary<string, string>
    {
        ["tenant-a"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-a",
        ["tenant-b"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-b"
    },
    
    // Enable keyring caching (recommended)
    EnableCaching = true,
    
    // Algorithm suite used to encrypt (default shown). The only other accepted value is
    // "ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY"; anything else throws ArgumentException.
    Algorithm = "ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384",
    
    // External blob storage configuration
    ExternalBlobBucket = "my-encrypted-blobs",
    ExternalBlobKeyPrefix = "encrypted-fields/",
    AutoExternalBlobThreshold = 350 * 1024  // 350KB
};
```

Accepted `Algorithm` values. They are the AWS Encryption SDK suite names (the `ESDKAlgorithmSuiteId` members) and need the `ALG_` prefix: the same names without it are rejected. Both use AES-256-GCM, HKDF-SHA512 and key commitment:

- `ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384` (default): signed. Each message also carries an ECDSA P-384 signature, a public-key algorithm.
- `ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY`: unsigned. The message has no signature.

The setting applies to encryption. The suite is stored in each message, so values written with either suite still decrypt, whichever one is configured. Suites without key commitment are not accepted.

### Per-Field Configuration

Override cache TTL per field:

```csharp
[Encrypted(CacheTtlSeconds = 600)]  // 10 minutes for this field
public string HighFrequencyField { get; set; } = string.Empty;

[Encrypted(CacheTtlSeconds = 60)]  // 1 minute for this field
public string LowFrequencyField { get; set; } = string.Empty;
```

## Multi-Tenant Encryption

### Setting the Context

Set the encryption context of the calling async flow. It reaches the encryptor as `FieldEncryptionContext.ContextId` on writes and on reads.

```csharp
DynamoDbOperationContext.EncryptionContextId = "tenant-123";

await customerTable.Customers.PutAsync(customerData);
var customer = await customerTable.Customers.GetAsync("customer-id");
```

### Ambient Context

Use ambient context for middleware scenarios:

```csharp
// In middleware or request handler
DynamoDbOperationContext.EncryptionContextId = httpContext.GetTenantId();

// All operations in this async flow use the context
await customerTable.Customers.Put(data).PutAsync();
await customerTable.Customers.Get("key").GetItemAsync();

// Context automatically cleared when request completes
```

**Thread Safety:** `DynamoDbOperationContext.EncryptionContextId` flows through an `AsyncLocal`, which:
- Flows through async/await calls and into child tasks (`Task.Run`), which start with the id of the flow that created them
- Is isolated per async flow: setting the id in a child task or an awaited async method replaces the value for that flow only, so the parent and sibling flows keep their own ids (the setter stores a copy, it does not write into a shared object)
- Is not visible to the caller when it is set inside an awaited async method, so set it in the request-level code that starts the work
- Does not protect an `OperationContextData` object that you modify yourself: do not change properties of `DynamoDbOperationContext.Current`

### Custom Key Resolver

Implement `IKmsKeyResolver` for dynamic key resolution:

```csharp
public class DatabaseKmsKeyResolver : IKmsKeyResolver
{
    private readonly IKeyRepository _keyRepo;
    private readonly string _defaultKey;
    
    public DatabaseKmsKeyResolver(IKeyRepository keyRepo, string defaultKey)
    {
        _keyRepo = keyRepo;
        _defaultKey = defaultKey;
    }
    
    public string ResolveKeyId(string? contextId)
    {
        if (contextId == null)
            return _defaultKey;
            
        // Load from database, cache, external service, etc.
        var keyArn = _keyRepo.GetKmsKeyForTenant(contextId);
        return keyArn ?? _defaultKey;
    }
}

// Usage
var keyResolver = new DatabaseKmsKeyResolver(keyRepository, defaultKeyArn);
var encryptor = new AwsEncryptionSdkFieldEncryptor(keyResolver, options);
```

## AWS Encryption SDK Integration

This package uses `AWS.Cryptography.EncryptionSDK` v4.x, the current AWS Encryption SDK for .NET.

### Message Format

The AWS Encryption SDK provides:
- **Standardized Format** - Recognized by AWS services and tools
- **Algorithm Suite Stored in the Message** - Decryption reads the suite from the message header
- **Key Commitment** - Prevents key substitution attacks
- **Encryption Context** - Additional authenticated data (AAD)
- **Digital Signatures** - With the signed default suite only

### Encryption Context

Each encrypted field includes encryption context for auditability:

```csharp
{
    "field": "SensitiveData",
    "context": "tenant-123",  // Your context ID
    "entity": "CustomerData"
}
```

This context:
- Appears in CloudTrail logs for audit trails
- Provides additional security (AAD)
- Prevents ciphertext substitution attacks
- Is validated during decryption

### Keyring Caching

When `EnableCaching` is set to `true`, keyrings are cached to reduce object creation overhead:

```csharp
var options = new AwsEncryptionSdkOptions
{
    EnableCaching = true  // Enable keyring caching
};
```

**Note:** The AWS Encryption SDK for .NET does not support data key caching like other language implementations (Java, Python). Each encryption operation calls KMS to generate a new data key. The `EnableCaching` option controls keyring object caching only.

**Benefits:**
- Reduced object creation overhead
- Tenant isolation via cache key partitioning (context ID included in cache key)

**For True Data Key Caching:** Consider using the AWS KMS Hierarchical Keyring, which stores branch keys in a DynamoDB table. This requires additional infrastructure setup but provides data key caching while maintaining SDK interoperability.

**Cost Context:** KMS API calls cost approximately $0.03 per 10,000 requests. For most applications, this overhead is acceptable.

## External Blob Storage

### Overview

For large fields that might exceed DynamoDB's 400KB item size limit, use external blob storage.

### Large Fields with BlobStorage

```csharp
[DynamoDbEntity]
public partial class Document
{
    [PartitionKey]
    public string DocumentId { get; set; } = string.Empty;
    
    // Stored in S3 through the registered blob provider
    [BlobStorage]
    [Sensitive]
    public BlobData<byte[]> LargeContent { get; set; } = default!;
}
```

`[BlobStorage]` and `[Encrypted]` on the same property do not compile today ([#280](https://github.com/oproto/fluent-dynamodb/issues/280)).

### Setup

```csharp
using Oproto.FluentDynamoDb.BlobStorage.S3;

var s3Client = new AmazonS3Client();
var blobStorage = new S3BlobStorage(
    s3Client,
    bucketName: "my-encrypted-blobs",
    keyPrefix: "documents/");

var encryptor = new AwsEncryptionSdkFieldEncryptor(
    keyResolver,
    options,
    blobStorage);  // Pass blob storage provider
```

### Automatic External Storage

Configure automatic external storage for large fields:

```csharp
var options = new AwsEncryptionSdkOptions
{
    AutoExternalBlobThreshold = 350 * 1024,  // 350KB
    ExternalBlobBucket = "my-encrypted-blobs",
    ExternalBlobKeyPrefix = "auto/"
};
```

When encrypted data exceeds the threshold, it's automatically stored externally even without `[BlobStorage]`.

## Error Handling

### FieldEncryptionException

All encryption errors throw `FieldEncryptionException`:

```csharp
try
{
    DynamoDbOperationContext.EncryptionContextId = "tenant-123";
    await table.Customers.Put(data).PutAsync();
}
catch (FieldEncryptionException ex)
{
    Console.WriteLine($"Field: {ex.FieldName}");
    Console.WriteLine($"Context: {ex.ContextId}");
    Console.WriteLine($"Key: {ex.KeyId}");
    Console.WriteLine($"Error: {ex.Message}");
    Console.WriteLine($"Inner: {ex.InnerException?.Message}");
}
```

### Common Errors

#### KMS Access Denied

**Error:**
```
FieldEncryptionException: Failed to encrypt field 'SensitiveData' - KMS access denied
```

**Solution:** Check IAM permissions for `kms:GenerateDataKey` and `kms:Decrypt`

**Required IAM Policy:**
```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Effect": "Allow",
      "Action": [
        "kms:GenerateDataKey",
        "kms:Decrypt"
      ],
      "Resource": "arn:aws:kms:us-east-1:123456789012:key/*"
    }
  ]
}
```

#### Data Key Generation Failed

**Error:**
```
FieldEncryptionException: Failed to generate data key for field 'SensitiveData'
```

**Solution:** Verify KMS key exists and is enabled

#### Decryption Failed

**Error:**
```
FieldEncryptionException: Failed to decrypt field 'SensitiveData' - data corruption or wrong key
```

**Solutions:**
- Verify correct KMS key is being used
- Check encryption context matches
- Verify data is not corrupted

## Performance Considerations

### KMS API Costs

KMS API calls have costs:
- `GenerateDataKey`: ~$0.03 per 10,000 requests
- `Decrypt`: ~$0.03 per 10,000 requests

**Recommendation:** Enable caching to minimize costs.

### Latency

Encryption adds latency:
- First encryption (no cache): ~50-100ms (KMS API call)
- Cached encryption: ~1-5ms (local encryption only)
- Decryption: Similar to encryption

**Recommendation:** Use caching and tune cache TTL based on your requirements.

### Throughput

Encryption is CPU-bound:
- AES-256-GCM: ~1-5 microseconds per KB
- Minimal impact on throughput for typical field sizes

**Recommendation:** Only encrypt truly sensitive fields.

## AOT Compatibility

### Build Configuration

This package is configured for AOT compatibility:
- `IsTrimmable=true`
- `IsAotCompatible=true`
- `EnableTrimAnalyzer=true`

**Build Status:** ✅ No trim/AOT warnings from encryption code

### Transitive Dependencies

The `AWS.Cryptography.EncryptionSDK` package has transitive dependencies that may have AOT limitations:

| Package | AOT Concern |
|---------|-------------|
| `DafnyRuntime` | Generated from Dafny; may use reflection internally |
| `BouncyCastle.Cryptography` | Known to have some AOT limitations |

### Recommendations

1. **Test in AOT Environment**: If deploying to Native AOT, thoroughly test encryption operations in that environment.

2. **Fallback Strategy**: If AOT issues are encountered at runtime, consider running encryption operations in a non-AOT service.

3. **Alternative for AOT-Critical Scenarios**: If full AOT compatibility is required, consider using AWS KMS directly with `AWSSDK.KeyManagementService` and implementing envelope encryption manually.

For detailed AOT compatibility information, see [IMPLEMENTATION_STATUS.md](./IMPLEMENTATION_STATUS.md).

## Security Best Practices

### Key Management

1. **Never Hardcode Keys** - Load KMS key ARNs from secure configuration
2. **Use IAM Policies** - Restrict KMS key access using IAM and key policies
3. **Enable CloudTrail** - Monitor KMS API calls for audit trails
4. **Rotate Keys** - Use KMS automatic key rotation
5. **Separate Keys** - Use different keys per tenant/environment

### Encryption

1. **Combine Attributes** - Use both `[Encrypted]` and `[Sensitive]`
2. **Selective Encryption** - Only encrypt truly sensitive fields
3. **Validate Context** - Ensure encryption context is set correctly
4. **Test Isolation** - Verify tenant data isolation

### Logging

1. **Always Use [Sensitive]** - Mark encrypted fields as sensitive
2. **Structured Logging** - Use structured logging to filter sensitive data
3. **Production Logging** - Consider disabling detailed logging in production

## Troubleshooting

### Diagnostic Warning

If you use `[Encrypted]` without this package, the source generator emits a warning:

```
Warning FDDB4001: Property 'SensitiveData' has [Encrypted] attribute but Oproto.FluentDynamoDb.Encryption.Kms package is not referenced
```

**Solution:** Add the package reference:

```bash
dotnet add package Oproto.FluentDynamoDb.Encryption.Kms
```

### Encryption Not Working

**Problem:** Data stored as plaintext

**Solutions:**
1. Verify `IFieldEncryptor` is passed to table constructor
2. Check `[Encrypted]` attribute is applied
3. Rebuild project to regenerate source code
4. Verify KMS key ARN is valid

### Context Not Flowing

**Problem:** Wrong encryption key used

**Solutions:**
1. Verify `DynamoDbOperationContext.EncryptionContextId` is set in the calling flow (`WithEncryptionContext()` was removed; it never had an effect)
2. Check the value is still set where the operation runs
3. Verify `IKmsKeyResolver` is configured correctly
4. Test key resolution logic

### Performance Issues

**Problem:** High latency or KMS costs

**Solutions:**
1. Enable caching: `EnableCaching = true`
2. Reduce encrypted field count
3. Monitor KMS API calls in CloudWatch

## Examples

### Basic Encryption

```csharp
// Entity definition
[DynamoDbEntity]
public partial class User
{
    [PartitionKey]
    public string UserId { get; set; } = string.Empty;
    
    [Encrypted]
    [Sensitive]
    public string Email { get; set; } = string.Empty;
}

// Setup
var keyResolver = new DefaultKmsKeyResolver(kmsKeyArn);
var encryptor = new AwsEncryptionSdkFieldEncryptor(keyResolver);
var table = new UserTable(dynamoClient, "users", encryptor);

// Usage
await table.PutItem(user).ExecuteAsync();
```

### Multi-Tenant Encryption

```csharp
// Setup with tenant-specific keys
var keyResolver = new DefaultKmsKeyResolver(
    defaultKeyId: defaultKeyArn,
    contextKeyMap: new Dictionary<string, string>
    {
        ["tenant-a"] = tenantAKeyArn,
        ["tenant-b"] = tenantBKeyArn
    });

var encryptor = new AwsEncryptionSdkFieldEncryptor(keyResolver);
var table = new CustomerTable(dynamoClient, "customers", encryptor);

// Usage with context
DynamoDbOperationContext.EncryptionContextId = "tenant-a";
await table.Customers.Put(customer).PutAsync();
```

### Custom Key Resolver

```csharp
// Custom resolver
public class DynamicKeyResolver : IKmsKeyResolver
{
    private readonly IConfiguration _config;
    
    public string ResolveKeyId(string? contextId)
    {
        if (contextId == null)
            return _config["Kms:DefaultKey"];
            
        return _config[$"Kms:Tenant:{contextId}:Key"] 
            ?? _config["Kms:DefaultKey"];
    }
}

// Usage
var keyResolver = new DynamicKeyResolver(configuration);
var encryptor = new AwsEncryptionSdkFieldEncryptor(keyResolver);
```

### External Blob Storage

```csharp
// Setup with blob storage
var s3Client = new AmazonS3Client();
var blobStorage = new S3BlobStorage(s3Client, "my-bucket", "encrypted/");

var options = new AwsEncryptionSdkOptions
{
    DefaultKeyId = kmsKeyArn,
    AutoExternalBlobThreshold = 350 * 1024
};

var encryptor = new AwsEncryptionSdkFieldEncryptor(
    keyResolver,
    options,
    blobStorage);

// Entity with a large blob field
[DynamoDbEntity]
public partial class Document
{
    [PartitionKey]
    public string DocumentId { get; set; } = string.Empty;
    
    [BlobStorage]
    public BlobData<byte[]> LargeContent { get; set; } = default!;
}
```

## See Also

- **[Field-Level Security Guide](../docs/advanced-topics/FieldLevelSecurity.md)** - Complete security guide
- **[Attribute Reference](../docs/reference/AttributeReference.md)** - Attribute documentation
- **[Advanced Types](../docs/advanced-topics/AdvancedTypes.md)** - Blob storage integration
- **[Error Handling](../docs/reference/ErrorHandling.md)** - Exception handling

## Links

- 📚 **Documentation**: [fluentdynamodb.dev](https://fluentdynamodb.dev/)
- 🐙 **GitHub**: [github.com/oproto/fluent-dynamodb](https://github.com/oproto/fluent-dynamodb)
- 📦 **NuGet**: [Oproto.FluentDynamoDb.Encryption.Kms](https://www.nuget.org/packages/Oproto.FluentDynamoDb.Encryption.Kms)

## License

MIT License - see [LICENSE](https://github.com/oproto/fluent-dynamodb/blob/main/LICENSE) for details.
