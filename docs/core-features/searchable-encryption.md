---
title: "Searchable Encryption (Blind Index)"
category: "core-features"
order: 15
keywords: ["blind index", "searchable encryption", "encrypted", "BlindIndex", "equality search", "key rotation", "KMS"]
---

[Documentation](../README.md) > [Core Features](README.md) > Searchable Encryption (Blind Index)

# Searchable Encryption (Blind Index)

An `[Encrypted]` property cannot be searched: the stored value is ciphertext that differs on every write, so DynamoDB cannot compare it, and a lambda that compares it throws (see [Encrypted Properties in Expressions](encryption-guide.md#encrypted-properties-in-expressions)). A **blind index** makes one encrypted `string` property searchable by equality. The library stores a second attribute next to the encrypted one. It holds a keyed hash (HMAC-SHA-256) of the value, as lowercase hex text. A search hashes the value you look for, asks DynamoDB for items with that hash, decrypts what comes back and keeps only the items whose decrypted value really equals the search value.

```csharp fixture=searchable-encryption
// The plaintext never reaches DynamoDB, in the item or in the request
var matches = await employees.SsnIndex.Query<Employee>(x => x.Ssn == "123-45-6789").ToListAsync();
```

**Contents**

- [When to use it](#when-to-use-it)
- [Quick start](#quick-start)
- [Declaring an index](#declaring-an-index)
- [Registering a hasher](#registering-a-hasher)
- [Tenants](#tenants)
- [Writing](#writing)
- [Searching](#searching)
- [Truncation: the `Bits` trade-off](#truncation-the-bits-trade-off)
- [Items that have no index yet: backfill](#items-that-have-no-index-yet-backfill)
- [Key rotation](#key-rotation)
- [Failures and logs](#failures-and-logs)
- [What the index reveals](#what-the-index-reveals)
- [A search finds nothing](#a-search-finds-nothing)
- [Diagnostics](#diagnostics)
- [What this release does not do](#what-this-release-does-not-do)

## When to use it

Use a blind index when you need to find items by an exact value of an encrypted field, for example a social security number, an email address or an account number, and you cannot keep the value in clear text.

It does not fit when:

- You need ranges, prefixes, `Contains` or `!=`. The index answers equality only.
- The field has few distinct values (a status, a country). Every item with the same value has the same hash, so the index key is a hot partition, and anyone who can read the table sees the distribution of the field.
- You can already narrow the result with the key. Query by the key, read the items, and compare in your code (see [Finding items by an encrypted value](encryption-guide.md#finding-items-by-an-encrypted-value)).

## Quick start

An entity declares the index on a `string` property next to its `[Encrypted]` source. The caller never assigns the index property, and it reads back `null`.

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("employees")]
[Scannable]
public partial class Employee
{
    // The tenant is the partition key
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string TenantId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string EmployeeId { get; set; } = string.Empty;

    [Encrypted]
    [Sensitive]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }

    // The blind index of Ssn: written from Ssn on every write, the key of a GSI
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }

    [DynamoDbAttribute("department")]
    public string? Department { get; set; }
}
```

The options register the encryptor and the hasher that computes the hash. This example keeps the master key in memory. Load a real key from your secret store (see [Registering a hasher](#registering-a-hasher)).

```csharp fixture=searchable-encryption
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;

var options = new FluentDynamoDbOptions()
    .WithEncryption(fieldEncryptor)
    .WithBlindIndex(new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = masterKey }));
var employees = new EmployeesTable(client, "employees", options);

// The tenant of the hash and of the encryption (see "Tenants")
DynamoDbOperationContext.EncryptionContextId = "tenant-a";

// Put: stored ssn (B) = the ciphertext, ssn_idx (S) = the hash text
await employees.Employees.Put(new Employee { TenantId = "tenant-a", EmployeeId = "e1", Ssn = "123-45-6789" }).PutAsync();

// Search by the source property. The value on the right is the plain text, never a hash.
var found = await employees.SsnIndex.Query<Employee>(x => x.Ssn == "123-45-6789").ToListAsync();
```

`CreateTableAsync` of the generated table class creates the GSI of the index property like any other GSI (see [Table Creation](../advanced-topics/TableCreation.md)).

## Declaring an index

`[BlindIndex]` goes on a `string` property that has `[DynamoDbAttribute]`. It takes named properties only:

| Property | Default | Meaning |
|----------|---------|---------|
| `Source` | none, required | The `[Encrypted]` `string` property of the same entity that the index is derived from. Use `nameof`. |
| `KeyVersion` | `1` | The version of the key that the index uses, 1 to 2147483647. A second index of the same source needs another version (see [Key rotation](#key-rotation)). |
| `Provider` | default provider | The name of the hasher registered with `WithBlindIndex(name, hasher)`. |
| `Normalization` | `None` | The rule applied to the value before it is hashed, for the stored value and for a searched value. |
| `Bits` | `256` | The truncation length, 8 to 256 (see [Truncation](#truncation-the-bits-trade-off)). |

The normalizers are fixed rules that work on Unicode code points and do not depend on the culture:

| `Normalization` | Rule | `" Alice@Example.COM "` becomes |
|-----------------|------|---------------------------------|
| `None` | the value as it is | `" Alice@Example.COM "` |
| `Trim` | removes White_Space code points at both ends | `"Alice@Example.COM"` |
| `AsciiLowercase` | lowercases `A` to `Z` only | `" alice@example.com "` |
| `Email` | `Trim`, then `AsciiLowercase` | `"alice@example.com"` |
| `DigitsOnly` | keeps `0` to `9` only | `""` (no index, see below) |

A value that is `null`, or empty after normalization (`"n/a"` with `DigitsOnly`), has **no index**: the library writes no index attribute and does not call the hasher. A GSI keyed on the index leaves such an item out.

Rules for the declaration:

- **The source must be `[Encrypted]`** ([BIDX003](../diagnostics/BIDX/BIDX003.md)) and a mapped `string` ([BIDX002](../diagnostics/BIDX/BIDX002.md)). Other source types are not supported.
- **The index property** cannot be the base table's partition key or sort key, `[Encrypted]`, `[Computed]`, `[Extracted]`, a blob, a map, a TTL field or a related entity ([BIDX004](../diagnostics/BIDX/BIDX004.md)). A `[BlindIndex]` works on a `[DynamoDbTable]` entity only ([BIDX008](../diagnostics/BIDX/BIDX008.md)), and a projection cannot contain it ([BIDX011](../diagnostics/BIDX/BIDX011.md)).
- **One index per source and `KeyVersion`** ([BIDX007](../diagnostics/BIDX/BIDX007.md)), and one attribute name per index.
- **The declaration is part of the data.** The item does not store the key version, the provider, the normalizer, `Bits` or the tenant. The attribute name is an input of the hash too. None of them can change in place once items exist: the stored hashes would stop matching and nothing in the item would say why. To change one, declare a second index and follow [Key rotation](#key-rotation).
- **The index property is sensitive.** It is treated like a `[Sensitive]` property: the generated logging redacts it.

### The GSI of an index

An index is searched with a key condition when its property is the partition key of a GSI (`[GsiPartitionKey]`, as in the quick start). Without a GSI the search is a filter and reads everything that the key condition or the scan covers: the generator reports that as the information [BIDX009](../diagnostics/BIDX/BIDX009.md). Use a GSI for a field that you search across the table.

The search reads the source property of every item it gets back, so the GSI must project it: `ProjectionType.All`, or `Include` with the source in `ProjectedProperties`. A `KeysOnly` GSI, or an `Include` GSI without the source, is the build error [BIDX010](../diagnostics/BIDX/BIDX010.md).

## Registering a hasher

The hasher computes the keyed hash. `FluentDynamoDbOptions.WithBlindIndex(hasher)` registers the default hasher, and `WithBlindIndex(name, hasher)` a named one that an index selects with `Provider = name`. Two hashers ship with the library and an index uses one of them:

| Hasher | Package | The HMAC key |
|--------|---------|--------------|
| `LocalBlindIndexHasher` | `Oproto.FluentDynamoDb` | A master key of at least 32 octets for each key version, held in your process. The key of a tenant is derived from it with HKDF. |
| `KmsBlindIndexHasher` | `Oproto.FluentDynamoDb.Encryption.Kms` | An AWS KMS HMAC key. Each hash is one `GenerateMac` request, and the key never leaves KMS. |

They are alternatives, not layers. A KMS key cannot be exported, so an index written with the KMS hasher cannot be searched with the local hasher. Switching means a new index (see [Switching between KMS and local](#switching-between-kms-and-local)).

```csharp
using Amazon.KeyManagementService;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Encryption.Kms;
using Oproto.FluentDynamoDb.Providers.Encryption;

IFieldEncryptor fieldEncryptor = null!;   // for example the AwsEncryptionSdkFieldEncryptor
var masterKey = new byte[32];             // load the real key from your secret store: random data, never the encryption key

// The default provider: a local key for key version 1
var localOptions = new FluentDynamoDbOptions()
    .WithEncryption(fieldEncryptor)
    .WithBlindIndex(new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = masterKey }));

// KMS: a key id or key ARN of an HMAC_256 key, never an alias
var ssnKeyArn = "arn:aws:kms:us-east-1:123456789012:key/1234abcd-12ab-34cd-56ef-1234567890ab";
var kmsOptions = new FluentDynamoDbOptions()
    .WithEncryption(fieldEncryptor)
    .WithBlindIndex(new KmsBlindIndexHasher(
        new AmazonKeyManagementServiceClient(),
        new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = ssnKeyArn }),
        keyVersions: new[] { 1 }));
```

- **Use a key that is not the encryption key.** A holder of the HMAC key can test guesses against the index. For a field with few possible values (a social security number has about a billion), prefer KMS: each guess is then a rate-limited, billed and logged KMS request, while a local key lets an attacker with the key and the table try every value offline.
- **Each registered hasher offers a set of key versions.** An index whose `KeyVersion` is not in the set of its provider, or whose provider is not registered, fails at the first write or search that needs it, with an `InvalidOperationException` that names the index attribute and never a value, key or tenant.
- **KMS needs** the key spec `HMAC_256`, the permission `kms:GenerateMac` and a key id or key ARN. An alias is rejected before KMS is called. The package [README](https://github.com/oproto/fluent-dynamodb/blob/main/Oproto.FluentDynamoDb.Encryption.Kms/README.md#blind-index-with-kms) lists the resolvers (one key per version, or one per tenant), the cost notes and the errors.
- **A hasher failure is a `BlindIndexException`** whose message names the index and the type of the cause, never the value, the tenant, the key reference or the SDK message.

## Tenants

The hash depends on a tenant id, so the same value gives different hashes for different tenants, and one tenant never finds another tenant's items. The tenant id is the ambient `DynamoDbOperationContext.EncryptionContextId`, the same value the encryptor uses, **read when the write or the search runs**. Set it for each request, before the first operation. A deployment without tenants sets none: `null`, an empty string and a string of white space only all mean no tenant.

```csharp fixture=searchable-encryption
// Per request, for example in a middleware
DynamoDbOperationContext.EncryptionContextId = tenantId;

// This search finds the items of that tenant only
var found = await employees.SsnIndex.Query<Employee>(x => x.Ssn == "123-45-6789").ToListAsync();
```

- `new LocalBlindIndexHasher(keys, requireContextId: true)` (and the same argument of `KmsBlindIndexHasher`) makes an operation without a tenant id fail with a `BlindIndexException`.
- A builder keeps the search text, not the hash. A builder that runs again hashes again with the tenant of that moment, so the same builder can run under another tenant.
- A write of an item under one tenant and a search under another does not find it. This is the most common reason for an empty result (see [A search finds nothing](#a-search-finds-nothing)).

## Writing

The generated mapper writes the index for every write that goes through it: `Put` (and `PutAsync(entity)`), a put in `DynamoDbBatch.Write` and a put in `DynamoDbTransactions.Write`. The hash is computed after the source is encrypted, once for each index, and the request carries the source and its indexes together.

An `Update` of the source keeps the index in the same request, also inside a transaction:

```csharp fixture=searchable-encryption
// SET ssn = <ciphertext>, ssn_idx = <hash>
await employees.Employees.Update(tenantId, employeeId).Set(x => new EmployeeUpdateModel { Ssn = "987-65-4321" }).UpdateAsync();

// SET ssn = <NULL> REMOVE ssn_idx
await employees.Employees.Update(tenantId, employeeId).Set(x => new EmployeeUpdateModel { Ssn = null }).UpdateAsync();

// REMOVE ssn, ssn_idx
await employees.Employees.Update(tenantId, employeeId).Set(x => new EmployeeUpdateModel { Ssn = x.Ssn.Remove() }).UpdateAsync();

// Touches neither attribute
await employees.Employees.Update(tenantId, employeeId).Set(x => new EmployeeUpdateModel { Ssn = x.Ssn.NoUpdate() }).UpdateAsync();
```

| Assignment to the source | Source attribute | Index attribute |
|--------------------------|------------------|-----------------|
| a value | the new ciphertext | the new hash |
| a value that is empty after normalization | the new ciphertext | removed |
| `null` | DynamoDB `NULL` (the contract of `= null` is unchanged) | removed |
| `x.Ssn.Remove()` | removed | removed |
| `x.Ssn.NoUpdate()` | unchanged | unchanged |

- The generated update model has no member for the index property, so no lambda can assign it.
- `IfNotExists`, arithmetic and collection helpers on the source throw `UnsupportedExpressionException`.
- A `Where(lambda)` condition on a put, update or delete that compares the source or the index property throws too. `AttributeExists()`, `AttributeNotExists()` and `== null` on them still work.
- An entity with `[EnableDynamicFields]` cannot set or remove a dynamic field that is named like an index attribute or its source attribute.

The full rules, the order of the steps and the errors are in [Writing a blind index in .NET](../reference/BlindIndexSpecification.md#writing-a-blind-index-in-net) and [Updating a blind index](../reference/BlindIndexSpecification.md#updating-a-blind-index).

### Writes that do not maintain the index

Some writes send what you built and do not add, change or remove an index attribute:

- `Put(...).WithItem(dictionary)` and `WithItem(item, mapper)`, and a prebuilt `PutItemRequest` or `UpdateItemRequest` (`WithRequest`).
- An `Update` with a string expression (`Set("SET #ssn = {0}", value)`): the library does not know which attribute a placeholder belongs to.
- `DynamoDbBatch.WriteAsync(client, request)` and `DynamoDbTransactions.WriteAsync(client, request)`, PartiQL, and `DynamicTable`.
- Every writer that is not this library (another language, the console, a migration script).

A writer like this must write the index attribute itself, **in the same request** as the source. Use `BlindIndexAlgorithm.ComputeStoredValueAsync` with the label, normalizer, `Bits` and key version of the declaration. A non-.NET writer follows [the algorithm](../reference/BlindIndexSpecification.md) and the rules of its section "Writes that do not maintain the index". A source that is removed, `null` or empty after normalization needs a `REMOVE` of the index attribute, never a `NULL` or an empty string.

```csharp fixture=searchable-encryption
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;

IBlindIndexHasher hasher = options.GetBlindIndexHasher(null)!;

// The text that the index stores: the tenant, the attribute name, the normalizer, Bits and the key version of the declaration
string? stored = await BlindIndexAlgorithm.ComputeStoredValueAsync(
    hasher, "tenant-a", "ssn_idx", BlindIndexNormalization.DigitsOnly, 256, 1, "123-45-6789");

// A raw item: the encrypted source (binary) and the index attribute, in one request
var item = new Dictionary<string, AttributeValue>
{
    ["pk"] = new AttributeValue { S = "tenant-a" },
    ["sk"] = new AttributeValue { S = "e2" },
    ["ssn"] = new AttributeValue { B = new MemoryStream(new byte[] { 1, 2, 3 }) },   // the ciphertext that your encryptor produced
};
if (stored != null)
{
    item["ssn_idx"] = new AttributeValue { S = stored };
}
await employees.Employees.Put(new Employee()).WithItem(item).PutAsync();
```

A search misses an item whose index attribute was not written. [Items that have no index yet](#items-that-have-no-index-yet-backfill) shows how to find and repair them.

## Searching

A search is an equality on the source property (`x.Ssn == value`) or on the index property (`x.SsnIndex == value`). In both cases `value` is the plain text. The translator replaces the comparison by an equality on the index attribute, and the terminal computes the hash when it runs.

```csharp fixture=searchable-encryption
// A key condition of the GSI whose key is the index property
var bySource = await employees.SsnIndex.Query<Employee>(x => x.Ssn == "123-45-6789").ToListAsync();
var byIndexProperty = await employees.SsnIndex.Query<Employee>(x => x.SsnIndex == "123 45 6789").ToListAsync();

// A filter of a query, for an index without a GSI (email_idx). It reads every item of the key condition.
var byFilter = await employees.Employees.Query(x => x.TenantId == tenantId)
    .WithFilter(x => x.Email == "ana@example.com")
    .ToListAsync();

// A filter of a scan (the entity is [Scannable]), with other conditions joined by &&
var byScan = await employees.Employees.Scan()
    .WithFilter(x => x.Ssn == "123-45-6789" && x.Department == "sales")
    .ToListAsync();
```

For an entity with a single index on a source, the two forms (`x.Ssn` and `x.SsnIndex`) are the same search. Both use the `KeyVersion`, provider, normalizer and `Bits` of that index. While a source has two indexes, `x.Ssn == value` throws `UnsupportedExpressionException` and you search by an index property (see [Key rotation](#key-rotation)).

**What a search does**

1. The translator writes one placeholder for the comparison and keeps the search text on the builder.
2. `ToListAsync()` reads the ambient tenant id of that moment, computes the hash with the provider of the index (one local HMAC, or one `GenerateMac` request) and sends **one request**.
3. Every returned item is decrypted. The library keeps an item only when its decrypted source, normalized with the normalizer of the index, equals the normalized search text. This **re-check** runs at every `Bits` value, including 256. It removes the false positives of a truncated hash, and the items whose index is stale because a writer that does not maintain the index changed the source.

### Terminals that answer a search

| Terminal or option | With a search |
|--------------------|---------------|
| `ToListAsync()` of an entity (Query and Scan) | Works. One request, every item re-checked. |
| A projection that **lists the source property** (`ToListAsync<TEntity, TResult>()`, `ToDiscriminatedListAsync<TEntity, TResult>()`, a builder typed on the projection) | Works, and requests only the attributes that the projection lists. |
| A projection without the source property | `InvalidOperationException` before any request, naming the projection and the property. |
| `Take`, `StartAt`, `Paginate` | Work, with a short page (see below). |
| `Count()`, `ToCompositeEntityAsync()`, `ToCompositeEntityListAsync()`, a manual `WithProjection(string)`, `ToDynamoDbResponseAsync()` of a query or scan, `ToQueryRequest()`, `ToScanRequest()` | `InvalidOperationException` before any request. They cannot check the returned items, and the library never returns unchecked items. |
| `ToListAsyncResult()` and the other [FluentResults](FluentResults.md) terminals | The row of the terminal they call, as a failed `Result`. |
| Batch get, transaction get | They read by key, so there is no search. The entity is read as usual, with its source decrypted and its index property `null`. |
| PartiQL | The statement is raw text: nothing is hashed or checked. |

[Searching a blind index in .NET](../reference/BlindIndexSpecification.md#searching-a-blind-index-in-net) lists every terminal and option.

```csharp fixture=searchable-encryption
// A projection that lists Ssn answers the same search
var summaries = await employees.Employees.Query(x => x.TenantId == tenantId)
    .WithFilter(x => x.Ssn == "123-45-6789")
    .ToListAsync<Employee, EmployeeSummary>();
```

### Expression shapes that are rejected

These throw `UnsupportedExpressionException` when the lambda is built, before any request. The message names the property and the rule and never holds a value:

- `!=`, `<`, `>`, `<=`, `>=`, `Between`, `CompareTo`, `StartsWith`, `Contains`, `Size()`, a member such as `x.Ssn.Length`, and a comparison with another property.
- A blind index equality under `||` or `!`. Two lookups of different values are two searches.
- A source that has two bound indexes (`x.Ssn == value`), see [Key rotation](#key-rotation).

A search value that is empty after normalization (`"n/a"` with `DigitsOnly`) or not valid Unicode throws a `BlindIndexException` when the lambda is built. `x.Ssn == null`, `!= null`, `AttributeExists()` and `AttributeNotExists()` keep testing the encrypted attribute itself and hash nothing.

### Pages are short, never refilled

`Take(n)` is DynamoDB's `Limit`, which DynamoDB applies before any filter. The re-check runs afterwards, so a page can hold fewer than `n` items, or none, while DynamoDB has more pages. The library never sends a second request to fill a page and never invents a continuation key. `Response.LastEvaluatedKey`, `Response.HasMorePages` and `Response.ScannedCount` are DynamoDB's own, and `Response.ResultCount` is the count DynamoDB returned **before** the re-check. Continue with the key DynamoDB gave you:

```csharp fixture=searchable-encryption
var matches = new List<Employee>();
Dictionary<string, AttributeValue>? startKey = null;
do
{
    var query = employees.SsnIndex.Query<Employee>(x => x.Ssn == "123-45-6789").Take(50);
    if (startKey != null)
    {
        query = query.StartAt(startKey);
    }
    matches.AddRange(await query.ToListAsync());
    startKey = query.Response?.LastEvaluatedKey is { Count: > 0 } key ? key : null;
}
while (startKey != null);
```

With the default `Bits = 256` the hash itself never makes a page short: the chance that two different values share a hash is negligible. A short page then comes from a filter that you added, or from an item whose index is stale.

## Truncation: the `Bits` trade-off

`Bits` keeps the first `b` bits of the 256-bit tag. The default of 256 is exact and costs nothing extra. A smaller value makes different values share a stored text. The re-check keeps the result exact, so the price is reads and decryptions: DynamoDB returns every item whose truncated hash equals the search hash, and the library decrypts all of them to drop the false ones.

The expected number of extra items per search is `(N - m) / 2^b`, where `N` is the number of items the query can see and `m` is the number of true matches. For one true match:

| N items | b=8 | b=16 | b=24 | b=32 | b=64 | b=256 |
|--------:|----:|-----:|-----:|-----:|-----:|------:|
| 10,000 | 39.06 | 0.15 | 6.0e-04 | 2.3e-06 | 5.4e-16 | 8.6e-74 |
| 1,000,000 | 3,906 | 15.26 | 0.06 | 2.3e-04 | 5.4e-14 | 8.6e-72 |
| 1,000,000,000 | 3,906,250 | 15,259 | 59.60 | 0.23 | 5.4e-11 | 8.6e-69 |

Truncation hides the link between a hash and one value only when `2^b` is much smaller than the number of distinct values. For a field such as a social security number (about 2^30 values), a `b` small enough to hide anything reads thousands of extra items per search. Truncation is not an access-control feature. Keep `Bits = 256` unless you have a reason.

A truncated index on a table that tenants share can reach an item of another tenant whose truncated hash collides, because the re-check compares values and not tenants. A tenant-bound encryptor then throws, and an encryptor that is not tenant-bound returns the item when its value is equal. Put the tenant in the key condition, or filter on a plain tenant attribute. The generator reports every valid `[BlindIndex]` with `Bits` below 256 as the warning [BIDX012](../diagnostics/BIDX/BIDX012.md).

## Items that have no index yet: backfill

A search misses an item that holds no index attribute. This happens for items written before you added the index, items written by a writer that does not maintain it, and items whose source normalizes to nothing (which have no index by design). The library never repairs an item on a read.

| State | How to find it | How to repair it |
|-------|----------------|------------------|
| An indexable source and no index attribute | A scan or query with the filter `attribute_type(#src, :B) AND attribute_not_exists(#idx)`. The source of a blind index is always `[Encrypted]`, so it is a binary (`B`) attribute. A source of the DynamoDB `NULL` type has no index by design and is not found. | Put the item back, or write the index attribute alone with a condition (below). |
| A stale index (the source changed, the index did not) | No filter can tell. Read, decrypt, recompute and compare. | Rewrite the index with the condition `#src = :rawSource AND #idx = :oldStored`. |

A source that holds text that normalizes to nothing (`"n/a"` with `DigitsOnly`) also has no index and the filter cannot know it. Your pass reads such an item on every run, so test it with `BlindIndexAlgorithm.Normalize` (it returns `null` for "no index"), count it and skip it. Both recipes below do that.

**Tenant rules for every backfill loop.** The hash and, for a tenant-bound encryptor, the decryption depend on the ambient `EncryptionContextId`. A page that mixes tenants cannot be processed under one id: decryption fails, or the index is computed under the wrong tenant.

1. Process **one tenant at a time**, or resolve a trusted tenant id for each raw item before you map it. The id comes from the item itself (normally its key), never from the caller's current request.
2. Set `DynamoDbOperationContext.EncryptionContextId` to that id for both the decryption and the hash, and restore it when the loop ends.
3. The tenant locator must not change. A partition key cannot. If the locator is a mutable attribute, put its raw value in the condition of the write as well.

The example reads one tenant's partition. Without tenants, use `Scan()` with the same filter.

```csharp fixture=searchable-encryption
// Put each item back: the mapper recomputes every declared index.
// Safe only while nothing else writes these items between the read and the Put.
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
var skippedNoIndexByDesign = 0;
var previousTenant = DynamoDbOperationContext.EncryptionContextId;
try
{
    foreach (var tenant in new[] { "tenant-a", "tenant-b" })
    {
        DynamoDbOperationContext.EncryptionContextId = tenant;
        Dictionary<string, AttributeValue>? startKey = null;
        do
        {
            var query = employees.Employees.Query(x => x.TenantId == tenant)
                .WithFilter("attribute_type(#src, {0}) AND attribute_not_exists(#idx)", "B")
                .WithAttribute("#src", "ssn")
                .WithAttribute("#idx", "ssn_idx")
                .Take(100);
            if (startKey != null)
            {
                query = query.StartAt(startKey);
            }
            foreach (var employee in await query.ToListAsync())
            {
                if (BlindIndexAlgorithm.Normalize(employee.Ssn, BlindIndexNormalization.DigitsOnly) is null)
                {
                    skippedNoIndexByDesign++;
                    continue;
                }
                await employees.Employees.Put(employee).PutAsync();
            }
            startKey = query.Response?.LastEvaluatedKey is { Count: > 0 } key ? key : null;
        }
        while (startKey != null);
    }
}
finally
{
    DynamoDbOperationContext.EncryptionContextId = previousTenant;
}
```

For items that other writers change at the same time, write **only the index attribute**, and only while the raw source is still the one you read. A `Put` replaces the whole item, so it would overwrite their change. If another writer changed the source between your read and your write, the condition fails and the item is skipped. Count it and find it again on the next pass: a stored hash that belongs to an older source is worse than a missing one.

```csharp fixture=searchable-encryption
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

DynamoDbOperationContext.EncryptionContextId = tenantId;
IBlindIndexHasher hasher = options.GetBlindIndexHasher(null)!;
var skippedNoIndexByDesign = 0;

var query = employees.Employees.Query(x => x.TenantId == tenantId)
    .WithFilter("attribute_type(#src, {0}) AND attribute_not_exists(#idx)", "B")
    .WithAttribute("#src", "ssn")
    .WithAttribute("#idx", "ssn_idx");

// The raw response of a query that holds no search: the items as stored, with the encrypted source as binary
QueryResponse response = await query.ToDynamoDbResponseAsync();
foreach (var raw in response.Items)
{
    // The entity, decrypted with the options of the table and the ambient tenant
    var employee = await Employee.FromDynamoDbAsync<Employee>(raw, options.BlobStorageProvider, options.FieldEncryptor, options);
    string? stored = await BlindIndexAlgorithm.ComputeStoredValueAsync(
        hasher, tenantId, "ssn_idx", BlindIndexNormalization.DigitsOnly, 256, 1, employee.Ssn);
    if (stored is null)
    {
        // The source normalizes to nothing: no index by design. Count it and skip it, there is no value to write
        skippedNoIndexByDesign++;
        continue;
    }
    try
    {
        await employees.Employees.Update(raw["pk"].S, raw["sk"].S)
            .Set("SET #idx = :idx")
            .Where("#src = :src AND attribute_not_exists(#idx)")
            .WithAttribute("#src", "ssn")
            .WithAttribute("#idx", "ssn_idx")
            .WithValue(":idx", stored)
            .WithValues(values => values[":src"] = raw["ssn"])
            .ToDynamoDbResponseAsync();
    }
    catch (ConditionalCheckFailedException)
    {
        // Another writer changed the item: count it as skipped and find it again on the next pass
    }
}
```

`UpdateAsync()` wraps a failed condition in a `DynamoDbMappingException`; `ToDynamoDbResponseAsync()` throws the `ConditionalCheckFailedException` itself. A write that updates an item consumes write capacity for the whole item, and with the KMS hasher each item also costs one `GenerateMac` request.

## Key rotation

Rotation replaces the key of an index, or its provider, normalizer or `Bits`. The item does not record any of them, so the library does **not** try several key versions for one search, and one search never becomes several requests. Rotation is explicit: you declare a **second index** on the same source with its own `KeyVersion`, its own attribute and its own GSI, move your searches to it, and remove the old one.

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("employees")]
[Scannable]
public partial class Employee
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string TenantId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string EmployeeId { get; set; } = string.Empty;

    [Encrypted]
    [Sensitive]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }

    // Key version 1 (the default). Searched by x.SsnIndex == value until the switch.
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }

    // Key version 2, its own attribute and its own GSI. Searched by x.SsnIndexV2 == value after the switch.
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly, KeyVersion = 2)]
    [GsiPartitionKey("ssn-index-v2")]
    [DynamoDbAttribute("ssn_idx_v2")]
    public string? SsnIndexV2 { get; set; }
}
```

While both are declared:

- **Every write computes both hashes** and writes both attributes (put, batch, transaction and update), and removes both when the source is removed, `null` or empty after normalization. One write is one request, with two hashes (two `GenerateMac` requests with the KMS hasher).
- **A search names exactly one index property.** `x.SsnIndexV2 == value` is one hash and one request. `x.Ssn == value` throws `UnsupportedExpressionException` with a message that names both index properties.
- During the backfill window, an item may have the old index only. If you must find every item in that window, run both searches in your code and merge the results.

### The recipe

1. **Create the new key.** A KMS HMAC key cannot rotate automatically, so a rotation is always a new key: a new master key for the local hasher, or a new KMS key id (or one per tenant) for key version 2. Use a fixed key id or key ARN, never an alias.
2. **Configure the hasher with both versions** (`[1] = oldKey, [2] = newKey`), declare both indexes as above, and create the second GSI (`ssn-index-v2`) on the table. Adding a GSI to an existing table is a table operation outside this library.
3. **Deploy to every writer** of the table and wait until no instance runs the old code. An old instance writes only version 1, so the items it writes lack version 2 and the next step finds them again. Writers that are not .NET follow the algorithm for both attributes.
4. **Backfill the new index** with the loops of [the previous section](#items-that-have-no-index-yet-backfill), using the filter `attribute_type(#src, {0}) AND attribute_not_exists(#idx)` with `#idx` = `ssn_idx_v2`. Repeat until a pass finds no item that it does not skip for a stated reason. Under the tenant rules, a `Put` back recomputes both attributes. For the conditioned write of the new attribute alone, compute the text with the label `ssn_idx_v2`, key version 2 and the provider of the new index.
5. **Switch the searches.** Change `x.SsnIndex == value` (and any `x.Ssn == value`) to `x.SsnIndexV2 == value` and deploy.
6. **Stop writing the old index.** Remove the `SsnIndex` property from the entity and deploy. A `Put` no longer writes `ssn_idx`.
7. **Remove the old data and the old GSI.** `ssn_idx` stays on every item until a write that no longer maps it replaces the item. Remove it with a scan and an `UpdateItem ... REMOVE ssn_idx` (the raw SDK or PartiQL, outside this library), then delete the old GSI. If the rotation was caused by the compromise of key version 1, this step ends the exposure: until the attribute is gone, a holder of the old key can still test guesses against it.
8. **Retire the old key version** from the hasher configuration when nothing needs to recompute old values.

The two attribute names are the contract. Do not point `KeyVersion = 2` at an attribute that holds version 1 hashes: every old hash would stop matching.

```csharp
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Requests.Extensions;

[DynamoDbTable("employees")]
public partial class Employee
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string TenantId { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string EmployeeId { get; set; } = string.Empty;
    [Encrypted] [Sensitive] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }

    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }

    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly, KeyVersion = 2)]
    [GsiPartitionKey("ssn-index-v2")]
    [DynamoDbAttribute("ssn_idx_v2")]
    public string? SsnIndexV2 { get; set; }
}

IFieldEncryptor fieldEncryptor = null!;
var oldKey = new byte[32];   // key version 1
var newKey = new byte[32];   // key version 2: a different random key

// Step 2: the hasher offers both key versions
var options = new FluentDynamoDbOptions()
    .WithEncryption(fieldEncryptor)
    .WithBlindIndex(new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = oldKey, [2] = newKey }));
var employees = new EmployeesTable(client, "employees", options);
DynamoDbOperationContext.EncryptionContextId = "tenant-a";

// While both are declared, a put writes both attributes
await employees.Employees.Put(new Employee { TenantId = "tenant-a", EmployeeId = "e1", Ssn = "123-45-6789" }).PutAsync();

// During the backfill window the application merges its own two searches
var viaOld = await employees.SsnIndex.Query<Employee>(x => x.SsnIndex == "123-45-6789").ToListAsync();
var viaNew = await employees.SsnIndexV2.Query<Employee>(x => x.SsnIndexV2 == "123-45-6789").ToListAsync();
var merged = viaOld.Concat(viaNew).GroupBy(e => (e.TenantId, e.EmployeeId)).Select(g => g.First()).ToList();

// Step 5: after the backfill, one search by the new index
var found = await employees.SsnIndexV2.Query<Employee>(x => x.SsnIndexV2 == "123-45-6789").ToListAsync();

// x.Ssn == value is ambiguous while both are declared
try
{
    employees.SsnIndexV2.Query<Employee>(x => x.Ssn == "123-45-6789");
}
catch (UnsupportedExpressionException ex)
{
    Console.WriteLine(ex.Message);   // names SsnIndex and SsnIndexV2, never the value
}
```

### Switching between KMS and local

A KMS key and a local key can never agree on a hash, so a switch is a rotation whose new index uses the other provider. Register both hashers, each under its own name or as the default, and select the provider on the new index. The old index keeps using the default provider.

```csharp
using Amazon.KeyManagementService;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Encryption.Kms;
using Oproto.FluentDynamoDb.Providers.Encryption;

[DynamoDbTable("employees")]
public partial class Employee
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string TenantId { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string EmployeeId { get; set; } = string.Empty;
    [Encrypted] [Sensitive] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }

    // The default provider (KMS in this example), key version 1
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }

    // The provider "local", key version 2
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly, KeyVersion = 2, Provider = "local")]
    [GsiPartitionKey("ssn-index-v2")]
    [DynamoDbAttribute("ssn_idx_v2")]
    public string? SsnIndexV2 { get; set; }
}

IFieldEncryptor fieldEncryptor = null!;
var ssnKeyArn = "arn:aws:kms:us-east-1:123456789012:key/1234abcd-12ab-34cd-56ef-1234567890ab";
var masterKeyV2 = new byte[32];

var options = new FluentDynamoDbOptions()
    .WithEncryption(fieldEncryptor)
    .WithBlindIndex(new KmsBlindIndexHasher(
        new AmazonKeyManagementServiceClient(),
        new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = ssnKeyArn }),
        new[] { 1 }))                                                                      // default provider, version 1
    .WithBlindIndex("local", new LocalBlindIndexHasher(
        new Dictionary<int, byte[]> { [2] = masterKeyV2 }));                              // provider "local", version 2
```

While both are declared, one `PutAsync` makes one `GenerateMac` request (for `ssn_idx`) and one local HMAC (for `ssn_idx_v2`) and writes both in the same `PutItem`. A search by `x.SsnIndexV2 == value` uses the local provider only and sends one request. The reverse switch (local to KMS) is the same with the providers exchanged.

### What a rotation costs

| Item | While two indexes of one source are declared |
|------|----------------------------------------------|
| Hashes per write | Two. With the KMS hasher on both, two `GenerateMac` requests. |
| Hashes per search | One. One request. |
| GSIs | A second GSI. Every write that changes either attribute writes both indexes. |
| Item size | One more attribute of 64 hex digits (at 256 bits) plus its name. |
| Backfill | For `N` items: `N` reads, `N` decryptions, `N` hashes and `N` writes. |

The cost ends when you remove the old index (step 6) and the old GSI (step 7). The numbers are not measured here.

## Failures and logs

- **The library creates no message that holds a hash or a search value.** A hasher failure, an invalid value or a missing key is a `BlindIndexException` or an `InvalidOperationException` that names the index attribute and the reason, with no value, key or tenant.
- **A failed DynamoDB call of an entity that has a blind index.** For `Put`, `Update`, `Delete`, batch write, transaction write and the search terminals, the log line holds the operation, the table, the index attribute and the exception type, never the exception object or its message. The declared index attributes are removed from the `Item` of a `ConditionalCheckFailedException` and from `TransactionCanceledException.CancellationReasons`. If the text or an item map still holds a hash that the operation generated and recorded (the mapper of a put, a generated update, a generated key condition or filter), the exception is replaced by a `BlindIndexException`.
- **A cancellation is never replaced.** An HTTP timeout is a `TaskCanceledException` whose inner exception is a `TimeoutException`, and callers rely on that shape. The library logs it without the exception object.
- **Not covered:** a hash that you supplied yourself through a manual update expression (`Set("SET #idx = :idx")` with `WithValue`) or a prebuilt update request. The library cannot tell which placeholder is an index, so it does not match such a hash in an exception text; it still removes the declared index attribute names from the supported item maps. A hash under an attribute name that is not a declared index attribute (a dynamic field that holds a copy, the orphan attribute of a retired index), a changed form of a hash, the request logging of the AWS SDK if you turn it on, and the writers that hold no entity (`DynamoDbBatch.WriteAsync`, `DynamoDbTransactions.WriteAsync`, PartiQL, `DynamicTable`). A response that you ask for (`ReturnValues`) holds the stored item with its index text, like any item that you read.
- **A hash of fewer than 16 hex digits (`Bits` below 64)** is not recognized by its content in a message, because it would match unrelated text. Its attribute is still removed from the item maps.

See [Failures of the DynamoDB call](../reference/BlindIndexSpecification.md#failures-of-the-dynamodb-call) for the rules in full.

## What the index reveals

The index is readable by anyone who can read the item. Equal values of one tenant have equal hashes, so a reader of the table sees which items share a value, and how many, but not the value. Anyone who can use the HMAC key can test guesses. A user who can write a chosen value into their own record and read its hash can find the records that hold the same value (inside one tenant): do not expose index attributes to users. The index is not signed: a writer to the table can change or delete an index attribute, which only makes a search miss an item, because the re-check compares the decrypted source. Put high-cardinality fields in an index and keep the HMAC key separate from the encryption key. The threat model is in the [specification](../reference/BlindIndexSpecification.md).

## A search finds nothing

A search that finds nothing returns an empty list and does not say why. Check:

1. **The tenant.** The ambient `EncryptionContextId` of the search must be the one of the write.
2. **The item has no index.** It was written before the declaration, by a writer that does not maintain the index, with a source that is `null` or empty after normalization, or through one of the [writes that do not maintain the index](#writes-that-do-not-maintain-the-index). Scan with the filter of [the backfill](#items-that-have-no-index-yet-backfill).
3. **The declaration changed.** The attribute name, `KeyVersion`, `Provider`, `Normalization`, `Bits` or the key itself differs from what the item was written with. The item does not say which.
4. **KMS and local.** An index written with one cannot be found with the other.
5. **A short page.** `HasMorePages` is true, or `LastEvaluatedKey` is set: continue with `StartAt`.
6. **No GSI.** A search on an index without a GSI is a filter on a query or a scan and finds only what that query or scan reads.
7. **The value normalizes differently.** `"123 45 6789"` and `"123-45-6789"` are the same search with `DigitsOnly` and different searches with `None`.

## Diagnostics

The generator checks every declaration. A declaration with an error is not written: its property is mapped like any other string property.

| Id | Severity | Meaning |
|----|----------|---------|
| [BIDX001](../diagnostics/BIDX/BIDX001.md) | Error | The index property is not a `string` with `[DynamoDbAttribute]` |
| [BIDX002](../diagnostics/BIDX/BIDX002.md) | Error | The source is not a mapped `string` property |
| [BIDX003](../diagnostics/BIDX/BIDX003.md) | Error | The source is not `[Encrypted]` |
| [BIDX004](../diagnostics/BIDX/BIDX004.md) | Error | `[BlindIndex]` is combined with an attribute that cannot go with it |
| [BIDX005](../diagnostics/BIDX/BIDX005.md) | Error | A setting is not valid (`Bits`, `KeyVersion`, `Provider`, `Normalization`) |
| [BIDX006](../diagnostics/BIDX/BIDX006.md) | Error | `Source` is missing |
| [BIDX007](../diagnostics/BIDX/BIDX007.md) | Error | Two indexes of one source have the same `KeyVersion`, or two indexes have the same attribute name |
| [BIDX008](../diagnostics/BIDX/BIDX008.md) | Error | Used on something other than a table entity |
| [BIDX009](../diagnostics/BIDX/BIDX009.md) | Info | The index is not the key of a GSI, so a search is a filter |
| [BIDX010](../diagnostics/BIDX/BIDX010.md) | Error | The GSI of the index does not project the source |
| [BIDX011](../diagnostics/BIDX/BIDX011.md) | Error | A projection contains an index property |
| [BIDX012](../diagnostics/BIDX/BIDX012.md) | Warning | `Bits` below 256 on a table that tenants may share |

## What this release does not do

- **A form without a source.** An index whose value the caller assigns is not available: `Source` is required (`BIDX006`).
- **Ranges, prefixes and buckets.** Only equality is searched.
- **A search across key versions.** There is no option that names a key version and no automatic search of several versions. See [Key rotation](#key-rotation).
- **A maintenance helper.** The backfill and the check of stale indexes are recipes in this guide, not a library API.
- **Source types other than `string`**, and a Unicode normalization form (no NFC or NFKC rule).

## See Also

- [Encryption Guide](encryption-guide.md)
- [Blind Index Specification](../reference/BlindIndexSpecification.md): the stored format, the test vectors, the terminal table and the failure rules
- [Attribute Reference: `[BlindIndex]`](../reference/AttributeReference.md#blindindex)
- [Blind Index With KMS](https://github.com/oproto/fluent-dynamodb/blob/main/Oproto.FluentDynamoDb.Encryption.Kms/README.md#blind-index-with-kms)
- [Diagnostics Reference](../diagnostics/README.md#bidx--blind-index)
- [Global Secondary Indexes](../advanced-topics/GlobalSecondaryIndexes.md)
- [LINQ Expressions](LinqExpressions.md#encrypted-properties-in-expressions)
