# AWS Encryption SDK Field Encryption - Implementation Status

## Overview

Field-level encryption using AWS Encryption SDK with KMS keyring support is **complete**. All core encryption functionality is implemented and tested.

## Completed Features

### Core Encryption ✅
- **EncryptAsync**: Full implementation using AWS Encryption SDK with KMS keyring
- **DecryptAsync**: Full implementation with encryption context validation
- **Algorithm Suite**: `AwsEncryptionSdkOptions.Algorithm` accepts `ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384` (default, signed) and `ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY` (unsigned). Both commit to the key. The values are the SDK's own suite names with the `ALG_` prefix, and a value without the prefix is rejected
- **Encryption Context**: Field name and context ID bound to ciphertext for audit trails

### Key Management ✅
- **IKmsKeyResolver**: Interface for resolving context IDs to KMS key ARNs
- **DefaultKmsKeyResolver**: Default implementation with context-to-key mapping
- **Keyring Caching**: Thread-safe keyring caching with tenant isolation

### Error Handling ✅
- **FieldEncryptionException**: Comprehensive exception with field name, context ID, and key ARN
- **Null Key Rejection**: Validates key resolver returns non-empty key ARN
- **Error Wrapping**: All SDK exceptions wrapped with context information
- **Clear Error Messages**: Specific messages for access denied, key not found, and decryption failures

