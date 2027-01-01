---
title: "Batch Operations"
category: "core-features"
order: 5
keywords: ["batch", "batch get", "batch write", "bulk operations", "performance", "unprocessed items"]
related: ["BasicOperations.md", "QueryingData.md", "Transactions.md", "../advanced-topics/PerformanceOptimization.md"]
---

[Documentation](../README.md) > [Core Features](README.md) > Batch Operations

# Batch Operations

[Previous: Expression Formatting](ExpressionFormatting.md) | [Next: Transactions](Transactions.md)

---

Batch operations allow you to read or write multiple items in a single request, significantly improving performance and reducing API calls compared to individual operations. This guide covers batch get and batch write operations with best practices for handling unprocessed items.

## Overview

DynamoDB provides two batch operations:

**BatchGetItem:**
- Retrieve up to 100 items or 16MB of data
- Read from one or more tables
- Items retrieved in parallel
- Supports projection expressions and consistent reads

**BatchWriteItem:**
- Put or delete up to 25 items
- Write to one or more tables
- Operations processed in parallel
- No conditional expressions supported

## Example Entities

The examples on this page use the entities below. Each entity has its own table, so the source generator creates `UsersTable`, `OrdersTable`, `AccountsTable`, `ProductsTable` and `AuditTable`. The variables `userTable`, `orderTable`, `accountTable`, `productTable` and `auditTable` hold instances of these tables.

```csharp fixture=batch-transactions
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
}

[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;
}

[DynamoDbTable("accounts")]
public partial class Account
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;
}

[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
}

[DynamoDbTable("audit")]
public partial class AuditEntry
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AuditId { get; set; } = Guid.NewGuid().ToString();
}
```

## Quick Start

The new batch API uses static entry points and reuses existing request builders:

```csharp fixture=batch-transactions
// Batch write
await DynamoDbBatch.Write
    .Add(userTable.Put(user1))
    .Add(userTable.Put(user2))
    .Add(orderTable.Delete(customerId, orderId))
    .ExecuteAsync();

// Batch get with deserialization
var (user, order) = await DynamoDbBatch.Get
    .Add(userTable.Get(userId))
    .Add(orderTable.Get(customerId, orderId))
    .ExecuteAndMapAsync<User, Order>();
```


## Batch Get Operations

Batch get operations retrieve multiple items efficiently in a single request.

### Basic Batch Get

```csharp fixture=batch-transactions
// Get multiple users
var response = await DynamoDbBatch.Get
    .Add(userTable.Get("user1"))
    .Add(userTable.Get("user2"))
    .Add(userTable.Get("user3"))
    .ExecuteAsync();

// Deserialize items
var users = response.GetItemsRange<User>(0, 2);
foreach (var user in users)
{
    if (user != null)
    {
        Console.WriteLine($"User: {user.Name}");
    }
}
```

### ExecuteAndMapAsync - Tuple Destructuring

For convenience with small numbers of items, use `ExecuteAndMapAsync`:

```csharp fixture=batch-transactions
// 2 items
var (user, order) = await DynamoDbBatch.Get
    .Add(userTable.Get(userId))
    .Add(orderTable.Get(customerId, orderId))
    .ExecuteAndMapAsync<User, Order>();

// 3 items
var (owner, account, latestOrder) = await DynamoDbBatch.Get
    .Add(userTable.Get(userId))
    .Add(accountTable.Get(accountId))
    .Add(orderTable.Get(customerId, orderId))
    .ExecuteAndMapAsync<User, Account, Order>();

// Up to 8 items supported
```


### Response Deserialization Methods

The `BatchGetResponse` provides multiple ways to deserialize items:

```csharp fixture=batch-transactions
var response = await DynamoDbBatch.Get
    .Add(userTable.Get("user1"))
    .Add(userTable.Get("user2"))
    .Add(userTable.Get("user3"))
    .Add(orderTable.Get("customer123", "order1"))
    .ExecuteAsync();

// Get single item by index
var user1 = response.GetItem<User>(0);

// Get multiple items of same type by indices
var users = response.GetItems<User>(0, 1, 2);

// Get contiguous range of items
var allUsers = response.GetItemsRange<User>(0, 2); // indices 0, 1, 2

// Get item from different table
var order = response.GetItem<Order>(3);

// Check total count
Console.WriteLine($"Retrieved {response.Count} items");

// Check for unprocessed keys
if (response.HasUnprocessedKeys)
{
    Console.WriteLine($"Warning: {response.UnprocessedKeys.Count} tables have unprocessed keys");
    // Implement retry logic
}
```

