---
title: "Performance Optimization"
category: "advanced-topics"
order: 4
keywords: ["performance", "optimization", "capacity", "throughput", "latency", "cost", "efficiency"]
related: ["GlobalSecondaryIndexes.md", "CompositeEntities.md", "../core-features/QueryingData.md", "../core-features/BatchOperations.md"]
---

[Documentation](../README.md) > [Advanced Topics](README.md) > Performance Optimization

# Performance Optimization

[Previous: Scoped Security](ScopedSecurity.md) | [Next: Manual Patterns](ManualPatterns.md)

---

This guide covers performance optimization strategies for Oproto.FluentDynamoDb applications, including source generator benefits, query optimization, and capacity management.

## Source Generator Performance Benefits

### Zero Runtime Reflection

The source generator eliminates reflection overhead by generating mapping code at compile time:

```csharp
// Traditional approach (reflection-based, illustrative)
// Slow: Uses reflection to discover properties and convert values at runtime
// var item = ReflectionMapper.ToAttributeMap(user);

// Source generator approach (compile-time)
// Fast: Direct property access, no reflection
var item = User.ToDynamoDb(user);
```

**Performance Impact:**
- 10-100x faster serialization/deserialization
- No runtime type discovery
- Predictable performance characteristics
- AOT-compatible (Native AOT support)


### Pre-Allocated Collections

Generated code pre-allocates collections with exact capacity:

```csharp skip
// Generated code (optimized, abridged)
public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity)
{
    // Pre-allocated with exact capacity - no resizing needed
    var item = new Dictionary<string, AttributeValue>(10);
    
    item["pk"] = new AttributeValue { S = typedEntity.UserId };
    item["email"] = new AttributeValue { S = typedEntity.Email };
    // ... 8 more properties
    
    return item;
}
```

A hand-written mapping starts with an empty dictionary and grows as items are added:

```csharp
// Manual approach (slower)
var item = new Dictionary<string, AttributeValue>();  // Starts with capacity 0
item["pk"] = new AttributeValue { S = user.UserId };  // May resize
item["email"] = new AttributeValue { S = user.Email };  // May resize again
// ... multiple resizes as items are added
```

**Performance Impact:**
- Eliminates dictionary resizing
- Reduces memory allocations
- Improves throughput by 20-30%

### Aggressive Inlining

Generated methods use aggressive inlining for hot paths:

```csharp skip
[MethodImpl(MethodImplOptions.AggressiveInlining)]
public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity)
{
    // Method body inlined at call site
    // Eliminates method call overhead
}
```

**Performance Impact:**
- Eliminates method call overhead
- Enables further JIT optimizations
- Improves CPU cache utilization

### Compile-Time Type Safety

Type errors caught at compile time, not runtime:

```csharp
// Compile-time error (caught during build): the key parameter is a string
// await table.Users.Get(123).GetItemAsync();  // Error: cannot convert int to string

// Runtime error (discovered during execution): attribute names are plain strings
await table.Get<User>()
    .WithKey("userId", User.Keys.Pk("user123"))  // Compiles, fails at runtime: the key attribute is "pk"
    .GetItemAsync();
```

**Performance Impact:**
- No runtime type checking overhead
- Faster execution
- Fewer error handling paths

## Query Optimization

### Use Specific Partition Keys

**✅ Efficient: Specific partition key**
```csharp
// Reads from single partition
var orders = await table.Orders
    .Query(x => x.CustomerId == Order.Keys.Pk("customer123"))
    .ToListAsync();

// Consumed capacity: ~5 RCUs for 40KB of data
```

**❌ Inefficient: Scan entire table**
```csharp
// Reads entire table
// Note: Requires [Scannable] attribute on at least one entity of the table
var orders = await table.Scan<Order>()
    .WithFilter(x => x.CustomerId == Order.Keys.Pk("customer123"))
    .ToListAsync();

// Consumed capacity: 500+ RCUs for 4MB table
```

**Performance Impact:**
- 100x faster query times
- 100x lower capacity consumption
- Predictable latency

### Leverage Sort Key Conditions

