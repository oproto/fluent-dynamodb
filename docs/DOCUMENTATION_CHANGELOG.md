# Documentation Changelog

This changelog tracks corrections and updates to the Oproto.FluentDynamoDb documentation.

## Purpose

This file is maintained **separately from the repository `CHANGELOG.md`** to facilitate synchronization with derived documentation maintained by other teams (e.g., website documentation at [fluentdynamodb.dev](https://fluentdynamodb.dev)).

The repository `CHANGELOG.md` tracks code changes, new features, and bug fixes. This file specifically tracks:
- Documentation corrections (fixing incorrect API references, outdated patterns)
- Documentation improvements (clarifications, additional examples)
- Documentation restructuring (file moves, reorganization)

## How to Use This Changelog

### For Documentation Maintainers

When syncing derived documentation:
1. Note the date of your last sync
2. Review all entries since that date
3. Apply the same corrections to your derived documentation
4. Update your sync date

### Entry Format

Each entry follows this structure:

```markdown
## [YYYY-MM-DD]

### File: path/to/file.md

**Before:**
```csharp
// incorrect code example
```

**After:**
```csharp
// corrected code example
```

**Reason:** Brief explanation of why this change was made.
```

### Categories

Entries may be categorized as:
- **API Correction**: Fixing incorrect method names or signatures
- **Pattern Update**: Updating code patterns to match current best practices
- **Clarification**: Adding notes or explanations for clarity
- **Example Fix**: Correcting code examples that wouldn't compile or work correctly

---

## Changelog Entries

<!-- Add new entries below this line, with most recent at the top -->

## [2026-11-29]

### API Correction: Developer Guide, Code Examples, Source Generator Guide and Attribute Reference Examples (batch 18)

**Category:** API Correction

**Summary:** `docs/DeveloperGuide.md` (15 of 17 failing examples fixed), `docs/CodeExamples.md` (5 of 9), `docs/SourceGeneratorGuide.md` (11 of 12) and `docs/reference/AttributeReference.md` (16 of 20) now compile against the current library and source generator. The remaining examples need single-valued `[RelatedEntity]` properties (rejected by the generator with DYNDB009), use the removed `[Queryable]` or `[BlobReference]` attributes, or depend on those; they and the five banned `[GlobalSecondaryIndex]` hits in `CodeExamples.md` are unchanged.

---

### File: docs/DeveloperGuide.md, docs/SourceGeneratorGuide.md, docs/reference/AttributeReference.md (generated Fields and Keys classes)

**Before:**
```csharp
// Generated: UserFields.cs
public static partial class UserFields { public const string UserId = "pk"; }
// Generated: UserKeys.cs
public static partial class UserKeys { public static string Pk(string userId) => userId; }
var key = UserKeys.Pk("user123");
```

**After:**
```csharp
// Nested in the entity: User.Fields.UserId, User.Keys.Pk(...)
public partial class User
{
    public static partial class Fields { public const string UserId = "pk"; }
    public static partial class Keys { public static string Pk(string userId) => $"USER#{userId}"; }  // only for prefixed or [Computed] keys
}
var key = User.Keys.Pk("user123");
```

**Reason:** The generator nests `Fields` and `Keys` in the entity. `Keys.Pk()`/`Sk()` exist only for keys with a prefix or a `[Computed]` format; a plain `[PartitionKey]` takes the raw value. The listings are abridged generated code, so they are marked `skip`. GSI constants are `Fields.<Index>.PartitionKey`/`SortKey`; there is no `UserIndexes` class (index properties are on the table class).

---

### File: docs/DeveloperGuide.md (usage examples)

**Before:**
```csharp
var response = await table.Query()
    .Where($"{UserFields.UserId} = {{0}}", UserKeys.Pk("user123")).ToListAsync<User>();
await table.Update().WithKey(UserFields.UserId, UserKeys.Pk("user123")).Set($"SET {UserFields.Name} = {{0}}", "Jane Doe").UpdateAsync();
var productsByStatus = await table.Query<Product>().UsingIndex("StatusIndex").Where($"{Product.Fields.Status} = {{0}}", "active").ToListAsync();
await table.Put().WithItem(user).WithConditionExpression($"attribute_not_exists({UserFields.UserId})").PutAsync();
var response = await table.Query().Where($"{UserFields.UserId} = :pk", new { pk = ... })
    .WithReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL).ToListAsync<User>();
[QueryableAttribute(AvailableInIndexes = new[] { "StatusIndex" })]
```

**After:**
```csharp
var users = await table.Users.Query($"{User.Fields.UserId} = {{0}}", "user123").ToListAsync();
await table.Users.Update("user123").Set($"SET #name = {{0}}", "Jane Doe").WithAttribute("#name", User.Fields.Name).UpdateAsync();
var productsByStatus = await productsTable.StatusIndex.Query<Product>(x => x.Status == "active").ToListAsync();
await table.Users.Put(user).Where(x => x.UserId.AttributeNotExists()).PutAsync();
var query = table.Users.Query(x => x.UserId == "user123").ReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL);
var users = await query.ToListAsync();   // query.Response?.ConsumedCapacity
[GsiPartitionKey("StatusIndex", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
```

**Reason:** `UserFields`/`UserKeys` and `table.Query()`/`Update()`/`Put()` without an entity accessor do not exist; `WithConditionExpression` and `WithReturnConsumedCapacity` are not builder methods. `name` is a DynamoDB reserved word, so format-string updates alias it. The date-range query puts `CreatedAt` in a filter (it is not a key) and the range example queries the `StatusIndex` sort key. `[Queryable]` was removed; the index-projection tip now shows `ProjectionType.KeysOnly`. The multi-item example declares `LedgerEntry` and uses a bare `[RelatedEntity]` list with `ToCompositeEntityAsync<T>()`; the configuration examples use `loggerFactory.ToDynamoDbLogger<T>()` and unique variable names; the entity-definition sample, the Best Practices fragments and the batch example declare what they use.

---

### File: docs/SourceGeneratorGuide.md (usage, queries, STS, FluentResults)

**Before:**
```csharp
public class TransactionsTableManual : DynamoDbTableBase { ... }
var table = new TransactionsTableManual(dynamoDbClient, "transactions");
var response = await table.Get<Transaction>().WithKey(TransactionFields.TenantId, TransactionKeys.Pk("tenant123")).GetItemAsync();
var transactions = await table.Query<Transaction>().Where($"{TransactionFields.TenantId} = :pk", new { pk = ... }).ToListAsync();
var result = await table.Get<Transaction>().WithKey(...).GetItemAsync();   // FluentResults
```

**After:**
```csharp
var table = new TransactionsTable(client, "transactions");
var loaded = await table.Transactions.Get("tenant123", "txn456").GetItemAsync();
var transactions = await table.Transactions.Query(x => x.TenantId == "tenant123").ToListAsync();
var result = await table.Transactions.Get("tenant123", "txn456").GetItemAsyncResult();
```

**Reason:** `DynamoDbTableBase` and hand-written table classes were removed (the section heading no longer says "Manual Pattern"). Plain keys have no `Keys.Pk()`; the FluentResults example uses `GetItemAsyncResult()`. The multi-entity example gives `Order` and `OrderLine` partition and sort keys and calls `ecommerceTable.Get(Order.Keys.Pk(...), Order.Keys.Sk(...))`. The multi-item entity uses `[RelatedEntity]` on `List<LedgerEntry>`; the string-based `[DynamoDbTable("orders")]` example is its own block (a body of `...` does not compile). The STS example declares its own `IStsTokenService` and uses `_table.Transactions.Get(...).WithClient(scopedClient)`. The `ToDynamoDb` mapper excerpt and the encrypted-field mapper excerpt are abridged generated code and are marked `skip`.

---

### File: docs/CodeExamples.md (service classes and repository pattern)

**Before:**
```csharp
private readonly DynamoDbTableBase _table;
_table = new DynamoDbTableBase(dynamoDb, "metrics");
await _table.Put().WithItem(metric).ExecuteAsync();
return await _table.Query().Where($"{MetricDataFields.Pk} = {{0}} AND {MetricDataFields.Sk} BETWEEN {{1}} AND {{2}}", ...).ToListAsync<MetricData>();
var response = await _table.Get().WithClient(scopedClient).WithKey(TenantResourceFields.Pk, ...).GetItemAsync<TenantResource>();
[DynamoDbEntity("users")]
public partial class UsersTable : DynamoDbTableBase { ... }
[GenerateAccessors(Operations = TableOperation.All, Modifier = AccessModifier.Private)]
.Set(x => new { Status = "inactive" }).ExecuteAsync();
```

**After:**
```csharp
private readonly MetricsTable _table;
_table = new MetricsTable(dynamoDb, "metrics");
await _table.Put(metric).PutAsync();
return await _table.Query(x => x.Pk == MetricData.Keys.Pk(serviceName, metricName) && x.Sk.Between(startKey, endKey)).ToListAsync();
return await _table.Get(TenantResource.Keys.Pk(tenantId, resourceType), TenantResource.Keys.Sk(resourceId)).WithClient(scopedClient).GetItemAsync();
[DynamoDbTable("users")]               // the generator creates UsersTable; custom methods go in a partial UsersTable
[GenerateAccessors(Operations = TableOperation.All, Modifier = AccessModifier.Internal)]   // on the entity
.Set(x => new UserUpdateModel { Status = "inactive" }).UpdateAsync();
```

**Reason:** `DynamoDbTableBase` and hand-written table classes were removed; table classes are generated from `[DynamoDbTable]` and extended with a `partial` class. `[DynamoDbEntity("...")]` has no argument and is for nested types only. `[GenerateAccessors]` goes on the entity; with `AccessModifier.Private` the generated table class does not compile (the generated table methods call the accessor), so the examples use `Internal` (blocked from other assemblies only). "All active users" scans with a filter (`[Scannable]`), and the mixed-visibility `Order` reads by customer through a `customer-index` GSI because `Query()` needs a key condition. Update models are the generated `<Entity>UpdateModel`, terminal `UpdateAsync()`; descending order is `ScanIndexForward(false)`. The e-commerce and CMS sections (entity listings and their two service classes) are unchanged: they depend on single-valued `[RelatedEntity]` properties, which the generator rejects.

---

### File: docs/reference/AttributeReference.md (examples)

**Before:**
```csharp
// one block with three entities named User, plus Order, Product ...
var users = await table.Query<User>().Where(x => x.PartitionKey == userId && x.CreatedAt > ...).ToListAsync();
table.Query().Where($"{UserFields.CreatedAt} > {{0:o}}", date)
await DynamoDbTransactions.Write().Put(table.Transactions, transaction).ExecuteAsync();
var options = ...; var options = ...;   // five times, in one block
```

**After:**
```csharp
// one block per entity, each with a [PartitionKey]
var users = await usersTable.Users.Query(x => x.UserId == userId, x => x.CreatedAt > date).ToListAsync();
usersTable.Users.Query(x => x.UserId == userId).WithFilter($"{User.Fields.CreatedAt} > {{0:o}}", date)
await DynamoDbTransactions.Write.Add(table.Transactions.Put(transaction)).ExecuteAsync();
var options = ...; var customOptions = ...; var aotOptions = ...;
```

**Reason:** Entities need a `[PartitionKey]`; several entities with the same name and fragments that declare the same member twice are separate blocks. `DynamoDbBatch.Write` and `DynamoDbTransactions.Write` are properties, and builders take `.Add(table.Entity.Put(...))`. The `Format` examples filter on `CreatedAt`/`Price` (not key properties). The AOT JSON example takes a `JsonSerializerContext` variable because the harness does not run the System.Text.Json source generator. The `[Queryable] DEPRECATED` section and the `[BlobReference]` example are unchanged (see below).

**Not changed (record):** the `[Queryable]` section header still says "deprecated, will be removed in v1.0" but `[Queryable]` no longer exists (CHANGELOG). `[BlobReference]` on a `byte[]` makes the generator emit invalid code.
### API Correction: Performance Optimization, Configuration and Computed Key Overloads Examples (batch 17)

**Category:** API Correction

**Summary:** `docs/advanced-topics/PerformanceOptimization.md` (36 of 38 failing examples fixed), `docs/core-features/Configuration.md` (18 of 20 fixed) and `docs/core-features/ComputedKeyOverloads.md` (all 6 fixed) now compile against the current library and source generator. New `configuration` and `computed-key-overloads` fixtures in `tools/docs-validate`.

---

### File: docs/advanced-topics/PerformanceOptimization.md (queries, scans, indexes, projections)

**Before:**
```csharp
var response = await table.Query<Order>()
    .Where($"{OrderFields.CustomerId} = {{0}}", OrderKeys.Pk("customer123"))
    .ToListAsync();
var response = await table.Scan().WithFilter($"{OrderFields.CustomerId} = {{0}}", "customer123").ToListAsync();
var response = await table.Query<Order>().UsingIndex(OrderIndexes.StatusIndex)
    .Where($"{OrderFields.StatusIndex.Status} = {{0}}", "pending").ToListAsync();
var response = await table.Query
    .Where($"{ProductFields.Category} = {{0}}", "electronics")
    .WithProjection($"{ProductFields.ProductId}, {ProductFields.Name}").ToListAsync();
var dropdown = response.Items.Select(item => new { Id = item[ProductFields.ProductId].S }).ToList();
```

**After:**
```csharp
var orders = await table.Orders
    .Query(x => x.CustomerId == Order.Keys.Pk("customer123"))
    .ToListAsync();
var orders = await table.Scan<Order>().WithFilter(x => x.CustomerId == Order.Keys.Pk("customer123")).ToListAsync();
var orders = await table.StatusIndex.Query<Order>(x => x.Status == "pending").ToListAsync();
var products = await table.Gsi1.Query<Product>(x => x.CategoryId == "electronics")
    .WithProjection("pk, #name").WithAttribute("#name", "name").ToListAsync();
var dropdown = products.Select(product => new { Id = product.ProductId, Name = product.Name }).ToList();
```

**Reason:** `OrderFields`, `OrderKeys`, `OrderIndexes` and `ProductFields` classes are not generated (use `Order.Keys.Pk(...)` and lambdas). `table.Query<T>()`, `Get<T>()` and `Put<T>()` are generic methods, so entity code goes through the entity accessor (`table.Orders`); `table.Query`, `table.Get` and `table.Put` without type arguments do not exist. Indexes are generated properties (`table.StatusIndex`, `table.Gsi1`, `table.Lsi1`) queried with `Query<T>(...)`. `ToListAsync()` returns the entities, not a response with `.Items`. `status` and `name` are DynamoDB reserved words, so projections use `#name` placeholders with `WithAttribute`. The sort key range example now goes through the `lsi1` local secondary index because `CreatedAt` is its sort key. Scans need `[Scannable]` on at least one entity of the table, not on the table class.

---

### File: docs/advanced-topics/PerformanceOptimization.md (batches, pagination, consistent reads, capacity)

**Before:**
```csharp
var builder = DynamoDbBatch.Get;
foreach (var userId in userIds) { builder = builder.Add(table.Get(userId)); }
var response = await table.Get<User>().WithKey(UserFields.UserId, UserKeys.Pk(userId)).GetItemAsync();
users.Add(response.Item);
await table.Put.WithItem(order).PutAsync();
query = query.WithExclusiveStartKey(lastEvaluatedKey);
.WithReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL)
[HttpGet]
public async Task<ActionResult<PagedResult<Order>>> GetOrders(string customerId, string? cursor = null, int pageSize = 50)
```

**After:**
```csharp
foreach (var id in userIds) { builder = builder.Add(table.Users.Get(User.Keys.Pk(id))); }
var found = await table.Users.GetAsync(User.Keys.Pk(id));
await table.Orders.Put(item).PutAsync();
query = query.StartAt(lastEvaluatedKey);
.ReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL)
public async Task<PagedResult<Order>> GetOrdersAsync(string customerId, string? cursor = null, int pageSize = 50)
{
    var query = table.Orders.Query(x => x.CustomerId == Order.Keys.Pk(customerId))
        .Paginate(new PaginationRequest(pageSize, cursor ?? string.Empty));
    // ... query.Response?.GetEncodedPaginationToken()
}
```

**Reason:** `WithExclusiveStartKey` is `StartAt`, `WithReturnConsumedCapacity` is `ReturnConsumedCapacity`, and `GetAsync`/`GetItemAsync` return the entity (no `.Item`). The cursor example used ASP.NET types and undefined `EncodePageToken`/`DecodePageToken` helpers; it now uses the library's `Paginate(new PaginationRequest(...))` and `GetEncodedPaginationToken()` and returns a `PagedResult<T>` record declared in the example, so it no longer depends on ASP.NET. Local variables `userIds`, `orders` and the other names the examples used were never declared; each example now declares them.

---

### File: docs/advanced-topics/PerformanceOptimization.md (generated-code listings, hot partitions, caching)

**Before:**
```csharp
var item = ReflectionMapper.ToAttributeMap(user);
var item = UserMapper.ToAttributeMap(user);
await table.Get<User>().WithKey(UserFields.UserId, 123).GetItemAsync();  // "compile-time error"
await table.Put.WithItem(evt).PutAsync();
var response = await table.Query<Event>().Where($"{EventFields.PartitionKey} = {{0}}", pk).ToListAsync();
private readonly DynamoDbTableBase _table;
```

**After:**
```csharp
// var item = ReflectionMapper.ToAttributeMap(user);   (illustrative, commented out)
var item = User.ToDynamoDb(user);
// await table.Users.Get(123).GetItemAsync();  // Error: cannot convert int to string
await table.Events.Put(evt).PutAsync();
return await table.Events.Query(x => x.PartitionKey == pk).ToListAsync();
private readonly UsersTable _table;
```

**Reason:** `ReflectionMapper` and `UserMapper` do not exist; the generated mapper is the static `User.ToDynamoDb(user)`. The generated `ToDynamoDb<TSelf>` listings are abridged signatures and are marked `skip`; the hand-written comparison is its own compiled block. `DynamoDbTableBase` was removed in v1.0; the caching and write-sharding services take the generated table class (`UsersTable`, `EventsTable`). The write-sharding example uses a plain `[PartitionKey]` string, because the service assigns the shard suffix to it and a `[Computed]` key would be rebuilt from its source properties on write.

---

### File: docs/core-features/Configuration.md

**Before:**
```csharp
var table = new UsersTable(client, "users");
var table = new UsersTable(client, "users", options);     // second declaration in the same block
public class UsersTable : DynamoDbTableBase
{
    public UsersTable(IAmazonDynamoDB client, string tableName) : base(client, tableName) { }
}
var logger = loggerFactory.CreateLogger<UsersTable>();   // no using Microsoft.Extensions.Logging
public class MyCustomLogger : IDynamoDbLogger { /* IsEnabled, LogTrace, LogDebug */ // ... other methods }
var encryptor = new AwsEncryptionSdkFieldEncryptor(keyResolver, encryptorOptions);   // keyResolver not declared
```

**After:**
```csharp
var table = new UsersTable(client, "users");
var tableWithOptions = new UsersTable(client, "users", options);
public partial class UsersTable : IDynamoDbTable   // generated, constructor signatures only (skip)
{
    public UsersTable(IAmazonDynamoDB client, string tableName);
    public UsersTable(IAmazonDynamoDB client, string tableName, FluentDynamoDbOptions? options);
}
using Microsoft.Extensions.Logging;
// MyCustomLogger implements all eight IDynamoDbLogger members (LogInformation, LogWarning, both LogError, LogCritical added)
var keyResolver = new DefaultKmsKeyResolver("arn:aws:kms:us-east-1:123456789012:key/my-key");
```

**Reason:** Table classes are generated (`<TableName>Table : IDynamoDbTable`), they do not derive from `DynamoDbTableBase` (removed in v1.0). `CreateLogger<T>()` is an extension in `Microsoft.Extensions.Logging`. `IDynamoDbLogger` has eight members and a class that implements it must declare all of them. The examples use the `configuration` fixture for the generated table classes. The two xunit examples in "Test Isolation" stay on the allowlist because the harness has no xunit reference.

---

### File: docs/core-features/ComputedKeyOverloads.md

**Before:**
```csharp
await table.Events.Delete(2024, 12, 25, "EVT#party").Where(x => x.Status == "cancelled").DeleteAsync();   // Event had no Status/Title
public GetItemRequestBuilder<Metric> Get(string tenantId, int year, int month)   // compiled as C#
var entry = await table.TimeSeriesEntries.Get("sensor-42", "us-west", 2024, 12, 25).GetItemAsync();   // accessor is TimeSeriesEntrys
var result = await table.Events.GetAsyncResult(2024, 12, 25, "EVT#party");   // entity without [UseFluentResults]
```

**After:**
```csharp
// Event declares Status and Title (computed-key-overloads fixture); the single-entity EventsTable has the table-level overloads
[DynamoDbTable("timeseries")]
[GenerateEntityProperty(Name = "TimeSeriesEntries")]
public partial class TimeSeriesEntry { ... }
[DynamoDbTable("events")]
[UseFluentResults]
public partial class Event { ... }
```

**Reason:** The accessor name is the class name plus `s` unless `[GenerateEntityProperty(Name = ...)]` renames it. The `Result` variants are only generated for entities with `[UseFluentResults]` (and need `using Oproto.FluentDynamoDb.FluentResults;`). Table-level typed overloads exist only on single-entity tables. The generated `Get(string tenantId, int year, int month)` signature listing is marked `skip`.

---
### API Correction: Advanced Types and Advanced Types Migration Examples (batch 16)

**Category:** API Correction

**Summary:** `docs/advanced-topics/AdvancedTypes.md` (25 of 30 failing examples fixed) and `docs/reference/AdvancedTypesMigration.md` (18 of 20 fixed; the two xunit examples in "Testing Your Migration" are left unchanged and stay on the allowlist because the harness has no xunit reference) now compile against the current library and source generator. New `advanced-types` and `advanced-types-migration` fixtures in `tools/docs-validate`.

---

### File: docs/advanced-topics/AdvancedTypes.md (entity definitions and usage)

**Before:**
```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [DynamoDbAttribute("pk")]
    public string Id { get; set; }
}

await table.Query<Product>().Where("contains(tags, {0})", "sale").ToListAsync();
var loaded = await table.Get<Order>().WithKey("pk", "order-123").GetItemAsync();
await table.Update<Product>().WithKey("pk", productId).Remove("REMOVE tags").UpdateAsync();
await table.Update<Session>().WithKey("pk", "sess-123").Set("SET expires_at = {0}", expiresAt).UpdateAsync();
var event = new Event { ... };
await table.Tokens.PutAsync(token);
var table = new DocumentTable(dynamoDbClient, "documents", options);
Assert.Equal(original, loaded.ScheduledTime);
```

**After:**
```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
}

await table.Products.Query(x => x.Id == "prod-123").WithFilter(x => x.Tags.Contains("sale")).ToListAsync();
var loaded = await table.Orders.Get("order-123").GetItemAsync();
await table.Products.Update(productId).Set("REMOVE tags").UpdateAsync();
await table.Sessions.Update("sess-123").Set("SET expires_at = {0}", expiresAt).UpdateAsync();
var evt = new Event { ... };
await table.AuthTokens.PutAsync(token);
var table = new DocumentsTable(dynamoDbClient, "documents", options);
var preserved = loaded.ScheduledTime == original;
```

**Reason:** Every entity needs a `[PartitionKey]` property. `table.Query<T>()`, `Get<T>()` and `Update<T>()` are generic methods, so entity-typed code goes through the entity accessor (`table.Products`, accessor name is the class name plus `s`: `AuthTokens`, `FileMetadatas`). `Get` and `Update` take the key value, not `WithKey(name, value)`. There is no `Remove(string)` on the update builder; a `REMOVE` clause goes through `Set(string)`. A set cannot be matched in a key condition, so the `contains` check is a filter. `event` is a C# keyword. The generated table class is named after the table (`documents` gives `DocumentsTable`, `files` gives `FilesTable`). The page has no xunit reference, so the assertion is a plain comparison.

---

### File: docs/advanced-topics/AdvancedTypes.md (blocks with `using` after code, duplicate declarations, error samples)

**Before:**
```csharp
// 3. Configure FluentDynamoDbOptions with System.Text.Json
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.SystemTextJson;

var options = new FluentDynamoDbOptions().WithBlobStorage(blobProvider);
var options = new FluentDynamoDbOptions().WithBlobStorage(blobProvider).WithBlobStorageStrategy(new BestEffortCleanupStrategy(blobProvider, logger));

// Before (deprecated):
[BlobReference(BlobProvider.S3)]
public byte[] Data { get; set; }
// After:
[BlobStorage]
public BlobData<byte[]> Data { get; set; } = default!;

[JsonBlob]
public ComplexObject Data { get; set; } // Warning: Add SystemTextJson or NewtonsoftJson package
```

**After:**
```csharp
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.SystemTextJson;

// 3. Configure FluentDynamoDbOptions with System.Text.Json
var options = new FluentDynamoDbOptions().WithBlobStorage(blobProvider);
var explicitOptions = new FluentDynamoDbOptions().WithBlobStorage(blobProvider).WithBlobStorageStrategy(new BestEffortCleanupStrategy(blobProvider, logger));

// Two separate code blocks: "Before (deprecated)" and "After"

[JsonBlob]
public ComplexObject Data { get; set; } // Error: Add SystemTextJson or NewtonsoftJson package
```

**Reason:** `using` directives must come before other code in a block, one block cannot declare the same local or member twice (the before/after pair is split into two blocks, and the second `options` is `explicitOptions`), and DYNDB102 is an error, not a warning. The three "Compilation Errors" examples (`DYNDB101`, `DYNDB102`, `DYNDB105`) are deliberately invalid and are marked `skip`. The "Step 2: Update Entity Definition" before/after pair is split the same way and both entities get a `[PartitionKey]`.

---

### File: docs/reference/AdvancedTypesMigration.md (entities, tables and updates)

**Before:**
```csharp
private readonly ProductTable _table;
.Where(x => x.Pk == "PRODUCT")
scan = scan.WithExclusiveStartKey(lastKey);
.Set(x => new { Tags = newTags })
public async Task AddTtlToExistingSessions(SessionTable table, TimeSpan sessionDuration)
.Set(x => new { ExpiresAt = DateTime.UtcNow.Add(sessionDuration) })
var response = await _tableV1.Get.WithKey("pk", id).GetItemAsync<ProductV1>();
return response.Item;
```

**After:**
```csharp
private readonly ProductsTable _table;
.Where(x => x.ProductId == "PRODUCT")
scan = scan.StartAt(lastKey);
.Set(x => new ProductUpdateModel { Tags = newTags })
public async Task AddTtlToExistingSessions(SessionsTable table, TimeSpan sessionDuration)
.Set(x => new SessionUpdateModel { ExpiresAt = DateTime.UtcNow.Add(sessionDuration) })
return await _table.ProductV1s.GetAsync(id);
```

**Reason:** The generated table class is named after the table (`products` gives `ProductsTable`). Updates use the generated `<Entity>UpdateModel`, not an anonymous type. `ScanRequestBuilder` continues with `StartAt(...)`. `Scan()` needs `[Scannable]` on the entity. `ProductV1` and `ProductV2` share one table, so `ProductV2` is the default entity (`IsDefault = true`) and both are read through the entity accessors of one `ProductsTable`. Every entity example has a `[PartitionKey]`, and `x.Pk` in Phase 4 is `x.ProductId`, the key property of the sample entity.

---

### File: docs/reference/AdvancedTypesMigration.md (before/after pairs and scenarios)

**Before:**
```csharp
// Before
[DynamoDbTable("products")] public partial class Product { ... }
// After: Add new property, keep old one temporarily
[DynamoDbTable("products")] public partial class Product { ... }

// After: String set
[DynamoDbAttribute("categories")]
public HashSet<string> Categories { get; set; }
public void MigrateCategories(Product product) { ... product.CategoriesOld ... }

// After: Reference to S3
[DynamoDbAttribute("content_ref")]
[BlobReference(BlobProvider.S3, BucketName = "my-content")]
public byte[] Content { get; set; }
var item = await Document.ToDynamoDbAsync(document, blobProvider);
await table.Client.PutItemAsync(new PutItemRequest { TableName = "documents", Item = item });
.Remove(x => x.ContentOld)
```

**After:**
```csharp
// Each "Before" and "After" is its own code block (a block cannot declare Product twice)

// The migration scenarios declare the old value next to the new one under separate attribute names
[DynamoDbAttribute("categories")]
public string? CategoriesOld { get; set; }
[DynamoDbAttribute("categories_set")]
public HashSet<string>? Categories { get; set; }

[BlobStorage]
[DynamoDbAttribute("content_ref")]
public BlobData<byte[]>? Content { get; set; }
document.Content = BlobData<byte[]>.Create(bytes);
await table.Documents.PutAsync(document);
.Set(x => new DocumentUpdateModel { ContentOld = x.ContentOld.Remove() })
```

**Reason:** A code block cannot declare the same type or member twice, so before/after pairs are separate blocks, and migration methods sit in a class. The old and the new property cannot share one attribute name, so the migration scenarios keep the old value under its own property (`CategoriesOld`, `MetadataJson`, `ContentOld`) and store the new one under a new attribute name, as Phase 1 already does for `tags_set`. `[BlobReference]` is ignored by the source generator (only `[BlobStorage]` with `BlobData<T>` is processed, as `AdvancedTypes.md` already says), so "Moving Large Data to S3" now uses `[BlobStorage]` and `PutAsync`. The example needs the interfaces and variables it uses (`IFeatureFlags`, `IProduct`, the table fields) in the block, and the unit and integration test examples that need xunit and FluentAssertions are left unchanged and stay on the allowlist.

---
### API Correction: Expression Formatting and Manual Patterns Examples (batch 15)

**Category:** API Correction

**Summary:** `docs/core-features/ExpressionFormatting.md` (39 failing examples) and `docs/advanced-topics/ManualPatterns.md` (30) now compile against the current library and source generator; all 69 are fixed. Both pages used the pre-1.0 table API (`table.Query`, `table.Update.WithKey(...)`, `table.Put.WithItem(...)`, `DynamoDbTableBase`). New `expression-formatting` and `manual-patterns` fixtures in `tools/docs-validate`.

---

### File: docs/core-features/ExpressionFormatting.md (builders and key access)

**Before:**
```csharp
await table.Query
    .Where($"{UserFields.UserId} = {{0}}", UserKeys.Pk("user123"))
    .ExecuteAsync();

await table.Update
    .WithKey(EventFields.EventId, EventKeys.Pk("event123"))
    .Set($"SET {EventFields.DateKey} = {{0:yyyy-MM-dd}}", DateTime.UtcNow)
    .ExecuteAsync();

await table.Put.WithItem(user).Where($"attribute_not_exists({UserFields.UserId})").ExecuteAsync();

.WithAttributeName("#status", UserFields.Status)
.OrderDescending()
```

**After:**
```csharp
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .ToListAsync();

await table.Events.Update(Event.Keys.Pk("event123"))
    .Set($"SET {Event.Fields.DateKey} = {{0:yyyy-MM-dd}}", DateTime.UtcNow)
    .UpdateAsync();

await table.Users.Put(user).Where($"attribute_not_exists({User.Fields.UserId})").PutAsync();

.WithAttribute("#status", "status")
.ScanIndexForward(false)
```

**Reason:** `table.Query`, `table.Update` and `table.Put` are generic methods, not properties, so entity-typed code goes through the entity accessor (`table.Users`). Updates take the key value (`Update(key)`), not `WithKey(name, value)`. Terminal methods are `ToListAsync()`, `UpdateAsync()` and `PutAsync()` (there is no `ExecuteAsync()` on these builders). `UserFields`/`UserKeys` are never generated at top level (use `User.Fields`/`User.Keys`). `WithAttributeName` is `WithAttribute`, and descending order is `ScanIndexForward(false)`.

---

### File: docs/core-features/ExpressionFormatting.md (fragments and key conditions)

**Before:**
```csharp
.Where($"{UserFields.CreatedAt} > {{0:o}}", DateTime.UtcNow.AddDays(-30))

await table.Query
    .Where($"{OrderFields.CustomerId} = {{0}} AND {OrderFields.CreatedAt} BETWEEN {{1:o}} AND {{2:o}}",
           OrderKeys.Pk("customer123"), startDate, endDate)
    .ExecuteAsync();
```

**After:**
```csharp
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"{User.Fields.CreatedAt} > {{0:o}}", DateTime.UtcNow.AddDays(-30))
    .ToListAsync();

await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = {{0}}", Order.Keys.Pk("customer123"))
    .WithFilter($"{Order.Fields.CreatedAt} BETWEEN {{0:o}} AND {{1:o}}", startDate, endDate)
    .ToListAsync();
```

**Reason:** A bare `.Where(...)` chain is not a statement. Each fragment is now a full query. `Where` is the key condition of a query, so conditions on non-key attributes (`CreatedAt`, `Status`, `Total`) are `WithFilter` conditions, and the key condition is the partition key.

---

### File: docs/core-features/ExpressionFormatting.md (numeric, boolean and enum values)

**Before:**
```csharp
.Set($"SET {OrderFields.SequenceKey} = {{0:D10}}", 42)            // Result: "0000000042"
.Set($"SET {AccountFields.BalanceDisplay} = {{0:N0}}", 1234567)   // Result: "1,234,567"
.Set($"SET {OrderFields.TotalDisplay} = {{0:C}}", 1234.56m)       // Result: "$1,234.56"
.Set($"SET {MetricFields.SuccessRate} = {{0:P}}", 0.9567m)        // Result: "95.67%"
.Where($"{UserFields.IsActive} = {{0}}", true)                    // Result: "true"
.Where($"{OrderFields.StatusCode} = {{0}}", (int)OrderStatus.Shipped)  // Result: "2"
```

**After:**
```csharp
.Set($"SET {Order.Fields.SequenceKey} = {{0}}", sequenceNumber.ToString("D10"))   // Result: "0000000042"
.Set($"SET {Account.Fields.BalanceDisplay} = {{0}}", 1234567.ToString("N0", CultureInfo.InvariantCulture))
.Set($"SET {Order.Fields.TotalDisplay} = {{0}}", 1234.56m.ToString("C", CultureInfo.GetCultureInfo("en-US")))
.Set($"SET {Metric.Fields.SuccessRate} = {{0:F4}}", 0.9567m)                      // the number 0.9567
.WithFilter($"{User.Fields.IsActive} = {{0}}", true)                              // BOOL true
.WithFilter($"{Order.Fields.StatusCode} = {{0}}", (int)OrderStatus.Shipped)       // the number 2
```

**Reason:** Numeric values are sent to DynamoDB as the Number type, so padding (`D10`) is trimmed and separators, currency and percent symbols (`N`, `C`, `P`) produce text that is not a valid number. Text results are formatted with `ToString(...)` before they are passed. Booleans are sent as `BOOL`, not as the string `"true"`. Culture-dependent outputs are shown for the invariant culture (`{0:d}` is `01/15/2024`). This matches the corrections made to `docs/reference/FormatSpecifiers.md` in batch 12.

---

### File: docs/core-features/ExpressionFormatting.md (Complete Example)

**Before:**
```csharp
var query = table.Query.Where(keyCondition, parameters.ToArray()).OrderDescending().Take(pageSize);
var response = await query.ExecuteAsync();
return response.Items.Select(OrderMapper.FromAttributeMap).ToList();
```

**After:**
```csharp
var query = table.Orders.Query().Where(keyCondition, parameters.ToArray()).ScanIndexForward(false).Take(pageSize);
return await query.ToListAsync();
```

**Reason:** `ToListAsync()` returns the mapped `Order` entities, so no hand-written mapper is needed. The date range moved from the key condition into the filters because `Order` is keyed by customer and order id.

---

### File: docs/advanced-topics/ManualPatterns.md (DynamoDbTableBase)

**Before:**
```csharp
var table = new DynamoDbTableBase(client, "users");
await table.Put.WithItem(item).ExecuteAsync();
var response = await table.Get.WithKey("pk", "USER#user123").ExecuteAsync();
var email = response.Item["email"].S;

public class UsersTable : DynamoDbTableBase
{
    public ScanRequestBuilder Scan() => new ScanRequestBuilder(DynamoDbClient, Logger).ForTable(Name);
}

[DynamoDbTable("users")]
[Scannable]
public partial class UsersTable : DynamoDbTableBase { }
```

**After:**
```csharp
var table = new DynamicTable(client, "users");
await table.PutAsync(new DynamicEntity { DynamicFields = new DynamicFieldCollection(item) });
var response = await table.GetAsync(new AttributeValue { S = "USER#user123" });
var email = response!.DynamicFields.GetRaw("email")!.S;

public class UsersTable
{
    private readonly DynamicTable _table;
    public ScanRequestBuilder<DynamicEntity> Scan() => _table.Scan();
}

[DynamoDbTable("users")]
[Scannable]
public partial class User { /* keys + attributes */ }   // generated UsersTable.Users.Scan()
```

**Reason:** `DynamoDbTableBase` was removed in v1.0. `DynamicTable` is the table type for tables without entity classes, and it returns `DynamicEntity` objects holding the raw attribute map. A table class has no base class to extend, so custom table logic wraps a `DynamicTable`. `[DynamoDbTable]` and `[Scannable]` belong on the entity, not on the table class. The other dynamic examples (multi-tenant table names, schema discovery, generic repository, query builder for user input) use `DynamicTable`, `GetAsync(GetItemRequest)` and `WithValues(...)` for `AttributeValue` parameters instead of `table.Get.WithKey(...)`/`ExecuteAsync()`.

---

### File: docs/advanced-topics/ManualPatterns.md (manual expressions)

**Before:**
```csharp
var response = await table.Query
    .Where("pk = :pk AND sk > :minDate")
    .WithValue(":pk", "USER#user123")
    .WithAttributeName("#status", "status")
    .WithFilter("#status = :status AND #email CONTAINS :domain")
    .ExecuteAsync();

var users = await table.Query.Where($"{UserFields.Status} = {{0}}", "active").ToListAsync();
// Expression formatting handles reserved words automatically
```

**After:**
```csharp
var response = await table.Users.Query()
    .Where("pk = :pk")
    .WithFilter("#status = :status AND #age > :minAge AND contains(#email, :domain)")
    .WithAttribute("#status", "status")
    .WithValue(":pk", "USER#user123")
    .ToListAsync();

var users = await table.Users.Query(x => x.UserId == User.Keys.Pk("user123"))
    .WithFilter(x => x.Status == "active")
    .ToListAsync();
// Lambda expressions alias attribute names automatically; format strings need WithAttribute("#status", ...)
```

**Reason:** Manual expressions go through the entity accessor (`table.Users.Query()`), `WithAttributeName` is `WithAttribute`, and `WithValue` has no `DateTime` or `object` overload (pass `DateTime.UtcNow.ToString("o")`, or `WithValues(...)` for `AttributeValue`). `CONTAINS` is the function `contains(#email, :domain)`. `Where` is the key condition, so a condition on `createdAt` is a filter. Lambda expressions alias attribute names automatically, but format strings only substitute values (`FormatStringProcessor`), so reserved words in a format string need `WithAttribute`; the old comment claimed otherwise.

---

### API Correction: Composite Entities and Global Secondary Indexes Examples (batch 14)

**Category:** API Correction

**Summary:** `docs/advanced-topics/CompositeEntities.md` (34 failing examples) and `docs/advanced-topics/GlobalSecondaryIndexes.md` (27) now compile against the current library and source generator; 53 of 61 are fixed. Seven CompositeEntities.md examples stay unchanged because they declare a single-valued `[RelatedEntity]` property, which the generator rejects with DYNDB009. One GlobalSecondaryIndexes.md example (querying the generated keys-only projection) stays unchanged because `ToListAsync()` does not accept the generated record.

---

### File: docs/advanced-topics/CompositeEntities.md (entity definitions)

**Before:**
```csharp
[PartitionKey]
[Computed(nameof(OrderId), Format = "ORDER#{0}")]
[DynamoDbAttribute("pk")]
public string OrderId { get; set; } = string.Empty;

[RelatedEntity("audit#*")]
public List<AuditEntry>? AuditEntries { get; set; }

public class AuditEntry { /* plain class */ }
```

**After:**
```csharp
[PartitionKey(Prefix = "ORDER")]
[DynamoDbAttribute("pk")]
public string OrderId { get; set; } = string.Empty;

[RelatedEntity("audit#*")]
public List<AuditEntry>? AuditEntries { get; set; }

[DynamoDbTable("transactions")]
public partial class AuditEntry { /* keys + attributes */ }
```

**Reason:** A `[Computed]` property cannot name itself as its source (DYNDB033/DYNDB034). A single-source `Format = "X#{0}"` is a `Prefix`. For two or more components the key uses `[Computed("TENANT#{TenantId}#TXN#{TransactionId}")]` with `[Extracted("Pk", n)]` source properties. A related entity must be a `[DynamoDbTable]` entity on the same table: the generated mapper calls its `FromDynamoDb`, so a plain class fails with CS0117. Fragments that list related collections (`List<AuditEntry>?`, `List<OrderItem>?`, `List<Address>?`, `List<OrderLine>?`) now compile against the new `composite-entities` fixture. The two named-placeholder alternatives were two properties called `Lines` in one block (CS0102) and are now two blocks.

---

### File: docs/advanced-topics/CompositeEntities.md (storing, querying and pagination examples)

**Before:**
```csharp
await table.Put
    .WithItem(new Dictionary<string, AttributeValue> { [OrderFields.OrderId] = new AttributeValue { S = OrderKeys.Pk(order.OrderId) } })
    .PutAsync();

var response = await table.Query<Order>()
    .Where($"{OrderFields.OrderId} = {{0}}", OrderKeys.Pk("order123"))
    .ToListAsync();
var order = response.Items.First();   // "all related entities populated"

query = query.WithExclusiveStartKey(lastEvaluatedKey);
var order = AssembleOrderFromItems(allItems);
```

**After:**
```csharp
await table.Put<Order>()
    .WithItem(new Dictionary<string, AttributeValue> { [Order.Fields.OrderId] = new AttributeValue { S = Order.Keys.Pk(order.OrderId) } })
    .PutAsync();

var order = await table.Orders
    .Query(x => x.OrderId == Order.Keys.Pk("order123"))
    .ToCompositeEntityAsync<Order>();

query = query.StartAt(lastEvaluatedKey);
var order = Order.FromDynamoDb<Order>(allItems);
```

**Reason:** `OrderFields`/`OrderKeys` are not generated: the constants are `Order.Fields.X` and the key builders `Order.Keys.Pk(...)`. `table.Put`, `table.Query` and `table.Get` are generic methods, not properties (CS0119). `WithExclusiveStartKey` does not exist, use `StartAt`. `ToListAsync()` maps only the items that match one entity type and does not assemble `[RelatedEntity]` collections; `ToCompositeEntityAsync<T>()` does. Raw items (header and line items together) come from `ToDynamoDbResponseAsync()`, and `Entity.FromDynamoDb<Entity>(items)` assembles them. Helpers that were never defined (`StoreOrderAsync`, `GetOrderAsync`, `StoreTransactionAsync`, `AddAuditEntryAsync`, `GetTransactionAsync`, `AssembleOrderFromItems`, `LoadAllLineItemsWithPagination`) are replaced by the accessor calls they stand for. Key properties are stored as written, so the examples set them with `Order.Keys.Pk(...)`. In section 1 the `OrderItem.Price` property is now `UnitPrice`, as in the Real-World Examples. Key listings written as `PK: ORDER#123 SK: ITEM#001` moved from `csharp` fences to plain fences.

---

### File: docs/advanced-topics/GlobalSecondaryIndexes.md (key and field listings)

**Before:**
```csharp
// Generated: OrderFields.g.cs
public static class OrderFields { public const string OrderId = "pk"; ... }

// Generated: OrderKeys.g.cs
public static class OrderKeys { public static class StatusIndex { public static string Pk(string status) => status; } }
var statusKey = OrderKeys.StatusIndex.Pk("pending");

var gsiKey = EventKeys.TenantTypeIndex.Pk("tenant123", "LOGIN");
```

**After:**
```csharp
// Generated: nested in the Order class
public partial class Order { public static partial class Fields { ... public static partial class StatusIndex { public const string PartitionKey = "status"; public const string SortKey = "createdAt"; } } }

// A plain GSI key has no builder: pass the value directly
.Where(x => x.Status == "pending" && x.CreatedAt > sevenDaysAgo)

var gsiKey = Event.Keys.TenantTypeIndex.Pk("tenant123", "LOGIN");
```

**Reason:** The generator emits `Order.Fields` and `Order.Keys` as nested classes. `Keys.<Index>.Pk()`/`Sk()` exist only for keys with a prefix, a constant value or a `[Computed]` format, so the plain `StatusIndex` example has none and the page now says so. The same `Entity.Keys.<Index>.Pk(...)` form replaces `ProductKeys`, `DocumentKeys`, `RelationshipKeys` and `OrderKeys` in the pattern examples.

---

### File: docs/advanced-topics/GlobalSecondaryIndexes.md (index queries and options)

**Before:**
```csharp
[GsiPartitionKey("CategoryIndex", ProjectionType = ProjectionType.KeysOnly)]

var orders = await table.StatusIndex.Query(x => x.Status == "pending").ToListAsync();

query = query.WithExclusiveStartKey(lastEvaluatedKey);

var response = await table.StatusIndex.Scan<Order>().WithFilter(x => x.Total > 100.00m).ToListAsync();

.WithReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL).ToResponseAsync();

public partial class Task { }
```

**After:**
```csharp
[GsiPartitionKey("CategoryIndex", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]

var orders = await table.StatusIndex.Query<Order>(x => x.Status == "pending").ToListAsync();

query = query.StartAt(lastEvaluatedKey);

var scannedOrders = await table.Orders.Scan().UsingIndex("StatusIndex").WithFilter(x => x.Total > 100.00m).ToListAsync();

var query = table.StatusIndex.Query<Order>().Where(...).ReturnTotalConsumedCapacity();
// after ToListAsync(): query.Response?.ConsumedCapacity

public partial class WorkItem { }
```

**Reason:** `ProjectionType` is ambiguous with `Amazon.DynamoDBv2.ProjectionType` (CS0104). The generator emits a plain `DynamoDbIndex` for single-entity tables too, so the entity type is a type argument of `Query<TEntity>()`; the section "Automatic Entity Projections for Single-Entity Tables" and the projection table now say so. `WithExclusiveStartKey`, `DynamoDbIndex.Scan<T>()`, `WithReturnConsumedCapacity` and `ToResponseAsync` do not exist; the equivalents are `StartAt`, `Scan().UsingIndex(name)` on a `[Scannable]` entity, `ReturnTotalConsumedCapacity()` with `query.Response?.ConsumedCapacity`. An entity named `Task` clashes with `System.Threading.Tasks.Task` (CS0117/CS0311), so the Status-Based Queries entity is `WorkItem`. A `[Computed]` GSI key no longer names itself as source: the tenant, follower and user ids are plain source properties and the key has its own property (`TenantKey`, `Pk`, `Sk`). The keys-only projection listing now shows `IReadOnlyEntity` (the generator emits no generic form), GSI keys first, and is marked `skip` as an abridged generated listing. Composite-key `Get(pk)` calls, `table.Put.WithItem(...)` (now `table.Products.PutAsync(product)`), the undefined `BatchGetFullItems` helper and the members-only fragments (now complete entities or the new `global-secondary-indexes` fixture) were corrected the same way.

---

### API Correction: Multi-Entity Tables and Discriminators Examples (batch 13)

**Category:** API Correction

**Summary:** `docs/advanced-topics/MultiEntityTables.md` (40 failing examples) and `docs/advanced-topics/Discriminators.md` (33) now compile against the current library and source generator; 69 of 73 are fixed. Three Discriminators.md examples that use `DiscriminatorMismatchException` stay unchanged because the name is ambiguous between `Oproto.FluentDynamoDb.Mapping` and `Oproto.FluentDynamoDb.Streams.Exceptions` in the docs harness. The xunit test example in "Test Discriminator Patterns" also stays unchanged because the harness has no xunit reference.

---

### File: docs/advanced-topics/MultiEntityTables.md (entity definitions)

**Before:**
```csharp
[SortKey]
[DynamoDbAttribute("sk")]
[Computed("ORDER#{OrderId}")]
public string OrderId { get; set; } = string.Empty;
```

**After:**
```csharp
[SortKey]
[DynamoDbAttribute("sk")]
[Computed("ORDER#{OrderId}")]
public string Sk { get; set; } = string.Empty;

[Extracted("Sk", 0)]
public string OrderId { get; set; } = string.Empty;
```

**Reason:** A computed key cannot be its own source property (DYNDB034/DYNDB033). The sort key is a separate `Sk` property and `OrderId`/`LineNumber` are `[Extracted]` from it. The same applies to `OrderLine`, `Payment` and `Shipment`. The page's `Order` and `Payment` also declare the same `StatusIndex` GSI on the `status`/`createdAt` attributes instead of a second property with the same attribute name. Entities shown as `// ...` stubs now have a `[PartitionKey]` property (DYNDB001).

---

### File: docs/advanced-topics/MultiEntityTables.md (operations on entity accessors)

**Before:**
```csharp
var orderResponse = await ecommerceTable.Orders.Get()
    .WithKey(OrderFields.CustomerId, "customer123")
    .WithKey(OrderFields.OrderId, "ORDER#order456")
    .GetItemAsync();

var linesResponse = await ecommerceTable.OrderLines.Query()
    .Where($"{OrderLineFields.CustomerId} = :pk AND begins_with({OrderLineFields.OrderId}, :sk)",
           new { pk = "customer123", sk = "ORDER#order456#LINE#" })
    .ToListAsync();
foreach (var line in linesResponse.Items) { ... }

var pendingOrders = await ecommerceTable.Query<Order>()
    .UsingIndex("StatusIndex")
    .Where($"{Order.Fields.StatusIndexPk} = {{0}}", "pending")
    .ToListAsync();
```

**After:**
```csharp
var fetchedOrder = await ecommerceTable.Orders
    .Get("customer123", Order.Keys.Sk("order456"))
    .GetItemAsync();

var lines = await ecommerceTable.OrderLines
    .Query(x => x.CustomerId == "customer123" && x.Sk.StartsWith("ORDER#order456#LINE#"))
    .ToListAsync();
foreach (var line in lines) { ... }

var pendingOrders = await ecommerceTable.StatusIndex
    .Query<Order>(x => x.Status == "pending")
    .ToListAsync();
```

**Reason:** There are no top-level `OrderFields`/`OrderLineFields` classes, the accessor's `Get()` needs the key values, and `ToListAsync()` returns `List<T>` (not a response with `.Items`). Key conditions use the lambda form first, and the GSI query goes through the generated index property (`table.StatusIndex.Query<Order>(...)`) as in the API reference. Transaction and batch examples use `Order.Keys.Sk(...)`/`OrderLine.Keys.Sk(orderId, lineNumber)` for sort keys and `Update(...).Set(x => new OrderUpdateModel { ... })` instead of `.Set(x => new { ... })`, which does not compile.

---

### File: docs/advanced-topics/MultiEntityTables.md (one query for related items)

**Before:**
```csharp
// Results include Order, OrderLines, Payment, and Shipment (if exists)
var allOrderItems = await ecommerceTable.Query()
    .Where($"{OrderFields.CustomerId} = :pk AND begins_with({OrderFields.OrderId}, :sk)", ...)
    .ToListAsync();
```

**After:**
```csharp
// One request reads all of it, but ToListAsync() on the Order query maps
// only the items that match Order
var orderItems = await ecommerceTable
    .Query(x => x.CustomerId == "customer123" && x.Sk.StartsWith("ORDER#order456"))
    .ToListAsync();
```

**Reason:** `ToListAsync()` keeps only the items for which the entity's generated `MatchesEntity` is true (`EntityExecuteAsyncExtensions`), so an `Order` query does not return `OrderLine` or `Payment` objects. The page now says so and points to Composite Entities for mapping related items onto a parent.

---

### File: docs/advanced-topics/MultiEntityTables.md (generated code listings, accessor customization)

**Before:**
```csharp
public partial class EcommerceTable : DynamoDbTableBase { ... new GetItemRequestBuilder<Order>(_table.Client, _table.TableName, OrderMetadata.Instance) ... }

[GenerateAccessors(Operations = TableOperation.All, Modifier = AccessModifier.Internal)]
[GenerateAccessors(Operations = TableOperation.Query, Modifier = AccessModifier.Public)]
```

**After:**
```csharp
// Generated (abridged, signatures only)
public partial class EcommerceTable : IDynamoDbTable { ... }

[GenerateAccessors(
    Operations = TableOperation.Get | TableOperation.Scan | TableOperation.Put | TableOperation.Delete | TableOperation.Update,
    Modifier = AccessModifier.Internal)]
[GenerateAccessors(Operations = TableOperation.Query, Modifier = AccessModifier.Public)]
```

**Reason:** `DynamoDbTableBase` and `*Metadata.Instance` no longer exist; the generated table implements `IDynamoDbTable`. An operation can be configured by only one `[GenerateAccessors]` attribute (FDDB003), and `TableOperation.All` already includes `Query`. The listings are `csharp skip` blocks.

---

### File: docs/advanced-topics/MultiEntityTables.md (usage next to its entities, migration)

**Before:** Separate "Usage" blocks (`ecommerceTable.Lines`, `table.GetOrderLinesAsync(...)`) that depended on entities declared in the previous block, and a migration script that used `OrdersTable`, `OrderLinesTable` and `EcommerceTable` together with `Scan().ToListAsync()` results read as `.Items`.

**After:** The usage is part of the block that declares the entities. The migration script declares `LegacyOrder`/`LegacyOrderLine` for the old tables (`[Scannable]`), reads them with `Scan().ToListAsync()` (a `List<T>`) and writes `Order`/`OrderLine` to the `ecommerce` table. The "Before"/"After" blocks of the migration steps and of the FDDB053 example are separate blocks; the deliberate FDDB001, FDDB002 and FDDB053 errors are `csharp skip` blocks.

**Reason:** A block compiled alone could not see types from other blocks, and two classes named `Order` for different tables cannot coexist in one compilation.

---

### File: docs/advanced-topics/Discriminators.md (queries)

**Before:**
```csharp
var users = await table.Query<User>()
    .Where($"{UserFields.TenantId} = {{0}}", "TENANT#abc")
    .WithProjectionExpression($"{UserFields.Name}, {UserFields.Email}")
    .ToListAsync();
```

**After:**
```csharp
var users = await table.Users
    .Query(x => x.TenantId == "TENANT#abc")
    .WithProjection($"{User.Fields.Name}, {User.Fields.Email}")
    .ToListAsync();
```

**Reason:** No top-level `UserFields` class is generated (use `User.Fields`), the queries use the entity accessor with a lambda key condition (preferred style), and the projection method is `WithProjection` (there is no `WithProjectionExpression`). The xunit test example in "Test Discriminator Patterns" is left unchanged and stays on the allowlist because the docs harness has no xunit reference.

---

### File: docs/advanced-topics/Discriminators.md (FDDB100 fix)

**Before:**
```csharp
// ✅ Fix: Align the format with the prefix
[PartitionKey(Prefix = "ORDER")]
[Computed("CustomerId", "OrderId", Format = "ORDER#{0}#{1}")]
public string Pk { get; set; } = string.Empty;
```

**After:**
```csharp
// ✅ Fix: Remove the Prefix and put it in the format
[PartitionKey]
[Computed("CustomerId", "OrderId", Format = "ORDER#{0}#{1}")]
public string Pk { get; set; } = string.Empty;
```

**Reason:** A `Prefix` on a `[Computed]` key is always reported as error FDDB125 (computed keys ignore the key attribute prefix), even when the format starts with the prefix. A note was added to the FDDB100 section.

---

### File: docs/advanced-topics/Discriminators.md (entity declarations, JSON listings)

**Before:** Several entities of one table without `IsDefault = true` (FDDB001) or without a `[PartitionKey]` (DYNDB001), `public partial class User { }` stubs and attribute-only fragments, "before"/"after" and "wrong"/"right" variants of the same class in one block, and several JSON objects in one `json` fence.

**After:** Exactly one entity per multi-entity table has `IsDefault = true`, every entity has a `[PartitionKey]`, variants of the same class are separate blocks, the abridged `{ ... }` classes of the DISC004/DISC006/"no discriminator" examples are `csharp skip` blocks, and each `json` fence is one array of items.

**Reason:** The examples did not compile (FDDB001, DYNDB001, CS0579, CS0102, CS7014, CS8635, JSON001).


### API Correction: Dynamic Fields and Format Specifiers Examples (batch 12)

**Category:** API Correction

**Summary:** `docs/core-features/DynamicFields.md` and `docs/reference/FormatSpecifiers.md` examples now compile against the current library and source generator (57 of 68 failing examples fixed). Eleven DynamicFields.md examples that call `ChangesOnly()` inside a `Set(x => new XUpdateModel { ... })` lambda stay unchanged because they do not compile today (library issue #235). FormatSpecifiers.md is fully cleared.

---

### File: docs/core-features/DynamicFields.md (Reading, Manual Expression Strings, Condition Expressions, Complete Example)

**Before:**
```csharp
var product = await table.Products.GetAsync(productId);

await table.Products.Update(pk, sk)
    .Set("#salePrice = :salePrice, #saleEnds = :saleEnds")
    .WithAttribute("#salePrice", "sale_price")
    .WithAttribute("#saleEnds", "sale_ends")
    .WithValue(":salePrice", new AttributeValue { N = "24.99" })
    .WithValue(":saleEnds", new AttributeValue { S = DateTime.UtcNow.AddDays(7).ToString("O") })
    .UpdateAsync();

await table.Products.Update(pk, sk)
    .Remove("#tempNote")
    .WithAttribute("#tempNote", "temporary_note")
    .UpdateAsync();

await table.Products.Update(pk, sk)
    .SetDynamicField("sale_price", 19.99m)
    .Where(x => x.DynamicFields.Exists("original_price"))
    .UpdateAsync();

var options = new FluentDynamoDbOptions().WithLogger(logger);
private readonly ProductTable _table;
```

**After:**
```csharp
var product = await table.Products.GetAsync(Product.Keys.Pk(productId), "META");

await table.Products.Update(pk, sk)
    .Set("SET #salePrice = :salePrice, #saleEnds = :saleEnds")
    .WithAttribute("#salePrice", "sale_price")
    .WithAttribute("#saleEnds", "sale_ends")
    .WithValue(":salePrice", 24.99m)
    .WithValue(":saleEnds", DateTime.UtcNow.AddDays(7).ToString("O"))
    .UpdateAsync();

await table.Products.Update(pk, sk)
    .Set("REMOVE #tempNote")
    .WithAttribute("#tempNote", "temporary_note")
    .UpdateAsync();

var salePrice = new DynamicFieldCollection();
salePrice.SetDecimal("sale_price", 19.99m);
await table.Products.Update(pk, sk)
    .Set(x => new ProductUpdateModel { DynamicFields = salePrice })
    .Where(x => x.DynamicFields.Exists("original_price"))
    .UpdateAsync();

var options = new FluentDynamoDbOptions().WithLogger(new MicrosoftExtensionsLoggingAdapter(logger));
private readonly ProductsTable _table;
```

**Reason:** The example entity has a partition key and a sort key, so `GetAsync` takes both (CS7036). Update builders have no `Remove(...)` method and no `SetDynamicField(...)` method (CS1929); `Set(string)` takes a full update expression with its `SET`/`REMOVE` keyword, and `WithValue` has `string` and `decimal` overloads but none for `AttributeValue`. `x.DynamicFields.SetDynamicField(...)` exists only inside an expression tree and the generated update model has no property to assign it to, so the example sets the field through a `DynamicFieldCollection` instead. `WithLogger` takes an `IDynamoDbLogger` (CS1503). The generated table class for `[DynamoDbTable("products")]` is `ProductsTable`.

---

### File: docs/core-features/DynamicFields.md ("Creating Changes Without Loading", "Updating Dynamic Fields")

**Before:**
```csharp
var changes = new DynamicFieldCollection();
changes.SetDecimal("sale_price", 24.99m);
changes.Remove("temporary_note");
```

**After:**
```csharp
var changes = new DynamicFieldCollection();
changes.SetDecimal("sale_price", 24.99m);
```
A note after the example explains that a new collection only sets fields and that a removal needs a loaded entity or a manual `REMOVE` expression.

**Reason:** `DynamicFieldCollection.Remove` records a removal only while change tracking is on and only for a field that exists (`DynamicFieldCollection.cs` lines 238-247). A new collection does not track changes, so `Remove("temporary_note")` did nothing and the update never contained a `REMOVE` clause.

---

### File: docs/reference/FormatSpecifiers.md (all examples)

**Before:**
```csharp
var users = await table.Query
    .WithKey(UserFields.UserId, UserKeys.Pk("user123"))
    .Where($"{UserFields.CreatedAt} > {{0:o}}", DateTime.UtcNow.AddDays(-30))
    .ToListAsync();

await table.Put
    .WithItem(new Order { OrderId = "order123", SequenceNumber = 42 })
    .Set($"SET {OrderFields.SequenceKey} = {{0:D10}}", 42) // "0000000042"
    .PutAsync();

.Where($"{UserFields.IsActive} = {{0}}", true) // Stored as "true"
```

**After:**
```csharp
var users = await table.Users.Query(x => x.UserId == userId)
    .WithFilter($"{User.Fields.CreatedAt} > {{0:o}}", DateTime.UtcNow.AddDays(-30))
    .ToListAsync();

var sequenceKey = sequenceNumber.ToString("D10"); // "0000000042"
await table.Orders.Update(customerId, orderId)
    .Set($"SET {Order.Fields.SequenceKey} = {{0}}", sequenceKey)
    .UpdateAsync();

.WithFilter($"{User.Fields.IsActive} = {{0}}", true) // Sent as a DynamoDB BOOL
```

**Reason:** `table.Query`, `table.Update` and `table.Put` are methods, there is no `WithKey(field, key)` on a query, `Put` has no update expression, and no top-level `UserFields`/`UserKeys` classes are generated (the generated names are `User.Fields.X` and `User.Keys.Pk(...)`). Attributes that are not keys cannot be in a key condition, so the format-string examples filter with `WithFilter`. The pages for DateOnly and TimeOnly now show a complete entity (properties alone are not C#) followed by lambda and format-string queries.

---

### File: docs/reference/FormatSpecifiers.md (outputs, numeric values, error messages, `Format` property)

**Before:**
```text
d (DateTime 2024-01-15)  "1/15/2024"        D  "Monday, January 15, 2024"    t  "10:30 AM"
P (0.1234)               "12.34%"           C (123.45)  "$123.45"
Padded integers for sorting: {0:D10} on an int, "0000000042"
To include literal braces, escape them by doubling.
FormatException: Invalid format specifier 'xyz' for parameter at index 0. 'xyz' is not a valid format string for DateTime.
3. Type Safety: Format is validated at compile time
```

**After:**
```text
d (DateTime 2024-01-15)  "01/15/2024"       D  "Monday, 15 January 2024"     t  "10:30"
P (0.1234)               "12.34 %"          C (123.45)  "¤123.45"
Numeric values are sent as DynamoDB Numbers; format a string yourself for padding, separators or symbols.
The library has no escape for literal braces; pass such text as an argument value.
FormatException: Input string was not in a correct format. (for {0:Q} on a DateTime)
3. Early Failure: an invalid format string throws a FormatException when the expression is translated
```

**Reason:** `AttributeValueInternal.FormatValue` and `ExpressionTranslator.ApplyFormat` format with `CultureInfo.InvariantCulture`, so outputs are the invariant-culture strings (verified by running .NET 8 `ToString` for each specifier). The same method sends every numeric value as `AttributeValue.N`, so a formatted number containing `%`, `¤`, `,` or letters is not a valid DynamoDB number, and DynamoDB trims leading zeros from a number. `FormatStringProcessor` treats every `{...}` as a placeholder and has no escape (it throws for `{literal}`). `xyz` is a valid `DateTime` custom format, and the message for an invalid specifier comes from .NET. `Format` on an attribute is applied in `ExpressionTranslator.CaptureValue` at translation time; the source generator does not validate it.

---

## [2026-11-28]

### API Correction: Per-Operation Consistent Read Override

**Category:** API Correction

**Summary:** Documentation showed `.UseConsistentRead(false)` on Query builders as a per-operation override. That method exists only on `FluentDynamoDbOptions`; builders had no way to turn consistent read off. Builders now have `UsingConsistentRead(bool)` ([#231](https://github.com/oproto/fluent-dynamodb/issues/231)), and the docs use it. Also corrected non-existent `.WithConsistentRead(...)` calls to `.UsingConsistentRead(...)`.

---

### File: docs/core-features/Configuration.md

**Before:**
```csharp
var users = await table.Users.Query()
    .Where(x => x.TenantId == tenantId)
    .UseConsistentRead(false)  // Explicit override
    .ToListAsync();
```

**After:**
```csharp
var users = await table.Users.Query()
    .Where(x => x.TenantId == tenantId)
    .UsingConsistentRead(false)  // Explicit override
    .ToListAsync();
```

**Reason:** `UseConsistentRead(bool)` is an options-level method and does not exist on request builders (CS1061). The builder method is `UsingConsistentRead(bool)`, added in #231. The `FluentDynamoDbOptions` method table in `Configuration.md` was updated to point to the new overload.

---

### File: docs/BREAKING_CHANGES_v0.9.md (removed)

**Change:** File deleted. It was superseded by `docs/BREAKING_CHANGES_v1.0.md`, and its only per-builder consistent read example used the nonexistent `.UseConsistentRead(false)`.

**Reason:** Obsolete migration guide for v0.9. Remove it from derived documentation as well.

---

### File: docs/reference/ApiReference.md

**Before:** Get, Query and Scan builder tables listed only `UsingConsistentRead()`.

**After:** Each table also lists `UsingConsistentRead(bool)`: "Explicitly enable or disable consistent reads (overrides an options-level default)".

**Reason:** Documents the new overload.

---

### File: docs/advanced-topics/InternalArchitecture.md, docs/reference/Troubleshooting.md, docs/reference/LoggingTroubleshooting.md

**Before:**
```csharp
.WithConsistentRead(true)
.WithConsistentRead(false)
```

**After:**
```csharp
.UsingConsistentRead(true)
.UsingConsistentRead(false)
```

**Reason:** `WithConsistentRead` does not exist on any builder. The method is `UsingConsistentRead`; the `bool` overload now exists. The surrounding examples in these files use older builder patterns and were not otherwise changed.

---

### API Correction: Removed Key, Index and Builder Patterns in Core Guides (batch 1)

**Category:** API Correction

**Summary:** Examples in the developer guide, source generator guide, computed key overloads page, logging page and table generation page used patterns that no longer exist. Each was replaced with the current API and checked with `tools/docs-validate`.

---

### File: docs/core-features/ComputedKeyOverloads.md

**Before:**

```csharp
var pk = Event.Keys.BuildPk(2024, 12, 25);

[PartitionKey(Prefix = "ORD")]
[Computed(nameof(Region), nameof(OrderNumber), Separator = "#")]
public string Pk { get; set; } = string.Empty;
```

**After:**

```csharp
var pk = Event.Keys.Pk(2024, 12, 25);

[PartitionKey]
[Computed("ORD#{Region}#{OrderNumber}")]
public string Pk { get; set; } = string.Empty;
```

**Reason:** `Keys.BuildPk`/`Keys.BuildSk` were removed in favor of `Keys.Pk(...)`/`Keys.Sk(...)`. A `Prefix` on a computed key is rejected with FDDB125; the prefix belongs in the `[Computed]` format. The prose that said `BuildPk` applies the prefix was rewritten.

---

### File: docs/SourceGeneratorGuide.md

**Before:**

```csharp
[GlobalSecondaryIndex("status-index", Name = "StatusIndex", IsPartitionKey = true)]
[GlobalSecondaryIndex("status-index", IsSortKey = true)]
```

**After:**

```csharp
[GsiPartitionKey("status-index", Name = "StatusIndex")]
[GsiSortKey("status-index")]
```

**Reason:** `[GlobalSecondaryIndex]` and `[LocalSecondaryIndex]` were removed. The "Custom Index Property Names" section now shows `Name` on `[GsiPartitionKey]`, `[GsiSortKey]` and `[LsiSortKey]`.

---

### File: docs/SourceGeneratorGuide.md, docs/DeveloperGuide.md, docs/advanced-topics/InternalArchitecture.md

**Before:**

```csharp
public partial class User : IDynamoDbEntity
{
    public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity) where TSelf : IDynamoDbEntity
    public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item) where TSelf : IDynamoDbEntity
}
```

**After:**

```csharp
// Abridged generated code: the generator adds ": IDynamoDbEntity" to your partial class
public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity, FluentDynamoDbOptions? options = null)
public static TSelf FromDynamoDb<TSelf>(IList<Dictionary<string, AttributeValue>> items, FluentDynamoDbOptions? options = null)
```

**Reason:** The listings show generated code, not code users write. They now say so, and the signatures match `IDynamoDbEntity` (`FluentDynamoDbOptions`, list of items). Users must not add `: IDynamoDbEntity` themselves.

---

### File: docs/core-features/LoggingConfiguration.md, docs/advanced-topics/TableGenerationCustomization.md

**Before:**

```csharp
await table.Get<Product>().WithKey("pk", "product-123").ExecuteAsync();
var item = await table.ReadOnlyEntities.Get().WithKey(ReadOnlyEntityFields.Id, "id123").ExecuteAsync();
var items = await table.ReadOnlyEntities.Query().Where($"{ReadOnlyEntityFields.Id} = :pk", new { pk = "id123" }).ExecuteAsync();
```

**After:**

```csharp
await table.Get<Product>().WithKey("pk", "product-123").GetItemAsync();
var item = await table.ReadOnlyEntities.Get("id123").GetItemAsync();
var items = await table.ReadOnlyEntities.Query(x => x.Id == "id123").ToListAsync();
```

**Reason:** `GetItemRequestBuilder` has `GetItemAsync()`, not `ExecuteAsync()`; queries end in `ToListAsync()`. The table generation page also names the accessor with `[GenerateEntityProperty(Name = "ReadOnlyEntities")]`, because the generated property is the class name plus `s` by default (`ReadOnlyEntitys`), and its entities now declare a partition key. The "Generated code" listing for the `ReadOnlyEntity` accessor now shows the real signatures (`Get(string pk, KeyInputMode mode = KeyInputMode.Default)`, `Query()` and the lambda `Query(...)` overload) instead of the removed parameterless `Get()`, and is marked as an abridged, signatures-only listing.

---

### File: .kiro/steering/documentation.md

**Before:**

```csharp
var users = await table.Users.Query()
    .Where($"{UserFields.PartitionKey} = {0} AND begins_with({UserFields.SortKey}, {1})", tenantId, "USER#")
    .WithFilter($"{UserFields.Status} = {0}", "active")
    .ExecuteAsync();
```

**After:**

```csharp
var orders = await table.Orders.Query()
    .Where("pk = {0} AND begins_with(sk, {1})", Order.Keys.Pk(customerId), "ORDER#2024")
    .WithFilter("category = {0}", "books")
    .ToListAsync();
```

**Reason:** The three API-style examples used `ExecuteAsync()` on a query builder (it ends in `ToListAsync()`), an interpolated string (`$"..."` evaluates `{0}` before the library sees it) and `Fields` classes that are not generated under those names. The nested changelog-entry example now sits in a four-backtick fence so its inner fences render correctly.

---

### File: .kiro/steering/entity-patterns.md

**Before:** One code block mixed the correct `Keys.Pk()` usage with the incorrect hand-written `CreatePk()`/`CreateSk()` methods.

**After:** The correct usage is its own compiled block, and the incorrect example is a separate `csharp skip` block.

**Reason:** The deliberately wrong example is exempt from compilation and from the banned-pattern check, while the correct usage is now verified.

---

### File: docs/core-features/BasicOperations.md, docs/core-features/QueryingData.md

**Before:**
```csharp
[GlobalSecondaryIndex("StatusIndex", IsPartitionKey = true)]
[DynamoDbAttribute("status")]
public string Status { get; set; } = string.Empty;

var orders = await table.Query<Order>()
    .UsingIndex(Order.Indexes.StatusIndex)
    .Where($"{Order.Fields.Status} = {{0}}", Order.Keys.StatusIndex.Pk("pending"))
    .ToListAsync();
```

**After:**
```csharp
[GsiPartitionKey("StatusIndex")]
[DynamoDbAttribute("status")]
public string Status { get; set; } = string.Empty;

var ordersTable = new OrdersTable(client, "orders");
var orders = await ordersTable.StatusIndex.Query<Order>(x => x.Status == "pending").ToListAsync();
```

**Reason:** `[GlobalSecondaryIndex]` was removed. Generated indexes are properties on the table class (`ordersTable.StatusIndex`), not `UsingIndex(Order.Indexes.X)`; `Order.Indexes` does not exist. The index property is a non-generic `DynamoDbIndex`, so the entity type is given to `Query<Order>(...)`. The BasicOperations "GSI Key Builders" section now shows a GSI key built with `[Computed("STATUS#{Status}")]` and `Order.Keys.StatusIndex.Pk("pending")`: GSI key builders are generated only for computed or prefixed GSI keys, not for a bare GSI key.

---

### File: docs/CodeExamples.md

**Before:**
```csharp
[Computed(nameof(TenantId), nameof(ResourceType))]
public string Pk { get; set; } = string.Empty;

[GlobalSecondaryIndex("ResourceTypeIndex", IsPartitionKey = true)]
[DynamoDbAttribute("resource_type_gsi")]
public string ResourceTypeGsi { get; set; } = string.Empty;
```

**After:**
```csharp
[Computed("TenantId", "ResourceType", Separator = "#")]
public string Pk { get; set; } = string.Empty;

[Extracted("Pk", 0)]
public string TenantId { get; set; } = string.Empty;

[GsiPartitionKey("ResourceTypeIndex")]
[DynamoDbAttribute("resource_type_gsi")]
public string ResourceTypeGsi { get; set; } = string.Empty;
```

**Reason:** The multi-tenant `TenantResource` entity now compiles. Source properties of a computed key are marked `[Extracted]`, and `[GlobalSecondaryIndex]` was replaced by `[GsiPartitionKey]`/`[GsiSortKey]`.

---

### File: docs/examples/ProjectionModelsExamples.md

**Before:**
```csharp
[GlobalSecondaryIndex("DateIndex")]
public string DateIndexPk { get; set; } = string.Empty;

var transactions = await _table.DateIndex.Query
    .Where("date BETWEEN {0:yyyy-MM-dd} AND {1:yyyy-MM-dd}", startDate, endDate)
    .ToListAsync<TransactionAnalytics>();
```

**After:**
```csharp
[GsiPartitionKey("DateIndex")]
[DynamoDbAttribute("date")]
public string Date { get; set; } = string.Empty;

var transactions = await _table.DateIndex
    .Query<Transaction>(x => x.Date == dayKey)
    .ToListAsync<Transaction, TransactionAnalytics>();
```

**Reason:** Example 17 (Analytics Dashboard). A GSI partition key only supports an equality condition, so the range query was replaced by one query per day. Projection results are read with `ToListAsync<TEntity, TProjection>()`.

### File: README.md, docs/README.md, docs/INDEX.md, docs/QUICK_REFERENCE.md, docs/CodeExamples.md, docs/DeveloperGuide.md, docs/advanced-topics/Discriminators.md, docs/advanced-topics/GlobalSecondaryIndexes.md, docs/advanced-topics/PerformanceOptimization.md

**Before:**
```markdown
[STS Integration](advanced-topics/STSIntegration.md#using-withclient-in-operations)
[Previous: STS Integration](STSIntegration.md) | [Next: Performance Optimization](PerformanceOptimization.md)
```

**After:**
```markdown
[Scoped Security](advanced-topics/ScopedSecurity.md#using-withclient-in-operations)
[Previous: Scoped Security](ScopedSecurity.md) | [Next: Performance Optimization](PerformanceOptimization.md)
```

**Reason:** `docs/advanced-topics/STSIntegration.md` was split into `ClientConfiguration.md` (table-level client, DynamoDB Local, timeouts, regions, proxies) and `ScopedSecurity.md` (per-request `WithClient()` and STS-scoped credentials). Links about custom clients, multi-region and timeouts now point to `ClientConfiguration.md`. Links about `WithClient()`, STS and multi-tenancy now point to `ScopedSecurity.md`. The previous/next navigation of `GlobalSecondaryIndexes.md` and `PerformanceOptimization.md` follows the page order of the two new documents.

---

### File: docs/INDEX.md, docs/QUICK_REFERENCE.md, docs/advanced-topics/SchemaVersioning.md, docs/getting-started/FirstEntity.md, docs/reference/Troubleshooting.md

**Before:**
```markdown
[Attribute Reference](reference/AttributeReference.md#sortkey-attribute)
[Querying Data](core-features/QueryingData.md#basic-queries)
[Error Handling](reference/ErrorHandling.md#throughput-exceptions)
```

**After:**
```markdown
[Attribute Reference](reference/AttributeReference.md#sortkey)
[Querying Data](core-features/QueryingData.md#basic-query-operations)
[Error Handling](reference/ErrorHandling.md#provisionedthroughputexceededexception)
```

**Reason:** About 55 anchors pointed at headings that were renamed. Each link now points at the current heading of the same topic (`AttributeReference.md`, `BasicOperations.md`, `QueryingData.md`, `ExpressionFormatting.md`, `FirstEntity.md`, `SingleEntityTables.md`, `MultiEntityTables.md`, `GlobalSecondaryIndexes.md`, `ErrorHandling.md`, `FormatSpecifiers.md`, `Troubleshooting.md`, `EntityDefinition.md`, `LinqExpressions.md`, `SchemaVersioning.md`, root `README.md`). Where a topic has no section of its own (the INDEX entries for `[GenerateAccessors]`, `[GenerateEntityProperty]` and `[Encrypted]`), the link points at the page that documents it: `TableGenerationCustomization.md` and `FieldLevelSecurity.md`.

---

### File: docs/reference/ApiReference.md, docs/core-features/datetime-kind-guide.md, docs/core-features/format-strings-guide.md, docs/core-features/encryption-guide.md

**Before:**
```markdown
[BatchOperations.md](../advanced-topics/BatchOperations.md)
[DynamoDbAttribute API Reference](../reference/dynamodb-attribute.md)
[Sensitive Attribute Guide](sensitive-attribute-guide.md)
```

**After:**
```markdown
[BatchOperations.md](../core-features/BatchOperations.md)
[DynamoDbAttribute API Reference](../reference/AttributeReference.md#dynamodbattribute)
[Sensitive Attribute Guide](../advanced-topics/FieldLevelSecurity.md#logging-redaction)
```

**Reason:** The linked pages never existed at those paths. `BatchOperations.md` and `Transactions.md` live in `docs/core-features/`. `[DynamoDbAttribute]` is documented in `AttributeReference.md`. `[Sensitive]` log redaction is documented in `FieldLevelSecurity.md`. The KMS package link now points at the package README (`Oproto.FluentDynamoDb.Encryption.Kms/README.md`).

---

### File: docs/core-features/ProjectionModels.md, docs/examples/ProjectionModelsExamples.md

**Before:**
```markdown
- [Manual Projection Configuration Examples](../../Oproto.FluentDynamoDb/Examples/ManualProjectionConfiguration.cs)
```

**After:** the entries are removed from "See Also".

**Reason:** `Oproto.FluentDynamoDb/Examples/` does not exist in the repository, so the three "See Also" links (`ManualProjectionConfiguration.cs`, `ProjectionPrecedenceRules.cs`, `PROJECTION_CONFIGURATION_README.md`) were dead.

---

### File: docs/templates/README.md

**Before:** the example document was opened with a three-backtick `markdown` fence and contained nested three-backtick `csharp` fences.

**After:** the example document is wrapped in a four-backtick `markdown` fence.

**Reason:** The nested fences closed the outer fence early, so the rest of the example (its `csharp` block and "See Also" links) rendered as live documentation and the template's relative links were checked as real links. The sample code inside the quoted example still shows pre-1.0 builder calls (`table.Put.WithItem(...)`); the example is a page-layout template and its code was not changed.

---

### API Correction: Getting Started and README Examples (batch 4)

**Category:** API Correction
**Summary:** The README, `docs/README.md` and every page under `docs/getting-started/` now compile against the current library and source generator. The main patterns are listed below.

---

### File: docs/getting-started/FirstEntity.md, docs/getting-started/QuickStart.md, docs/getting-started/Installation.md

**Before:**
```csharp
// Generated: UserMapper.g.cs
public static class UserMapper
{
    public static Dictionary<string, AttributeValue> ToAttributeMap(User entity) { ... }
    public static User FromAttributeMap(Dictionary<string, AttributeValue> attributes) { ... }
}

var attributeMap = UserMapper.ToAttributeMap(user);
var user = UserMapper.FromAttributeMap(attributeMap);
```

**After:**
```csharp
var attributeMap = User.ToDynamoDb(user);
var restored = User.FromDynamoDb<User>(attributeMap);
```

**Reason:** The generator does not create a `{Entity}Mapper` class. The mapping methods are static members of the entity itself (`IDynamoDbEntity.ToDynamoDb<TSelf>` and `IReadOnlyEntity.FromDynamoDb<TSelf>`). Troubleshooting text that told readers to look for `UserFields`, `UserKeys` or `UserMapper` now names `User.Fields`, `User.Keys` and `User.ToDynamoDb`. The top-level `{Entity}Fields` class is not emitted (`FieldsGenerator.GenerateFieldsClass` has no caller); use the nested `User.Fields`.

---

### File: docs/getting-started/FirstEntity.md

**Before:**
```csharp
[PartitionKey]
[Computed("PRODUCT#{ProductId}")]
[DynamoDbAttribute("pk")]
public string ProductId { get; set; } = string.Empty;

[PartitionKey]
[Extracted("Date", "yyyy-MM-dd")]
[DynamoDbAttribute("pk")]
public string DateKey { get; set; } = string.Empty;
```

**After:**
```csharp
[PartitionKey]
[DynamoDbAttribute("pk")]
[Computed("PRODUCT#{ProductId}")]
public string Pk { get; set; } = string.Empty;

[Extracted("Pk", 0)]
public string ProductId { get; set; } = string.Empty;

[PartitionKey]
[DynamoDbAttribute("pk")]
[Computed("{Date:yyyy-MM-dd}")]
public string Pk { get; set; } = string.Empty;

[Extracted("Pk", 0)]
public DateTime Date { get; set; }
```

**Reason:** A computed key property cannot be its own source property (DYNDB034). The computed value lives on the key property and the source properties are marked `[Extracted]` with the key property name and the segment index. `[Extracted]` does not take a format string. The generated builders are `Product.Keys.Pk("abc123")` and `Product.Keys.Sk(5)`, not `ProductKeys.Pk(...)`. The "Complete Example" now uses `[PartitionKey(Prefix = "USER")]` and a constant sort key (`public string Sk => "PROFILE";`) instead of a self-referencing `[Computed]`. The `[PartitionKey]` attribute was added to the first property-mapping example (DYNDB001).

---

### File: docs/getting-started/FirstEntity.md, docs/getting-started/QuickStart.md, docs/getting-started/SingleEntityTables.md, README.md

**Before:**
```csharp
await table.Put<User>().WithItem(user).PutAsync();

var response = await table.Get<User>()
    .WithKey(User.Fields.UserId, "user123")
    .GetItemAsync();
if (response.IsSuccess)
{
    Console.WriteLine(response.Item.Name);
}

var queryResponse = await table.Query<User>()
    .Where($"{User.Fields.UserId} = {{0}}", "user123")
    .ToListAsync();
foreach (var u in queryResponse.Items) { ... }

var products = await productsTable.Query<Product>()
    .UsingIndex("CategoryIndex")
    .Where($"{Product.Fields.Category} = {{0}}", "Electronics")
    .ToListAsync();
```

**After:**
```csharp
await table.Users.PutAsync(user);

var found = await table.Users.Get("user123").GetItemAsync();   // User? (null when missing)
if (found != null)
{
    Console.WriteLine(found.Name);
}

var users = await table.Users.Query(x => x.UserId == "user123").ToListAsync();   // List<User>
foreach (var u in users) { ... }

var products = await productsTable.CategoryIndex
    .Query<Product>(x => x.Category == "Electronics")
    .ToListAsync();
```

**Reason:** `GetItemAsync()` returns the entity (or `null`), not a response object with `IsSuccess`/`Item`. `ToListAsync()` returns `List<T>`, not an object with `Items`. The pages now show the lambda style first, then the format-string alternative, and query a GSI through the generated index property instead of `UsingIndex("...")`. The `Update` examples use `Set(x => new UserUpdateModel { ... })`. `QuickStart.md` uses the raw key value (`"user123"`) because its `User` has a bare `[PartitionKey]`, for which the generator emits no `Keys.Pk()`; `FirstEntity.md` and `SingleEntityTables.md` use `User.Keys.Pk(...)` because their `User` has `Prefix = "USER"`. `SingleEntityTables.md` also gave the GSI partition key and sort key of the blog and product examples distinct attribute names (two properties mapped to the same attribute `name`/`authorId`).

---

### File: README.md

**Before:**
```csharp
await table.Users.Query(x => x.TenantId == tenantId && x.CreatedAt.Between(startDate, endDate))
    .WithFilter(x => x.Status == "active" && x.Email.Contains("@company.com"))
    .ToListAsync();

var order = new Order { Pk = orderId, Sk = lineId };

var evt = await table.Events.GetAsync(2024, 12, 25);

[SortKey(Prefix = "ORDER")] public string Sk { get; set; }  // Order entity
[SortKey(Prefix = "LINE")]  public string Sk { get; set; }  // OrderLine entity
```

**After:**
```csharp
var startDate = DateTime.UtcNow.AddDays(-30);
var endDate = DateTime.UtcNow;

await table.Orders.Query(x => x.CustomerId == customerId && x.OrderId.StartsWith("2024"))
    .WithFilter(x => x.CreatedAt.Between(startDate, endDate) && x.Category.Contains("books"))
    .ToListAsync();

var newOrder = new Order { CustomerId = "12345", OrderId = "abc" };

var evt = await table.Events.GetAsync(2024, 12, 25, "keynote");

[DynamoDbTable("orders", IsDefault = true)]
public partial class Order { [SortKey(Prefix = "ORDER")] ... }
[DynamoDbTable("orders")]
public partial class OrderLine { [SortKey(Prefix = "LINE")] ... }
```

**Reason:** Key conditions may only use the partition and sort key, so the date range moved into a filter. `Order` has `CustomerId`/`OrderId` key properties, not `Pk`/`Sk`. A typed computed-key accessor takes the sort key as well when the entity has a sort key. The discriminator example declared two `Sk` properties in one class. The README transaction example used an `Accounts` accessor and `AccountUpdateModel` that no sample entity defines. The "Update with condition" example no longer sets a `ShippedAt` property that `Order` does not have.

---

### File: docs/README.md

**Before:**
```csharp
.Where($"{UserFields.Status} = {0} AND {UserFields.CreatedAt} > {1:o}", "active", DateTime.UtcNow.AddDays(-30))
```

**After:**
```csharp
var recentActive = await table.Users.Query(x => x.UserId == userId)
    .WithFilter($"{User.Fields.Status} = {{0}} AND {User.Fields.CreatedAt} > {{1:o}}", "active", DateTime.UtcNow.AddDays(-30))
    .ToListAsync();
```

**Reason:** In an interpolated string `{0}` is an interpolation hole, so placeholders must be written `{{0}}`. The field-name class is the nested `User.Fields` (see above). The example was also a bare method-call fragment.

---

### File: docs/getting-started/Installation.md

**Before:**
```csharp
[DynamoDbTable("test-table")]
public partial class TestItem { [PartitionKey] ... }
var table = new TestItemsTable(client, "test-table");
var key = TestItem.Keys.Pk("test123");
```

**After:**
```csharp
[DynamoDbTable("test-items")]
public partial class TestItem { [PartitionKey(Prefix = "TEST")] ... }
var table = new TestItemsTable(client, "test-items");
var key = TestItem.Keys.Pk("test123");
```

**Reason:** The generated table class is named after the table name, PascalCased per hyphen/underscore part, plus `Table`: `"test-table"` gives `TestTableTable`, `"test-items"` gives `TestItemsTable`. `Keys.Pk()` is generated only when the key has a prefix or `[Computed]`. The geospatial, blob storage and encryption examples now declare an entity so that the generated `LocationsTable`, `DocumentsTable` and `SecretsTable` exist. The logging adapter call is `loggerFactory.ToDynamoDbLogger<UsersTable>()`; `CreateLogger<T>().ToDynamoDbLogger()` on an `ILoggerFactory` does not compile.

---
### API Correction: Basic Operations and Entity Definition Examples (batch 5)
**Category:** API Correction
**Summary:** Examples in `docs/core-features/BasicOperations.md` and `docs/core-features/EntityDefinition.md` now compile against the current library and source generator, except the ones listed in the batch report as open library issues (#236 and the record-type and enum-format cases).
---
### File: docs/core-features/BasicOperations.md
**Before:**
```csharp
var response = await table.Users.Get("user123").GetItemAsync();
if (response.Item != null) { Console.WriteLine(response.Item.Name); }

var oldUser = UserMapper.FromAttributeMap(response.Attributes);

var response = await DynamoDbBatch.Get.Add(table.Get(userIds[0])).ExecuteAsync();
if (response.Responses.TryGetValue("users", out var items)) { ... UserMapper.FromAttributeMap(item) ... }

await table.Update
    .WithKey(UserFields.UserId, UserKeys.Pk("user123"))
    .Set($"SET {UserFields.FullName} = list_append({UserFields.FirstName}, {{0}})", " " + user.LastName)
    .UpdateAsync();

.Set(x => new UserUpdateModel { Tags = x.Tags.Add("premium", "verified") })   // Tags was documented as a set
catch (ValidationException ex) { ... }
```
**After:**
```csharp
var user = await table.Users.Get("user123").GetItemAsync();   // User? (null when missing)
if (user != null) { Console.WriteLine(user.Name); }

var oldUser = User.FromDynamoDb<User>(response.Attributes);

var response = await DynamoDbBatch.Get.Add(table.Get(userIds[0])).ExecuteAsync();
var found = response.GetItem<User>(0);        // by the position the request was added at
if (response.HasUnprocessedKeys) { ... }

await table.Users.Update("user123")
    .Set($"SET {User.Fields.Tags} = list_append({User.Fields.Tags}, {{0}})", new List<string> { "vip" })
    .UpdateAsync();

.Set(x => new UserUpdateModel { Categories = x.Categories.Add("premium", "verified") })   // set operations need a HashSet<T>
catch (AmazonDynamoDBException ex) when (ex.ErrorCode == "ValidationException") { ... }
```
**Reason:** `GetItemAsync()` returns the entity (or `null`), not a response object with `Item`. The generator adds `User.FromDynamoDb<User>(...)` to the entity; there is no `UserMapper` class. `BatchGetResponse` has no `Responses` dictionary; items are read with `GetItem<T>(index)` and `HasUnprocessedKeys`. `UserFields`/`UserKeys` are not generated; the nested `User.Fields`/`User.Keys` are. DynamoDB has no string concatenation in update expressions, so the example now appends to a list. `Add(...)`/`Delete(...)` with several elements exist for `HashSet<T>` properties only; list properties use `ListAppend`/`ListPrepend` (or `Append`/`Prepend` for one element). The AWS SDK has no `ValidationException` type in `Amazon.DynamoDBv2.Model`; the error code is checked on `AmazonDynamoDBException`. The page's examples now use properties that exist on its sample `User` (`Count`, `Categories`, `Tags`, `MiddleName`) instead of undeclared `Credits`, `ViewCount`, `OldTags`, `History`, `RecentActivity` and `CachedValue`. Fragments that began with `.Where(...)` or `.WithProjection(...)` are complete statements, and the retry helper and the service example are complete. The `Where("attribute_not_exists({0})", User.Fields.UserId)` call in the service example passed a field name as a value; it is now `Where(x => x.UserId.AttributeNotExists())`.
---
### File: docs/core-features/EntityDefinition.md
**Before:**
```csharp
// UserKeys.g.cs
public static class UserKeys { public static string Pk(string userId) { return userId; } }

var users = await table.Query
    .UsingIndex(UserIndexes.EmailIndex)
    .Where($"{UserFields.Email} = {{0}}", "john@example.com")
    .ToListAsync();

[DynamoDbTable("users")]
public partial class User { }
[DynamoDbTable("entities", EntityDiscriminator = "USER")]
public partial class User { }

[QueryableAttribute(SupportedOperations = new[] { DynamoDbOperation.Equals })]
[DynamoDbAttribute("price")]
public decimal Price { get; set; }

[Computed("InvoiceNumber", Format = "...")]   // plain property used as the source of a named placeholder
[Extracted(nameof(PartitionKey), 1, Separator = "#")]
public string ExtractedOrderId { get; set; }  // on a [Computed("ORDER#{0}")] key
public List<OrderItem> Items { get; set; }    // OrderItem without [DynamoDbEntity], Items without [DynamoDbMap]
```
**After:**
```csharp
// A key without Prefix or [Computed] has no generated Keys.Pk()/Keys.Sk(); pass the value directly:
await table.Users.GetAsync("user123");
// Prefixed and computed keys: User.Keys.Pk("user123") ("USER#user123"), nested in the entity.

var users = await table.EmailIndex
    .Query<User>(x => x.Email == "john@example.com")
    .ToListAsync();

[DynamoDbTable("users")]
public partial class User { [PartitionKey] [DynamoDbAttribute("pk")] public string UserId { get; set; } = string.Empty; }
[DynamoDbTable("entities", EntityDiscriminator = "USER")]
public partial class User { [PartitionKey] [DynamoDbAttribute("pk")] public string UserId { get; set; } = string.Empty; }

// [Queryable] has been removed. Key roles define the supported operations.

[Computed("INVOICE#{InvoiceNumber}#LINE#{LineNumber}")]   // placeholders name [Extracted] properties
[Extracted("Sk", 0)] public string InvoiceNumber { get; set; }
[Extracted(nameof(PartitionKey), 0)]                      // index = placeholder index
[DynamoDbMap]
[DynamoDbAttribute("items")]
public List<OrderItem> Items { get; set; }                // OrderItem is [DynamoDbEntity]
```
**Reason:** The generator emits nested `Keys`, `Fields` and a `DynamoDbIndex` property per index on the generated table class (`UsersTable.EmailIndex`); there are no `UserKeys`, `UserFields` or `UserIndexes` classes, and `Keys.Pk()` exists only for prefixed or computed keys. Every entity needs a `[PartitionKey]` (DYNDB001), so the stub entities now declare one. `[Queryable]` was removed (see CHANGELOG, v0.9 deprecation); the "Queryable Attributes" section is now "Query Capabilities" and the matching best practice was dropped. Named `[Computed]` placeholders resolve against mapped or `[Extracted]` properties (FDDB092), and the index of `[Extracted]` on a computed key is the placeholder index. A nested list of entities needs `[DynamoDbMap]` and a `[DynamoDbEntity]` element type. A constant sort key is a read-only property (`{ get; } = "METADATA"`), not `[Computed(Format = "METADATA")]`. Fragments that put attributes outside a class or declared two properties named `Sk` are now complete entities.
---
### File: docs/INDEX.md
**Before:** `[Entity Definition](core-features/EntityDefinition.md#queryable-attributes)`
**After:** `[Entity Definition - Query Capabilities](core-features/EntityDefinition.md#query-capabilities)`
**Reason:** The heading was renamed together with the removal of the `[Queryable]` section.

---

### API Correction: Querying Data and Key Input Mode Examples (batch 6)

**Category:** API Correction

**Summary:** Examples in `docs/core-features/QueryingData.md` and `docs/core-features/KeyInputMode.md` now compile against the current library and source generator.

---

### File: docs/core-features/QueryingData.md

**Before:**
```csharp
await table.Query
    .Where<User>(x => x.UserId == userId && x.SortKey.StartsWith("ORDER#"))
    .WithFilter<User>(x => x.Status == "ACTIVE" && x.Age >= 18)
    .ToListAsync();

var response = await table.Query
    .Where($"{OrderFields.CustomerId} = {{0}}", OrderKeys.Pk("customer123"))
    .ToListAsync();
foreach (var item in response.Items)
{
    var order = OrderMapper.FromAttributeMap(item);
}
```

**After:**
```csharp
var orders = await table.Orders
    .Query(x => x.CustomerId == customerId && x.OrderId.StartsWith("ORDER#"))
    .WithFilter(x => x.Status == "ACTIVE" && x.TotalAmount >= 100m)
    .ToListAsync();

var byFormat = await table.Orders
    .Query("pk = {0}", Order.Keys.Pk("customer123"))
    .ToListAsync();   // List<Order>, already mapped
```

**Reason:** `table.Query` is a generic method, not a property, so `table.Query.Where<T>(...)` does not compile. The query entry point is the entity accessor (`table.Orders.Query(...)`) or a single-entity table's `Query(...)`, which take the key condition directly and return a builder whose `ToListAsync()` returns mapped entities. `UserFields`, `OrderFields`, `UserKeys`, `OrderKeys` and `OrderMapper` are not generated types; use `Order.Keys.Pk(...)`/`Order.Keys.Sk(...)`, literal attribute names in format strings and the mapped list.

---

### File: docs/core-features/QueryingData.md

**Before:**
```csharp
.Where<Order>(x => x.CustomerId == customerId && x.OrderId > "ORDER#2024-01-01")
.Where($"... {OrderFields.OrderDate} > {{1:o}}", ...)
```

**After:**
```csharp
.Query(x => x.CustomerId == customerId && x.OrderId.CompareTo("ORDER#2024-01-01") > 0)
.Query("pk = {0} AND sk > {1}", Order.Keys.Pk("customer123"), Order.Keys.Sk("2024-01-01"))
```

**Reason:** C# has no `<`/`>` operators on strings, so range conditions in lambdas use `CompareTo(...)` (or `Between(...)`). In format strings the DynamoDB attribute names are written literally, and a reserved word such as `status` is aliased with `#status` plus `WithAttribute("#status", "status")`.

---

### File: docs/core-features/QueryingData.md

**Before:**
```csharp
var scannableTable = new ScannableDynamoDbTable(client, "users");
var response = await scannableTable.Scan.ToListAsync();
var lastKey = ...; // hand-written JSON page token (EncodePageToken/DecodePageToken)
.UsingIndex(OrderIndexes.StatusIndex)
.Where($"{OrderFields.Status} = {{0}}", "pending")
```

**After:**
```csharp
var logs = await logsTable.Scan().ToListAsync();           // entity marked [Scannable]
.Query(...).Paginate(new PaginationRequest(pageSize, pageToken ?? string.Empty))
query.Response?.GetEncodedPaginationToken()
table.Gsi1.Query<Product>(x => x.CategoryId == "electronics" && x.CategorySort.StartsWith("PRICE#"))
```

**Reason:** `ScannableDynamoDbTable` does not exist; Scan is generated for entities marked `[Scannable]`. The library already encodes and decodes pagination tokens (`Paginate`, `GetEncodedPaginationToken`), so the hand-written JSON helpers were removed. Index queries go through the generated index property (`table.StatusIndex`, `table.Gsi1`) with `Query<TEntity>(...)`; `UsingIndex(OrderIndexes.X)` and `OrderIndexes` do not exist. Projection expressions take DynamoDB attribute names (`"pk, sk, totalAmount"`), and the computed-key sample uses named placeholders (`[Computed("CUSTOMER#{CustomerId}")]`) with `[Extracted]` source properties.

---

### File: docs/core-features/KeyInputMode.md

**Before:**
```csharp
var table = new OrdersTable(client, "orders", options);
var order = await table.Orders.Get("12345").GetItemAsync();   // entity has a partition key and a sort key

var order = await table.Orders.Get("ORDER#12345").GetItemAsync();   // second `var order` in the same block
```
```csharp
public GetItemRequestBuilder<Order> Get(string pK, string sK, KeyInputMode mode = KeyInputMode.Default)
```

**After:**
```csharp
var fromRaw = await table.Orders.Get("12345", "001").GetItemAsync();
var prefixed = await table.Orders.Get("ORDER#12345", "LINE#001").GetItemAsync();
var item = await mixedTable.Get("123", "sort-value", KeyInputMode.Value).GetItemAsync();
```
The sample `Order` sort key prefix is now `LINE` throughout (it was `META` in the entity definition and `LINE` in the per-call section).

**Reason:** An entity with a partition key and a sort key needs both key values in `Get`, so every example passes both and the comments show both resulting key values. Examples that declared the same local twice use distinct names. The signature listing is marked as an abridged listing of generated code with the real parameter names (`pk`, `sk`). The page now compiles against a `key-input-mode` validation fixture holding the three sample entities (`Order`, `SimpleEntity`, `MixedEntity`).

---
### API Correction: Expression-Based Update Examples (batch 7)

**Category:** API Correction

**Summary:** Examples in `docs/core-features/ExpressionBasedUpdates.md` and `docs/core-features/MixingUpdateExpressionApproaches.md` now compile against the current library and source generator. Three prose claims that contradicted the library were corrected.

---

### File: docs/core-features/ExpressionBasedUpdates.md

**Before:**
```csharp
await table.Update()
    .WithKey(UserFields.UserId, UserKeys.Pk("user123"))
    .Set(x => new UserUpdateModel { LoginCount = x.LoginCount.Add(1) })
    .UpdateAsync();

await table.Update()
    .WithKey(UserFields.UserId, UserKeys.Pk("user123"))
    .Set($"SET {UserFields.Name} = {{0}}", "John Doe")
    .UpdateAsync();
```

**After:**
```csharp
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel { LoginCount = x.LoginCount.Add(1) })
    .UpdateAsync();

await usersTable.Update("user123")
    .Set("SET #name = {0}", "John Doe")
    .WithAttribute("#name", "name")
    .UpdateAsync();
```

**Reason:** `table.Update()` without a type argument does not exist, and `UserFields`/`UserKeys` are not generated as top-level classes. Updates go through the generated table or entity accessor (`usersTable.Update(key)`). The page now defines one full `User` entity up front, and every example builds on it (validation fixture `expression-updates`). Examples that show a nullable or formatted property declare their own complete entity, including the partition key. Property-only fragments such as `LoginCount = x.LoginCount.Add(1)` became complete statements.

---

### File: docs/core-features/ExpressionBasedUpdates.md (property-to-property arithmetic)

**Before:**
```csharp
TotalScore = x.BaseScore + x.BonusScore
```
"Supports property-to-property operations"

**After:**
```csharp
var baseScore = 80;
var bonusScore = 15;
TotalScore = baseScore + bonusScore
```
"Only property-and-value arithmetic (no operator between two properties)"

**Reason:** `UpdateExpressionProperty<T>` only defines `+` and `-` between a property and a value, so the two-property form fails with CS0019.

---

### File: docs/core-features/ExpressionBasedUpdates.md (field encryption)

**Before:**
> Implementation Deferred - Field-level encryption in expression-based updates is not yet implemented. Use string-based `Set()` for encrypted properties. A missing encryptor raises `EncryptionRequiredException`.

**After:**
> Properties marked `[Encrypted]` are encrypted when they are assigned in an expression-based update. `UpdateAsync()` encrypts the value with the table's `IFieldEncryptor`. Without a configured encryptor `UpdateAsync()` throws an `InvalidOperationException`.

**Reason:** `UpdateExpressionTranslator.CaptureValue` marks parameters of encrypted properties and `UpdateItemRequestBuilder.EncryptParametersAsync` encrypts them before the request is sent (covered by `UpdateItemRequestBuilderTests`). A missing encryptor is reported there as `InvalidOperationException`; the private `ApplyEncryption` helper that throws `EncryptionRequiredException` is not called. The "Planned Implementation" section and the "Encrypted Property Not Encrypted" troubleshooting entry were rewritten accordingly. The string-based workaround that used `UserFields.SocialSecurityNumber` was removed.

---

### File: docs/core-features/ExpressionBasedUpdates.md (error handling)

**Before:**
```csharp
.Set(x => new UserUpdateModel { UserId = "new-id" })        // expected InvalidUpdateOperationException
.Set(x => new UserUpdateModel { NonExistentProperty = "v" })  // expected UnmappedPropertyException
.Set(x => new UserUpdateModel { Name = x.Name.ToUpper() })    // expected UnsupportedExpressionException
```

**After:**
```csharp
// All three are compile errors: key properties and unmapped names are not generated on UserUpdateModel,
// and x.Name is an UpdateExpressionProperty<string>, not a string.
```

**Reason:** The generator leaves key properties and properties without `[DynamoDbAttribute]` out of the update model, so these mistakes never reach the translator. The section now separates compile errors, translation exceptions (`ExpressionTranslationException` and subclasses) and the `InvalidOperationException` for a missing encryptor. The invented exception messages were removed.

---

### File: docs/core-features/ExpressionBasedUpdates.md (mixing approaches)

**Before:**
```csharp
await table.Update()
    .WithKey(UserFields.UserId, UserKeys.Pk("user123"))
    .Set(x => new UserUpdateModel { Name = "John Doe" })   // expression-based
    .Set($"SET {UserFields.LegacyField} = {{0}}", "value") // string-based, same builder
    .UpdateAsync();

await table.Update()...
    .Set($"SET ... ", ...)
    .Set($"ADD {UserFields.LoginCount} {{0}}", 1)          // each Set() replaces the previous one
    .Set($"REMOVE {UserFields.TempData}")
    .UpdateAsync();
```

**After:**
```csharp
await usersTable.Update("user123")
    .Set("SET #name = {0}, #status = {1} ADD login_count {2} REMOVE temp_data", "John Doe", "active", 1)
    .WithAttribute("#name", "name")
    .WithAttribute("#status", "status")
    .UpdateAsync();

// Expression-based and string-based updates each use their own builder
await usersTable.Update("user123").Set(x => new UserUpdateModel { Name = "John Doe" }).UpdateAsync();
await usersTable.Update("user123").Set("SET legacy_field = {0}", "value").UpdateAsync();
```

**Reason:** `UpdateItemRequestBuilder.SetUpdateExpression` throws `InvalidOperationException` when string-based and expression-based `Set()` are mixed on one builder, and a second `Set()` of the same kind replaces the first. The migration and best-practice examples showed both patterns as working. "Test Update Expressions" used `Get().WithKey(...).UpdateAsync()` and an xunit method; it now builds the request with `ToUpdateItemRequest()` and inspects `UpdateExpression`. The "Debugging" snippet that constructed `UpdateExpressionTranslator` with a `ConsoleLogger` now configures `FluentDynamoDbOptions.WithLogger(new MicrosoftExtensionsLoggingAdapter(logger))`.

---

### File: docs/core-features/MixingUpdateExpressionApproaches.md

**Before:**
```csharp
builder
    .Set("SET #lastLogin = :lastLogin")
    .WithAttribute("#lastLogin", "last_login")
    .WithValue(":lastLogin", DateTime.UtcNow);
await table.Users.Update(userId)...
```

**After:**
```csharp
var builder = usersTable.Update(userId);

builder
    .Set("SET #updatedAt = :updatedAt")
    .WithAttribute("#updatedAt", "updated_at")
    .WithValue(":updatedAt", DateTime.UtcNow.ToString("o"));  // WithValue has no DateTime overload
await usersTable.Update(userId)...
```

**Reason:** `builder` was never declared, `WithValue` has no `DateTime` overload, and `table.Users` is not part of the single-entity table the page uses. Each example now declares `builder` from `usersTable.Update(userId)`, and the sample properties were changed to ones that exist on the page's `User` entity (`UpdatedAt`, `Description`).

---

### API Correction: LINQ Expression Examples (batch 8)

**Category:** API Correction

**Summary:** Examples in `docs/core-features/LinqExpressions.md` now compile against the current library and source generator. Prose that contradicted the library was corrected in five places.

---

### File: docs/core-features/LinqExpressions.md (entry point and generic arguments)

**Before:**
```csharp
await table.Query()
    .Where<User>(x => x.PartitionKey == userId && x.SortKey.StartsWith("ORDER#"))
    .WithFilter<User>(x => x.Status == "ACTIVE" && x.Age >= 18)
    .ExecuteAsync();

await table.Put(newUser)
    .WithCondition<User>(x => x.Id.AttributeNotExists())
    .PutAsync();

var users = await table.Query()
    .OnIndex("RegionIndex")
    .Where<User>(x => x.Region == region)
    .ExecuteAsync();
```

**After:**
```csharp
await table.Users.Query()
    .Where(x => x.PartitionKey == userId && x.SortKey.StartsWith("ORDER#"))
    .WithFilter(x => x.Status == "ACTIVE" && x.Age >= 18)
    .ToListAsync();

await table.Users.Put(newUser)
    .Where(x => x.PartitionKey.AttributeNotExists())
    .PutAsync();

var users = await table.RegionIndex.Query<User>(x => x.Region == region)
    .ToListAsync();
```

**Reason:** `table.Query()` without an entity accessor, `Where<T>()`, `WithFilter<T>()`, `WithCondition<T>()`, `OnIndex()` and `ExecuteAsync()` on a query builder do not exist. The expression type comes from the entity accessor (`table.Users`), `Where()` is the condition method on Put, Update and Delete builders, a GSI is queried through its generated property, and a query is executed with `ToListAsync()`. The page now defines its `User`, `Order` and `Product` entities once ("Example Entities") and every example builds on them (validation fixture `linq-expressions`). Order dates are string sort keys, so range examples use `CompareTo()`/`Between()` with ISO date strings, and filters on dates use the `CreatedDate` property.

---

### File: docs/core-features/LinqExpressions.md ("Local Function Evaluation")

**Before:**
```csharp
int GetMinScore() => DateTime.Now.Hour > 12 ? 100 : 50;

await table.Query()
    .Where<User>(x => x.PartitionKey == tenantId)
    .WithFilter<User>(x => x.Score > GetMinScore())
    .ExecuteAsync();
```

**After:**
```csharp
await table.Users.Query()
    .Where(x => x.PartitionKey == tenantId)
    .WithFilter(x => x.Score > QueryDefaults.GetMinScore())
    .ToListAsync();

public static class QueryDefaults
{
    public static int GetMinScore() => DateTime.Now.Hour > 12 ? 100 : 50;
}
```

**Reason:** C# does not allow a local function inside an expression tree (compiler error CS8110), and the translator does not handle delegate invocations. Methods that do not reference the entity parameter work when they are static methods or methods of a captured object (the library's `ExpressionTranslatorLocalFunctionTests` use exactly those). The section is now "Method Evaluation". The "AOT Safety Note" no longer claims that no dynamic code is used: captured values are evaluated by compiling a small value-only expression.

---

### File: docs/core-features/LinqExpressions.md (OR between entity conditions)

**Before:**
```text
OR between two entity conditions throws UnsupportedExpressionException
x => x.Status == "ACTIVE" || x.Status == "PENDING"
// Error: "OR operator between two entity property conditions is not supported in DynamoDB expressions."
```

**After:**
```text
OR between two entity conditions is supported in WithFilter() and rejected in key conditions (Where() on a query)
// Error (key condition only): "OR operator between two entity property conditions is not supported in
//         DynamoDB key expressions. Use separate queries or restructure your data model."
```

**Reason:** `ExpressionTranslator` throws only when the validation mode is key-only. The same page already shows `x.Type == "A" || x.Type == "B"` in a filter. A condition that uses an entity property (`x.Active || ...`) is not a local condition; it becomes a normal OR in the filter. `.kiro/steering/fluentdynamodb.md` carries the same incorrect rule and is not changed here.

---

### File: docs/core-features/LinqExpressions.md (exception messages)

**Before:**
```text
Property 'Status' is not a key attribute and cannot be used in Query().Where(). 
Use WithFilter() instead.

Method 'ToUpper' cannot be used on entity properties in DynamoDB expressions.
```

**After:**
```text
Property 'Status' is not a key attribute and cannot be used in Query().Where(). 
Use WithFilter() to filter on non-key attributes.

Method 'ToUpper' cannot reference the entity parameter or its properties. 
DynamoDB expressions cannot execute C# methods with entity data. ...
```

**Reason:** The messages quoted in the Troubleshooting section now match `InvalidKeyExpressionException`, `UnmappedPropertyException` and `ExpressionTranslator.VisitMethodCall`.

---

### File: docs/core-features/LinqExpressions.md ("Manual Encryption in Queries")

**Before:**
```text
(no note: the section presented table.Encrypt() and table.EncryptValue() as available)
```

**After:**
```text
> **Note:** `table.Encrypt()` and `table.EncryptValue()` were members of `DynamoDbTableBase`, which was removed in v1.0. The current library has no equivalent on the generated table classes, so the examples in this section do not compile today. ...
```

**Reason:** A search of the library source finds no `Encrypt`/`EncryptValue` method on any table class, and `EncryptionContext.Current` was replaced by `DynamoDbOperationContext.EncryptionContextId`/`WithEncryptionContext()`. The examples themselves are unchanged and stay on the validation allowlist until the intended replacement is decided.

---

### API Correction: Batch and Transaction Examples (batch 9)

**Category:** API Correction

**Summary:** Examples in `docs/core-features/BatchOperations.md` and `docs/core-features/Transactions.md` now compile against the current library and source generator. Both pages declare their entities once ("Example Entities") and use one table per entity (`UsersTable`, `OrdersTable`, `AccountsTable`, ...).

---

### File: docs/core-features/BatchOperations.md, docs/core-features/Transactions.md (limit errors)

**Before:**
```csharp
catch (ValidationException ex)
{
    // "Batch contains 26 operations, but DynamoDB supports a maximum of 25 operations per batch write. Consider chunking your operations."
}
```

**After:**
```csharp
catch (InvalidOperationException ex)
{
    // "Batch contains 26 operations, but DynamoDB supports a maximum of 25 operations per batch. Consider splitting your operations into multiple batches or using chunking logic."
}
```

**Reason:** `BatchGetBuilder`, `BatchWriteBuilder`, `TransactionWriteBuilder` and `TransactionGetBuilder` throw `InvalidOperationException` when `ExecuteAsync()` finds more operations than DynamoDB allows. `ValidationException` is not a type in the AWS SDK for DynamoDB (the service reports it as `AmazonDynamoDBException` with `ErrorCode == "ValidationException"`). The quoted messages now match the library. In `Transactions.md` the "Missing client" example (`ExecuteAsync(null)` after adding a builder) was replaced by a description, because a builder added to the transaction supplies the client and nothing is thrown.

---

### File: docs/core-features/BatchOperations.md ("Retry Logic with Exponential Backoff")

**Before:**
```csharp
public async Task<BatchGetResponse> BatchGetWithRetry(BatchGetBuilder builder, int maxRetries = 3)
{
    // ...
    response = new BatchGetResponse(retryResponse, tableOrder);
}
```

**After:**
```csharp
async Task<Dictionary<string, List<Dictionary<string, AttributeValue>>>> RetryUnprocessedKeys(
    IAmazonDynamoDB dynamoDb, BatchGetResponse response, int maxRetries = 3)
{
    // resend response.UnprocessedKeys with dynamoDb.BatchGetItemAsync(new BatchGetItemRequest { RequestItems = ... })
}
```

**Reason:** The `BatchGetResponse` constructor is internal and takes the requested keys, so it cannot be called from user code. The retry now works on the SDK response and returns the raw items.

---

### File: docs/core-features/BatchOperations.md, docs/core-features/Transactions.md (chunking helpers, entry points)

**Before:**
```csharp
public async Task BatchWriteInChunks<T>(List<T> items, Func<T, PutItemRequestBuilder<T>> putBuilder, int chunkSize = 25)
// ...
.Add(orderTable.Get(orderId))
.Add(orderTable.Update(pk, sk).Set(x => new { Status = "confirmed" }))
.Set(x => new UpdateModel { Balance = x.Balance - amount })
```

**After:**
```csharp
async Task BatchWriteInChunks<T>(List<T> items, Func<T, PutItemRequestBuilder<T>> putBuilder, int chunkSize = 25)
    where T : class, IDynamoDbEntity
// ...
.Add(orderTable.Get(customerId, orderId))
.Add(orderTable.Update(customerId, orderId).Set(x => new OrderUpdateModel { Status = "confirmed" }))
.Set(x => new AccountUpdateModel { Balance = x.Balance - amount })
```

**Reason:** `PutItemRequestBuilder<T>` requires `T : class, IDynamoDbEntity`. The `Order` entity has a partition and a sort key, so `Get`/`Update`/`Delete` take both values. Lambda `Set()` needs the generated `{Entity}UpdateModel` type, and an anonymous type or an undeclared `UpdateModel` does not compile. Best practice 3 in `BatchOperations.md` now chunks with `Enumerable.Chunk(25)`.

---

### File: docs/core-features/Transactions.md (string-based `Set()` and conditions)

**Before:**
```csharp
.Add(userTable.Update(userId).Set("name = {0}, updatedAt = {1:o}", "Jane Doe", DateTime.UtcNow))
.Add(userTable.Put(user).Where("attribute_not_exists(userId)"))
```

**After:**
```csharp
.Add(userTable.Update(userId)
    .Set("SET #name = {0}, updatedAt = {1:o}", "Jane Doe", DateTime.UtcNow)
    .WithAttribute("#name", "name"))
.Add(userTable.Put(user).Where(x => x.UserId.AttributeNotExists()))
```

**Reason:** A string-based update expression must start with the `SET`/`ADD`/`REMOVE`/`DELETE` clause keyword, and `name` is a DynamoDB reserved word, so it needs an attribute-name alias. `userId` is the C# property name; the stored attribute is `pk`, so conditions are written with the lambda form (or the real attribute name). The `Update<T>().WithKey(...)` alternative in "Use Source-Generated Methods" now uses the string-based `Set()`, because the lambda `Set()` is only available on the builders returned by the generated `Update(...)` methods.

---

### File: docs/core-features/Transactions.md ("Encryption Support", "Return Item Collection Metrics")

**Before:**
```csharp
// "Field encryption is required for property 'SocialSecurityNumber' but no IFieldEncryptor is configured."
catch (FieldEncryptionException ex) { }
Console.WriteLine($"Size: {metric.Value.ItemCollectionKey}");
```

**After:**
```csharp
// "Transaction execution failed: Field encryption is required for properties [SocialSecurityNumber] (DynamoDB attributes: [ssn]) but no IFieldEncryptor is configured. ..."
catch (Oproto.FluentDynamoDb.Mapping.FieldEncryptionException ex) { }
foreach (var collection in metric.Value)
{
    Console.WriteLine($"Size estimate (GB): {string.Join(" - ", collection.SizeEstimateRangeGB)}");
}
```

**Reason:** The quoted messages now match `UpdateItemRequestBuilder` and `TransactionWriteBuilder`. `FieldEncryptionException` exists in two namespaces (`Oproto.FluentDynamoDb.Mapping`, thrown by the transaction builder, and the KMS package), so the example qualifies it. `ItemCollectionMetrics` values are lists of SDK `ItemCollectionMetrics` objects, which have no `ItemCollectionKey` on the list. In `BatchOperations.md` the "Encryption Support" text now says the put builder serializes the entity with the table's `IFieldEncryptor` and quotes the generated mapper's message.

---
### API Correction: Quick Reference Examples (batch 10, part 1)
**Category:** API Correction
**Summary:** `docs/QUICK_REFERENCE.md` was written against the pre-1.0 builder API. Its examples now compile against the current library and source generator. The page states which sample entities it uses (`User` and `Product` on single-entity tables, `Order`/`OrderLine` on a multi-entity table, `Invoice`/`InvoiceLine` for composite entities) and uses them throughout.
---
### File: docs/QUICK_REFERENCE.md (operations on generated tables)
**Before:**
```csharp
await table.Put().WithItem(entity).PutAsync();
var entity = await table.Get().WithKey(EntityFields.Id, EntityKeys.Pk("id123")).GetItemAsync();
await table.Update().WithKey(EntityFields.Id, EntityKeys.Pk("id123")).Set(x => new EntityUpdateModel { ... }).UpdateAsync();
var items = await table.Query().Where<Entity>(x => x.PartitionKey == pk).ToListAsync();
var items = await table.Query().UsingIndex(EntityIndexes.IndexName).Where($"{EntityFields.GsiPartitionKey} = {{0}}", "value").ToListAsync();
```
**After:**
```csharp
await usersTable.Put(user).PutAsync();
var found = await usersTable.Get(userId).GetItemAsync();
await usersTable.Update(userId).Set(x => new UserUpdateModel { ... }).UpdateAsync();
var items = await productsTable.Query(x => x.ProductId == pk).ToListAsync();
var items = await productsTable.CategoryIndex.Query<Product>(x => x.Category == "electronics").ToListAsync();
```
**Reason:** `Put()`, `Get()`, `Update()`, `Delete()` and `Query()` without a key or entity do not exist on generated tables (or need a type argument), `Where<TEntity>()` does not exist on `QueryRequestBuilder<TEntity>` (use `Where(x => ...)`), `UsingIndex` was replaced by the generated index property, and the top-level `{Entity}Fields`, `{Entity}Keys` and `{Entity}Indexes` classes are never generated (`Entity.Keys` and `Entity.Fields` are nested). `DynamoDbTableBase` was removed in v1.0, so the "manual table class" setup option is gone. Format-string examples use plain attribute names instead of `$"{EntityFields.X} = {{0}}"`, and reserved words (`status`, `name`) are aliased with `#` and `WithAttribute`.
---
### File: docs/QUICK_REFERENCE.md (update, batch, transaction and error-handling examples)
**Before:**
```csharp
TotalScore = x.BaseScore + x.BonusScore,  // Property-to-property
.Add(table.ConditionCheck().WithKey(EntityFields.Id, EntityKeys.Pk("id789")).Where($"{EntityFields.Balance} >= {{0}}", 100))
.Add(table.Entities.Get("id1"))
var entity = await table.Get().WithClient(scopedClient).WithKey(...).GetItemAsync();
```
**After:**
```csharp
Score = x.Score + 10,
.Add(usersTable.ConditionCheck("user789").Where(x => x.Balance >= 100))
.Add(usersTable.Get("user1"))
var found = await usersTable.Get(userId).WithClient(scopedClient).GetItemAsync();
```
**Reason:** Property-to-property arithmetic in an update expression does not compile (only `property op value` operators exist). Batch and transaction builders take the builders of the generated table (`usersTable.Get(...)`, `usersTable.Put(...)`); `table.Entities` is not a generated accessor. `WithClient` is a method of the generated builders (it takes the key through `Get(key)`).
---
### File: docs/QUICK_REFERENCE.md (entity definition, composite entities and blob storage)
**Before:**
```csharp
[Computed(nameof(UserId), Format = "USER#{0}")]       // on a property that also holds the value
[Extracted(nameof(PartitionKey), 1, Separator = "#")]
[RelatedEntity("PREFERENCES")] public CustomerPreferences? Preferences { get; set; }
[BlobReference(BlobProvider.S3, BucketName = "my-bucket")] public byte[] Data { get; set; }
var item = await Entity.ToDynamoDbAsync(entity, blobProvider);
```
**After:**
```csharp
[Computed("USER#{UserId}")] public string Pk { get; set; }   // plus [Extracted("Pk", 0)] public string UserId
[BlobStorage] public BlobData<byte[]> Data { get; set; }
new FluentDynamoDbOptions().WithBlobStorage(new S3BlobProvider(s3Client, "my-bucket"))
await attachmentsTable.Put(attachment).PutAsync();
```
**Reason:** A `[Computed]` property cannot name itself as a source (DYNDB034); the source properties are `[Extracted]` properties and placeholders are `{PropertyName}`. `[BlobReference]` is deprecated (DYNDB104) in favour of `[BlobStorage]` with `BlobData<T>` and a provider registered on `FluentDynamoDbOptions`. Discriminator examples declare a partition key (DYNDB001), the three discriminator forms are separate entities, and the nested-map and TTL examples are complete entities. The single-valued `[RelatedEntity]` property (`CustomerPreferences? Preferences`) was removed from the Related Entities example because the generator currently reports DYNDB009 for it (recorded as a library candidate, not a documentation claim).
---
### API Correction: Troubleshooting, Error Handling and API Reference Examples (batch 10, part 2)
**Category:** API Correction
**Summary:** The examples in `docs/reference/Troubleshooting.md`, `docs/reference/ErrorHandling.md` and `docs/reference/ApiReference.md` now compile against the current library. Deliberately wrong examples that cannot compile (a non-`partial` entity, an assignment inside a lambda) are flagged `skip` in their own block, so the corrected code next to them is still compiled.
---
### File: docs/reference/Troubleshooting.md (diagnostic codes and generated files)
**Before:**
```text
error DYNAMO001: Entity class 'User' must be marked as partial to allow source generation
error DYNAMO002: Entity 'User' must have exactly one property marked with [PartitionKey]
error DYNAMO003: Entity 'User' has multiple properties marked with [PartitionKey]. Only one is allowed.
error CS0103: The name 'UserFields' does not exist in the current context
- `User.Fields.g.cs`, `User.Keys.g.cs`, `User.Mapper.g.cs`
```
**After:**
```text
error DYNDB010: Entity class 'User' must be declared as 'partial' to support source generation
error DYNDB001: Entity 'User' must have exactly one property marked with [PartitionKey]
error DYNDB002: Entity 'User' has multiple properties marked with [PartitionKey]. Only one is allowed.
error CS0117: 'User' does not contain a definition for 'Keys'
- `User.g.cs`, `UserUpdateModel.g.cs`, `UserUpdateExpressions.g.cs`, `UsersTable.g.cs`
```
**Reason:** The generator reports DYNDB001, DYNDB002 and DYNDB010 (DiagnosticDescriptors.cs); there are no DYNAMO00x codes. Generated file names come from the `AddSource` calls in `DynamoDbSourceGenerator.cs`; `Fields` and `Keys` are nested classes of the entity, so a missing generator shows up as CS0117 on `User.Keys`, not as a missing `UserFields` type.
---
### File: docs/reference/Troubleshooting.md, docs/reference/ErrorHandling.md (builder calls)
**Before:**
```csharp
await table.Query.Where<User>(x => x.PartitionKey == userId).WithFilter<User>(x => x.Status == "active").ToListAsync<User>();
await table.Put().WithItem(user).WithCondition($"attribute_not_exists({UserFields.UserId})").PutAsync();
var response = await table.Get().WithKey(UserFields.UserId, UserKeys.Pk("user123")).GetItemAsync<User>();
.WithAttributeName("#status", UserFields.Status)
.WithReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL)
```
**After:**
```csharp
await table.Users.Query().Where(x => x.PartitionKey == userId).WithFilter(x => x.Status == "active").ToListAsync();
await usersTable.Put(user).Where(x => x.UserId.AttributeNotExists()).PutAsync();
var found = await usersTable.Get("user123").GetItemAsync();
.WithAttribute("#status", "status")
.ReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL)  // read the value from ToDynamoDbResponseAsync()
```
**Reason:** `table.Query` is a generic method, `Where<TEntity>()`/`WithFilter<TEntity>()` do not exist, `WithCondition()` and `WithItem()` do not exist on the builders (conditions use `Where()`), `GetItemAsync()` returns the entity (not a response with `.Item`), and `UserFields`/`UserKeys` are never generated at top level. `WithAttributeName` is `WithAttribute`, and the consumed capacity of a put is read from `ToDynamoDbResponseAsync()`.
---
### File: docs/reference/ErrorHandling.md (exception types)
**Before:**
```csharp
catch (ValidationException ex)
catch (ValidationException ex) when (ex.Message.Contains("Item size"))
```
**After:**
```csharp
catch (AmazonDynamoDBException ex) when (ex.ErrorCode == "ValidationException")
```
**Reason:** The AWS SDK for .NET has no `ValidationException` type for DynamoDB; the service returns it as an `AmazonDynamoDBException` whose `ErrorCode` is `ValidationException`. The FluentResults example now uses the library's `PutAsyncResult()`/`UpdateAsyncResult()` instead of hand-written `try`/`catch` wrappers and a `Bind` chain; `DynamoDbTableBase` (removed in v1.0) in the repository examples is the generated `UsersTable`.
---
### File: docs/reference/ApiReference.md (generated accessor methods)
**Before:**
```text
When you define an entity with `[DynamoDbEntity]` ... public class MyTable : DynamoDbTableBase
| `table.Entity.Get()` | ... | `table.Entity.Update()` | ... | `table.Entity.Delete()` | ... | `table.Entity.QueryAsync(pk)` |
var user = await table.Users.Get().WithKey(x => x.TenantId, tenantId).WithKey(x => x.UserId, userId).GetItemAsync();
```
**After:**
```text
When you define an entity with `[DynamoDbTable]` ... public partial class MyTable : IDynamoDbTable
| `table.Entity.Get(pk)` | `table.Entity.Update(pk)` | `table.Entity.Delete(pk)` | `table.Entity.ConditionCheck(pk)` |
var order = await table.Orders.Get(Order.Keys.Pk(customerId), Order.Keys.Sk(orderId)).UsingConsistentRead().GetItemAsync();
```
**Reason:** The accessor generator (`TableGenerator.GenerateAccessorOperationMethods`) emits `Get`, `Update`, `Delete` and `ConditionCheck` only with key arguments, `Put()` and `Put(entity)`, three `Query` overloads and `Scan` for `[Scannable]` entities. There is no `QueryAsync(pk)` accessor method. `[DynamoDbEntity]` is for nested map types; table entities use `[DynamoDbTable]`.
---
### API Correction: Maps and Lists and FluentResults Examples (batch 11)

**Category:** API Correction
**Summary:** `docs/core-features/MapsAndLists.md` and `docs/core-features/FluentResults.md` examples now compile against the current library and source generator (65 of 67 failing examples fixed). Two examples in MapsAndLists.md (nested list operations, nested counter) stay on the validation allowlist because the generated update expression types do not expose nested members.

---

### File: docs/core-features/MapsAndLists.md ("Set Operations", "Troubleshooting", "Common Patterns")

**Before:**
```csharp
await table.Products.Update(productId)
    .Add(x => x.Categories, "electronics")
    .UpdateAsync();

await table.Products.Update(productId)
    .Delete(x => x.Categories, new[] { "clearance", "discontinued" })
    .UpdateAsync();
```

**After:**
```csharp
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel { Categories = x.Categories.Add("electronics") })
    .UpdateAsync();

await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel { Categories = x.Categories.Delete("clearance", "discontinued") })
    .UpdateAsync();
```

**Reason:** The update builders have no `Add(x => x.Set, value)` or `Delete(x => x.Set, value)` methods (CS1929). Set `ADD`/`DELETE` operations are the `Add<T>(params T[])` and `Delete<T>(params T[])` extension methods on `UpdateExpressionProperty<HashSet<T>>`, used inside a `Set(x => new XUpdateModel { ... })` lambda, as in ExpressionBasedUpdates.md. The Set Operations Reference table was updated to match.

---

### File: docs/core-features/MapsAndLists.md (entity definitions and usage examples)

**Before:**
```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    // ...
}

var customers = await table.Customers
    .Query(x => x.TenantId == tenantId)
    .WithFilter(x => x.ShippingAddress.City == "Seattle")
    .ToListAsync();

await table.Orders.Update(orderId)
    .Set(x => new OrderUpdateModel { Status = "confirmed" })
    .UpdateAsync();

// Product.LineItems without [DynamoDbMap]
[DynamoDbAttribute("lineItems")]
public List<LineItem> LineItems { get; set; } = new();
```

**After:**
```csharp
[DynamoDbTable("Orders")]
[Scannable]  // Scan() is only generated for entities marked [Scannable]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;
    // ...
}

var customers = await table.Customers
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.ShippingAddress.City == "Seattle")
    .ToListAsync();

await table.Orders.Update(customerId, orderId)
    .Set(x => new OrderUpdateModel { Status = "confirmed" })
    .UpdateAsync();

// Product.LineItems with [DynamoDbMap]
[DynamoDbMap]
[DynamoDbAttribute("lineItems")]
public List<LineItem> LineItems { get; set; } = new();
```

**Reason:** The examples queried non-key properties (`TenantId`, `Category`) as key conditions and called `Update(orderId)` on an entity that has a sort key. The entities now declare the key properties and the extra properties (`Status`, `Version`, `Stats`) the examples use, and the page gains an "Entities Used in the Query Examples" block for `Item` and `Setting`. A `List<NestedEntity>` property without `[DynamoDbMap]` fails inside the generated code (CS1503).

---

### File: docs/core-features/MapsAndLists.md ("Dynamic Index Support", "Entity Parameter Restriction", "Troubleshooting")

**Before:**
```csharp
int index = GetIndexToUpdate();
.WithFilter(x => x.Tags[x.PrimaryIndex] == "featured")   // ❌ and ✅ examples mixed in one block, unbound fragments
.Set(x => x.Tags.SetAt(index, "updated"))                  // fragment without the Update(...) call
```

**After:**
```csharp
// Helpers are declared in the example; the method-call index uses a static method, because an
// expression tree cannot call a local function (CS8110).
static class IndexHelper { public static int GetTargetIndex() => 1; }

await table.Products.Update(productId)
    .Set(x => x.Tags.SetAt(IndexHelper.GetTargetIndex(), "updated"))
    .UpdateAsync();
```
The ❌ examples are separate `csharp skip` blocks. Each ✅ example is a complete statement.

**Reason:** Fragments such as `.Set(...)` on a line of their own do not parse. A method-call list index must be a real method, not a local function.

---

### File: docs/core-features/MapsAndLists.md ("Nested List Operations", "Pattern: Atomic Counter in Nested Object")

**Before:**
```text
(no note: the sections presented x.Metadata.Keywords.Append(...) and x.Stats.ViewCount + 1 as working)
```

**After:**
```text
> ⚠️ Does not compile with the current generated types. The generated ProductUpdateExpressions.Metadata property is an UpdateExpressionProperty<Metadata>, which exposes no Keywords member ...
(workaround block: assign the complete nested list through MetadataUpdateModel)
```

**Reason:** `UpdateExpressionsGenerator` emits `UpdateExpressionProperty<{propertyType}>` for every property, so nested members of a map are not reachable in a `Set` lambda (CS1061), although `UpdateExpressionPropertyExtensions` and `UpdateExpressionTranslator` document `x.Metadata.Keywords.Append(...)`. The two blocks stay on the validation allowlist as a library candidate.

---

### File: docs/core-features/FluentResults.md

**Before:**
```csharp
// Query Operations
var result = await table.Users.Query()
    .Where(x => x.TenantId == tenantId && x.CreatedAt > startDate)
    .ToListAsyncResult();

// Batch Get
var users = response.Responses["Users"];

// Transaction Get
var userItem = response.Responses[0].Item;

// Transaction Write
.Add(table.Audit.ConditionCheck(auditId)

// Geospatial
.Take(pagination.PageSize ?? 100));
var result = await table.gsi1.SpatialQueryAsyncResult<Store>(...);
```

**After:**
```csharp
// Query Operations (tenant GSI)
var queryResult = await table.TenantIndex.Query<User>()
    .Where(x => x.TenantId == tenantId && x.CreatedAt > startDate)
    .ToListAsyncResult();

// Batch Get
var users = response.GetItems<User>(0, 1, 2);

// Transaction Get
var userItem = response.GetItem<User>(0);

// Transaction Write
.Add(table.Audits.ConditionCheck(auditId)

// Geospatial
.Take(pagination.PageSize));
var indexResult = await table.LocationIndex.SpatialQueryAsyncResult<Store>(...);
```

**Reason:** `BatchGetResponse` and `TransactionGetResponse` have `GetItem<T>(int)`/`GetItems<T>(params int[])`, not a `Responses` property (CS1061). `IPaginationRequest.PageSize` is a non-nullable `int` (CS0019). Index properties are PascalCase (`TenantIndex`, not `gsi1`), and the accessor for an entity named `Audit` is `Audits`. A query on a non-key property such as `TenantId` needs a GSI. Repeated `var result` declarations in one block (CS0128) were renamed (`consistentResult`, `projectionResult`, `conditionalResult`, ...).

---

### File: docs/core-features/FluentResults.md ("UseFluentResults Attribute", "Migration Guide", "Best Practices")

**Before:**
```csharp
[DynamoDbTable("Users")]
[UseFluentResults]
public partial class User { ... }

[DynamoDbTable("Users")]
[UseFluentResults(HideGeneratedAsyncMethods = false)]
public partial class User { ... }
```

**After:**
```csharp
[DynamoDbTable("Users")]
[UseFluentResults]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    // ... other properties
}
```
Each variant is its own block with a partition key, so it is a valid entity. The logging examples start with `using Microsoft.Extensions.Logging;` (`LogError` and `LogWarning` are extension methods in that namespace).

**Reason:** `{ ... }` is not valid C#, and two declarations of `User` in one block collide. The `Microsoft.Extensions.Logging` extension methods need their namespace imported.

---
## [2026-09-21]

### New Feature Documentation: Bare `[RelatedEntity]` Inference

**Category:** New Feature Documentation

**Summary:** The `[RelatedEntity]` attribute now supports a parameterless form that infers the sort key matching pattern from the child entity's `DerivedDiscriminatorPattern` metadata. The child entity type is automatically extracted from the property's generic type argument (`List<T>` → `T`). Three new compile-time diagnostics (FDDB130, FDDB131, FDDB132) provide actionable errors when inference fails. Existing explicit `[RelatedEntity("pattern")]` usage is fully backward compatible and unaffected.

---

### File: docs/advanced-topics/CompositeEntities.md

**Change:** Added "Bare RelatedEntity (Recommended)" subsection presenting the parameterless `[RelatedEntity]` as the recommended approach for composite entity relationships. Added "Fallback: Explicit Pattern" subsection with the existing explicit pattern example. Added comparison table listing three tiers (bare, explicit pattern, named placeholder) with description and when-to-use guidance.

**Before:**
```csharp
// Only explicit pattern syntax documented
[RelatedEntity("{InvoiceNumber}#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();
```

**After:**
```csharp
// Bare RelatedEntity (recommended) — pattern inferred from child entity
[RelatedEntity]
public List<InvoiceLine> Lines { get; set; } = new();

// Explicit pattern (fallback) — still supported
[RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();
```

**Reason:** New bare `[RelatedEntity]` inference feature eliminates manual pattern duplication by deriving the sort key matching pattern from the child entity's key definition. Documentation added to show the recommended bare syntax alongside the existing explicit pattern as a fallback.

---

### File: docs/reference/AttributeReference.md

**Change:** Updated the `[RelatedEntity]` section to document the parameterless constructor `RelatedEntityAttribute()`, the nullable `SortKeyPattern` property (type `string?`, default `null`), inference behavior (child entity type from property generic type argument, sort key pattern from child entity's `DerivedDiscriminatorPattern`), and compile-time diagnostic codes FDDB130, FDDB131, FDDB132 with their trigger conditions.

**Before:**
```csharp
// Only explicit constructor documented
[RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();
```

**After:**
```csharp
// Parameterless constructor (recommended) — pattern inferred automatically
[RelatedEntity]
public List<InvoiceLine> Lines { get; set; } = new();

// Explicit pattern constructor (still supported)
[RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();

// Diagnostics: FDDB130 (unresolved entity type), FDDB131 (trivial sort key),
// FDDB132 (table mismatch)
```

**Reason:** Reference documentation updated to reflect the full bare `[RelatedEntity]` API surface including parameterless constructor, nullable `SortKeyPattern`, inference behavior, and new compile-time diagnostics.

---

### File: .kiro/steering/fluentdynamodb.md

**Change:** Updated "Composite Entity Definition" section to show bare `[RelatedEntity]` syntax first with a comment indicating it is recommended, retained the existing explicit-pattern example as fallback. Updated the `RelatedEntity Attribute` properties table to mark `Pattern (positional)` as optional with default `null` (inferred from child entity metadata).

**Before:**
```csharp
// Only explicit pattern shown
[RelatedEntity("{InvoiceNumber}#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();
```

**After:**
```csharp
// Bare inference (recommended) — pattern inferred from child entity's DerivedDiscriminatorPattern
[RelatedEntity]
public List<InvoiceLine> Lines { get; set; } = new();

// Explicit pattern (fallback — still supported)
[RelatedEntity("{InvoiceNumber}#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();
```

**Reason:** Steering file updated so AI assistants in consuming projects see the recommended bare `[RelatedEntity]` syntax first. The bare form eliminates manual pattern duplication while producing identical generated code to the explicit form.

---

## [2026-09-19]

### New Feature Documentation: Named Property Placeholders

**Category:** New Feature Documentation

**Summary:** Named property placeholders allow developers to write `{PropertyName}` and `{PropertyName:format}` tokens directly in `[Computed]` format strings and `[RelatedEntity]` sort key patterns, replacing the positional `{0}`, `{1}` syntax that requires separately listed source property names. The source generator normalizes named placeholders to positional form at compile time, preserving full backward compatibility. Six new diagnostics (FDDB091–FDDB096) provide compile-time feedback for common mistakes.

---

### File: docs/core-features/EntityDefinition.md

**Change:** Added "Named Property Placeholders" section under the Computed Keys documentation. Includes a complete entity class example using named placeholder syntax, a side-by-side comparison of named vs positional producing the same key output, and a note that existing positional syntax remains supported and is not deprecated.

**Before:**
```csharp
// Only positional syntax documented
[Computed("InvoiceId", "LineNumber", Format = "INVOICE#{0}#LINE#{1}")]
public string Sk { get; set; } = string.Empty;
```

**After:**
```csharp
// Named placeholders (preferred) — self-documenting
[Computed("INVOICE#{InvoiceId}#LINE#{LineNumber}")]
public string Sk { get; set; } = string.Empty;

// Positional (also supported) — equivalent output
[Computed("InvoiceId", "LineNumber", Format = "INVOICE#{0}#LINE#{1}")]
public string Sk { get; set; } = string.Empty;
```

**Reason:** New named property placeholder feature implemented. Documentation added to show the preferred `{PropertyName}` syntax alongside the existing positional syntax, with a note on backward compatibility.

---

### File: docs/core-features/ComputedFieldFormatSpecifiers.md

**Change:** Updated to present named placeholder syntax as the recommended approach throughout. Added `{Date:yyyy-MM-dd}` and `{Sequence:D4}` examples using named syntax paired with their positional equivalents. Added "Named Placeholders (Recommended)" subsections in Basic Usage and each format specifier example. Updated the Quick Reference table to include named placeholder column.

**Before:**
```csharp
// Only positional syntax shown
[Computed("EventDate", "Category", Format = "{0:yyyy-MM-dd}#{1}")]
public string Sk { get; set; } = string.Empty;
```

**After:**
```csharp
// Named placeholders (recommended)
[Computed("{EventDate:yyyy-MM-dd}#{Category}")]
public string Sk { get; set; } = string.Empty;

// Positional (also supported)
[Computed("EventDate", "Category", Format = "{0:yyyy-MM-dd}#{1}")]
public string Sk { get; set; } = string.Empty;
```

**Reason:** Named placeholders support .NET format specifiers using `{PropertyName:format}` syntax. Documentation updated to show named syntax first (recommended) with positional equivalents for each example, demonstrating feature parity.

---

### File: docs/advanced-topics/CompositeEntities.md

**Change:** Added "Named Placeholder Patterns" subsection alongside existing wildcard-only pattern documentation. Shows `[RelatedEntity("{OrderId}#LINE#*")]` example and a multi-property example with `{InvoiceNumber}`. Added note that existing wildcard-only patterns continue to work unchanged.

**Before:**
```csharp
// Only wildcard patterns documented
[RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();
```

**After:**
```csharp
// Named placeholder — references the OrderId property by name
[RelatedEntity("{OrderId}#LINE#*")]
public List<OrderLine> Lines { get; set; } = new();

// Wildcard-only (also supported)
[RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();
```

**Reason:** Named placeholders in `[RelatedEntity]` sort key patterns make patterns self-documenting. `{PropertyName}` tokens are resolved against entity properties at compile time while `*` wildcards are preserved. Documentation added alongside existing wildcard-only examples.

---

### File: docs/reference/AttributeReference.md

**Change:** Updated `[Computed]` attribute section with: named placeholder format string syntax documentation, detection rule (single `params` arg containing `{`), format specifier support with named placeholders, FDDB091–FDDB096 diagnostic references, and backward compatibility note. Updated `[RelatedEntity]` attribute section with: "Named Placeholders in Sort Key Patterns" subsection documenting `{PropertyName}` token resolution, source property inference from patterns, and updated pattern examples table.

**Before:**
```csharp
// [Computed] section — only positional syntax
[Computed("InvoiceNumber", "LineNumber", Format = "INVOICE#{0}#LINE#{1}")]

// [RelatedEntity] section — only wildcard patterns
[RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
```

**After:**
```csharp
// [Computed] section — named placeholders (recommended) + positional (also supported)
[Computed("INVOICE#{InvoiceNumber}#LINE#{LineNumber}")]
// Detection rule: single params arg containing '{' → named-placeholder format string

// [RelatedEntity] section — named placeholders + wildcard patterns
[RelatedEntity("{OrderId}#LINE#*")]
// {PropertyName} tokens resolved at compile time; SourceProperties inferred from pattern
```

**Reason:** Reference documentation updated to reflect the full named placeholder API surface for both `[Computed]` and `[RelatedEntity]` attributes, including detection rules, format specifier support, diagnostic codes, and backward compatibility.

---

### File: docs/core-features/format-strings-guide.md

**Change:** Added "Format Strings in Computed Keys" section with "Named Placeholders (Recommended)" listed before "Positional Placeholders (Also Supported)". Includes complete entity examples for both syntaxes, format specifier examples with named placeholders, and a "Named vs Positional Comparison" table labeling named as recommended.

**Before:**
```
// No computed key format string section existed in this guide
```

**After:**
```csharp
// Named Placeholders (Recommended)
[Computed("ENTRY#{Date:yyyy-MM-dd}")]
public string Pk { get; set; } = string.Empty;

// Positional Placeholders (Also Supported)
[Computed("Date", Format = "ENTRY#{0:yyyy-MM-dd}")]
public string Pk { get; set; } = string.Empty;
```

**Reason:** The format strings guide is the primary reference for formatting in the library. Added computed key format string section with named syntax presented as recommended, giving users a clear entry point for the preferred approach.

---

### Files: docs/diagnostics/FDDB/FDDB091.md, FDDB092.md, FDDB093.md, FDDB094.md, FDDB095.md, FDDB096.md

**Description:** Created six new diagnostic reference pages for named placeholder diagnostics. Each page follows the existing FDDB diagnostic format with Code & Severity table, Message section, Description, Example triggering the diagnostic, and Fix section with corrected code.

| Code | Severity | Title |
|------|----------|-------|
| FDDB091 | Error | Ambiguous named placeholder usage — multiple positional args with `{`, or named Format with explicit source properties |
| FDDB092 | Error | Unresolved named placeholder — `{Name}` not matching any declared property |
| FDDB093 | Error | Mixed named and positional placeholders in same format string |
| FDDB094 | Error | Malformed placeholder — unclosed brace `{Name` without `}` |
| FDDB095 | Error | Empty placeholder — `{}` in format string |
| FDDB096 | Warning | Ambiguous placeholder name/index — `{0}` matching both property name and positional index |

**Before:**
```csharp
// No diagnostic — ambiguous or invalid named placeholder syntax silently ignored
[Computed("{InvoiceNumber}", "{LineNumber}")]  // Multiple args with '{'
[Computed("INVOICE#{InvoiceNubmer}")]          // Typo in property name
[Computed("{Year}#{0}")]                       // Mixed named and positional
```

**After:**
```
Error FDDB091: Multiple positional arguments containing '{' — use single format string
Error FDDB092: Named placeholder '{InvoiceNubmer}' does not match any property
Error FDDB093: Format string mixes named and positional placeholders
Error FDDB094: Unclosed brace at character offset N
Error FDDB095: Empty placeholder '{}' at character offset N
Warning FDDB096: Placeholder '{0}' matches both property name and positional index
```

**Reason:** Six new compile-time diagnostics provide actionable feedback for common named placeholder mistakes. Each diagnostic page documents the exact compiler message, common causes, example triggering code, and the corrected form.

---

### File: .kiro/steering/fluentdynamodb.md

**Change:** Updated "Computed Keys with Format String" section to show named placeholder syntax first (labeled "preferred") with positional syntax retained below (labeled "also supported"). Updated "Separator vs Format" table to include named format row. Updated `[RelatedEntity]` composite entity example to use `{InvoiceNumber}` named placeholder with wildcard-only pattern noted as alternative.

**Before:**
```csharp
// Computed Keys with Format String — positional only
[Computed("InvoiceId", "LineNumber", Format = "INVOICE#{0}#LINE#{1}")]
public string Sk { get; set; } = string.Empty;

// RelatedEntity — wildcard only
[RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
```

**After:**
```csharp
// Named placeholders (preferred) — source properties inferred automatically
[Computed("INVOICE#{InvoiceId}#LINE#{LineNumber}")]
public string Sk { get; set; } = string.Empty;

// Positional placeholders (also supported)
[Computed("InvoiceId", "LineNumber", Format = "INVOICE#{0}#LINE#{1}")]
public string Sk { get; set; } = string.Empty;

// RelatedEntity — named placeholder with wildcard
[RelatedEntity("{InvoiceNumber}#LINE#*", EntityType = typeof(InvoiceLine))]
// Also supported: wildcard-only pattern "INVOICE#*#LINE#*"
```

**Reason:** Steering file updated so AI assistants in consuming projects see the preferred named placeholder syntax first. Named placeholders are self-documenting and eliminate positional index bookkeeping while producing identical generated output.

---

## [2026-09-18]

### AOT-Safe Pattern Matching in Generated Code

**Category:** Clarification

### File: docs/advanced-topics/CompositeEntities.md

**Change:** Updated "Pattern Matching Rules" section and added new "How Pattern Matching Works" subsection documenting that generated code uses AOT-safe `string.Split` + segment comparison instead of `System.Text.RegularExpressions.Regex.IsMatch`. Added generated code example, supported delimiters list, and known limitation about adjacent wildcard-literal patterns.

**Before:**
```
1. **Exact match**: No wildcard, matches SK exactly
2. **Prefix match**: Ends with `*`, matches SK starting with the prefix
3. **Case sensitive**: Patterns are case-sensitive
4. **Order matters**: Items are returned in sort key order
```

**After:**
```
1. **Exact match**: No wildcard, matches SK exactly (or starts with pattern followed by `#`)
2. **Wildcard match**: `*` matches any single segment between delimiters
3. **Case sensitive**: Patterns are case-sensitive
4. **Order matters**: Items are returned in sort key order

[New subsection: "How Pattern Matching Works" with generated code example, delimiter inference explanation, and known limitation]
```

**Reason:** Generated code changed from `Regex.IsMatch` to `string.Split` + segment comparison for Native AOT compatibility. Documentation updated to reflect the actual matching mechanism and document a known limitation with adjacent wildcard-literal patterns (e.g., `"PREFIX#*SUFFIX"`).

---

### File: docs/reference/AttributeReference.md

**Change:** Updated `[RelatedEntity]` Behavior section to clarify that pattern matching is AOT-safe using `string.Split`, note delimiter inference, and list supported custom delimiters.

**Before:**
```
- The source generator creates the mapping logic automatically
```

**After:**
```
- The source generator creates AOT-safe mapping logic automatically using `string.Split` + segment comparison (no regex)
- The delimiter is inferred from the character before the first `*` in the pattern (defaults to `#`)
- Custom delimiters (`_`, `:`, `|`) are supported and auto-detected
```

**Reason:** Same AOT-safe pattern matching change. Reference documentation updated for consistency with the CompositeEntities guide.

---

## [2026-08-17]

### New Feature: Compound Key Discrimination (FDDB104)

**Category:** New Feature Documentation

### File: docs/advanced-topics/Discriminators.md

**Description:** Added "Compound Key Discrimination" section documenting the new automatic compound promotion behavior. When two entities share the same discriminator pattern on one key property (same specificity score), the source generator inspects the other key's pattern and, if different, generates a compound `MatchesEntity` check that verifies both key patterns. This suppresses FDDB102/DISC004 false positives and emits FDDB104 info diagnostics. Section covers: symmetric positive constraints, asymmetric exclusion guards, resolution rules table, multi-entity group behavior, and generated code examples.

### File: docs/diagnostics/FDDB/FDDB104.md

**Description:** Created new diagnostic documentation page for FDDB104 (Info severity). Documents the message format, when it fires, example triggering code, generated behavior, and relationship to FDDB102/DISC004 suppression.

### File: .kiro/steering/fluentdynamodb.md

**Description:** Added compact "Compound Key Discrimination (Multi-Entity Tables)" reference section with code example, behavior table, and diagnostics reference. Updated file date to 2026-08-17.

**Before:**
```csharp
// Two entities with same SK prefix on same table → DISC004 error or FDDB102 warning
// No automatic resolution for same-score overlaps
```

**After:**
```csharp
// Two entities with same SK prefix but different PK prefixes → FDDB104 info
// Generated MatchesEntity checks BOTH sk StartsWith("CAP#") AND pk StartsWith("PLATFORM#"/"TENANT#")
// FDDB102/DISC004 suppressed — resolved automatically via compound promotion
```

**Reason:** New compound key discrimination feature automatically resolves same-score discriminator overlaps by inspecting cross-key patterns. Documentation added across all relevant files: human-readable advanced topics guide, diagnostic reference page, and AI steering file.

---

## [2026-08-14]

### New Diagnostic: FDDB126 — Constant Key Non-Const Reference Detection

**Category:** New Feature Documentation

### File: docs/diagnostics/FDDB/FDDB126.md

**Description:** Added diagnostic documentation page for FDDB126, which is emitted when a key property (`[PartitionKey]` or `[SortKey]`) uses expression-body (`=>`) or read-only auto-property (`{ get; }`) syntax but references a non-compile-time-constant value (e.g., `static readonly` field, property access, or method call). The diagnostic has Error severity and halts code generation for the affected entity.

| Code | Severity | Title |
|------|----------|-------|
| FDDB126 | Error | Key property references non-compile-time-constant value |

**Before:**
```csharp
// No diagnostic — generator silently produces uncompilable code (CS0200)
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk => DynamoDB.DefaultSortKeyValue;  // static readonly — NOT const
}
// Generated: entity.Sk = attrValue.S; → CS0200 "property has no setter"
```

**After:**
```csharp
// FDDB126 Error: Property 'Sk' uses expression-body or read-only auto-property syntax
// but its value is not a compile-time constant — use a string literal or a 'const' field instead
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk => "PROFILE";  // ✅ String literal — compile-time constant
    // OR
    public string Sk => Constants.SortKey;  // ✅ const field — compile-time constant
}
```

**Reason:** New diagnostic detects when a read-only key property references a value that `SemanticModel.GetConstantValue()` cannot resolve at compile time. Previously the source generator silently fell through to normal code generation, emitting property assignments for properties with no setter — producing uncompilable output. The diagnostic guides users to use string literals or `const` field references instead.

---

### File: docs/diagnostics/README.md

**Change:** Updated diagnostic index to include FDDB126. Incremented total count and added row to the FDDB table.

---

### File: docs/core-features/ConstantKeyDetection.md

**Change:** Added "Non-Compile-Time Constants (FDDB126)" subsection documenting which patterns are NOT supported as constant keys and why, with examples of `static readonly`, property access, and method call patterns that trigger FDDB126.

**Reason:** Users need to understand the boundary between valid constant key patterns (string literals, `const` fields) and invalid patterns (runtime values) that trigger the new diagnostic.

---

## [2026-08-14]

### Unified Keys Class API — Breaking Change Documentation

**Category:** Pattern Update

**Summary:** All documentation files referencing `BuildPk()`/`BuildSk()` or `Keys.Key()` have been updated to use the unified `Pk()`/`Sk()` API. The `Key()` composite method and `BuildPk()`/`BuildSk()` methods have been removed from the generated Keys class. Bare keys (no prefix, no computed) no longer generate passthrough methods.

---

### File: .kiro/steering/fluentdynamodb.md

**Before:**
```csharp
// Generated methods:
Order.Keys.Pk("12345")           // Returns "ORDER#12345"
Order.Keys.Sk("abc")             // Returns "META#abc" (if SK has prefix)
Order.Keys.Key("12345", "abc")   // Returns ("ORDER#12345", "META#abc")

// Computed keys:
Event.Keys.BuildPk(2024, 12, 25)              // Returns "2024#12#25"

// Best practice:
var (pk, sk) = Order.Keys.Key(orderId, lineId);
```

**After:**
```csharp
// Generated methods:
Order.Keys.Pk("12345")           // Returns "ORDER#12345"
Order.Keys.Sk("abc")             // Returns "META#abc" (if SK has prefix)

// Computed keys use same Pk()/Sk() methods:
Event.Keys.Pk(2024, 12, 25)                   // Returns "2024#12#25"

// Best practice — use Pk() and Sk() separately:
var pk = Order.Keys.Pk(orderId);
var sk = Order.Keys.Sk(lineId);
```

**Reason:** The `Key()` composite method and `BuildPk()`/`BuildSk()` methods have been removed. All key construction now flows through unified `Pk()` and `Sk()` methods, which handle prefix-based, computed, and constant key patterns.

---

### File: .kiro/steering/entity-patterns.md

**Before:**
```csharp
// Quick Reference table:
| Key construction | `Entity.Keys.Pk(value)` | `Entity.CreatePk(value)` |
```

**After:**
```csharp
// Quick Reference table:
| Key construction (prefix) | `Entity.Keys.Pk(value)` | `Entity.CreatePk(value)` |
| Key construction (computed) | `Entity.Keys.Pk(a, b, c)` | `Entity.Keys.BuildPk(a, b, c)` |
| Construct PK and SK separately | `Entity.Keys.Pk(...)` + `Entity.Keys.Sk(...)` | `Entity.Keys.Key(pk, sk)` |
```

**Reason:** Added computed key construction pattern and separate PK/SK construction to the Quick Reference. Added "Common Mistakes" entries for `BuildPk`/`BuildSk` and `Keys.Key()`.

---

### File: docs/core-features/BasicOperations.md

**Before:**
```csharp
// Composite Key Patterns section existed with Keys.Key() examples
var (pk, sk) = User.Keys.Key(userId, profileType);
```

**After:**
Section removed entirely — `Keys.Key()` no longer exists.

**Reason:** The `Key()` composite method has been removed from the generated Keys class. Use `Pk()` and `Sk()` independently.

---

### File: docs/core-features/ConstantKeyDetection.md

**Before:**
```csharp
// Composite Key() Method section:
Customer.Keys.Key("cust-123")  // Returns ("CUSTOMER#cust-123", "PROFILE")
AppConfig.Keys.Key()           // Returns ("APP_CONFIG", "SETTINGS")
```

**After:**
Section removed — use `Pk()` and `Sk` independently.

**Reason:** The `Key()` composite method has been removed. Documentation updated to show `Pk()` and `Sk` used independently.

---

### File: DISCUSSION_whats_new_since_1.0.7.md

**Before:**
```csharp
Event.Keys.BuildPk(2024, 12, 25)
Keys.BuildSk(new DateOnly(2024, 3, 15), "electronics")
var (pk, sk) = Customer.Keys.Key("cust-123");
```

**After:**
```csharp
Event.Keys.Pk(2024, 12, 25)
Keys.Sk(new DateOnly(2024, 3, 15), "electronics")
var pk = Customer.Keys.Pk("cust-123");
var sk = Customer.Keys.Sk;  // constant key
```

**Reason:** Updated all key construction examples to unified API. Added new "Unified Keys Class API" section documenting the consolidation.

---

## [2026-07-17]

### SonarQube S6966 False Positive — Transaction Composition Pattern

**Category:** Clarification

### File: docs/reference/Troubleshooting.md

**Description:** Added new "Third-Party Analyzer False Positives" section documenting SonarQube rule S6966 ("Awaitable method should be used") incorrectly firing on transaction composition patterns. When users pass builders to `DynamoDbTransactions.Write.Add(...)`, SonarQube detects that the builder has an async terminal method (`PutAsync()`, `UpdateAsync()`, `DeleteAsync()`) and suggests awaiting it — but the builder is being composed into a transaction, not executed independently. The section explains the false positive, why it's incorrect, and provides `#pragma warning disable S6966` suppression guidance.

**Before:**
No documentation existed for this third-party analyzer interaction.

**After:**
```csharp
// SonarQube S6966 fires here — suppress with pragma
#pragma warning disable S6966
await DynamoDbTransactions.Write
    .Add(table.Transactions.Put(transaction))
    .Add(table.Orders.Update(orderId).Set(x => new OrderUpdateModel { Status = "shipped" }))
    .ExecuteAsync();
#pragma warning restore S6966
```

**Reason:** Users reported SonarQube S6966 warnings when composing operations into transactions via `.Add()`. The warning is a false positive from SonarAnalyzer.CSharp — the analyzer doesn't understand that builder objects passed to `.Add()` are not meant to be awaited individually. This is the same class of false positive reported for EF Core `DbContext.Add` vs `AddAsync`. Documentation added to help users understand and suppress the warning.

---

## [2026-07-12]

### New Diagnostics: FDDB120–FDDB123 — Constant Key Conflict Detection

**Category:** New Feature Documentation

### Files: docs/diagnostics/FDDB/FDDB120.md, FDDB121.md, FDDB122.md, FDDB123.md

**Description:** Added per-code diagnostic documentation pages for the four new constant key detection diagnostics. Each page includes code identifier, severity, message format, description, triggering example, and fix example. Updated `docs/diagnostics/README.md` index to include the new codes.

| Code | Severity | Title |
|------|----------|-------|
| FDDB120 | Error | Constant key conflicts with computed attribute |
| FDDB121 | Error | Prefix not applicable to constant key |
| FDDB122 | Error | Cannot extract from constant key |
| FDDB123 | Error | Empty constant key value |

**Reason:** The constant key detection feature (introduced in this release) adds four new compile-time diagnostics that catch invalid configurations. Each diagnostic halts code generation for the affected entity. Documentation pages enable the `helpLinkUri` on each `DiagnosticDescriptor` to resolve to a useful page at `https://fluentdynamodb.dev/diagnostics/FDDB12x`.

---

## [2026-07-12]

### New Feature Documentation: Constant Key Detection

**Category:** New Feature Documentation

### File: docs/core-features/ConstantKeyDetection.md

**Description:** Added comprehensive documentation for the constant key detection feature. The source generator now detects key properties returning fixed compile-time string values via expression-body (`=>`) or read-only auto-property syntax and propagates the constant through the entire generation pipeline. Documentation covers: detection patterns, Keys class simplification, convenience method simplification, serialization/deserialization behavior, update model exclusion, auto-discriminator derivation, and four new diagnostics (FDDB120–FDDB123).

**Before:**
```csharp
// Manual discriminator configuration required for fixed sort key values
[DynamoDbTable("Customers", DiscriminatorProperty = "sk", DiscriminatorValue = "PROFILE")]
public partial class Customer
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}

// Convenience methods required passing the constant sort key value
var customer = await table.Customers.Get(customerId, "PROFILE").GetItemAsync();
```

**After:**
```csharp
// Constant key detected automatically — no manual discriminator needed
[DynamoDbTable("Customers")]
public partial class Customer
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk => "PROFILE";  // Constant key — expression body
}

// Convenience methods simplified — constant SK injected internally
var customer = await table.Customers.Get(customerId).GetItemAsync();
```

**Reason:** New feature enables concise declaration of fixed key values using C# language constructs (expression-body and read-only auto-property syntax). The source generator auto-derives discriminator patterns, simplifies generated convenience methods, and handles serialization/deserialization correctly for properties that may lack setters. Four new diagnostics (FDDB120–FDDB123) catch invalid configurations at compile time.

---

## [2026-06-29]

### Fix: Update Method Parameter Ordering in KeyInputMode Documentation

**Category:** API Correction

### File: docs/core-features/KeyInputMode.md

**Before:**
```csharp
// Generated accessor signature
public GetItemRequestBuilder<Order> Get(
    string pK, 
    string sK, 
    KeyInputMode mode = KeyInputMode.Default)
```

(No clarification that Update methods have a different parameter order due to pre-existing KeyCondition parameter)

**After:**
```csharp
// Generated Get/Delete/ConditionCheck accessor signature
public GetItemRequestBuilder<Order> Get(
    string pK, 
    string sK, 
    KeyInputMode mode = KeyInputMode.Default)

// Generated Update accessor signature (KeyCondition before KeyInputMode)
public OrderUpdateBuilder Update(
    string pK,
    string sK,
    KeyCondition keyCondition = KeyCondition.None,
    KeyInputMode mode = KeyInputMode.Default)
```

**Reason:** The "Parameter Position" section only showed the Get signature, implying `KeyInputMode` is always the parameter immediately after keys. For `Update` methods, `KeyCondition` was the pre-existing optional parameter and must come before `KeyInputMode` for backwards compatibility. Added the Update signature to clarify this distinction.

---

## [2026-06-29]

### New Feature Documentation: Computed Field Format Specifiers

**Category:** New Feature Documentation

### File: docs/core-features/ComputedFieldFormatSpecifiers.md

**Description:** Added comprehensive documentation for .NET format specifier support in computed field format strings. Documents usage with DateOnly (`{0:yyyy-MM-dd}`), integer zero-padding (`{0:D4}`), and enum formatting (`{0:G}`). Covers format specifier precedence rules, source property `DynamoDbAttribute.Format` fallback behavior, `CultureInfo.InvariantCulture` usage, and backwards compatibility.

**Before:**
```csharp
// Format specifiers in computed fields were not supported — silently broken
[DynamoDbTable("Events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("EventDate", "Category", Format = "{0}#{1}")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("eventDate")]
    public DateOnly EventDate { get; set; }

    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;
}
// Produced: "03/15/2024#electronics" (locale-dependent ToString())
```

**After:**
```csharp
// Format specifiers now work correctly across all operation paths
[DynamoDbTable("Events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("EventDate", "Category", Format = "{0:yyyy-MM-dd}#{1}")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("eventDate")]
    public DateOnly EventDate { get; set; }

    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;
}
// Produces: "2024-03-15#electronics" (consistent across Put, Update, and Key builder paths)
```

**Reason:** New format specifier support for computed field format strings. Typed values are now passed directly to `string.Format` with `CultureInfo.InvariantCulture` when format specifiers are present, enabling correct formatting via `IFormattable` implementations. Additionally, source properties with `[DynamoDbAttribute(Format = "...")]` now serve as a fallback format specifier when the computed format placeholder has no explicit specifier.

---

## [2026-06-28]

### Breaking Change: Async KMS Key Resolver and Per-Property Key Alias Support

**Category:** Pattern Update

**Summary:** The `IKmsKeyResolver` interface has been converted from synchronous to asynchronous, the `[Encrypted]` attribute gains a `KeyAlias` property for per-property key selection, and the encryption pipeline now threads key alias through `FieldEncryptionContext` to `ResolveKeyIdAsync`. This is a **breaking change** — all `IKmsKeyResolver` implementations must be updated.

---

### File: docs/advanced-topics/FieldLevelSecurity.md

#### IKmsKeyResolver Interface — Breaking Change

**Before:**
```csharp
public interface IKmsKeyResolver
{
    string ResolveKeyId(string? contextId);
}
```

**After:**
```csharp
public interface IKmsKeyResolver
{
    Task<string> ResolveKeyIdAsync(
        string? contextId,
        string? keyAlias = null,
        CancellationToken cancellationToken = default);
}
```

**Reason:** The synchronous `ResolveKeyId` method was the only blocking call in an otherwise fully-async encryption pipeline, forcing multi-tenant implementations into anti-patterns (preloading all mappings, blocking on async contexts). The new async method also accepts a `keyAlias` parameter for per-property key selection and a `CancellationToken` for cooperative cancellation.

---

#### [Encrypted] Attribute — New KeyAlias Property

**Before:**
```csharp
[Encrypted]
[DynamoDbAttribute("ssn")]
public string Ssn { get; set; } = string.Empty;

[Encrypted]
[DynamoDbAttribute("accountNumber")]
public string AccountNumber { get; set; } = string.Empty;
// All encrypted properties use the same KMS key
```

**After:**
```csharp
[Encrypted(KeyAlias = "pii")]
[DynamoDbAttribute("ssn")]
public string Ssn { get; set; } = string.Empty;

[Encrypted(KeyAlias = "financial")]
[DynamoDbAttribute("accountNumber")]
public string AccountNumber { get; set; } = string.Empty;
// Different properties can use different KMS keys based on data classification
```

**Reason:** Per-property key alias support enables different encrypted fields on the same entity to use different KMS keys based on data classification (e.g., PII vs. financial data). The `KeyAlias` property defaults to `null`; when omitted, the resolver falls through to context-based or default key resolution.

---

#### DefaultKmsKeyResolver Constructor — New aliasKeyMap Parameter

**Before:**
```csharp
var resolver = new DefaultKmsKeyResolver(
    defaultKeyId: "arn:aws:kms:us-east-1:123456789012:key/default-key",
    contextKeyMap: new Dictionary<string, string>
    {
        ["tenant-a"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-a-key",
        ["tenant-b"] = "arn:aws:kms:us-east-1:123456789012:key/tenant-b-key"
    });
```

**After:**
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
```

**Reason:** The new `aliasKeyMap` parameter enables mapping key aliases (declared on `[Encrypted(KeyAlias = "...")]`) to specific KMS key ARNs. Resolution priority is: aliasKeyMap → contextKeyMap → defaultKeyId. Both maps use case-sensitive lookups.

---

#### FieldEncryptionContext — New KeyAlias Property

**Before:**
```csharp
public class FieldEncryptionContext
{
    public string? ContextId { get; init; }
    public int CacheTtlSeconds { get; init; } = 300;
    public bool IsExternalBlob { get; init; }
    public string? EntityId { get; init; }
}
```

**After:**
```csharp
public class FieldEncryptionContext
{
    public string? ContextId { get; init; }
    public string? KeyAlias { get; init; }
    public int CacheTtlSeconds { get; init; } = 300;
    public bool IsExternalBlob { get; init; }
    public string? EntityId { get; init; }
}
```

**Reason:** The `KeyAlias` property carries the data classification alias from the `[Encrypted]` attribute through the pipeline to `ResolveKeyIdAsync`. The source generator populates this from `[Encrypted(KeyAlias = "...")]`; when omitted, it defaults to `null`.

---

#### Migration Guide for Existing IKmsKeyResolver Implementations

**Before (custom implementation):**
```csharp
public class MyTenantKeyResolver : IKmsKeyResolver
{
    public string ResolveKeyId(string? contextId)
    {
        // Synchronous lookup
        return _tenantKeyMap[contextId ?? "default"];
    }
}
```

**After (custom implementation):**
```csharp
public class MyTenantKeyResolver : IKmsKeyResolver
{
    public async Task<string> ResolveKeyIdAsync(
        string? contextId,
        string? keyAlias = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Can now use async operations (database lookups, vault calls, etc.)
        if (keyAlias is not null && _aliasMap.TryGetValue(keyAlias, out var aliasKey))
            return aliasKey;

        return await _tenantKeyService.GetKeyAsync(contextId ?? "default", cancellationToken);
    }
}
```

**Reason:** All `IKmsKeyResolver` implementations must migrate from `ResolveKeyId` to `ResolveKeyIdAsync`. The new method signature enables true async key resolution (e.g., from databases, secrets managers, or external APIs), per-property key selection via `keyAlias`, and cooperative cancellation via `CancellationToken`.

---

## [2026-06-27]

### New Feature Documentation: Named Blob Providers

**Category:** New Feature Documentation

### File: docs/core-features/NamedBlobProviders.md

**Description:** Added comprehensive documentation for the Named Blob Providers feature, which extends `FluentDynamoDbOptions` to support registering multiple `IBlobStorageProvider` instances by name and extends the `[BlobStorage]` attribute with an optional `Provider` property for per-property blob backend routing.

Documentation covers:
- Motivation (multiple blob backends per entity)
- `[BlobStorage(Provider = "name")]` attribute usage with examples
- `FluentDynamoDbOptions` registration patterns (default + named providers)
- `GetBlobProvider(string? name)` resolution behavior and error scenarios
- Backwards compatibility (existing entities work unchanged)
- Complete end-to-end example with multiple providers

### New Attribute Property: `BlobStorageAttribute.Provider`

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Provider` | `string?` | `null` | Name of the blob storage provider to use. When null, the default provider is used. |

**Before:**
```csharp
// Single provider for all blob properties — no per-property routing
var options = new FluentDynamoDbOptions()
    .WithBlobStorage(new S3BlobProvider(s3Client, "my-bucket"));

[DynamoDbTable("Documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [BlobStorage]
    [DynamoDbAttribute("content")]
    public Stream Content { get; set; } = Stream.Null;

    [BlobStorage]
    [DynamoDbAttribute("thumbnail")]
    public Stream Thumbnail { get; set; } = Stream.Null;
}
// Both Content and Thumbnail use the same S3 bucket
```

**After:**
```csharp
// Multiple named providers for different blob properties
var options = new FluentDynamoDbOptions()
    .WithBlobStorage(new S3BlobProvider(s3Client, "default-bucket"))
    .WithBlobStorage("images", new S3BlobProvider(s3Client, "images-bucket"))
    .WithBlobStorage("documents", new S3BlobProvider(s3Client, "docs-bucket"));

[DynamoDbTable("Documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [BlobStorage(Provider = "documents")]
    [DynamoDbAttribute("content")]
    public Stream Content { get; set; } = Stream.Null;

    [BlobStorage(Provider = "images")]
    [DynamoDbAttribute("thumbnail")]
    public Stream Thumbnail { get; set; } = Stream.Null;
}
// Content routes to "docs-bucket", Thumbnail routes to "images-bucket"
```

**Reason:** New feature enables per-property blob provider routing. Entities can now store different blob properties in different backends (e.g., images in one S3 bucket, documents in another). The `Provider` property on `[BlobStorage]` specifies which named provider to use; when omitted, the default provider is used, preserving full backwards compatibility.

---

## [2026-06-27]

### Removed Per-Call IBlobStorageProvider Examples from FluentResults Documentation

**Category:** Pattern Update

### File: docs/core-features/FluentResults.md

**Description:** Removed four code examples that showed passing `IBlobStorageProvider` directly to FluentResults terminal methods. These overloads were removed as part of the hydration path consolidation (see CHANGELOG.md `[Unreleased]` → `### Removed`). Blob storage is now configured exclusively via `FluentDynamoDbOptions.WithBlobStorage(...)` at table construction time.

**Before:**
```csharp
// With blob storage support
var result = await table.Users.Get(userId)
    .GetItemAsyncResult(blobProvider);

// With blob storage
var result = await table.Users.Put(user).PutAsyncResult(blobProvider);

// With blob storage
var result = await table.Users.Query()
    .Where(x => x.TenantId == tenantId)
    .ToListAsyncResult(blobProvider);

// With blob storage
var result = await table.Logs.Scan()
    .ToListAsyncResult(blobProvider);
```

**After:**
```csharp
// All terminal methods resolve the blob provider automatically from options
var result = await table.Users.Get(userId).GetItemAsyncResult();
var result = await table.Users.Put(user).PutAsyncResult();
var result = await table.Users.Query()
    .Where(x => x.TenantId == tenantId)
    .ToListAsyncResult();
var result = await table.Logs.Scan().ToListAsyncResult();
```

**Reason:** The `IBlobStorageProvider` parameter overloads on `GetItemAsyncResult`, `PutAsyncResult`, and `ToListAsyncResult` have been removed. Blob storage is now configured at table construction time via `new FluentDynamoDbOptions().WithBlobStorage(provider)`. Documentation updated to reflect the only supported pattern.

---

## [2026-06-27]

### New Feature Documentation: Schema Versioning Attribute

**Category:** New Feature Documentation

### File: docs/advanced-topics/SchemaVersioning.md

**Description:** Added comprehensive documentation for the new `FluentDynamoDbSchemaVersionAttribute` assembly-level attribute, which provides a schema versioning mechanism that decouples generated code shapes from the NuGet package version. Consumers declare a target schema version, and the source generator uses that declaration to determine which code shape to emit.

Documentation covers:
- Purpose and motivation (graceful generated code evolution)
- Consumer usage with `[assembly: FluentDynamoDbSchemaVersion(1, 0)]`
- Versioning semantics (major = breaking changes, minor = additive-only)
- Support window policy (N and N-1 major versions)
- Migration guidance template for future version bumps
- All seven new diagnostic codes (FDDB110–FDDB116)

### New Diagnostics: FDDB110–FDDB116

| Code | Severity | Description |
|------|----------|-------------|
| FDDB110 | Warning | Assembly does not declare `[FluentDynamoDbSchemaVersion]` — defaults to 1.0 |
| FDDB111 | Error | Declared schema version is below the minimum supported version |
| FDDB112 | Error | Declared schema version is above the current (unrecognized future version) |
| FDDB113 | Info | Declared version is older but still supported — upgrade available |
| FDDB114 | Error | Major version must be at least 1 |
| FDDB115 | Error | Minor version must be at least 0 |
| FDDB116 | Error | Multiple `[FluentDynamoDbSchemaVersion]` attributes detected |

**Before:**
```csharp
// No schema version declaration — consumer has no explicit contract with the
// source generator about which code shape they target. Generated code may
// change silently on NuGet package upgrade.
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
}
```

**After:**
```csharp
// Explicit schema version contract — consumer declares which generated code
// shape they target. Generator emits compatible code and diagnostics guide
// migration when needed.
[assembly: FluentDynamoDbSchemaVersion(1, 0)]

[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
}
```

**Reason:** New schema versioning mechanism enables graceful generated code evolution. Consumers can now migrate at their own pace by bumping their declared version when ready to adopt new code shapes, rather than being forced to adapt on NuGet package upgrade. The attribute acts as a contract: the generator emits code compatible with the declared version, and consumers use only APIs from that version.

---

## [2026-06-26]

### New Feature Documentation: Centralized Diagnostics Reference

**Category:** New Feature Documentation

**Description:** Added `docs/diagnostics/` directory containing structured documentation for all 103 diagnostic codes emitted by the source generator. Organized into five prefix subdirectories:
- `DYNDB/` — Core entity validation (62 codes)
- `FDDB/` — Table/index generation (25 codes)
- `PROJ/` — Projection model validation (8 codes)
- `DISC/` — Discriminator configuration (6 codes)
- `SEC/` — Security and package dependencies (2 codes)

Each code has a dedicated markdown page with: code identifier, severity, message format, description, triggering example, and fix example.

An index page at `docs/diagnostics/README.md` provides grouped tables with links to all per-code pages.

**Reason:** The fluentdynamodb.dev website team can serve per-code diagnostic pages at the URL pattern `https://fluentdynamodb.dev/diagnostics/{CODE}` (e.g., `https://fluentdynamodb.dev/diagnostics/DYNDB001`). This matches the `helpLinkUri` now set on all `DiagnosticDescriptor` definitions, making diagnostics clickable directly from the IDE error list.

---

## [2026-07-07]

### New Diagnostics: FDDB100–FDDB103 — Unified Key Format & Discriminator Conflict Detection

**Category:** New Feature Documentation

### File: docs/advanced-topics/Discriminators.md

**Description:** Added documentation for four new compile-time diagnostics that detect conflicts and redundancy in key format and discriminator pattern configurations. These diagnostics are emitted by the source generator during entity analysis.

---

#### FDDB100 — PrefixFormatConflict (Error)

**Before:**
```csharp
// No compile-time detection — runtime mismatch between prefix and format
[PartitionKey(Prefix = "ORDER")]
[DynamoDbAttribute("pk")]
[Computed("CustomerId", "OrderId", Format = "TENANT#{0}#{1}")]
public string Pk { get; set; } = string.Empty;
// Key prefix says "ORDER#..." but format produces "TENANT#..." — silent contradiction
```

**After:**
```csharp
// FDDB100 Error: Property 'Pk' has Prefix='ORDER' (expecting format to start with 'ORDER#')
// but ComputedAttribute.Format='TENANT#{0}#{1}' does not match
[PartitionKey(Prefix = "ORDER")]
[DynamoDbAttribute("pk")]
[Computed("CustomerId", "OrderId", Format = "TENANT#{0}#{1}")]
public string Pk { get; set; } = string.Empty;

// Fix: Either remove the Prefix or align the Format
[PartitionKey(Prefix = "ORDER")]
[DynamoDbAttribute("pk")]
[Computed("CustomerId", "OrderId", Format = "ORDER#{0}#{1}")]
public string Pk { get; set; } = string.Empty;
```

**Reason:** FDDB100 detects when a key property's explicit `Prefix` conflicts with an explicit `ComputedAttribute.Format` that doesn't start with `"{Prefix}{Separator}"`. This prevents silent runtime mismatches between key building and discriminator logic.

---

#### FDDB101 — DiscriminatorKeyFormatConflict (Error)

**Before:**
```csharp
// No compile-time detection — explicit discriminator silently disagrees with key shape
[DynamoDbTable("orders", DiscriminatorProperty = "sk", DiscriminatorPattern = "USER#*")]
public partial class Order
{
    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    // Key produces "ORDER#..." but discriminator expects "USER#..." — incorrect filtering
}
```

**After:**
```csharp
// FDDB101 Error: Entity 'Order' specifies DiscriminatorPattern on attribute 'sk' as 'USER#*'
// but the key format derives pattern 'ORDER#*'
[DynamoDbTable("orders", DiscriminatorProperty = "sk", DiscriminatorPattern = "USER#*")]
public partial class Order
{
    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}

// Fix: Align the discriminator with the key format, or remove it (auto-derived)
[DynamoDbTable("orders")]
public partial class Order
{
    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    // Auto-derives DiscriminatorPattern = "ORDER#*" from key format
}
```

**Reason:** FDDB101 detects when an explicit `DiscriminatorPattern` on `DynamoDbTableAttribute` contradicts the pattern that would be derived from the referenced key property's format. This prevents incorrect entity filtering in multi-entity tables.

---

#### FDDB102 — OverlappingAutoDerivedPatterns (Warning)

**Before:**
```csharp
// No warning — overlapping auto-derived patterns silently resolved by exclusion guards
[DynamoDbTable("shared")]
public partial class Order
{
    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    // Derived: "ORDER#*"
}

[DynamoDbTable("shared")]
public partial class OrderLine
{
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("OrderId", "LineId", Format = "ORDER#{0}#LINE#{1}")]
    public string Sk { get; set; } = string.Empty;
    // Derived: "ORDER#*#LINE#*" — overlaps with Order's "ORDER#*"
}
```

**After:**
```csharp
// FDDB102 Warning: Entities 'Order' and 'OrderLine' have overlapping auto-derived patterns
// 'ORDER#*' and 'ORDER#*#LINE#*' on attribute 'sk' — consider adding more specificity
// to key formats

// Exclusion guards are still generated (warning is advisory).
// Fix: Add more specificity to the less-specific entity's key format
[DynamoDbTable("shared")]
public partial class Order
{
    [SortKey(Prefix = "ORDER_META")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    // Derived: "ORDER_META#*" — no longer overlaps with "ORDER#*#LINE#*"
}
```

**Reason:** FDDB102 warns when two entities on the same table both have auto-derived discriminator patterns where one is a superset of the other. The source generator still generates correct exclusion guards, but the warning encourages clearer key design. Only emitted when both patterns are auto-derived (not explicit).

---

#### FDDB103 — RedundantExplicitDiscriminator (Info)

**Before:**
```csharp
// Explicit discriminator is specified but matches what would be auto-derived
[DynamoDbTable("orders", DiscriminatorProperty = "sk", DiscriminatorPattern = "ORDER#*")]
public partial class Order
{
    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    // Developer manually specified what the generator would derive anyway
}
```

**After:**
```csharp
// FDDB103 Info: Entity 'Order' specifies DiscriminatorPattern='ORDER#*' which is
// automatically derivable from the key format — the explicit specification can be removed

// Simplified (remove redundant explicit discriminator):
[DynamoDbTable("orders")]
public partial class Order
{
    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    // Auto-derives DiscriminatorPattern = "ORDER#*" from sort key format
}
```

**Reason:** FDDB103 informs the developer that their explicit `DiscriminatorPattern` exactly matches the auto-derived pattern from the key format. The explicit specification is redundant and can be removed to simplify the entity definition. This is informational only — no behavior change.

---

### Auto-Derivable DiscriminatorPattern from Key Format

**Category:** New Feature Documentation

### File: docs/advanced-topics/Discriminators.md

**Description:** `DiscriminatorPattern` is now automatically derivable from key format configurations. When a key property has a prefix or computed format, the source generator derives the discriminator pattern by replacing `{N}` placeholders with `*` wildcards. This eliminates the need to manually specify `DiscriminatorPattern` in most cases.

**Before:**
```csharp
// Developer must manually keep discriminator in sync with key format
[DynamoDbTable("orders", DiscriminatorProperty = "sk", DiscriminatorPattern = "ORDER#*")]
public partial class Order
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}
```

**After:**
```csharp
// Generator auto-derives discriminator from key format — no manual specification needed
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    // Auto-derived: NormalizedKeyFormat = "ORDER#{0}"
    // Auto-derived: DiscriminatorPattern = "ORDER#*" (on "sk" attribute)
    // Sort key preferred over partition key for discrimination
}
```

**Reason:** The key format string already describes the shape of a key value (e.g., `"ORDER#{0}"`). By replacing placeholders with `*`, the discriminator pattern (`"ORDER#*"`) is derived automatically. This eliminates redundancy, prevents drift between key definitions and discriminator logic, and reduces boilerplate. Sort keys are preferred over partition keys for discrimination (single-table designs typically discriminate on SK). Explicit discriminators remain supported for cases where discrimination cannot be inferred from key format.

---

## [2026-07-06]

### Internal Simplification: ComputedFieldMetadata Format Normalization

**Category:** Pattern Update

### File: Oproto.FluentDynamoDb/Metadata/ComputedFieldMetadata.cs

**Before:**
```csharp
public class ComputedFieldMetadata
{
    public string[] SourceProperties { get; set; } = Array.Empty<string>();
    public string Separator { get; set; } = "#";
    public string? Prefix { get; set; }
    public string? PrefixSeparator { get; set; }
}
```

**After:**
```csharp
public class ComputedFieldMetadata
{
    public string[] SourceProperties { get; set; } = Array.Empty<string>();
    public string Format { get; set; } = "{0}";
}
```

**Reason:** Internal simplification — all computed field configurations (Separator, Prefix, PrefixSeparator) are now pre-compiled into a single format string at source-generator time. The runtime only needs `string.Format(Format, values)` to reconstruct computed values, aligning the Update path with the existing Put and Key builder paths. The user-facing `ComputedAttribute` API is unchanged.

---

### New Diagnostic: FDDB090 — Format Placeholder Count Mismatch

**Category:** New Feature Documentation

### File: Oproto.FluentDynamoDb.SourceGenerator/Diagnostics/DiagnosticDescriptors.cs

**Before:**
No `FDDB090` diagnostic existed.

**After:**
```csharp
// FDDB090 is emitted when an explicit Format placeholder count doesn't match source property count
// Severity: Error
// Message: "Computed property '{0}' has format '{1}' with {2} placeholders but {3} source properties"
```

**Reason:** Compile-time validation of format string correctness. When a user specifies an explicit `Format` on a `ComputedAttribute`, the source generator now verifies that the number of positional placeholders (`{0}`, `{1}`, etc.) matches the number of declared source properties, and emits an error diagnostic if they don't match.

---

## [2026-07-05]

### New Documentation: Computed Field Updates

**Category:** New Feature Documentation

### File: docs/core-features/ComputedFieldUpdates.md

**Description:** Added comprehensive documentation for the computed field update model redesign. Documents the source-property-based update pattern (setting source properties to trigger automatic recomputation of computed field values), update model property exclusions (key properties, extracted-of-keys, source-of-key-computed excluded at compile time), direct assignment as an alternative, and the three new runtime diagnostics (FDDB071, FDDB072, FDDB073). Includes complete examples for GSI key updates via source properties, multiple independent computed fields, conditional updates, and best practices.

**Key Sections:**
- Update Model Property Exclusions — what's included/excluded and why
- Source-Property-Based Updates — automatic recomputation pattern with prefix handling
- Direct Assignment — alternative approach for pre-computed values
- Diagnostics (FDDB071, FDDB072, FDDB073) — causes, messages, and fixes
- Examples — GSI key updates, multiple computed fields, conditional patterns
- Best Practices — prefer source properties, local variables, don't mix approaches

**Before (runtime error):**
```csharp
// Previously, setting key properties threw at runtime
.Set(x => new ProductUpdateModel { Pk = "new-value" })
// Threw InvalidUpdateOperationException at runtime
```

**After (compile-time error):**
```csharp
// Now, key properties are excluded from the update model entirely
// .Set(x => new ProductUpdateModel { Pk = "new-value" })
// ↑ Compile error: ProductUpdateModel does not contain 'Pk'

// Source-property-based update for non-key computed fields:
.Set(x => new ProductUpdateModel { Status = "Active", Region = "US-East" })
// Automatically generates: SET #gsi1pk = :p0 (value: "Active#US-East")
```

**Reason:** New feature enables type-safe computed field updates with automatic recomputation, replacing manual string concatenation and preventing common bugs (partial updates, mixed assignment, entity parameter references).

## [2026-06-23]

### New Documentation: Put Key Prefix Automatic Application

**Category:** Added

### File: docs/core-features/PutKeyPrefixBehavior.md

**Description:** Added documentation explaining automatic key prefix application during Put operations. Covers how Auto mode detects and applies prefixes to key properties, how Value mode always prepends the prefix, how Raw mode passes key values unchanged, computed key exclusion, and per-call `WithKeyMode(KeyInputMode)` overrides. Includes code examples for each mode and migration guidance for existing users.

**Before:**
```csharp
// Manual prefix construction required before Put
var order = new Order
{
    Pk = Order.Keys.Pk(orderId),  // "ORDER#12345"
    Sk = Order.Keys.Sk(lineId),   // "LINE#abc"
    Total = 99.99m
};
await table.Orders.Put(order).PutAsync();
```

**After:**
```csharp
// Auto mode applies prefix automatically during Put serialization
var order = new Order
{
    Pk = orderId,   // Automatically becomes "ORDER#12345"
    Sk = lineId,    // Automatically becomes "LINE#abc"
    Total = 99.99m
};
await table.Orders.Put(order).PutAsync();
```

**Reason:** Put operations now automatically apply configured key prefixes during serialization based on the resolved `KeyInputMode`. This eliminates the most common source of bugs for new library users who forgot to call `Entity.Keys.Pk(value)` before Put operations. Existing code using `Entity.Keys.Pk(value)` continues to work unchanged because Auto mode detects the prefix is already present and passes through.

## [2026-07-03]

### New Documentation: Computed Key Typed Parameter Overloads

**Category:** New Feature Documentation

### File: docs/core-features/ComputedKeyOverloads.md

**Description:** Added comprehensive documentation for the new typed parameter convenience overloads generated for entities with computed keys. Documents when overloads are generated vs. skipped, before/after patterns, parameter type resolution, computed key with prefix handling, both-keys-computed scenarios, consistency across CRUD methods, table-level overloads, and the relationship with KeyInputMode.

### Updated Documentation: KeyInputMode Per-Call Parameter on Generated Accessors

**Category:** New Feature Documentation

### File: docs/core-features/KeyInputMode.md

**Description:** Added "Per-Call KeyInputMode Parameter on Generated Accessors" section documenting when the `KeyInputMode mode` parameter appears on generated accessor methods, its position in the signature, per-call override examples for Auto/Value/Raw modes, propagation to convenience async methods and table-level methods, and interaction with prefix configuration on individual keys.

## [2026-06-19]

### Non-String Key Type Support — Bugfix Clarification

**Category:** Clarification

**Summary:** Added documentation clarifying that non-string key types (enum, int, long, Guid, DateTime, DateOnly, TimeOnly, and nullable value types) are fully supported as partition keys and sort keys when they have no prefix and are not computed. Previously, the source generator produced uncompilable code for these configurations. The fix ensures correct `AttributeValue` construction in generated accessor methods.

### File: docs/core-features/EntityDefinition.md

**Change:** Added "Non-String Key Types" section documenting support for entities with non-string partition/sort key types (enum, int, Guid, DateTime, etc.) without prefixes. Includes examples showing that the source generator correctly handles type-appropriate DynamoDB serialization (numeric types as `N`, string/enum/Guid/date types as `S`).

**Reason:** The source generator previously produced uncompilable code (CS1503 errors) for entities with non-string key types that had no prefix and were not computed. After the bugfix, non-string keys are a first-class supported pattern that should be documented.

### Tautological Exclusion Guard Detection — New Diagnostic (DISC006)

**Category:** Clarification

**Summary:** Added documentation for the new DISC006 diagnostic to the "Overlapping Pattern Resolution" section in `docs/advanced-topics/Discriminators.md`. DISC006 fires when a computed exclusion guard is tautological — identical to the entity's own positive match criterion — which would make `MatchesEntity` always return `false`.

### File: docs/advanced-topics/Discriminators.md

**Change:** Updated the "Compile-Time Diagnostics" table to include DISC006 (Error severity). Added a complete example showing when DISC006 fires (Contains-strategy entity `*#ROLE#*` overlapping with Complex-strategy entity `USER#*#ROLE#*`), an explanation of why this happens, and resolution steps (use StartsWith instead of Contains, use ExactMatch, or redesign key structure).

**Reason:** New source generator bugfix detects tautological exclusion guards at compile time (emitting DISC006 error) instead of silently generating unreachable code. Users encountering this diagnostic need to understand what it means and how to fix their discriminator patterns.

## [2026-06-20]

### Overlapping Discriminator Pattern Resolution — New Feature Documentation

**Category:** Clarification

**Summary:** Added a new "Overlapping Pattern Resolution" section to `docs/advanced-topics/Discriminators.md` documenting the most-specific pattern matching feature for overlapping discriminator patterns on multi-entity tables.

### File: docs/advanced-topics/Discriminators.md

**Change:** Added comprehensive "Overlapping Pattern Resolution" section covering:
- How specificity scoring works (split on `*`, count non-empty literal segments)
- ExactMatch always wins precedence
- Complete Invoice/InvoiceLine hierarchy example without `entity_type` attribute
- Generated exclusion guard code examples
- DISC004 (error), DISC005 (info), and DISC006 (error) compile-time diagnostics
- When overlap resolution does and does not apply

**Reason:** New source generator feature enables automatic disambiguation of overlapping discriminator patterns using compile-time specificity analysis. Users need to understand how the feature works, what diagnostics they may encounter, and how to resolve DISC004 ambiguity errors and DISC006 tautological exclusion errors.

## [2026-06-16]

### MatchesEntity Three-Tier Discrimination — Behavioral Fix

**Category:** Clarification

**Summary:** Added warnings and best practices to `docs/advanced-topics/Discriminators.md` and `docs/advanced-topics/MultiEntityTables.md` documenting that multi-entity tables without discriminator configuration will only check key attribute presence for entity type filtering. Without a discriminator, items from different entity types sharing the same key structure may pass the `MatchesEntity` check, leading to wrong-type hydration.

### File: docs/advanced-topics/Discriminators.md

**Change:** Added "Best Practice 6: Always Configure Discriminators on Multi-Entity Tables" section with a prominent warning block explaining the Tier 3 behavior, code examples showing the risky pattern vs the correct pattern, and guidance that single-entity tables do not need discriminators.

**Reason:** The `MatchesEntity` method now uses a three-tier approach. Tier 3 (multi-entity without discriminator) only checks key attributes — users need to understand this tradeoff and configure discriminators explicitly.

### File: docs/advanced-topics/MultiEntityTables.md

**Change:** Added "Best Practice 7: Always Configure Discriminators" section with a warning block and code example, cross-linking to the Discriminators guide.

**Reason:** Multi-entity table users should be warned at the point where they're configuring multi-entity tables, not only in the discriminator-specific docs.

## [2026-04-30]

### Index Attribute Redesign — Breaking API Change

**Category:** Pattern Update

**Summary:** All documentation files referencing `[GlobalSecondaryIndex]` and `[LocalSecondaryIndex]` have been updated to use the new `[GsiPartitionKey]`, `[GsiSortKey]`, and `[LsiSortKey]` attributes. This is a breaking API change — the old attributes have been removed entirely.

**Reason:** The old `[GlobalSecondaryIndex]` attribute required `IsPartitionKey = true` or `IsSortKey = true` boolean flags, which were error-prone. The new attributes encode the key role and index type directly in the attribute name, making misconfiguration impossible. New diagnostic codes DYNDB120–DYNDB127 have been added for compile-time validation of index attribute configurations.

### File: docs/advanced-topics/GlobalSecondaryIndexes.md

**Before:**
```csharp
[GlobalSecondaryIndex("status-index", IsPartitionKey = true)]
[DynamoDbAttribute("status")]
public string Status { get; set; } = string.Empty;

[GlobalSecondaryIndex("status-index", IsSortKey = true)]
[DynamoDbAttribute("createdAt")]
public DateTime CreatedAt { get; set; }
```

**After:**
```csharp
[GsiPartitionKey("status-index")]
[DynamoDbAttribute("status")]
public string Status { get; set; } = string.Empty;

[GsiSortKey("status-index")]
[DynamoDbAttribute("createdAt")]
public DateTime CreatedAt { get; set; }
```

**Reason:** Replaced `[GlobalSecondaryIndex]` with `[GsiPartitionKey]` and `[GsiSortKey]`. Replaced `[LocalSecondaryIndex]` with `[LsiSortKey]`.

### File: docs/reference/AttributeReference.md

**Before:**
```csharp
[GlobalSecondaryIndex("index-name", IsPartitionKey = true)]
[LocalSecondaryIndex("index-name")]
```

**After:**
```csharp
[GsiPartitionKey("index-name")]
[GsiSortKey("index-name")]
[LsiSortKey("index-name")]
```

**Reason:** Replaced `[GlobalSecondaryIndex]` and `[LocalSecondaryIndex]` sections with `[GsiPartitionKey]`, `[GsiSortKey]`, and `[LsiSortKey]` sections.

### File: docs/QUICK_REFERENCE.md

**Before:**
```csharp
[GlobalSecondaryIndex("gsi1", IsPartitionKey = true)]
```

**After:**
```csharp
[GsiPartitionKey("gsi1")]
```

**Reason:** Updated GSI/LSI attribute examples to new syntax.

### File: docs/DeveloperGuide.md

**Before:**
```csharp
[GlobalSecondaryIndex("status-index", IsPartitionKey = true)]
```

**After:**
```csharp
[GsiPartitionKey("status-index")]
```

**Reason:** Updated index attribute examples to new syntax.

### File: docs/reference/AdoptionGuide.md

**Before:**
```csharp
[GlobalSecondaryIndex("gsi1", IsPartitionKey = true)]
```

**After:**
```csharp
[GsiPartitionKey("gsi1")]
```

**Reason:** Updated index attribute examples to new syntax.

### File: docs/reference/Troubleshooting.md

**Before:**
```csharp
[GlobalSecondaryIndex("index-name", IsPartitionKey = true)]
```

**After:**
```csharp
[GsiPartitionKey("index-name")]
```

**Reason:** Updated index attribute examples to new syntax.

### File: docs/core-features/EntityDefinition.md

**Before:**
```csharp
[GlobalSecondaryIndex("gsi1", IsPartitionKey = true)]
```

**After:**
```csharp
[GsiPartitionKey("gsi1")]
```

**Reason:** Updated GSI/LSI attribute examples to new syntax.

### File: docs/getting-started/FirstEntity.md, docs/getting-started/SingleEntityTables.md

**Before:**
```csharp
[GlobalSecondaryIndex("status-index", IsPartitionKey = true)]
```

**After:**
```csharp
[GsiPartitionKey("status-index")]
```

**Reason:** Updated getting-started examples to new index attribute syntax.

### File: docs/advanced-topics/MultiEntityTables.md, docs/advanced-topics/Discriminators.md

**Before:**
```csharp
[GlobalSecondaryIndex("gsi1", IsPartitionKey = true, DiscriminatorProperty = "entityType")]
```

**After:**
```csharp
[GsiPartitionKey("gsi1", DiscriminatorProperty = "entityType")]
```

**Reason:** Updated multi-entity and discriminator examples to new syntax. Discriminator properties remain on `[GsiPartitionKey]`.

### File: docs/advanced-topics/SchemaValidation.md, docs/advanced-topics/TableCreation.md

**Before:**
```csharp
[GlobalSecondaryIndex("gsi1", IsPartitionKey = true)]
[LocalSecondaryIndex("lsi1")]
```

**After:**
```csharp
[GsiPartitionKey("gsi1")]
[LsiSortKey("lsi1")]
```

**Reason:** Updated schema validation and table creation examples. Added new diagnostic codes DYNDB120–DYNDB127 for index attribute validation.

## [2026-03-31]

### File: docs/advanced-topics/FieldLevelSecurity.md

**Category:** API Correction

**Before:**
```csharp
var encryptorOptions = new AwsEncryptionSdkOptions
{
    EnableCaching = true,
    DefaultCacheTtlSeconds = 300,  // 5 minutes
    MaxMessagesPerDataKey = 100,
    MaxBytesPerDataKey = 100 * 1024 * 1024  // 100 MB
};
```

**After:**
```csharp
var encryptorOptions = new AwsEncryptionSdkOptions
{
    EnableCaching = true
};
```

**Reason:** Removed `DefaultCacheTtlSeconds`, `MaxMessagesPerDataKey`, `MaxBytesPerDataKey`, and `CacheEntryCapacity` properties from `AwsEncryptionSdkOptions`. The AWS Encryption SDK for .NET does not support data key caching, so these properties were non-functional. Since the API is unreleased, they were removed entirely rather than deprecated. The `AwsEncryptionSdkOptions` API reference section was also updated to reflect the current class shape. The `EncryptedAttribute.CacheTtlSeconds` doc comment was updated to remove the reference to the deleted `AwsEncryptionSdkOptions.DefaultCacheTtlSeconds`. Troubleshooting section updated to remove suggestion to increase `DefaultCacheTtlSeconds`.

### File: docs/core-features/Configuration.md

**Category:** API Correction

**Before:**
```csharp
var encryptorOptions = new AwsEncryptionSdkOptions
{
    EnableCaching = true,
    DefaultCacheTtlSeconds = 300,
    MaxMessagesPerDataKey = 1000
};
```

**After:**
```csharp
var encryptorOptions = new AwsEncryptionSdkOptions
{
    EnableCaching = true
};
```

**Reason:** Same as above — removed references to deleted `AwsEncryptionSdkOptions` properties.

## [2026-01-20]

### Fresh Start - External Sources Synchronized

**Category:** Documentation Reset

**Summary:** This documentation changelog has been truncated to provide a fresh start. All external documentation sources (e.g., fluentdynamodb.dev) have been synchronized with the current state of the repository documentation.

**Changes Applied:**
- String Comparison Operators (`CompareTo()`) documentation added to Lambda Expressions
- Dynamic Fields Enhancements (prefix-based operations, typed Map operations, bulk operations)
- DateOnly and TimeOnly serialization documentation
- Key Condition Shortcuts for Put, Update, and Delete operations
- Empty Expression Handling documentation
- NoUpdate() method and null behavior change documentation
- SetAt/RemoveAt extension methods for list operations

**Reason:** Previous changelog entries have been applied to all derived documentation. Starting fresh reduces file size and improves maintainability while ensuring all documentation sources are in sync.

## [2025-07-14]

### New Documentation

### File: docs/core-features/KeyInputMode.md

**Description:** Added comprehensive documentation for the new `KeyInputMode` enum and its integration with `FluentDynamoDbOptions`. Documents all four modes (Default, Auto, Value, Raw), configuration options, examples for each mode, and migration guidance for existing users.

**Category:** New Feature Documentation