### Batch Get with Composite Keys

```csharp fixture=batch-transactions
// Using source-generated methods (no generic parameters)
var response = await DynamoDbBatch.Get
    .Add(orderTable.Get("customer123", "order1"))
    .Add(orderTable.Get("customer123", "order2"))
    .Add(orderTable.Get("customer456", "order3"))
    .ExecuteAsync();

var orders = response.GetItemsRange<Order>(0, 2);
```


### Batch Get with Projection

Retrieve only specific attributes to reduce data transfer:

```csharp fixture=batch-transactions
// "name" is a DynamoDB reserved word, so it is written as the alias "#name"
var response = await DynamoDbBatch.Get
    .Add(userTable.Get("user1").WithProjection("#name, email").WithAttribute("#name", "name"))
    .Add(userTable.Get("user2").WithProjection("#name, email").WithAttribute("#name", "name"))
    .Add(userTable.Get("user3").WithProjection("#name, email").WithAttribute("#name", "name"))
    .ExecuteAsync();

var users = response.GetItemsRange<User>(0, 2);
```

### Batch Get with Consistent Reads

```csharp fixture=batch-transactions
var response = await DynamoDbBatch.Get
    .Add(userTable.Get("user1").UsingConsistentRead())
    .Add(userTable.Get("user2").UsingConsistentRead())
    .ExecuteAsync();

var users = response.GetItemsRange<User>(0, 1);
```

**Note:** Consistent reads consume twice the read capacity. Use them only when you need the most up-to-date data.

### Batch Get from Multiple Tables

```csharp fixture=batch-transactions
var response = await DynamoDbBatch.Get
    .Add(userTable.Get("user123"))
    .Add(userTable.Get("user456"))
    .Add(orderTable.Get("customer123", "order1"))
    .Add(productTable.Get("prod789"))
    .ExecuteAsync();

// Items are returned in the order they were added
var user1 = response.GetItem<User>(0);
var user2 = response.GetItem<User>(1);
var order = response.GetItem<Order>(2);
var product = response.GetItem<Product>(3);
```


## Batch Write Operations

Batch write operations put or delete multiple items in a single request.

### Basic Batch Put

```csharp fixture=batch-transactions
var users = new List<User>
{
    new User { UserId = "user1", Name = "Alice", Email = "alice@example.com" },
    new User { UserId = "user2", Name = "Bob", Email = "bob@example.com" },
    new User { UserId = "user3", Name = "Charlie", Email = "charlie@example.com" }
};

await DynamoDbBatch.Write
    .Add(userTable.Put(users[0]))
    .Add(userTable.Put(users[1]))
    .Add(userTable.Put(users[2]))
    .ExecuteAsync();
```

### Basic Batch Delete

```csharp fixture=batch-transactions
await DynamoDbBatch.Write
    .Add(userTable.Delete("user1"))
    .Add(userTable.Delete("user2"))
    .Add(userTable.Delete("user3"))
    .ExecuteAsync();
```

### Mixed Put and Delete Operations

```csharp fixture=batch-transactions
await DynamoDbBatch.Write
    // Add new users
    .Add(userTable.Put(user1))
    .Add(userTable.Put(user2))
    
    // Delete old users
    .Add(userTable.Delete("oldUser1"))
    .Add(userTable.Delete("oldUser2"))
    .ExecuteAsync();
```

### Batch Write to Multiple Tables

```csharp fixture=batch-transactions
await DynamoDbBatch.Write
    .Add(userTable.Put(user))
    .Add(orderTable.Put(order))
    .Add(auditTable.Put(auditEntry))
    .ExecuteAsync();
```

### Batch Delete with Composite Keys

```csharp fixture=batch-transactions
// Using source-generated methods
await DynamoDbBatch.Write
    .Add(orderTable.Delete("customer123", "order1"))
    .Add(orderTable.Delete("customer123", "order2"))
    .Add(orderTable.Delete("customer456", "order3"))
    .ExecuteAsync();
```