**✅ Efficient: Sort key range**
```csharp
// Query with sort key condition
// (CreatedAt is the sort key of the lsi1 local secondary index)
var sevenDaysAgo = DateTime.UtcNow.AddDays(-7);

var orders = await table.Lsi1
    .Query<Order>(x => x.CustomerId == Order.Keys.Pk("customer123") && x.CreatedAt > sevenDaysAgo)
    .ToListAsync();

// Returns only recent orders
```

**❌ Inefficient: Filter expression only**
```csharp
// Query all orders, filter in application
var sevenDaysAgo = DateTime.UtcNow.AddDays(-7);

var orders = await table.Orders
    .Query(x => x.CustomerId == Order.Keys.Pk("customer123"))
    .WithFilter(x => x.CreatedAt > sevenDaysAgo)
    .ToListAsync();

// Reads all orders, filters after (consumes more RCUs)
```

**Performance Impact:**
- 50-90% reduction in data read
- Lower capacity consumption
- Faster response times

### Use GSIs for Alternative Access Patterns

**✅ Efficient: Query GSI**
```csharp
// Query by status using GSI
var orders = await table.StatusIndex
    .Query<Order>(x => x.Status == "pending")
    .ToListAsync();

// Efficient: Uses index
```

**❌ Inefficient: Scan with filter**
```csharp
// Scan entire table
// Note: Requires [Scannable] attribute on at least one entity of the table
var orders = await table.Scan<Order>()
    .WithFilter(x => x.Status == "pending")
    .ToListAsync();

// Inefficient: Reads entire table
```

**Performance Impact:**
- 10-100x faster queries
- Significantly lower costs
- Better scalability


## Projection Expressions

### Request Only Needed Attributes

**✅ Efficient: Projection expression**
```csharp
// Request only needed attributes
// ("status" is a DynamoDB reserved word, so it goes through a #status placeholder)
var orders = await table.Orders
    .Query(x => x.CustomerId == Order.Keys.Pk("customer123"))
    .WithProjection("sk, totalAmount, #status")
    .WithAttribute("#status", "status")
    .ToListAsync();

// Reads: 10KB (3 attributes)
// Consumed: 2 RCUs
```

**❌ Inefficient: Fetch all attributes**
```csharp
// Fetch entire items
var orders = await table.Orders
    .Query(x => x.CustomerId == Order.Keys.Pk("customer123"))
    .ToListAsync();

// Reads: 40KB (all attributes)
// Consumed: 5 RCUs
```

**Performance Impact:**
- 50-80% reduction in data transfer
- Lower capacity consumption
- Faster network transfer
- Reduced deserialization time

### Projection for List Operations

```csharp
// Efficient: Get only IDs and names for dropdown
// ("name" is a DynamoDB reserved word, so it goes through a #name placeholder)
var products = await table.Gsi1
    .Query<Product>(x => x.CategoryId == "electronics")
    .WithProjection("pk, #name")
    .WithAttribute("#name", "name")
    .ToListAsync();

// Process lightweight results
var dropdown = products.Select(product => new
{
    Id = product.ProductId,
    Name = product.Name
}).ToList();
```

## Batch Operations vs Individual Calls

### Batch Get Operations

**✅ Efficient: Batch get**
```csharp
// Single request for multiple items
var userIds = new List<string> { "user-1", "user-2", "user-3" };
var builder = DynamoDbBatch.Get;

foreach (var id in userIds)
{
    builder = builder.Add(table.Users.Get(User.Keys.Pk(id)));
}

var response = await builder.ExecuteAsync();

// 1 request for up to 100 items
// Latency: ~10ms
```

**❌ Inefficient: Individual gets**
```csharp
// Multiple sequential requests
var userIds = new List<string> { "user-1", "user-2", "user-3" };
var users = new List<User>();

foreach (var id in userIds)
{
    var found = await table.Users.GetAsync(User.Keys.Pk(id));

    if (found != null)
    {
        users.Add(found);
    }
}

// 100 requests for 100 items
// Latency: ~1000ms (100 * 10ms)
```

**Performance Impact:**
- 100x lower latency
- Reduced network overhead
- Better throughput

### Batch Write Operations

