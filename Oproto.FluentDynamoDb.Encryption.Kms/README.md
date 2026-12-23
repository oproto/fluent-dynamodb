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
- 🔎 **Blind Index Hasher** - `KmsBlindIndexHasher` computes the keyed hash of a blind index with KMS `GenerateMac` (see [Blind Index With KMS](#blind-index-with-kms))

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
- Oproto.FluentDynamoDb (core library) of the same version, which NuGet installs with this package. It contains the source generator and the `[Encrypted]` and `[Sensitive]` attributes
- .NET 8 or .NET 10 (the package targets `net8.0` and `net10.0`)
- AWS account with KMS access
- IAM permissions for `kms:GenerateDataKey` and `kms:Decrypt`

**Package Dependencies:**
This package uses `AWS.Cryptography.EncryptionSDK` (v5.x), the AWS Encryption SDK for .NET. It provides:
- Standardized encryption message format compatible with AWS Encryption SDK implementations in other languages
- Key commitment to prevent key substitution attacks
- A choice of two committing algorithm suites (`AwsEncryptionSdkOptions.Algorithm`)

## Quick Start

### 1. Mark Fields for Encryption

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("customers")]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [Encrypted]  // Encrypted at rest
    [Sensitive]  // Also redacted from logs
    [DynamoDbAttribute("ssn")]
    public string SocialSecurityNumber { get; set; } = string.Empty;

    [Encrypted]
    [Sensitive]
    [DynamoDbAttribute("card_number")]
    public string CreditCardNumber { get; set; } = string.Empty;
}
```

### 2. Configure Encryption

```csharp
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Encryption.Kms;

// Load KMS key ARN from secure configuration
var keyResolver = new DefaultKmsKeyResolver(
    defaultKeyId: configuration["Kms:DefaultKeyArn"]);

var encryptor = new AwsEncryptionSdkFieldEncryptor(
    keyResolver,
    new AwsEncryptionSdkOptions { EnableCaching = true });

var tableOptions = new FluentDynamoDbOptions().WithEncryption(encryptor);
```

### 3. Use with Table

```csharp
var table = new CustomersTable(dynamoClient, "customers", tableOptions);

// Encryption happens automatically
await table.Customers.PutAsync(customer);