## Handling Unprocessed Items

DynamoDB may not process all items in a batch request due to capacity limits or other constraints. Always check for and handle unprocessed items.

### Checking for Unprocessed Items

```csharp fixture=batch-transactions
// Batch get
var getResponse = await DynamoDbBatch.Get
    .Add(userTable.Get("user1"))
    .Add(userTable.Get("user2"))
    .ExecuteAsync();

if (getResponse.HasUnprocessedKeys)
{
    Console.WriteLine($"Unprocessed keys in {getResponse.UnprocessedKeys.Count} tables");
    // Implement retry logic
}

// Batch write
var writeResponse = await DynamoDbBatch.Write
    .Add(userTable.Put(user1))
    .Add(userTable.Put(user2))
    .ExecuteAsync();

if (writeResponse.UnprocessedItems.Count > 0)
{
    Console.WriteLine($"Unprocessed items in {writeResponse.UnprocessedItems.Count} tables");
    // Implement retry logic
}
```

### Retry Logic with Exponential Backoff

`BatchGetResponse` is index based and cannot be constructed outside the library, so a retry works on the raw SDK response. Resend the unprocessed keys with the DynamoDB client and collect the returned items:

```csharp fixture=batch-transactions
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Requests;

async Task<Dictionary<string, List<Dictionary<string, AttributeValue>>>> RetryUnprocessedKeys(
    IAmazonDynamoDB dynamoDb,
    BatchGetResponse response,
    int maxRetries = 3)
{
    // Items of the first call, grouped by table name
    var items = response.RawResponse.Responses
        .ToDictionary(r => r.Key, r => new List<Dictionary<string, AttributeValue>>(r.Value));

    var unprocessedKeys = response.UnprocessedKeys;
    var retryCount = 0;

    while (unprocessedKeys.Count > 0 && retryCount < maxRetries)
    {
        // Exponential backoff: 100ms, 200ms, 400ms
        var delayMs = 100 * (int)Math.Pow(2, retryCount);
        await Task.Delay(delayMs);

        Console.WriteLine($"Retry {retryCount + 1}: unprocessed keys remaining");

        var retryResponse = await dynamoDb.BatchGetItemAsync(new BatchGetItemRequest
        {
            RequestItems = unprocessedKeys
        });

        foreach (var (tableName, tableItems) in retryResponse.Responses)
        {
            if (!items.TryGetValue(tableName, out var existing))
            {
                items[tableName] = existing = new List<Dictionary<string, AttributeValue>>();
            }
            existing.AddRange(tableItems);
        }

        unprocessedKeys = retryResponse.UnprocessedKeys;
        retryCount++;
    }

    if (unprocessedKeys.Count > 0)
    {
        Console.WriteLine($"Failed to process all items after {maxRetries} retries");
    }

    return items;
}

// Usage
var response = await DynamoDbBatch.Get
    .Add(userTable.Get("user1"))
    .Add(userTable.Get("user2"))
    .ExecuteAsync();

var allItems = await RetryUnprocessedKeys(client, response);
```

The retried items are raw attribute dictionaries. Convert them with the generated `User.FromDynamoDb<User>(item)` method when you need entities.


## Client Configuration

The batch builders automatically infer the DynamoDB client from the first request builder, or you can explicitly specify it.

### Automatic Client Inference

```csharp fixture=batch-transactions
// Client is automatically extracted from userTable
await DynamoDbBatch.Write
    .Add(userTable.Put(user))
    .Add(orderTable.Put(order))
    .ExecuteAsync();
```

### Explicit Client with WithClient()

```csharp fixture=batch-transactions
using Amazon;
using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb;

// A client with narrower permissions, for example one created from STS credentials
// (see [Scoped Security](../advanced-topics/ScopedSecurity.md))
var scopedClient = new AmazonDynamoDBClient(RegionEndpoint.USEast1);

await DynamoDbBatch.Write
    .WithClient(scopedClient)
    .Add(userTable.Put(user))
    .Add(orderTable.Put(order))
    .ExecuteAsync();
```

### Client as ExecuteAsync Parameter