**✅ Efficient: Batch write**
```csharp
// Single request for multiple writes
var orders = new List<Order> { order };  // Up to 25 orders per batch
var builder = DynamoDbBatch.Write;

foreach (var item in orders)
{
    builder = builder.Add(table.Orders.Put(item));
}

await builder.ExecuteAsync();

// 1 request for up to 25 items
```

**❌ Inefficient: Individual puts**
```csharp
// Multiple sequential requests
var orders = new List<Order> { order };

foreach (var item in orders)
{
    await table.Orders.Put(item).PutAsync();
}

// 25 requests for 25 items
```

**Performance Impact:**
- 25x lower latency
- Reduced WCU consumption (no per-request overhead)
- Better throughput

### Parallel Batch Operations

For large datasets, parallelize batch operations:

```csharp
// Efficient: Parallel batch operations
var userIds = Enumerable.Range(1, 1000).Select(i => $"user-{i}").ToList();

var batches = userIds
    .Chunk(100)  // DynamoDB batch limit
    .Select(async batch =>
    {
        var builder = DynamoDbBatch.Get;
        
        foreach (var id in batch)
        {
            builder = builder.Add(table.Users.Get(User.Keys.Pk(id)));
        }
        
        return await builder.ExecuteAsync();
    });

var results = await Task.WhenAll(batches);

// Process 1000 items in ~10 parallel batches
// Total time: ~100ms (vs 10 seconds sequential)
```

## Pagination Strategies

### Efficient Pagination

**✅ Efficient: Use LastEvaluatedKey**
```csharp
var allOrders = new List<Order>();
Dictionary<string, AttributeValue>? lastEvaluatedKey = null;

do
{
    var query = table.Orders
        .Query(x => x.CustomerId == Order.Keys.Pk("customer123"))
        .Take(100);  // Page size
    
    if (lastEvaluatedKey != null)
    {
        query = query.StartAt(lastEvaluatedKey);
    }
    
    var orders = await query.ToListAsync();
    allOrders.AddRange(orders);
    
    // Access pagination key via builder.Response
    lastEvaluatedKey = query.Response?.LastEvaluatedKey;
    
} while (lastEvaluatedKey != null);
```

**❌ Inefficient: Fetch all at once**
```csharp
// No pagination - may hit 1MB limit
var orders = await table.Orders
    .Query(x => x.CustomerId == Order.Keys.Pk("customer123"))
    .ToListAsync();

// May require multiple round trips internally
// No control over memory usage
```

### Optimal Page Size

Choose page size based on item size and use case:

```csharp
// Small items (1KB each): Larger page size
var smallItems = await table.Orders
    .Query(x => x.CustomerId == Order.Keys.Pk("customer123"))
    .Take(1000)  // 1MB / 1KB = 1000 items
    .ToListAsync();

// Large items (100KB each): Smaller page size
var largeItems = await table.Orders
    .Query(x => x.CustomerId == Order.Keys.Pk("customer123"))
    .Take(10)  // 1MB / 100KB = 10 items
    .ToListAsync();
```

**Guidelines:**
- Target ~1MB per page (DynamoDB limit)
- Balance between round trips and memory usage
- Consider network latency

### Cursor-Based Pagination for APIs

```csharp
public record PagedResult<T>(List<T> Items, string? NextCursor, bool HasMore);

public async Task<PagedResult<Order>> GetOrdersAsync(
    string customerId,
    string? cursor = null,
    int pageSize = 50)
{
    // The cursor is the encoded pagination token returned with the previous page
    var query = table.Orders
        .Query(x => x.CustomerId == Order.Keys.Pk(customerId))
        .Paginate(new PaginationRequest(pageSize, cursor ?? string.Empty));
    
    var orders = await query.ToListAsync();
    
    // Access pagination metadata via builder.Response
    var hasMore = query.Response?.HasMorePages ?? false;
    
    return new PagedResult<Order>(
        orders,
        hasMore ? query.Response?.GetEncodedPaginationToken() : null,
        hasMore);
}
```


## Consistent Reads vs Eventual Consistency

### Eventually Consistent Reads (Default)

```csharp
// Eventually consistent (default)
var user = await table.Users.Get(User.Keys.Pk("user123")).GetItemAsync();

// Cost: 0.5 RCU per 4KB
// Latency: ~5-10ms
// Consistency: May read stale data (< 1 second old)
```