// Decryption happens automatically
var result = await table.Customers.GetAsync("customer-123");
```

## Configuration

### AwsEncryptionSdkOptions

The options that `AwsEncryptionSdkFieldEncryptor` reads:

```csharp
var options = new AwsEncryptionSdkOptions
{
    // Enable keyring caching (default: true)
    EnableCaching = true,

    // Algorithm suite used to encrypt (default shown). The only other accepted value is
    // "ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY"; anything else throws ArgumentException.
    Algorithm = "ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384"
};
```

Accepted `Algorithm` values. They are the AWS Encryption SDK suite names (the `ESDKAlgorithmSuiteId` members) and need the `ALG_` prefix: the same names without it are rejected. Both use AES-256-GCM, HKDF-SHA512 and key commitment:

- `ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384` (default): signed. Each message also carries an ECDSA P-384 signature, a public-key algorithm.
- `ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY`: unsigned. The message has no signature.

The setting applies to encryption. The suite is stored in each message, so values written with either suite still decrypt, whichever one is configured. Suites without key commitment are not accepted.

`AwsEncryptionSdkOptions` also has `DefaultKeyId` and `ContextKeyMap` properties. The encryptor does not read them. The KMS key of every operation comes from the `IKmsKeyResolver` that you pass to the constructor.

### Key Selection

`DefaultKmsKeyResolver` picks the key in this order: the alias map entry for the `KeyAlias` of the property, then the context map entry for `DynamoDbOperationContext.EncryptionContextId`, then the default key:

```csharp
var keyResolver = new DefaultKmsKeyResolver(
    defaultKeyId: "arn:aws:kms:us-east-1:123456789012:key/abc-123",
    contextKeyMap: new Dictionary<string, string>
    {
        ["tenant-a"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-a",
        ["tenant-b"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-b"
    },
    aliasKeyMap: new Dictionary<string, string>
    {
        ["pii"] = "arn:aws:kms:us-east-1:123456789012:key/pii",
        ["financial"] = "arn:aws:kms:us-east-1:123456789012:key/financial"
    });
```

### Per-Property Keys

`[Encrypted(KeyAlias = "...")]` passes the alias to the key resolver when the generated mapper writes the property with `Put` and when it reads the property. An update expression (`Update().Set(...)`) encrypts the value without the alias, so the resolver picks the key from the context id or the default key and a later read, which resolves the alias key, can fail. Write a property that has a `KeyAlias` with `Put`. Use a string literal:

```csharp
[Encrypted(KeyAlias = "pii")]
[DynamoDbAttribute("email")]
public string Email { get; set; } = string.Empty;

[Encrypted(KeyAlias = "financial")]
[DynamoDbAttribute("card_number")]
public string CardNumber { get; set; } = string.Empty;
```

`[Encrypted]` also has a `CacheTtlSeconds` property, and `FieldEncryptionContext` carries it to the encryptor. `AwsEncryptionSdkFieldEncryptor` does not read it, because the AWS Encryption SDK for .NET has no data key cache (see [Keyring Caching](#keyring-caching)).

## Multi-Tenant Encryption

### Setting the Context

Set the encryption context of the calling async flow. It reaches the encryptor as `FieldEncryptionContext.ContextId` on writes and on reads.

```csharp
using Oproto.FluentDynamoDb.Context;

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
await customerTable.Customers.PutAsync(data);
await customerTable.Customers.GetAsync("key");

// Nothing clears the id. It is stored in an AsyncLocal, so it is visible in this async flow and in
// the flows started from it, and it ends with the flow. DynamoDbOperationContext.Clear() resets it earlier.
```

**Thread Safety:** `DynamoDbOperationContext.EncryptionContextId` flows through an `AsyncLocal`, which:
- Flows through async/await calls and into child tasks (`Task.Run`), which start with the id of the flow that created them
- Is isolated per async flow: setting the id in a child task or an awaited async method replaces the value for that flow only, so the parent and sibling flows keep their own ids (the setter stores a copy, it does not write into a shared object)
- Is not visible to the caller when it is set inside an awaited async method, so set it in the request-level code that starts the work
- Does not protect an `OperationContextData` object that you modify yourself: do not change properties of `DynamoDbOperationContext.Current`

### Custom Key Resolver

Implement `IKmsKeyResolver` for dynamic key resolution. The encryptor calls `ResolveKeyIdAsync` with the ambient context id and the `KeyAlias` of the property (both can be `null`):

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

    public async Task<string> ResolveKeyIdAsync(
        string? contextId,
        string? keyAlias = null,
        CancellationToken cancellationToken = default)
    {
        if (contextId == null)
            return _defaultKey;

        // Load from database, cache, external service, etc.
        var keyArn = await _keyRepo.GetKmsKeyForTenantAsync(contextId, cancellationToken);
        return keyArn ?? _defaultKey;
    }
}

// Usage
var keyResolver = new DatabaseKmsKeyResolver(keyRepository, defaultKeyArn);
var encryptor = new AwsEncryptionSdkFieldEncryptor(keyResolver, options);
```

## AWS Encryption SDK Integration

This package uses `AWS.Cryptography.EncryptionSDK` v5.x, the AWS Encryption SDK for .NET.

### Message Format

The AWS Encryption SDK provides:
- **Standardized Format** - Recognized by AWS services and tools
- **Algorithm Suite Stored in the Message** - Decryption reads the suite from the message header
- **Key Commitment** - Prevents key substitution attacks
- **Encryption Context** - Additional authenticated data (AAD)
- **Digital Signatures** - With the signed default suite only

### Encryption Context

Each encrypted field includes encryption context for auditability. The encryptor builds it from the name of the property and the context id:

```text
{
    "field": "SocialSecurityNumber",  // The property name
    "context": "tenant-123"           // DynamoDbOperationContext.EncryptionContextId, only when it is set
}
```

This context:

- Appears in CloudTrail logs for audit trails
- Provides additional security (AAD)
- Prevents ciphertext substitution attacks
- Is validated during decryption: a ciphertext whose `field` differs from the one of the read is rejected, and when the read has a context id, a ciphertext whose `context` differs is rejected. A read without a context id does not check `context`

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

## Blob Storage

`[Encrypted]` together with `[BlobStorage]` on one property is not supported. The source generator reports the error DYNDB140. `[Encrypted]` encrypts the value in the DynamoDB item, not the blob content; let the blob provider encrypt the content (for example S3 server-side encryption).

## Error Handling

### FieldEncryptionException

`AwsEncryptionSdkFieldEncryptor` throws `Oproto.FluentDynamoDb.Encryption.Kms.FieldEncryptionException`. (The core library has another class with the same name in `Oproto.FluentDynamoDb.Mapping`, so qualify the name when both namespaces are imported.) Your code sees that exception only where it calls the encryptor itself:

```csharp
using Oproto.FluentDynamoDb.Providers.Encryption;
IFieldEncryptor encryptor = null!;  // your AwsEncryptionSdkFieldEncryptor
var context = new FieldEncryptionContext { ContextId = "tenant-123" };
var plaintext = System.Text.Encoding.UTF8.GetBytes("123-45-6789");
try
{
    var encrypted = await encryptor.EncryptAsync(plaintext, "SocialSecurityNumber", context);
}
catch (Oproto.FluentDynamoDb.Encryption.Kms.FieldEncryptionException fe)
{
    Console.WriteLine($"Field: {fe.FieldName}");
    Console.WriteLine($"Context: {fe.ContextId}");
    Console.WriteLine($"Key: {fe.KeyId}");
    Console.WriteLine($"Alias: {fe.KeyAlias}");
    Console.WriteLine($"Error: {fe.Message}");
    Console.WriteLine($"Inner: {fe.InnerException?.Message}");
}
```

The entity mapper does not keep the exception of the encryptor on a write either. When `EncryptAsync` fails while an entity is written (`Put`, a `Put` in a transaction or a batch, `ToDynamoDbAsync`), the failure is an `Oproto.FluentDynamoDb.Mapping.FieldEncryptionException` with a message such as `Encryption of 'SocialSecurityNumber' failed (AmazonKeyManagementServiceException). The cause message is not shown because the property is [Encrypted].`, with no inner exception and no `Data`. `PutAsync` puts it in a `DynamoDbMappingException` as the inner exception. A cancellation stays an `OperationCanceledException`. A `catch` of the `Oproto.FluentDynamoDb.Encryption.Kms.FieldEncryptionException` around a write does not match.

```csharp
using Oproto.FluentDynamoDb.Mapping;

try
{
    DynamoDbOperationContext.EncryptionContextId = "tenant-123";
    await table.Customers.PutAsync(customer);
}
catch (DynamoDbMappingException ex)
    when (ex.InnerException is Oproto.FluentDynamoDb.Mapping.FieldEncryptionException)
{
    // The message names the property and the type of the cause, for example AmazonKeyManagementServiceException.
    Console.WriteLine(ex.InnerException.Message);
}
```

If you need the underlying KMS error of a write, log it in an `IFieldEncryptor` wrapper that catches the exception of `EncryptAsync`.

On a read, the mapper does not keep the exception of the encryptor. The `DynamoDbMappingException` ends in a `FormatException` that names the property and the type of the exception, because the message of an encryptor exception can hold decrypted text. See [Encryption Guide](https://github.com/oproto/fluent-dynamodb/blob/main/docs/core-features/encryption-guide.md#the-text-of-an-encrypted-value). If you need the underlying error, log it in an `IFieldEncryptor` wrapper that catches the exception of `DecryptAsync`. An `IKmsKeyResolver` runs before the decrypt call and sees only its own failures.

### Common Errors

The messages below are the ones that `AwsEncryptionSdkFieldEncryptor` creates.

#### KMS Access Denied

**Error (decryption):**

```
FieldEncryptionException: KMS access denied for key 'arn:aws:kms:...'. Verify IAM permissions for kms:Decrypt.
```

An encryption failure has the message `Failed to encrypt field '{field}': {message of the AWS exception}`.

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

#### Key Not Found or Disabled

**Error (decryption):**

```
FieldEncryptionException: KMS key 'arn:aws:kms:...' not found or disabled. Verify the key ARN is correct and the key is enabled.
```

**Solution:** Verify KMS key exists and is enabled

#### Key Resolver Returned No Key

**Error:**

```
FieldEncryptionException: Key resolver returned null or empty key ARN for field 'SocialSecurityNumber' (contextId: 'tenant-123', keyAlias: '').
```

**Solution:** Make `IKmsKeyResolver.ResolveKeyIdAsync` return a key for every context id and alias that your application uses

#### Decryption Failed

**Error:**

```
FieldEncryptionException: Failed to decrypt field 'SocialSecurityNumber': The ciphertext may have been encrypted with a different key or is corrupted.
```

**Solutions:**
- Verify correct KMS key is being used
- Check encryption context matches. A context mismatch has the message `Encryption context validation failed for field '{field}': Expected context '{expected}', found '{actual}'.`
- Verify data is not corrupted

## Blind Index With KMS

A blind index is a second attribute that holds a keyed hash (HMAC-SHA-256) of a plaintext, so that items with the same plaintext can be found by equality without storing the plaintext. `KmsBlindIndexHasher` computes that hash with AWS KMS `GenerateMac`, so the HMAC key never leaves KMS. It is the KMS key profile of the [Blind Index Specification](https://github.com/oproto/fluent-dynamodb/blob/main/docs/reference/BlindIndexSpecification.md), which defines the stored text that every writer must produce.

For the whole feature (declaring an index, tenants, searching, backfill and key rotation) see the [Searchable Encryption guide](https://github.com/oproto/fluent-dynamodb/blob/main/docs/core-features/searchable-encryption.md). The `[BlindIndex]` attribute declares an index. The generated mapper writes it on a put, a batch put and a transaction put, and an `Update(...).Set(x => new M { Ssn = ... })` of the source keeps it (also in a transaction), with the hasher that `FluentDynamoDbOptions.WithBlindIndex` registers for the index (the default provider, or the one that `Provider` names). An equality search of an entity-typed `Query` or `Scan` by the source (`x.Ssn == v`) or by the index property (`x.SsnIndex == v`) makes one `GenerateMac` call with the provider of the index, and the result is re-checked after the items are read. A projection that lists the source property answers the same search; a projection without it, `Count()`, a manual projection, the composite terminals and the raw response throw before any request, because they cannot check the items. A writer that does not go through the mapper uses the hasher through `BlindIndexAlgorithm`, the same call that the mapper makes.

### The KMS key

- Create an HMAC key: key spec `HMAC_256`, key usage `GENERATE_VERIFY_MAC`. The algorithm is `HMAC_SHA_256`.
- The principal that writes and searches needs `kms:GenerateMac` on the key.
- Never use the key that encrypts the field.
- Give the resolver a **key id or a key ARN, never an alias**. An alias can be pointed at another key without any change to your configuration, and then every stored value of that key version cannot be found any more, with nothing in the item to say why. `KmsBlindIndexHasher` throws a `BlindIndexException` for a key reference that is `alias/...` or an ARN whose resource starts with `alias/`, before it calls KMS. It checks only those two shapes; KMS rejects any other malformed reference.
- For one key version the mapping from (key version, tenant) to a key must not change to a key with different key material. A rotation uses a new key version and a new index attribute.

### One key per key version (the default)

```csharp
using Amazon.KeyManagementService;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Encryption.Kms;
using Oproto.FluentDynamoDb.Providers.Encryption;

var kmsClient = new AmazonKeyManagementServiceClient();
var ssnKeyArn = "arn:aws:kms:us-east-1:123456789012:key/1234abcd-12ab-34cd-56ef-1234567890ab";

var hasher = new KmsBlindIndexHasher(
    kmsClient,
    new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = ssnKeyArn }),
    keyVersions: new[] { 1 });

// Registered under a name, so that an index can select it with its Provider
var options = new FluentDynamoDbOptions().WithBlindIndex("kms", hasher);

// The text that a blind index stores for a value (null when the value has no index)
string? stored = await BlindIndexAlgorithm.ComputeStoredValueAsync(
    options.GetBlindIndexHasher("kms")!, "tenant-a", "ssn_idx", BlindIndexNormalization.DigitsOnly, 256, 1, "123-45-6789");
```

All tenants of a key version share the KMS key. The tenant id is in the HMAC message, so two tenants still get different text for the same value, but the key is shared: KMS has no key derivation.

### One key per tenant

```csharp
using Amazon.KeyManagementService;
using Oproto.FluentDynamoDb.Encryption.Kms;

var kmsClient = new AmazonKeyManagementServiceClient();
var sharedKeyArn = "arn:aws:kms:us-east-1:123456789012:key/1234abcd-12ab-34cd-56ef-1234567890ab";
var tenantKeyArns = new Dictionary<string, string>
{
    ["tenant-a"] = "arn:aws:kms:us-east-1:123456789012:key/aaaaaaaa-12ab-34cd-56ef-1234567890ab"
};

var resolver = new KmsKeyPerTenantResolver(
    (keyVersion, tenantId) => tenantId is not null && tenantKeyArns.TryGetValue(tenantId, out var arn) ? arn : null,
    fallbackByVersion: new Dictionary<int, string> { [1] = sharedKeyArn });

var hasher = new KmsBlindIndexHasher(kmsClient, resolver, new[] { 1 }, requireContextId: true);
```

A tenant that has no key gets the shared key of the key version when `fallbackByVersion` has one, otherwise the call fails with a `BlindIndexException`. A resolver of your own implements `IKmsBlindIndexKeyResolver`.

The tenant id is the same ambient value that encryption uses (`DynamoDbOperationContext.EncryptionContextId`). `null`, an empty string and a string of white space only are the same: no tenant. With `requireContextId: true` an operation without a tenant fails.

### What to know before you use it

- **KMS receives the message.** It holds the tenant id, the index attribute name and the normalized value, so the value that is indexed is sent to KMS (over TLS, like every KMS request). Decide whether that fits the sensitivity of the field.
- **One `GenerateMac` call for each hash.** The library does not cache a MAC and does not retry; the retry policy of your `IAmazonKeyManagementService` client applies. The price, the latency and the request quota of those calls are not measured here: check the AWS KMS pricing and quotas pages for your account and region.
- **KMS and local keys are alternatives.** A KMS key cannot be exported, so an index written with `KmsBlindIndexHasher` cannot be searched with `LocalBlindIndexHasher`, and the reverse. Switching uses a new index attribute.
- **Region.** The client calls the region it is configured for. Create it for the region of the keys.
- **The hasher does not own the client.** You create, configure and dispose it.
- **Nothing is called at construction.** A wrong key mapping, a missing permission or a key that is not an HMAC key fails on the first use. Compute one value per key version at startup if you want to find that early.

### Errors

Every failure of the resolver or of KMS (throttling, access denied, a disabled or missing key, a network error, a timeout of the client) is a `BlindIndexException`. The message names the type of the cause, for example `the KMS call failed (AmazonKeyManagementServiceException)`, and never the value, the tenant id, the key reference, the message of the AWS SDK or the MAC. The hasher replaces every exception from the resolver or from KMS, a `BlindIndexException` thrown by your own resolver or client too, so the message of your exception is not kept either (the message of a missing tenant key from `KmsKeyPerTenantResolver` is `the key resolver failed (BlindIndexException)`). The exception has no inner exception and no `Data`, so the original exception is not available to your code or to logs. A MAC from KMS that is not exactly 32 octets is rejected.

A cancelled token ends the operation with a bare `OperationCanceledException`. A timeout of the client while your token is not cancelled is reported as a failure of KMS.

## Performance Considerations

### KMS API Costs

KMS API calls have costs:

- `GenerateDataKey`: ~$0.03 per 10,000 requests
- `Decrypt`: ~$0.03 per 10,000 requests

Every encryption calls KMS to generate a data key, and every decryption calls KMS to decrypt one (see [Keyring Caching](#keyring-caching)). `EnableCaching` does not reduce the number of KMS calls.

**Recommendation:** Only encrypt the properties that need it. Each encrypted property of an item is one KMS call.

### Latency

The KMS calls dominate the cost of encryption. Each encrypted property of an item adds a KMS call to the write (`GenerateDataKey`) and to the read (`Decrypt`), so the added time depends on the region of the key, the network between your code and KMS, and KMS throttling. The keyring cache (see [Keyring Caching](#keyring-caching)) does not reduce the number of KMS calls. Measure the latency in your own environment.

**Recommendation:** Keep encrypted properties out of list views and projections that do not need them.

### Throughput

KMS limits the request rate per account and region, so many concurrent reads and writes of encrypted items can be throttled. The local AES-256-GCM work depends on the size of the field.

**Recommendation:** Only encrypt truly sensitive fields.

## AOT Compatibility

### Build Configuration

This package is configured for AOT compatibility:
- `IsTrimmable=true`
- `IsAotCompatible=true`
- `EnableTrimAnalyzer=true`

**Build Status:** ✅ No trim/AOT warnings from encryption code

`KmsBlindIndexHasher` and the two resolvers use the `IAmazonKeyManagementService` client of `AWSSDK.KeyManagementService` and no reflection of their own. A build of this package reports no trim or AOT warning from their source files. A run under Native AOT has not been tested.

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

For detailed AOT compatibility information, see [IMPLEMENTATION_STATUS.md](https://github.com/oproto/fluent-dynamodb/blob/main/Oproto.FluentDynamoDb.Encryption.Kms/IMPLEMENTATION_STATUS.md).

## Security Best Practices

### Key Management

1. **Never Hardcode Keys** - Load KMS key ARNs from secure configuration
2. **Use IAM Policies** - Restrict KMS key access using IAM and key policies
3. **Enable CloudTrail** - Monitor KMS API calls for audit trails
4. **Rotate Keys** - Use KMS automatic key rotation
5. **Separate Keys** - Use different keys per tenant/environment
6. **Blind Index Keys** - A blind index uses its own HMAC key (`kms:GenerateMac`), never the encryption key, and the resolver returns a key id or key ARN, not an alias (see [Blind Index With KMS](#blind-index-with-kms))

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
Warning SEC001: Property 'SocialSecurityNumber' on entity 'Customer' is marked with [Encrypted] but the Oproto.FluentDynamoDb.Encryption.Kms package is not referenced. Add the package reference to enable field-level encryption.
```

**Solution:** Add the package reference:

```bash
dotnet add package Oproto.FluentDynamoDb.Encryption.Kms
```

### Encryption Not Working

**Problem:** Data stored as plaintext

**Solutions:**
1. Verify the `IFieldEncryptor` is set on the options (`new FluentDynamoDbOptions().WithEncryption(encryptor)`) and that the options are passed to the table constructor. Without an encryptor, a Put throws a `DynamoDbMappingException` whose inner exception is an `InvalidOperationException`, and an update expression throws the `InvalidOperationException` directly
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
1. Keep `EnableCaching = true` (the default). It avoids creating a keyring for every call, it does not reduce KMS calls
2. Reduce encrypted field count
3. Monitor KMS API calls in CloudWatch

## Examples

### Basic Encryption

```csharp
// Entity definition
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [Encrypted]
    [Sensitive]
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
}

// Setup
var keyResolver = new DefaultKmsKeyResolver(kmsKeyArn);
var encryptor = new AwsEncryptionSdkFieldEncryptor(keyResolver);
var table = new UsersTable(dynamoClient, "users", new FluentDynamoDbOptions().WithEncryption(encryptor));

// Usage
await table.Users.PutAsync(user);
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
var table = new CustomersTable(dynamoClient, "customers", new FluentDynamoDbOptions().WithEncryption(encryptor));

// Usage with context
DynamoDbOperationContext.EncryptionContextId = "tenant-a";
await table.Customers.PutAsync(customer);
```

### Custom Key Resolver

```csharp
using Microsoft.Extensions.Configuration;

// Custom resolver
public class DynamicKeyResolver : IKmsKeyResolver
{
    private readonly IConfiguration _config;

    public DynamicKeyResolver(IConfiguration config) => _config = config;

    public Task<string> ResolveKeyIdAsync(
        string? contextId,
        string? keyAlias = null,
        CancellationToken cancellationToken = default)
    {
        if (contextId == null)
            return Task.FromResult(_config["Kms:DefaultKey"]!);

        return Task.FromResult(
            _config[$"Kms:Tenant:{contextId}:Key"]
            ?? _config["Kms:DefaultKey"]!);
    }
}

// Usage
var keyResolver = new DynamicKeyResolver(configuration);
var encryptor = new AwsEncryptionSdkFieldEncryptor(keyResolver);
```

## See Also

- **[Field-Level Security Guide](https://github.com/oproto/fluent-dynamodb/blob/main/docs/advanced-topics/FieldLevelSecurity.md)** - Complete security guide
- **[Encryption Guide](https://github.com/oproto/fluent-dynamodb/blob/main/docs/core-features/encryption-guide.md)** - How encrypted values are stored, read and migrated
- **[Attribute Reference](https://github.com/oproto/fluent-dynamodb/blob/main/docs/reference/AttributeReference.md)** - Attribute documentation
- **[Advanced Types](https://github.com/oproto/fluent-dynamodb/blob/main/docs/advanced-topics/AdvancedTypes.md)** - Blob storage integration
- **[Error Handling](https://github.com/oproto/fluent-dynamodb/blob/main/docs/reference/ErrorHandling.md)** - Exception handling

## Links

- 📚 **Documentation**: [fluentdynamodb.dev](https://fluentdynamodb.dev/)
- 🐙 **GitHub**: [github.com/oproto/fluent-dynamodb](https://github.com/oproto/fluent-dynamodb)
- 📦 **NuGet**: [Oproto.FluentDynamoDb.Encryption.Kms](https://www.nuget.org/packages/Oproto.FluentDynamoDb.Encryption.Kms)

## License

MIT License - see [LICENSE](https://github.com/oproto/fluent-dynamodb/blob/main/LICENSE) for details.