```csharp fixture=batch-transactions
var otherClient = new AmazonDynamoDBClient();

await DynamoDbBatch.Write
    .Add(userTable.Put(user))
    .ExecuteAsync(otherClient); // Highest precedence
```

### Client Precedence

The client is determined in this order (highest to lowest precedence):

1. **ExecuteAsync parameter** - `ExecuteAsync(client)`
2. **Explicit WithClient()** - `.WithClient(client)`
3. **Inferred from first builder** - Extracted automatically

See [Transactions](Transactions.md#client-configuration) for more details on client configuration.


## Batch Limits and Validation

### Size Limits

**BatchGetItem:**
- Maximum 100 items per request
- Maximum 16MB of data per request
- Items retrieved in parallel

**BatchWriteItem:**
- Maximum 25 put or delete operations per request
- Each item can be up to 400KB
- Operations processed in parallel

### Validation Errors

The batch builder validates the operation count when `ExecuteAsync()` is called and throws an `InvalidOperationException` before it sends anything to DynamoDB:

```csharp fixture=batch-transactions
// Too many write operations
try
{
    var batch = DynamoDbBatch.Write;
    for (int i = 0; i < 26; i++)
    {
        batch.Add(userTable.Put(new User { UserId = $"user{i}" }));
    }
    await batch.ExecuteAsync();
}
catch (InvalidOperationException ex)
{
    // "Batch contains 26 operations, but DynamoDB supports a maximum of 25 operations per batch. Consider splitting your operations into multiple batches or using chunking logic."
}

// Too many get operations
try
{
    var batch = DynamoDbBatch.Get;
    for (int i = 0; i < 101; i++)
    {
        batch.Add(userTable.Get($"user{i}"));
    }
    await batch.ExecuteAsync();
}
catch (InvalidOperationException ex)
{
    // "Batch contains 101 operations, but DynamoDB supports a maximum of 100 operations per batch. Consider splitting your operations into multiple batches or using chunking logic."
}
```


## Batch-Level Configuration

Configure batch-level settings that apply to the entire batch:

### Return Consumed Capacity

```csharp fixture=batch-transactions
var response = await DynamoDbBatch.Write
    .Add(userTable.Put(user1))
    .Add(userTable.Put(user2))
    .ReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL)
    .ExecuteAsync();

// Check capacity consumption
if (response.ConsumedCapacity != null)
{
    foreach (var capacity in response.ConsumedCapacity)
    {
        Console.WriteLine($"Table: {capacity.TableName}");
        Console.WriteLine($"Capacity: {capacity.CapacityUnits} units");
    }
}
```

### Return Item Collection Metrics

```csharp fixture=batch-transactions
var response = await DynamoDbBatch.Write
    .Add(userTable.Put(user))
    .ReturnItemCollectionMetrics()
    .ExecuteAsync();

// Check item collection metrics
if (response.ItemCollectionMetrics != null)
{
    foreach (var metric in response.ItemCollectionMetrics)
    {
        Console.WriteLine($"Table: {metric.Key}");
    }
}
```


## Encryption Support

Field encryption works automatically in batch write operations when putting entities with encrypted fields:

```csharp fixture=batch-transactions
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string SocialSecurityNumber { get; set; } = string.Empty;
}

// Register the encryptor once, when the table is created
var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
var userTable = new UsersTable(client, "users", options);

var user = new User
{
    UserId = "user123",
    SocialSecurityNumber = "123-45-6789"
};

await DynamoDbBatch.Write
    .Add(userTable.Put(user)) // The encrypted entity is serialized with the table's IFieldEncryptor
    .ExecuteAsync();
```

**How it works:**
1. `Put(entity)` records the entity on the put builder
2. When the entity is serialized (while it is added to the batch, or at the start of `ExecuteAsync()` for entities that need asynchronous work such as blob storage), the `[Encrypted]` fields are encrypted with the table's `IFieldEncryptor`
3. The batch sends the serialized item as is
4. No additional encryption is needed during batch execution

**Error handling:**
```csharp fixture=batch-transactions
try
{
    await DynamoDbBatch.Write
        .Add(userTable.Put(user))
        .ExecuteAsync();
}
catch (InvalidOperationException ex)
{
    // "Property SocialSecurityNumber is marked with [Encrypted] but no IFieldEncryptor is configured. ..."
}
```


### Reading Encrypted and Blob Entities

An entity with `[Encrypted]` or `[BlobStorage]` properties is read with the async methods of the response. They decrypt with the table's `IFieldEncryptor` and load blobs with the table's blob storage provider. Each item is read with the options of the table whose `Get` requested it, so one call can mix tables that have different encryptors or blob providers. `ExecuteAndMapAsync` already uses them, so it needs no change.

```csharp fixture=batch-transactions
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string SocialSecurityNumber { get; set; } = string.Empty;
}
// ExecuteAndMapAsync decrypts the entity
var (first, second) = await DynamoDbBatch.Get
    .Add(userTable.Get("user123"))
    .Add(userTable.Get("user456"))
    .ExecuteAndMapAsync<User, User>();
// Or read from the response by index
var response = await DynamoDbBatch.Get
    .Add(userTable.Get("user123"))
    .Add(userTable.Get("user456"))
    .ExecuteAsync();
var decrypted = await response.GetItemAsync<User>(0);
var range = await response.GetItemsRangeAsync<User>(0, 1);
```

| Sync method | Async twin |
|-------------|------------|
| `GetItem<T>(index)` | `GetItemAsync<T>(index, cancellationToken)` |
| `GetItems<T>(params int[] indices)` | `GetItemsAsync<T>(indices, cancellationToken)` |
| `GetItemsRange<T>(start, end)` | `GetItemsRangeAsync<T>(start, end, cancellationToken)` |

The sync methods still serve entities without encrypted or blob properties. Called for an entity that needs the async twin, a sync method throws `DynamoDbMappingException` and its message names the twin to call. The ambient `DynamoDbOperationContext.EncryptionContextId` is read when the async method runs, so set it in the flow that calls `GetItemAsync`. The analyzer `DYNDB147` reports a call of a sync method with such an entity at build time and names the twin: see [DYNDB147](../diagnostics/DYNDB/DYNDB147.md).

## Performance Considerations

### Chunking Large Batches

```csharp fixture=batch-transactions
async Task BatchWriteInChunks<T>(
    List<T> items,
    Func<T, PutItemRequestBuilder<T>> putBuilder,
    int chunkSize = 25)
    where T : class, IDynamoDbEntity
{
    // Split into chunks of 25 (BatchWriteItem limit)
    for (int i = 0; i < items.Count; i += chunkSize)
    {
        var chunk = items.Skip(i).Take(chunkSize).ToList();

        var batch = DynamoDbBatch.Write;
        foreach (var item in chunk)
        {
            batch.Add(putBuilder(item));
        }

        var response = await batch.ExecuteAsync();

        // Handle unprocessed items
        if (response.UnprocessedItems.Count > 0)
        {
            Console.WriteLine($"Chunk {i / chunkSize + 1}: unprocessed items");
            // Implement retry logic
        }
    }
}

// Usage
var allUsers = new List<User>();
await BatchWriteInChunks(allUsers, u => userTable.Put(u));
```

### Parallel Batch Operations

```csharp fixture=batch-transactions
async Task ParallelBatchWrite<T>(
    List<T> items,
    Func<T, PutItemRequestBuilder<T>> putBuilder,
    int maxParallel = 4)
    where T : class, IDynamoDbEntity
{
    // Split into chunks
    var chunks = items
        .Select((item, index) => new { item, index })
        .GroupBy(x => x.index / 25)
        .Select(g => g.Select(x => x.item).ToList())
        .ToList();

    // Process chunks in parallel (with limit)
    var semaphore = new SemaphoreSlim(maxParallel);
    var tasks = chunks.Select(async chunk =>
    {
        await semaphore.WaitAsync();
        try
        {
            var batch = DynamoDbBatch.Write;
            foreach (var item in chunk)
            {
                batch.Add(putBuilder(item));
            }
            await batch.ExecuteAsync();
        }
        finally
        {
            semaphore.Release();
        }
    });

    await Task.WhenAll(tasks);
}

// Usage
await ParallelBatchWrite(new List<User>(), u => userTable.Put(u));
```


## Error Handling

### Common Exceptions

```csharp fixture=batch-transactions
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb;

try
{
    await DynamoDbBatch.Write
        .Add(userTable.Put(user1))
        .Add(userTable.Put(user2))
        .ExecuteAsync();
}
catch (ProvisionedThroughputExceededException ex)
{
    // Throughput exceeded - implement exponential backoff
    Console.WriteLine("Throughput exceeded, retry with backoff");
}
catch (ResourceNotFoundException ex)
{
    // Table doesn't exist
    Console.WriteLine($"Table not found: {ex.Message}");
}
catch (ItemCollectionSizeLimitExceededException ex)
{
    // Item collection too large (for tables with LSI)
    Console.WriteLine($"Item collection size limit exceeded: {ex.Message}");
}
catch (InvalidOperationException ex)
{
    // Raised by the batch builder before the request is sent (empty batch,
    // more than 25 writes or 100 reads, no client, builders with different clients)
    Console.WriteLine($"Invalid batch: {ex.Message}");
}
catch (AmazonDynamoDBException ex) when (ex.ErrorCode == "ValidationException")
{
    // DynamoDB rejected the request parameters
    Console.WriteLine($"Validation error: {ex.Message}");
}
```


## Best Practices

### 1. Always Handle Unprocessed Items

```csharp fixture=batch-transactions
// ✅ Good - handles unprocessed items
var response = await DynamoDbBatch.Write
    .Add(userTable.Put(user))
    .ExecuteAsync();
    
if (response.UnprocessedItems.Count > 0)
{
    // Retry with exponential backoff
}

// ❌ Avoid - ignores unprocessed items
await DynamoDbBatch.Write.Add(userTable.Put(user)).ExecuteAsync();
```

### 2. Use Projection Expressions

```csharp fixture=batch-transactions
// ✅ Good - only retrieve needed attributes
await DynamoDbBatch.Get
    .Add(userTable.Get("user123").WithProjection("#name, email").WithAttribute("#name", "name"))
    .ExecuteAsync();

// ❌ Avoid - retrieves all attributes
await DynamoDbBatch.Get
    .Add(userTable.Get("user123"))
    .ExecuteAsync();
```

### 3. Chunk Large Batches

```csharp fixture=batch-transactions
var allUsers = new List<User>(); // for example 500 users

// ✅ Good - chunks into batches of 25
foreach (var chunk in allUsers.Chunk(25))
{
    var chunkBatch = DynamoDbBatch.Write;
    foreach (var u in chunk)
    {
        chunkBatch.Add(userTable.Put(u));
    }
    await chunkBatch.ExecuteAsync();
}

// ❌ Avoid - trying to write more than 25 items
var batch = DynamoDbBatch.Write;
foreach (var u in allUsers) // Could be > 25 items
{
    batch.Add(userTable.Put(u));
}
await batch.ExecuteAsync(); // Throws InvalidOperationException
```

### 4. Monitor Capacity Consumption

```csharp fixture=batch-transactions
// ✅ Good - monitors capacity
var response = await DynamoDbBatch.Write
    .Add(userTable.Put(user))
    .ReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL)
    .ExecuteAsync();

// Check response
if (response.ConsumedCapacity != null)
{
    // Log or alert on high consumption
}
```


### 5. Use Batch Operations for Bulk Reads/Writes

```csharp fixture=batch-transactions
// ✅ Good - single batch request
await DynamoDbBatch.Get
    .Add(userTable.Get("user1"))
    .Add(userTable.Get("user2"))
    .Add(userTable.Get("user3"))
    .ExecuteAsync();

// ❌ Avoid - multiple individual requests
var userIds = new[] { "user1", "user2", "user3" };
foreach (var id in userIds)
{
    await userTable.Get(id).GetItemAsync();
}
```

### 6. Implement Exponential Backoff

```csharp fixture=batch-transactions
// ✅ Good - exponential backoff for retries
var retryCount = 2;
var delayMs = 100 * (int)Math.Pow(2, retryCount);
await Task.Delay(delayMs);

// ❌ Avoid - fixed delay or immediate retry
await Task.Delay(100); // Same delay every time
```

### 7. Use Source-Generated Methods

```csharp fixture=batch-transactions
// ✅ Good - no generic parameters, cleaner code
await DynamoDbBatch.Write
    .Add(userTable.Put(user))
    .Add(orderTable.Delete("customer123", "order456"))
    .ExecuteAsync();

// ⚠️ Acceptable - generic parameters required
await DynamoDbBatch.Write
    .Add(userTable.Put<User>().WithItem(user))
    .Add(orderTable.Delete<Order>().WithKey("pk", "customer123").WithKey("sk", "order456"))
    .ExecuteAsync();
```


## Batch Operations vs Transactions

**Use Batch Operations When:**
- You need to read/write many items efficiently
- Operations are independent (no atomicity required)
- You can handle partial failures
- Cost optimization is important (1x capacity vs 2x for transactions)

**Use Transactions When:**
- You need ACID guarantees
- Operations must succeed or fail together
- You need conditional writes across items
- Data consistency is critical

See [Transactions](Transactions.md) for transactional operations.

## Complete Example

Here's a comprehensive example with retry logic and error handling:

```csharp fixture=batch-transactions
public class BatchOperationService
{
    private readonly UsersTable _userTable;
    private readonly int _maxRetries = 3;
    
    public BatchOperationService(UsersTable userTable)
    {
        _userTable = userTable;
    }
    
    public async Task<List<User>> GetUsersInBatch(List<string> userIds)
    {
        var batch = DynamoDbBatch.Get;
        foreach (var userId in userIds)
        {
            batch.Add(_userTable.Get(userId).WithProjection("pk, #name, email").WithAttribute("#name", "name"));
        }
        
        var response = await batch
            .ReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL)
            .ExecuteAsync();
        
        // Log capacity consumption
        if (response.RawResponse.ConsumedCapacity != null)
        {
            var capacity = response.RawResponse.ConsumedCapacity.FirstOrDefault();
            Console.WriteLine($"Consumed {capacity?.CapacityUnits} RCUs");
        }
        
        // Deserialize all users
        var users = new List<User>();
        for (int i = 0; i < response.Count; i++)
        {
            var user = response.GetItem<User>(i);
            if (user != null)
            {
                users.Add(user);
            }
        }
        
        // Handle unprocessed keys
        if (response.HasUnprocessedKeys)
        {
            Console.WriteLine("Warning: Some keys were not processed");
            // Implement retry logic here
        }
        
        return users;
    }
    
    public async Task SaveUsersInBatch(List<User> users)
    {
        // Chunk into batches of 25
        for (int i = 0; i < users.Count; i += 25)
        {
            var chunk = users.Skip(i).Take(25).ToList();
            await SaveChunkWithRetry(chunk);
        }
    }
    
    private async Task SaveChunkWithRetry(List<User> chunk)
    {
        var retryCount = 0;
        
        while (retryCount <= _maxRetries)
        {
            var batch = DynamoDbBatch.Write;
            foreach (var user in chunk)
            {
                batch.Add(_userTable.Put(user));
            }
            
            var response = await batch
                .ReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL)
                .ExecuteAsync();
            
            // Log capacity consumption
            if (response.ConsumedCapacity != null)
            {
                var capacity = response.ConsumedCapacity.FirstOrDefault();
                Console.WriteLine($"Consumed {capacity?.CapacityUnits} WCUs");
            }
            
            // Check for unprocessed items
            if (response.UnprocessedItems.Count == 0)
            {
                break; // Success
            }
            
            if (retryCount < _maxRetries)
            {
                var delayMs = 100 * (int)Math.Pow(2, retryCount);
                Console.WriteLine($"Retry {retryCount + 1}: unprocessed items, waiting {delayMs}ms");
                await Task.Delay(delayMs);
                retryCount++;
            }
            else
            {
                throw new Exception($"Failed to save all users after {_maxRetries} retries");
            }
        }
    }
}
```

## Next Steps

- **[Transactions](Transactions.md)** - ACID transactions across items
- **[Performance Optimization](../advanced-topics/PerformanceOptimization.md)** - Optimize batch operations
- **[Error Handling](../reference/ErrorHandling.md)** - Handle batch operation errors
- **[Basic Operations](BasicOperations.md)** - Individual CRUD operations

---

[Previous: Expression Formatting](ExpressionFormatting.md) | [Next: Transactions](Transactions.md)

**See Also:**
- [Querying Data](QueryingData.md)
- [Entity Definition](EntityDefinition.md)
- [Troubleshooting](../reference/Troubleshooting.md)