### Blind Index Hasher (KMS profile) ✅
Part of the blind index for searching `[Encrypted]` properties (#320). The hasher is implemented and the generated mapper writes the index on a put, a batch put and a transaction put (a substitute KMS client in the tests of the write path). The update path is implemented. An equality search of an entity-typed `Query` or `Scan` (`x.Ssn == v` or `x.SsnIndex == v`) makes one `GenerateMac` call with the provider of the index and is re-checked after the read; a projection that lists the source property answers the same search, and a projection without it, `Count()`, a manual projection, the composite terminals and the raw response throw before any request.
- **KmsBlindIndexHasher**: implements `IBlindIndexHasher`. One KMS `GenerateMac` call (`HMAC_SHA_256`) for each MAC, over the message that `BlindIndexAlgorithm` builds. No caching of a MAC, no retry in the library (the retry policy of the client applies). The result must be exactly 32 octets
- **IKmsBlindIndexKeyResolver**: maps (key version, canonical tenant id) to a KMS key id or key ARN
- **KmsKeyPerVersionResolver** (one key per key version, the documented default) and **KmsKeyPerTenantResolver** (a function from key version and tenant to a key, with an optional shared key per key version)
- **Alias rejection**: a key reference that is `alias/...` or an ARN whose resource starts with `alias/` is rejected with `BlindIndexException` before KMS is called (`KmsKeyPerVersionResolver` and the fallback map of `KmsKeyPerTenantResolver` reject an alias at construction; the key that the callback of `KmsKeyPerTenantResolver` returns, and the result of any other resolver, is rejected by `KmsBlindIndexHasher` on first use). No other shape of key reference is checked
- **Sanitized failures**: every resolver or KMS failure, a `BlindIndexException` thrown by a resolver or a client included, is replaced by a `BlindIndexException` that names the type of the cause and holds no value, tenant id, key reference, tag or message of the cause; no inner exception, no `Data`. A cancelled token gives a bare `OperationCanceledException`; a client timeout with an uncancelled token is a failure of KMS
- **Tests**: `Oproto.FluentDynamoDb.Encryption.Kms.UnitTests/BlindIndex/` uses a substitute `IAmazonKeyManagementService` whose keys hold the key material of the specification vectors: the direct-key vectors DK1 to DK3 and every stored-value vector that has an index equal the KMS result. They cover alias rejection, tenant-per-key mapping, failure sanitization with a marker value, cancellation, MAC length and throttling
- **Not verified**: that a real KMS key returns the same MAC as a local HMAC with the same key material (the claim rests on the KMS documentation, which states conformance with RFC 2104; a non-exportable key cannot be compared), and any call against real KMS. No latency, throughput or price figure was measured. A Native AOT run was not tested
- The main package gained `InternalsVisibleTo("Oproto.FluentDynamoDb.Encryption.Kms")` so that the hasher can create `BlindIndexException`; it adds no public API

### Public API Changes
- **Added**: `KmsBlindIndexHasher`, `IKmsBlindIndexKeyResolver`, `KmsKeyPerVersionResolver` and `KmsKeyPerTenantResolver`. Nothing existing changed
- **IFieldEncryptor**: Members unchanged (`EncryptAsync`, `DecryptAsync`); the interface is in the `Oproto.FluentDynamoDb.Providers.Encryption` namespace
- **IKmsKeyResolver**: `ResolveKeyId` became `ResolveKeyIdAsync(string? contextId, string? keyAlias = null, CancellationToken cancellationToken = default)`, which returns `Task<string>`. An implementation written for the earlier interface must be changed
- **FieldEncryptionContext**: Gained the optional `KeyAlias` property; the other members are unchanged
- **FieldEncryptionException**: Gained the `KeyAlias` property and constructors with a `keyAlias` parameter; the earlier constructors remain

### Testing
- **Property-Based Tests**: Key resolution priority, cache key partitioning by context id, null and invalid key rejection, error wrapping. Round-trip consistency, ciphertext shape, encryption context preservation and tenant isolation of ciphertext need AWS KMS access and are marked `Skip = "Requires AWS KMS access"`
- **Unit Tests**: Constructor, key resolution, error handling, configuration
- **Public API Surface Tests**: Interface and class signature verification

## Known Limitations

### Data Key Caching Not Supported
The AWS Encryption SDK for .NET does not support data key caching like other language implementations (Java, Python, JavaScript). Each encryption operation calls KMS to generate a new data key.

**Impact:**
- Higher KMS API call volume compared to implementations with data key caching
- Cost: ~$0.03 per 10,000 KMS API calls (acceptable for most applications)

**Workaround:**
For applications requiring reduced KMS API calls, consider using the AWS KMS Hierarchical Keyring, which stores branch keys in a DynamoDB table. This requires additional infrastructure setup.

### AOT Compatibility

**Build Status:** ✅ No trim/AOT warnings from encryption code

The `Oproto.FluentDynamoDb.Encryption.Kms` project is configured with:
- `IsTrimmable=true`
- `IsAotCompatible=true`
- `EnableTrimAnalyzer=true`

The encryption code itself produces **zero trim analyzer warnings**. However, the `AWS.Cryptography.EncryptionSDK` package has transitive dependencies that may have AOT limitations:

#### Transitive Dependencies with AOT Considerations

| Package | Version | AOT Concern |
|---------|---------|-------------|
| `DafnyRuntime` | 4.9.0 | Generated from Dafny specifications; may use reflection internally |
| `BouncyCastle.Cryptography` | 2.6.2 | Known to have some AOT limitations in certain cryptographic operations |
| `AWS.Cryptography.MaterialProviders` | 2.0.0 | Depends on DafnyRuntime |
| `AWS.Cryptography.Internal.*` | 2.0.0 | Internal AWS packages with Dafny-generated code |

#### What This Means

1. **Our Code is AOT-Safe**: The `AwsEncryptionSdkFieldEncryptor` class and all supporting code in this package:
   - Uses no reflection
   - Uses no dynamic code generation
   - Produces no trim analyzer warnings

2. **AWS SDK Dependencies May Not Be**: The AWS Encryption SDK and its dependencies are generated from Dafny and may use patterns that are not fully AOT-compatible. AWS has not officially certified these packages for Native AOT.

3. **Runtime Behavior**: The encryption operations may work in AOT environments, but this depends on:
   - Which code paths are exercised
   - Whether the trimmer preserves necessary types
   - The specific AOT runtime configuration

#### Recommendations

1. **Test in AOT Environment**: If deploying to Native AOT, thoroughly test encryption operations in that environment during CI/CD.

2. **Fallback Strategy**: If AOT issues are encountered at runtime:
   - Consider running encryption operations in a non-AOT service/Lambda
   - Use a separate microservice for encryption that runs in standard .NET runtime

3. **Monitor AWS Updates**: AWS may improve AOT support in future versions of the Encryption SDK.

4. **Alternative for AOT-Critical Scenarios**: If full AOT compatibility is required:
   - Consider using AWS KMS directly with `AWSSDK.KeyManagementService` (which has better AOT support)
   - Implement envelope encryption manually using .NET's built-in AES-GCM
   - Note: This loses interoperability with AWS Encryption SDK in other languages

### Pluggable Data Key Cache Deferred
The pluggable data key cache feature (IDataKeyCache) was removed from this implementation because:
- AWS Encryption SDK handles data key generation internally
- Implementing custom envelope encryption would break interoperability with other AWS Encryption SDK implementations
- The AWS KMS Hierarchical Keyring is the recommended alternative for data key caching

## Build Status

✅ **Project builds successfully** with no compilation errors
✅ **All unit tests passing**
✅ **All property-based tests that do not need AWS KMS access passing**
✅ **No trim analyzer warnings**