**Use Cases:**
- Dashboard displays
- List views
- Non-critical reads
- High-throughput scenarios

### Strongly Consistent Reads

```csharp
// Strongly consistent
var user = await table.Users.Get(User.Keys.Pk("user123"))
    .UsingConsistentRead()
    .GetItemAsync();

// Cost: 1 RCU per 4KB (2x more expensive)
// Latency: ~10-15ms
// Consistency: Always reads latest data
```

**Use Cases:**
- Financial transactions
- Inventory management
- After write operations
- Critical business logic

### Cost Comparison

```csharp
// Scenario: Read 1000 items, 4KB each

// Eventually consistent
// Cost: 1000 * 0.5 = 500 RCUs
// Monthly cost: ~$0.06 (at $0.25 per million RCUs)

// Strongly consistent
// Cost: 1000 * 1 = 1000 RCUs
// Monthly cost: ~$0.13 (at $0.25 per million RCUs)
```

**Recommendation:** Use eventually consistent reads by default, strongly consistent only when necessary.

## Monitoring Consumed Capacity

### Track Capacity Usage

```csharp
// Enable capacity tracking
var query = table.Orders
    .Query(x => x.CustomerId == Order.Keys.Pk("customer123"))
    .ReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL);

var orders = await query.ToListAsync();

// Access consumed capacity via builder.Response
var capacity = query.Response?.ConsumedCapacity;
Console.WriteLine($"Consumed capacity: {capacity?.CapacityUnits} RCUs");
Console.WriteLine($"Table: {capacity?.TableName}");

// Track GSI capacity separately
if (capacity?.GlobalSecondaryIndexes != null)
{
    foreach (var gsi in capacity.GlobalSecondaryIndexes)
    {
        Console.WriteLine($"GSI {gsi.Key}: {gsi.Value.CapacityUnits} RCUs");
    }
}
```

### Detailed Capacity Tracking

```csharp
// Track capacity per operation
var query = table.Orders
    .Query(x => x.CustomerId == Order.Keys.Pk("customer123"))
    .ReturnConsumedCapacity(ReturnConsumedCapacity.INDEXES);

var orders = await query.ToListAsync();

// Access detailed breakdown via builder.Response
var capacity = query.Response?.ConsumedCapacity;
Console.WriteLine($"Total: {capacity?.CapacityUnits} RCUs");
Console.WriteLine($"Table: {capacity?.Table?.CapacityUnits} RCUs");
Console.WriteLine($"Local Secondary Indexes: {capacity?.LocalSecondaryIndexes?.Sum(x => x.Value.CapacityUnits)} RCUs");
Console.WriteLine($"Global Secondary Indexes: {capacity?.GlobalSecondaryIndexes?.Sum(x => x.Value.CapacityUnits)} RCUs");
```

### Capacity Monitoring Service

```csharp
using System.Diagnostics;
using Amazon.DynamoDBv2;
using Microsoft.Extensions.Logging;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Your application's metrics abstraction
public interface IMetrics
{
    void Gauge(string name, double value, string[] tags);
    void Timer(string name, long milliseconds, string[] tags);
}

public class CapacityMonitoringService
{
    private readonly ILogger<CapacityMonitoringService> _logger;
    private readonly IMetrics _metrics;
    
    public CapacityMonitoringService(ILogger<CapacityMonitoringService> logger, IMetrics metrics)
    {
        _logger = logger;
        _metrics = metrics;
    }
    
    public async Task<List<T>> QueryWithMonitoringAsync<T>(
        QueryRequestBuilder<T> query,
        string operationName) where T : class, IDynamoDbEntity
    {
        var stopwatch = Stopwatch.StartNew();
        
        query = query.ReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL);
        var items = await query.ToListAsync();
        
        stopwatch.Stop();
        
        // Access metrics via builder.Response
        var consumedRCUs = query.Response?.ConsumedCapacity?.CapacityUnits ?? 0;
        _metrics.Gauge("dynamodb.consumed_capacity", consumedRCUs, 
            tags: new[] { $"operation:{operationName}" });
        _metrics.Timer("dynamodb.latency", stopwatch.ElapsedMilliseconds,
            tags: new[] { $"operation:{operationName}" });
        
        // Log warnings for high consumption
        if (consumedRCUs > 100)
        {
            _logger.LogWarning(
                "High capacity consumption: {Operation} consumed {RCUs} RCUs in {Latency}ms",
                operationName, consumedRCUs, stopwatch.ElapsedMilliseconds);
        }
        
        return items;
    }
}
```

