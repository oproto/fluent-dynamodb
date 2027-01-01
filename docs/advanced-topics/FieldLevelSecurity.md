---
title: "Field-Level Security"
category: "advanced-topics"
order: 50
keywords: ["security", "encryption", "sensitive", "kms", "logging", "redaction", "multi-tenant"]
---

[Documentation](../README.md) > [Advanced Topics](README.md) > Field-Level Security

# Field-Level Security

Protect sensitive data in your DynamoDB entities through logging redaction and optional KMS-based encryption. This guide covers both mechanisms and how to use them together.

## Overview

Oproto.FluentDynamoDb provides two complementary security features:

1. **Logging Redaction** (Built-in) - Exclude sensitive field values from log output
2. **Field Encryption** (Optional) - Encrypt fields at rest using AWS KMS

Both features use simple attributes and integrate seamlessly with the source generator.

## Table of Contents

- [Logging Redaction](#logging-redaction)
- [Field Encryption](#field-encryption)
- [Multi-Context Encryption](#multi-context-encryption)
- [Per-Property Key Aliases](#per-property-key-aliases)
- [Projections](#encrypted-and-sensitive-properties-in-projections)
- [Combined Security Features](#combined-security-features)
- [Integration with Blob Storage](#integration-with-blob-storage)
- [Best Practices](#best-practices)
- [Troubleshooting](#troubleshooting)

---

## Logging Redaction

### Overview

The `[Sensitive]` attribute marks fields that should be excluded from logging output. This is useful for compliance with data protection regulations like GDPR, HIPAA, or PCI-DSS.

### Basic Usage

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("Users")]
public partial class User
{
    [PartitionKey]
    public string UserId { get; set; } = string.Empty;
    
    public string Name { get; set; } = string.Empty;
    
    [Sensitive]  // Redacted from logs
    public string Email { get; set; } = string.Empty;
    
    [Sensitive]  // Redacted from logs
    public string PhoneNumber { get; set; } = string.Empty;
}
```

### How It Works

When logging is enabled, sensitive field values are replaced with `[REDACTED]`:

```csharp
// Log output:
// { UserId: "user-123", Name: "John Doe", Email: "[REDACTED]", PhoneNumber: "[REDACTED]" }
```

The field name is preserved for debugging, but the value is hidden.

### What Gets Redacted

The `[Sensitive]` attribute affects:
- LINQ expression logging (query and filter expressions)
- String-based expression logging
- Query parameter logging
- Query results logging
- Lambda expressions on a projection type (a projection takes the `[Sensitive]` flag of its source property)
- Put operation logging
- Update operation logging
- Error messages containing entity data
- The exception of a failed read: for a `[Sensitive]` or `[Encrypted]` property, the message, `Context`, `ToString()` and the inner exceptions of the `DynamoDbMappingException` hold neither the stored nor the decrypted value. The inner exception is a `FormatException` that names the property and the expected type. A failed decrypt names the property and the type of the encryptor's exception, not its message. The reference key of a `[Sensitive]` `[BlobStorage]` property, the text of the components of a `[Sensitive]` key (`Keys.Extract*Components`, `[Extracted]`, the failure of a computed key, the warnings of a constant key and of a related child item) and the attribute values of a composite entity that failed to assemble (only the key attributes are kept) are not shown either. The same holds for a cancelled decrypt, a property setter that throws while a decrypted value is assigned, a failed `IFieldEncryptor.EncryptAsync` (a `FieldEncryptionException` that names the property and the type of the cause) and the sort key of a related child item whose own sort key is `[Sensitive]` while the parent's is not. For a `[Sensitive]` or `[Encrypted]` blob, the upload, cleanup and delete paths of `BestEffortCleanupStrategy` and `NoCleanupStrategy` and the generated write log `[redacted]` in place of the reference key and the type name of the provider's or serializer's exception in place of its message; the `BlobStorageException` has a null `ReferenceKey`
- All diagnostic output from `IDynamoDbLogger`

### Redaction in LINQ Expressions

When using LINQ expressions, sensitive property values are automatically redacted:

```csharp
var email = "user@example.com";
var ssn = "123-45-6789";

await table.Query<User>()
    .Where(x => x.PartitionKey == userId)
    .WithFilter<User>(x => x.Email == email && x.SocialSecurityNumber == ssn)
    .ToListAsync();

// Log output:
// Filter expression: email = :p0 AND ssn = :p1
// Parameters: { :p0 = [REDACTED], :p1 = [REDACTED] }
```

### Installation

No additional packages required - logging redaction is built into the core library.

```bash
dotnet add package Oproto.FluentDynamoDb
```

---

## Field Encryption

### Overview

The `[Encrypted]` attribute marks fields for encryption at rest using AWS KMS. Encrypted data is stored in DynamoDB as binary (B) attribute type using the AWS Encryption SDK message format.

### Installation

Field encryption requires the optional encryption package:

```bash
dotnet add package Oproto.FluentDynamoDb.Encryption.Kms
```

This package includes:
- AWS Encryption SDK integration
- KMS keyring support
- Data key caching
- Encryption context management

### Basic Usage

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("CustomerData")]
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

### Setup and Configuration

#### 1. Configure KMS Key Resolution

```csharp
using Oproto.FluentDynamoDb.Encryption.Kms;

// Load KMS key ARNs from secure configuration (NOT hardcoded!)
var keyResolver = new DefaultKmsKeyResolver(
    defaultKeyId: configuration["Kms:DefaultKeyArn"],
    contextKeyMap: new Dictionary<string, string>
    {
        ["tenant-a"] = configuration["Kms:TenantA:KeyArn"],
        ["tenant-b"] = configuration["Kms:TenantB:KeyArn"]
    },
    aliasKeyMap: new Dictionary<string, string>
    {
        ["pii"] = configuration["Kms:PiiKeyArn"],
        ["financial"] = configuration["Kms:FinancialKeyArn"]
    });
```

**Security Note:** Never hardcode KMS key ARNs in source code. Always load from secure configuration, environment variables, or a secrets manager.

#### 2. Configure Encryption Options

```csharp
var encryptorOptions = new AwsEncryptionSdkOptions
{
    EnableCaching = true
};
```

#### 3. Create Field Encryptor

```csharp
var encryptor = new AwsEncryptionSdkFieldEncryptor(keyResolver, encryptorOptions);
```

#### 4. Configure FluentDynamoDbOptions and Pass to Table

```csharp
using Oproto.FluentDynamoDb;

var options = new FluentDynamoDbOptions()
    .WithEncryption(encryptor);

var table = new CustomerDataTable(dynamoClient, "customers", options);
```

#### Complete Setup Example

Here's a complete example showing all the steps together:

```csharp
using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Encryption.Kms;

// 1. Create DynamoDB client
var dynamoClient = new AmazonDynamoDBClient();

// 2. Configure key resolver (load from secure configuration!)
var keyResolver = new DefaultKmsKeyResolver(
    defaultKeyId: configuration["Kms:DefaultKeyArn"]);

// 3. Configure encryption options
var encryptorOptions = new AwsEncryptionSdkOptions
{
    EnableCaching = true
};

// 4. Create encryptor
var encryptor = new AwsEncryptionSdkFieldEncryptor(keyResolver, encryptorOptions);

// 5. Configure FluentDynamoDbOptions with encryption
var options = new FluentDynamoDbOptions()
    .WithEncryption(encryptor);

// 6. Create table with options
var table = new CustomerDataTable(dynamoClient, "customers", options);
```

### How It Works

1. **Encryption**: Before storing in DynamoDB, the source generator calls `IFieldEncryptor.EncryptAsync()`
2. **Storage**: Encrypted data is stored as Binary (B) attribute type in AWS Encryption SDK format
3. **Decryption**: When reading from DynamoDB, the source generator calls `IFieldEncryptor.DecryptAsync()`
4. **Transparency**: Your application code works with plaintext - encryption/decryption is automatic

### Encryption Format

Encrypted fields use the AWS Encryption SDK message format, which includes:
- Algorithm suite identifier
- Encrypted data key(s)
- Initialization vector (IV)
- Encrypted content
- Authentication tag
- Digital signature (only with the signed default suite; see `AwsEncryptionSdkOptions.Algorithm`)

This format is:
- Industry-standard and interoperable with other AWS services
- Includes built-in integrity checking
- Stores the algorithm suite in each message, so decryption does not depend on the configured suite
- Prevents key substitution attacks (key commitment)

---

## Multi-Context Encryption

### Overview

Multi-context encryption allows different encryption keys for different contexts (tenants, customers, regions, etc.). This is essential for:
- Multi-tenant applications
- Data residency requirements
- Customer-managed keys
- Regulatory compliance

### Context Flow

The encryption context is passed at runtime, not hardcoded in attributes:

```csharp
// The ambient context of the calling async flow (set it in middleware, or before the operation).
// It reaches the encryptor as FieldEncryptionContext.ContextId on writes and on reads.
DynamoDbOperationContext.EncryptionContextId = "tenant-123";
await table.Customers.Put(customer).PutAsync();
var found = await table.Customers.Query(x => x.CustomerId == customerId).ToListAsync();
```

### Encrypted Properties in Expressions

An `[Encrypted]` property can only be used in a key condition, a filter or a condition expression with `AttributeExists()`, `AttributeNotExists()` and a comparison with `null`, on the property itself. The stored attribute is ciphertext that changes with every write, so a comparison could never match, and the plaintext would be sent to DynamoDB. A lambda that compares the property with a value throws `UnsupportedExpressionException` when the expression is built, unless the property is the source of a `[BlindIndex]` and the comparison is `==` (see [Searchable Encryption](../core-features/searchable-encryption.md)):

```csharp
[DynamoDbTable("patients")]
public partial class Patient
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PatientId { get; set; } = string.Empty;

    [Encrypted]
    [Sensitive]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }
}

var patientId = "patient-1";
var ssn = "123-45-6789";
try
{
    table.Patients.Query(x => x.PatientId == patientId).WithFilter(x => x.Ssn == ssn);
}
catch (UnsupportedExpressionException ex)
{
    // "Property 'Ssn' is marked [Encrypted] and cannot be compared in a key, filter or condition expression. ..."
    Console.WriteLine(ex.Message);
}
```

- `AttributeExists()` and `AttributeNotExists()` send no value and keep working on the encrypted property itself (`x.Ssn`, `x.Profile.TaxId`). A comparison with `null` is not rejected either. A member or element of the property (`x.Ssn.Length.AttributeNotExists()`) is rejected: the attribute is stored as one block of ciphertext, so the check would give the same answer for every item.
- The same applies to `!=`, `<`, `>`, `Between`, `StartsWith`, `Contains`, `CompareTo` and `Size()` (also with a `null` argument), to another property on the other side (`x.Ssn == x.Name`), and to a member or element of the property, on entities, projections, KeysOnly records and nested map members.
- In an update expression, a collection assigned to an `[Encrypted]` property (`Set()` of a list or set, `Add`, `Delete`, `ListAppend`, `ListPrepend`), and `Append`, `Prepend`, `AppendRange`, `PrependRange` and `SetAt`, throw, because only a single value (a string, a number, a `bool` or a `byte[]`) is encrypted. A `byte[]` assigned to an `[Encrypted]` `byte[]` property is encrypted as its raw bytes. Keep sensitive values in `[Encrypted]` string properties, or in one encrypted string such as serialized JSON.
- Format strings and `WithValue()` are not checked, because a placeholder does not say which attribute it is compared with. Do not pass the plaintext of an encrypted attribute there.
- To find items by an exact encrypted value, declare a `[BlindIndex]` on a `string` property and search `x.Ssn == value` (see [Searchable Encryption](../core-features/searchable-encryption.md)). Without one, compare after the read or keep a separate lookup attribute that is not encrypted: see [Encrypted Properties in Expressions](../core-features/encryption-guide.md#encrypted-properties-in-expressions) in the Encryption Guide.

### Key Resolution

The context string (e.g., "tenant-123") and optional key alias are passed to `IKmsKeyResolver`, which returns the appropriate KMS key ARN:

```csharp
public interface IKmsKeyResolver
{
    Task<string> ResolveKeyIdAsync(
        string? contextId,
        string? keyAlias = null,
        CancellationToken cancellationToken = default);
}
```

The resolver receives:
- `contextId` — A runtime value (e.g., tenant ID) set via `DynamoDbOperationContext.EncryptionContextId`
- `keyAlias` — An optional data classification alias from `[Encrypted(KeyAlias = "...")]` on the property
- `cancellationToken` — For cooperative cancellation of async operations

### Default Implementation

The `DefaultKmsKeyResolver` uses dictionary-based lookup with a three-tier resolution priority:

1. **Alias map** — `keyAlias` → `aliasKeyMap` (highest priority)
2. **Context map** — `contextId` → `contextKeyMap`
3. **Default key** — `defaultKeyId` (fallback)

```csharp
var keyResolver = new DefaultKmsKeyResolver(
    defaultKeyId: "arn:aws:kms:us-east-1:123456789012:key/default-key-id",
    contextKeyMap: new Dictionary<string, string>
    {
        ["tenant-a"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-a-key",
        ["tenant-b"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-b-key",
        ["tenant-c"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-c-key"
    },
    aliasKeyMap: new Dictionary<string, string>
    {
        ["pii"] = "arn:aws:kms:us-east-1:123456789012:key/pii-key",
        ["financial"] = "arn:aws:kms:us-east-1:123456789012:key/financial-key"
    });

// Resolution examples:
// keyAlias="pii", contextId="tenant-a" → uses pii-key (alias wins)
// keyAlias=null, contextId="tenant-a"  → uses tenant-a-key (context fallback)
// keyAlias=null, contextId="unknown"   → uses default-key-id (final fallback)
// keyAlias=null, contextId=null        → uses default-key-id
```

All lookups are case-sensitive. All code paths return `Task.FromResult` (no actual async I/O).

### Custom Key Resolver

For dynamic key resolution (database, external service, etc.):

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
        cancellationToken.ThrowIfCancellationRequested();
        
        if (contextId == null)
            return _defaultKey;
            
        // Load from database, cache, external service, etc.
        var keyArn = await _keyRepo.GetKmsKeyForTenantAsync(contextId, cancellationToken);
        return keyArn ?? _defaultKey;
    }
}
```

### Ambient Context (AsyncLocal)

For middleware scenarios, use the ambient context:

```csharp
// In middleware or request handler
// AsyncLocal keeps the id per async flow, so concurrent requests do not share it
DynamoDbOperationContext.EncryptionContextId = tenantId;

// All operations in this async flow use the context
await table.Customers.Put(customer).PutAsync();
await table.Customers.Get("key").GetItemAsync();

// Context automatically cleared when request completes
```

**Thread Safety:** `DynamoDbOperationContext.EncryptionContextId` flows through an `AsyncLocal`, which:
- Flows through async/await calls and into child tasks (`Task.Run`), which start with the id of the flow that created them
- Is isolated per async flow: setting the id in a child task or an awaited async method replaces the value for that flow only, so the parent and sibling flows keep their own ids (the setter stores a copy, it does not write into a shared object)
- Is not visible to the caller when it is set inside an awaited async method, so set it in the request-level code that starts the work
- Does not protect an `OperationContextData` object that you modify yourself: do not change properties of `DynamoDbOperationContext.Current`

### Encryption Context in AWS Encryption SDK

The context identifier is included in the AWS Encryption SDK encryption context:

```csharp
{
    "field": "SensitiveData",
    "context": "tenant-123",  // Your context ID
    "entity": "CustomerData"
}
```

This provides:
- Audit trail in CloudTrail logs
- Additional authenticated data (AAD)
- Protection against ciphertext substitution

---

## Per-Property Key Aliases

### Overview

Key aliases enable per-property KMS key selection based on data classification. Different encrypted properties on the same entity can use different KMS keys — for example, PII fields can use one key while financial data uses another.

This is configured declaratively via the `[Encrypted(KeyAlias = "...")]` attribute property and resolved at runtime by `IKmsKeyResolver`.

### Basic Usage

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("CustomerData")]
public partial class CustomerData
{
    [PartitionKey]
    public string CustomerId { get; set; } = string.Empty;
    
    public string Name { get; set; } = string.Empty;
    
    // PII data → encrypted with the "pii" key alias
    [Encrypted(KeyAlias = "pii")]
    [Sensitive]
    public string SocialSecurityNumber { get; set; } = string.Empty;
    
    // Financial data → encrypted with the "financial" key alias
    [Encrypted(KeyAlias = "financial")]
    [Sensitive]
    public string CreditCardNumber { get; set; } = string.Empty;
    
    // General encrypted field → no alias, uses context or default key
    [Encrypted]
    [Sensitive]
    public string InternalNotes { get; set; } = string.Empty;
}
```

### How It Works

1. The source generator reads `KeyAlias` from `[Encrypted(KeyAlias = "...")]`
2. It emits the alias into `FieldEncryptionContext.KeyAlias` in the generated mapper code
3. At runtime, `ResolveKeyIdAsync(contextId, keyAlias, ct)` receives both the context and alias
4. The resolver uses the alias to select the appropriate KMS key

### Multi-Tenant with Data Classification

Combine `contextId` (tenant isolation) with `keyAlias` (data classification) for fine-grained key selection:

```csharp
public class MultiTenantClassifiedKeyResolver : IKmsKeyResolver
{
    private readonly IKeyRepository _keyRepo;
    private readonly IReadOnlyDictionary<string, string> _classificationKeys;
    private readonly string _defaultKey;
    
    public MultiTenantClassifiedKeyResolver(
        IKeyRepository keyRepo,
        IReadOnlyDictionary<string, string> classificationKeys,
        string defaultKey)
    {
        _keyRepo = keyRepo;
        _classificationKeys = classificationKeys;
        _defaultKey = defaultKey;
    }
    
    public async Task<string> ResolveKeyIdAsync(
        string? contextId,
        string? keyAlias = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        
        // Priority 1: Data classification key (e.g., PII, financial)
        if (keyAlias != null && _classificationKeys.TryGetValue(keyAlias, out var classKey))
            return classKey;
        
        // Priority 2: Tenant-specific key from external source
        if (contextId != null)
        {
            var tenantKey = await _keyRepo.GetKeyForTenantAsync(contextId, cancellationToken);
            if (tenantKey != null)
                return tenantKey;
        }
        
        // Priority 3: Default key
        return _defaultKey;
    }
}
```

### Convention-Based Resolver Using KMS Aliases

Use KMS aliases (e.g., `alias/pii-encryption`, `alias/financial-encryption`) instead of key ARNs for a simpler, convention-based approach:

```csharp
public class KmsAliasConventionResolver : IKmsKeyResolver
{
    private readonly string _aliasPrefix;
    private readonly string _defaultAlias;
    
    /// <param name="aliasPrefix">
    /// KMS alias prefix (e.g., "alias/myapp-"). The key alias from [Encrypted(KeyAlias)] 
    /// will be appended to form the full KMS alias.
    /// </param>
    /// <param name="defaultAlias">
    /// Default KMS alias when no keyAlias is specified (e.g., "alias/myapp-default").
    /// </param>
    public KmsAliasConventionResolver(string aliasPrefix, string defaultAlias)
    {
        _aliasPrefix = aliasPrefix;
        _defaultAlias = defaultAlias;
    }
    
    public Task<string> ResolveKeyIdAsync(
        string? contextId,
        string? keyAlias = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        
        // Convention: [Encrypted(KeyAlias = "pii")] → "alias/myapp-pii"
        if (keyAlias != null)
            return Task.FromResult($"{_aliasPrefix}{keyAlias}");
        
        // Convention: contextId "tenant-a" → "alias/myapp-tenant-a"
        if (contextId != null)
            return Task.FromResult($"{_aliasPrefix}{contextId}");
        
        return Task.FromResult(_defaultAlias);
    }
}

// Usage:
var resolver = new KmsAliasConventionResolver(
    aliasPrefix: "alias/myapp-",
    defaultAlias: "alias/myapp-default");

// [Encrypted(KeyAlias = "pii")]      → resolves to "alias/myapp-pii"
// [Encrypted(KeyAlias = "financial")] → resolves to "alias/myapp-financial"
// [Encrypted] with context "tenant-a" → resolves to "alias/myapp-tenant-a"
// [Encrypted] with no context         → resolves to "alias/myapp-default"
```

### DefaultKmsKeyResolver with Alias Map

For static alias-to-key mappings, use the built-in `DefaultKmsKeyResolver`:

```csharp
var resolver = new DefaultKmsKeyResolver(
    defaultKeyId: "arn:aws:kms:us-east-1:123456789012:key/default-key",
    contextKeyMap: new Dictionary<string, string>
    {
        ["tenant-a"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-a-key",
        ["tenant-b"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-b-key"
    },
    aliasKeyMap: new Dictionary<string, string>
    {
        ["pii"] = "arn:aws:kms:us-east-1:123456789012:key/pii-key",
        ["financial"] = "arn:aws:kms:us-east-1:123456789012:key/financial-key"
    });

var encryptor = new AwsEncryptionSdkFieldEncryptor(resolver, new AwsEncryptionSdkOptions());
var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
```

### Resolution Priority

When both `contextId` and `keyAlias` are available, `DefaultKmsKeyResolver` follows this priority:

| Priority | Condition | Result |
|----------|-----------|--------|
| 1 (highest) | `keyAlias` is non-null AND found in `aliasKeyMap` | Returns alias mapping |
| 2 | `contextId` is non-null AND found in `contextKeyMap` | Returns context mapping |
| 3 (lowest) | Neither matches | Returns `defaultKeyId` |

---

## Encrypted and Sensitive Properties in Projections

A [projection model](../core-features/ProjectionModels.md) can include properties that its source entity marks `[Encrypted]` or `[Sensitive]`. The settings stay on the source property. An attribute written on the projection property is ignored and reported as [PROJ008](../diagnostics/PROJ/PROJ008.md).

```csharp
[DynamoDbTable("Employees")]
public partial class Employee
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [Encrypted]
    [Sensitive]
    [DynamoDbAttribute("ssn")]
    public string? SocialSecurityNumber { get; set; }
}

[DynamoDbProjection(typeof(Employee))]
public partial class EmployeeProfile
{
    public string Id { get; set; } = string.Empty;
    public string? SocialSecurityNumber { get; set; }   // Decrypted by the projection's mapper
}

var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
var employees = new EmployeesTable(client, "Employees", options);

// A context-bound encryptor reads the ambient id when the query runs
DynamoDbOperationContext.EncryptionContextId = "tenant-1";

var profiles = await employees.Employees.Query(x => x.Id == "emp-123")
    .ToListAsync<Employee, EmployeeProfile>();
```

- **Decryption**: the query terminals map each item through the projection's async mapper, which calls `IFieldEncryptor.DecryptAsync()` with the source property name as the field name. The projection does not need to include the partition key.
- **Sync mapper**: `FromDynamoDb()` of a projection with an encrypted property throws `NotSupportedException`. Use a query terminal or `FromDynamoDbAsync()`.
- **No encryptor configured**: the query fails with a `DynamoDbMappingException` whose inner `InvalidOperationException` names `IFieldEncryptor`. The property is never left `null` silently.
- **Encryption context**: the context id is the ambient `DynamoDbOperationContext.EncryptionContextId` at the time the query runs.
- **Redaction**: a lambda expression on a projection type redacts the values of a `[Sensitive]` source property in the logs, as it does on the entity.
- **Cost**: decrypts run one after the other, per row and per field. For list views, leave encrypted properties out of the projection.

## Combined Security Features

### Using Both Attributes

Combine `[Sensitive]` and `[Encrypted]` for maximum protection:

```csharp
[DynamoDbTable("SecureEntities")]
public partial class SecureEntity
{
    [PartitionKey]
    public string EntityId { get; set; } = string.Empty;
    
    // Encrypted at rest AND redacted from logs
    [Encrypted]
    [Sensitive]
    public string HighlyConfidentialData { get; set; } = string.Empty;
    
    // Only redacted from logs (not encrypted)
    [Sensitive]
    public string Email { get; set; } = string.Empty;
    
    // Only encrypted (still appears in logs)
    [Encrypted]
    public string EncryptedButLogged { get; set; } = string.Empty;
    
    // Neither encrypted nor redacted
    public string PublicData { get; set; } = string.Empty;
}
```

### When to Use Each

| Scenario | Use `[Sensitive]` | Use `[Encrypted]` |
|----------|-------------------|-------------------|
| PII in logs | ✅ | Optional |
| Data at rest protection | Optional | ✅ |
| Compliance (GDPR, HIPAA) | ✅ | ✅ |
| Performance-critical | ✅ | ⚠️ Consider |
| Multi-tenant isolation | Optional | ✅ |
| Audit trail needed | Optional | ✅ |

---

## Integration with Blob Storage

### Overview

For large fields that might exceed DynamoDB's 400KB item size limit, use external blob storage.

### Large Fields with BlobStorage

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.BlobStorage;

[DynamoDbTable("Documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string DocumentId { get; set; } = string.Empty;
    
    public string Title { get; set; } = string.Empty;
    
    // Stored in S3 through the registered blob provider
    [BlobStorage]
    [Sensitive]
    [DynamoDbAttribute("content")]
    public BlobData<byte[]> LargeContent { get; set; } = default!;
}
```

`[BlobStorage]` and `[Encrypted]` on the same property are the error [DYNDB140](../diagnostics/DYNDB/DYNDB140.md): `[Encrypted]` encrypts the value in the DynamoDB item, not the blob content. Let the blob provider encrypt the content (for example S3 server-side encryption), or use `[Encrypted]` on an inline property.

### S3 Blob Storage Setup

An entity with `[Encrypted]` properties and, on other properties, `[BlobStorage]` properties needs both configured in `FluentDynamoDbOptions`:

```csharp
using Amazon.S3;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.BlobStorage.S3;
using Oproto.FluentDynamoDb.Encryption.Kms;

// Create S3 blob provider
var s3Client = new AmazonS3Client();
var blobProvider = new S3BlobProvider(
    s3Client,
    bucketName: "my-encrypted-blobs",
    keyPrefix: "documents/");

// Create encryptor
var keyResolver = new DefaultKmsKeyResolver(configuration["Kms:DefaultKeyArn"]);
var encryptor = new AwsEncryptionSdkFieldEncryptor(keyResolver);

// Configure both blob storage and encryption
var options = new FluentDynamoDbOptions()
    .WithBlobStorage(blobProvider)
    .WithEncryption(encryptor);

var table = new DocumentsTable(dynamoClient, "documents", options);
```

---

## Configuration Reference

### FluentDynamoDbOptions

The central configuration object for FluentDynamoDb. Use `WithEncryption()` to enable field-level encryption:

```csharp
var options = new FluentDynamoDbOptions()
    .WithEncryption(encryptor);
```

See the [Configuration Guide](../core-features/Configuration.md) for complete details on `FluentDynamoDbOptions`.

### AwsEncryptionSdkOptions

Configuration options for the AWS Encryption SDK field encryptor:

```csharp
public class AwsEncryptionSdkOptions
{
    /// <summary>
    /// Enable keyring caching (default: true).
    /// Caches keyring objects to reduce creation overhead.
    /// Note: The AWS Encryption SDK for .NET does not support data key caching.
    /// Each encryption operation calls KMS to generate a new data key.
    /// </summary>
    public bool EnableCaching { get; set; } = true;
    
    /// <summary>
    /// Algorithm suite used to encrypt new values (default: ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384).
    /// Any value other than the two names below makes the encryptor constructor throw ArgumentException.
    /// </summary>
    public string Algorithm { get; set; } = 
        "ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384";
}
```

Accepted `Algorithm` values. They are the AWS Encryption SDK suite names (the `ESDKAlgorithmSuiteId` members) and need the `ALG_` prefix: the same names without it are rejected. Both use AES-256-GCM, HKDF-SHA512 and key commitment:

| Value | Meaning |
|-------|---------|
| `ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY_ECDSA_P384` (default) | Signed: each message also carries an ECDSA P-384 signature, a public-key algorithm. |
| `ALG_AES_256_GCM_HKDF_SHA512_COMMIT_KEY` | Unsigned: the message has no signature. |

The setting applies to encryption. The suite is stored in each message, so values written with either suite still decrypt, whichever one is configured. Suites without key commitment are not accepted, because the encryptor uses the AWS Encryption SDK default commitment policy, which refuses them.

### DefaultKmsKeyResolver

Resolves KMS key ARNs based on context identifiers and key aliases with three-tier priority:

```csharp
// Single key for all contexts
var keyResolver = new DefaultKmsKeyResolver(
    defaultKeyId: "arn:aws:kms:us-east-1:123456789012:key/my-key");

// Multi-tenant with per-tenant keys
var keyResolver = new DefaultKmsKeyResolver(
    defaultKeyId: "arn:aws:kms:us-east-1:123456789012:key/default-key",
    contextKeyMap: new Dictionary<string, string>
    {
        ["tenant-a"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-a-key",
        ["tenant-b"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-b-key"
    });

// Multi-tenant with per-property key aliases
var keyResolver = new DefaultKmsKeyResolver(
    defaultKeyId: "arn:aws:kms:us-east-1:123456789012:key/default-key",
    contextKeyMap: new Dictionary<string, string>
    {
        ["tenant-a"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-a-key",
        ["tenant-b"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-b-key"
    },
    aliasKeyMap: new Dictionary<string, string>
    {
        ["pii"] = "arn:aws:kms:us-east-1:123456789012:key/pii-key",
        ["financial"] = "arn:aws:kms:us-east-1:123456789012:key/financial-key"
    });
```

**Constructor Parameters:**

| Parameter | Type | Required | Description |
|-----------|------|----------|-------------|
| `defaultKeyId` | `string` | Yes | Fallback KMS key ARN. Must be non-null/non-whitespace. |
| `contextKeyMap` | `IReadOnlyDictionary<string, string>?` | No | Maps context IDs → key ARNs |
| `aliasKeyMap` | `IReadOnlyDictionary<string, string>?` | No | Maps key aliases → key ARNs |

### EncryptedAttribute

Per-field encryption configuration:

```csharp
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false)]
public sealed class EncryptedAttribute : Attribute
{
    /// <summary>
    /// Cache TTL for data keys (seconds) for this specific field.
    /// Default: 300 (5 minutes)
    /// Note: This value is passed via FieldEncryptionContext and may be used
    /// by encryption providers that support data key caching.
    /// </summary>
    public int CacheTtlSeconds { get; set; } = 300;
    
    /// <summary>
    /// Key alias for per-property KMS key selection.
    /// When specified, the resolver uses this alias to select a specific KMS key
    /// based on data classification (e.g., "pii", "financial").
    /// Default: null (uses context-based or default key selection)
    /// </summary>
    public string? KeyAlias { get; set; }
}
```

Example:

```csharp
[Encrypted(CacheTtlSeconds = 600)]  // 10 minutes for this field
public string HighFrequencyField { get; set; } = string.Empty;

[Encrypted(CacheTtlSeconds = 60)]  // 1 minute for this field
public string LowFrequencyField { get; set; } = string.Empty;

[Encrypted(KeyAlias = "pii")]  // Uses PII-specific KMS key
public string SocialSecurityNumber { get; set; } = string.Empty;

[Encrypted(KeyAlias = "financial", CacheTtlSeconds = 120)]  // Financial key, 2 min cache
public string CreditCardNumber { get; set; } = string.Empty;
```

---

## Best Practices

### Security

1. **Never Hardcode Keys**: Load KMS key ARNs from secure configuration, not source code
2. **Use IAM Policies**: Restrict KMS key access using IAM policies and key policies
3. **Enable CloudTrail**: Monitor KMS API calls for audit trails
4. **Rotate Keys**: Use KMS automatic key rotation
5. **Combine Attributes**: Use both `[Encrypted]` and `[Sensitive]` for maximum protection

### Performance

1. **Enable Caching**: Keep `EnableCaching = true` to minimize KMS API calls
2. **Tune Cache TTL**: Balance security and performance based on your requirements
3. **Selective Encryption**: Only encrypt truly sensitive fields
4. **Monitor Costs**: KMS API calls have costs - use caching effectively
5. **Consider Field Size**: Large encrypted fields increase latency

### Multi-Tenancy

1. **Per-Tenant Keys**: Use separate KMS keys per tenant for isolation
2. **Ambient Context**: Use `DynamoDbOperationContext.EncryptionContextId` in middleware for automatic context flow
3. **Validate Context**: Ensure context is set before operations
4. **Test Isolation**: Verify data encrypted with one tenant's key cannot be decrypted with another's

### Logging

1. **Always Use [Sensitive]**: Mark encrypted fields as sensitive to prevent accidental logging
2. **Structured Logging**: Use structured logging to filter sensitive data
3. **Production Logging**: Consider disabling detailed logging in production
4. **Configure Both**: When using encryption with logging, configure both in `FluentDynamoDbOptions`:

```csharp
var options = new FluentDynamoDbOptions()
    .WithLogger(logger.ToDynamoDbLogger())
    .WithEncryption(encryptor);
```

---

## Error Handling

### FieldEncryptionException

`AwsEncryptionSdkFieldEncryptor` throws `Oproto.FluentDynamoDb.Encryption.Kms.FieldEncryptionException`. Your code sees it where it calls the encryptor itself:

```csharp
using Oproto.FluentDynamoDb.Providers.Encryption;
IFieldEncryptor encryptor = null!;  // your AwsEncryptionSdkFieldEncryptor
var context = new FieldEncryptionContext { ContextId = "tenant-123" };
var plaintext = System.Text.Encoding.UTF8.GetBytes("123-45-6789");
try
{
    var encrypted = await encryptor.EncryptAsync(plaintext, "SensitiveData", context);
}
catch (Oproto.FluentDynamoDb.Encryption.Kms.FieldEncryptionException ex)
{
    Console.WriteLine($"Field: {ex.FieldName}");
    Console.WriteLine($"Context: {ex.ContextId}");
    Console.WriteLine($"Key Alias: {ex.KeyAlias}");  // Data classification alias
    Console.WriteLine($"Key: {ex.KeyId}");
    Console.WriteLine($"Error: {ex.Message}");
    Console.WriteLine($"Inner: {ex.InnerException?.Message}");
}
```

The entity mapper does not keep the exception of the encryptor, because it can hold the plaintext of the property. A failed encrypt in `Put`, in a transaction or batch, or in `ToDynamoDbAsync` is an `Oproto.FluentDynamoDb.Mapping.FieldEncryptionException` (`Encryption of 'SensitiveData' failed (AmazonKeyManagementServiceException). The cause message is not shown because the property is [Encrypted].`) with no inner exception and no `Data`; `PutAsync` puts it in a `DynamoDbMappingException` as the inner exception. A failed decrypt on a read is a `DynamoDbMappingException` that ends in a `FormatException` with the same kind of message. Neither is the Kms type, so a `catch` of `Oproto.FluentDynamoDb.Encryption.Kms.FieldEncryptionException` around `PutAsync` or a read does not match. To see the KMS error, log it in an `IFieldEncryptor` wrapper. A cancellation is an `OperationCanceledException` that names the property.

### Common Errors

#### KMS Access Denied

```
FieldEncryptionException: Failed to encrypt field 'SensitiveData' - KMS access denied
  FieldName: SensitiveData
  ContextId: tenant-123
  KeyId: arn:aws:kms:us-east-1:123456789012:key/abc-123
```

**Solution**: Check IAM permissions for `kms:GenerateDataKey` and `kms:Decrypt`

#### Data Key Generation Failed

```
FieldEncryptionException: Failed to generate data key for field 'SensitiveData'
  FieldName: SensitiveData
  ContextId: tenant-123
  KeyId: arn:aws:kms:us-east-1:123456789012:key/abc-123
```

**Solution**: Verify KMS key exists and is enabled

#### Decryption Failed

```
FieldEncryptionException: Failed to decrypt field 'SensitiveData' - data corruption or wrong key
  FieldName: SensitiveData
  ContextId: tenant-123
```

**Solution**: Verify correct KMS key is being used, check for data corruption

---

## Troubleshooting

### Diagnostic Warning

If you use `[Encrypted]` without the Encryption.Kms package, the source generator emits a warning:

```
Warning FDDB4001: Property 'SensitiveData' has [Encrypted] attribute but Oproto.FluentDynamoDb.Encryption.Kms package is not referenced
```

**Solution**: Add the package reference:

```bash
dotnet add package Oproto.FluentDynamoDb.Encryption.Kms
```

### Logging Not Redacting

**Problem**: Sensitive fields appear in logs

**Solutions**:
1. Verify `[Sensitive]` attribute is applied
2. Rebuild project to regenerate source code
3. Check logging is enabled
4. Verify `FluentDynamoDbOptions` with `WithLogger()` is passed to table constructor

**Example fix**:
```csharp
using Oproto.FluentDynamoDb.Logging.Extensions;

var options = new FluentDynamoDbOptions()
    .WithLogger(loggerFactory.ToDynamoDbLogger<UsersTable>());
var table = new UsersTable(client, "users", options);
```

### Encryption Not Working

**Problem**: Data stored as plaintext

**Solutions**:
1. Verify `FluentDynamoDbOptions` with `WithEncryption()` is passed to table constructor
2. Check `[Encrypted]` attribute is applied to the property
3. Rebuild project to regenerate source code
4. Verify KMS key ARN is valid

**Example fix**:
```csharp
// Before (encryption not configured)
var table = new SecretsTable(client, "secrets");

// After (encryption configured)
var encryptor = new AwsEncryptionSdkFieldEncryptor(keyResolver);
var options = new FluentDynamoDbOptions()
    .WithEncryption(encryptor);
var table = new SecretsTable(client, "secrets", options);
```

### Context Not Flowing

**Problem**: Wrong encryption key used

**Solutions**:
1. Verify `DynamoDbOperationContext.EncryptionContextId` is set in the calling flow before the operation (`WithEncryptionContext()` was removed; it never had an effect)
2. Check the value is still set where the operation runs (it flows through an `AsyncLocal`)
3. Verify `IKmsKeyResolver` is configured correctly
4. Test key resolution logic
5. Entity reads and projection reads read the same ambient `DynamoDbOperationContext.EncryptionContextId`

### Performance Issues

**Problem**: High latency or KMS costs

**Solutions**:
1. Enable caching: `EnableCaching = true`
2. Reduce encrypted field count
3. Monitor KMS API calls in CloudWatch

---

## See Also

- **[Attribute Reference](../reference/AttributeReference.md)** - Complete attribute documentation
- **[Logging Configuration](../core-features/LoggingConfiguration.md)** - Configure logging and diagnostics
- **[Advanced Types](AdvancedTypes.md)** - Blob storage integration
- **[Error Handling](../reference/ErrorHandling.md)** - Exception handling patterns
- **[Encryption.Kms Package README](../../Oproto.FluentDynamoDb.Encryption.Kms/README.md)** - Detailed encryption package documentation

---

[Back to Advanced Topics](README.md) | [Back to Documentation Home](../README.md)