## Hot Partition Avoidance

### Problem: Hot Partitions

```csharp
// ❌ Bad: All items have same partition key
[DynamoDbTable("events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Type { get; set; } = "EVENT";  // Same for all events
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public DateTime Timestamp { get; set; }
}

// All writes go to single partition
// Throughput limited to 1000 WCU per partition
```

### Solution 1: Distribute Across Partitions

```csharp
// ✅ Good: Distribute by date
[DynamoDbTable("events")]
public partial class Event
{
    public DateTime Timestamp { get; set; }
    
    [PartitionKey]
    [Computed(nameof(Timestamp), Format = "EVENT#{0:yyyy-MM-dd}")]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
    
    [SortKey]
    [Computed(nameof(Timestamp), Format = "{0:HH:mm:ss.fff}")]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;
}

// Distributes writes across daily partitions
// Each partition handles 1 day of events
```

### Solution 2: Add Shard Suffix

```csharp
// ✅ Good: Add shard suffix
[DynamoDbTable("events")]
public partial class Event
{
    public string EventId { get; set; } = string.Empty;
    
    [PartitionKey]
    [Computed(nameof(EventId), Format = "EVENT#{0}")]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
}

// Generate EventId with shard suffix
var shardId = Random.Shared.Next(0, 10);  // 10 shards
var eventId = $"{Guid.NewGuid()}-{shardId}";

// Distributes across 10 partitions
```

### Solution 3: Use Write Sharding

```csharp
// Same Event as above, but with a plain partition key that the service sets
[DynamoDbTable("events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;  // e.g. "EVENT#2024-12-01"
}

public class ShardedWriteService
{
    private const int ShardCount = 10;
    private readonly EventsTable table;
    
    public ShardedWriteService(EventsTable table) => this.table = table;
    
    public async Task WriteEventAsync(Event evt)
    {
        // Add shard suffix to partition key
        var shardId = Random.Shared.Next(0, ShardCount);
        evt.PartitionKey = $"{evt.PartitionKey}#{shardId}";
        
        await table.Events.Put(evt).PutAsync();
    }
    
    public async Task<List<Event>> ReadAllEventsAsync(string basePartitionKey)
    {
        var allEvents = new List<Event>();
        
        // Query all shards in parallel
        var queries = Enumerable.Range(0, ShardCount)
            .Select(async shardId =>
            {
                var pk = $"{basePartitionKey}#{shardId}";
                return await table.Events
                    .Query(x => x.PartitionKey == pk)
                    .ToListAsync();
            });
        
        var results = await Task.WhenAll(queries);
        allEvents.AddRange(results.SelectMany(x => x));
        
        return allEvents;
    }
}
```

## Caching Strategies

### Application-Level Caching

```csharp
using Microsoft.Extensions.Caching.Memory;
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}

public class CachedUserService
{
    private readonly IMemoryCache _cache;
    private readonly UsersTable _table;
    
    public CachedUserService(IMemoryCache cache, UsersTable table)
    {
        _cache = cache;
        _table = table;
    }
    
    public async Task<User?> GetUserAsync(string userId)
    {
        var cacheKey = $"user:{userId}";
        
        // Check cache first
        if (_cache.TryGetValue<User>(cacheKey, out var cachedUser))
        {
            return cachedUser;
        }
        
        // Query DynamoDB
        var user = await _table.Users.GetAsync(User.Keys.Pk(userId));
        
        // Cache result
        if (user != null)
        {
            _cache.Set(cacheKey, user, TimeSpan.FromMinutes(5));
        }
        
        return user;
    }
}
```

### DAX (DynamoDB Accelerator)

```csharp
// Configure DAX client
var daxConfig = new DaxClientConfig("my-cluster.dax-clusters.us-east-1.amazonaws.com:8111")
{
    AwsCredentials = new DefaultAWSCredentialsProvider().GetCredentials()
};

var daxClient = new ClusterDaxClient(daxConfig);

// Use DAX client for reads
var response = await table.Get
    .WithKey(UserFields.UserId, UserKeys.Pk("user123"))
    .WithClient(daxClient)
    .GetItemAsync();

// Microsecond latency for cached items
// Millisecond latency for cache misses
```

**DAX Benefits:**
- Microsecond read latency
- Reduces DynamoDB read costs
- Transparent caching
- Write-through cache

## Best Practices Summary

### 1. Use Source Generation

```csharp
// ✅ Always use source generation
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}

// Automatic: Zero-overhead mapping
```

### 2. Query, Don't Scan

```csharp
// ✅ Query with partition key
await table.Orders
    .Query(x => x.CustomerId == Order.Keys.Pk("customer123"))
    .ToListAsync();

// ❌ Avoid scans (requires [Scannable] attribute)
await table.Scan<Order>().ToListAsync();
```

### 3. Use Batch Operations

```csharp
var id1 = "user-1";
var id2 = "user-2";
var ids = new[] { id1, id2 };

// ✅ Batch get for multiple items
var response = await DynamoDbBatch.Get
    .Add(table.Users.Get(User.Keys.Pk(id1)))
    .Add(table.Users.Get(User.Keys.Pk(id2)))
    .ExecuteAsync();

// ❌ Avoid individual gets in loop
foreach (var id in ids)
{
    await table.Users.GetAsync(User.Keys.Pk(id));
}
```

### 4. Project Only Needed Attributes

```csharp
// ✅ Request specific attributes
await table.Orders
    .Query(x => x.CustomerId == Order.Keys.Pk("customer123"))
    .WithProjection("sk, totalAmount")
    .ToListAsync();
```

### 5. Use Eventually Consistent Reads

```csharp
// ✅ Eventually consistent (default)
await table.Users.Get(User.Keys.Pk("user123")).GetItemAsync();

// Only use strongly consistent when necessary
await table.Users.Get(User.Keys.Pk("user123"))
    .UsingConsistentRead()
    .GetItemAsync();
```

### 6. Monitor Capacity Usage

```csharp
// ✅ Track consumed capacity
var query = table.Orders
    .Query(x => x.CustomerId == Order.Keys.Pk("customer123"))
    .ReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL);

var orders = await query.ToListAsync();

Console.WriteLine($"Consumed: {query.Response?.ConsumedCapacity?.CapacityUnits} RCUs");
```

### 7. Avoid Hot Partitions

```csharp
[DynamoDbTable("events")]
public partial class Event
{
    public DateTime Timestamp { get; set; }

    // ✅ Distribute across partitions
    [PartitionKey]
    [Computed(nameof(Timestamp), Format = "EVENT#{0:yyyy-MM-dd}")]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
}
```

### 8. Implement Caching

```csharp
using Microsoft.Extensions.Caching.Memory;

private readonly IMemoryCache _cache = new MemoryCache(new MemoryCacheOptions());

public async Task<User?> GetUserAsync(string userId)
{
    var cacheKey = $"user:{userId}";

    // ✅ Cache frequently accessed data
    if (_cache.TryGetValue<User>(cacheKey, out var cachedValue))
    {
        return cachedValue;
    }

    var user = await table.Users.GetAsync(User.Keys.Pk(userId));
    _cache.Set(cacheKey, user, TimeSpan.FromMinutes(5));
    return user;
}
```

## Next Steps

- **[Global Secondary Indexes](GlobalSecondaryIndexes.md)** - Optimize GSI usage
- **[Composite Entities](CompositeEntities.md)** - Efficient multi-item patterns
- **[Querying Data](../core-features/QueryingData.md)** - Query optimization techniques
- **[Batch Operations](../core-features/BatchOperations.md)** - Batch operation patterns

---

[Previous: Scoped Security](ScopedSecurity.md) | [Next: Manual Patterns](ManualPatterns.md)

**See Also:**
- [Expression Formatting](../core-features/ExpressionFormatting.md)
- [Pagination](../core-features/QueryingData.md#pagination)
- [Error Handling](../reference/ErrorHandling.md)
- [Troubleshooting](../reference/Troubleshooting.md)
