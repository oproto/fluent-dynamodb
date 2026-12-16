---
title: "Global Secondary Indexes"
category: "advanced-topics"
order: 2
keywords: ["GSI", "global secondary index", "query", "access patterns", "projection"]
related: ["CompositeEntities.md", "../core-features/EntityDefinition.md", "../core-features/QueryingData.md", "../core-features/ProjectionModels.md"]
---

[Documentation](../README.md) > [Advanced Topics](README.md) > Global Secondary Indexes

# Global Secondary Indexes

[Previous: Composite Entities](CompositeEntities.md) | [Next: Client Configuration](ClientConfiguration.md)

---

Global Secondary Indexes (GSIs) enable alternative query patterns on your DynamoDB tables. This guide covers GSI configuration, generated code, and best practices for using GSIs with Oproto.FluentDynamoDb.

## GSI Attribute Configuration

### Basic GSI Definition

Define a GSI using the `[GsiPartitionKey]` and `[GsiSortKey]` attributes:

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("users")]
public partial class User
{
    // Primary table keys
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    // GSI partition key
    [GsiPartitionKey("EmailIndex")]
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
```

**Generated GSI Constants:**
```csharp
public static class UserIndexes
{
    public const string EmailIndex = "EmailIndex";
}
```

### GSI with Sort Key

Add a sort key to your GSI for range queries:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    
    // GSI partition key
    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    
    // GSI sort key
    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
    
    [DynamoDbAttribute("customerId")]
    public string CustomerId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}
```


### Multiple GSIs

Define multiple GSIs on the same entity for different access patterns:

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    
    // GSI 1: Query by category
    [GsiPartitionKey("CategoryIndex")]
    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;
    
    [GsiSortKey("CategoryIndex")]
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
    
    // GSI 2: Query by vendor
    [GsiPartitionKey("VendorIndex")]
    [DynamoDbAttribute("vendorId")]
    public string VendorId { get; set; } = string.Empty;
    
    [GsiSortKey("VendorIndex")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
    
    // GSI 3: Query by status
    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "active";
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
```

**Generated Code:**
```csharp
public static class ProductIndexes
{
    public const string CategoryIndex = "CategoryIndex";
    public const string VendorIndex = "VendorIndex";
    public const string StatusIndex = "StatusIndex";
}
```

### GSI with ProjectionType

The `ProjectionType` property on `[GsiPartitionKey]` specifies the DynamoDB projection type for the index. This is metadata that affects schema validation and table creation:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    
    // GSI with ALL projection (default)
    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    
    // GSI with KEYS_ONLY projection - auto-generates projection record
    [GsiPartitionKey("CategoryIndex", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;
}
```

`ProjectionType` is also the name of an enum in `Amazon.DynamoDBv2`. In a file that imports both namespaces, qualify it as `Oproto.FluentDynamoDb.Metadata.ProjectionType`, as above, or the compiler reports an ambiguous reference (CS0104).

**ProjectionType Values:**

| Value | Description | Generated Code |
|-------|-------------|----------------|
| `All` (default) | All attributes projected | Single-entity table: a typed index class whose `Query()` returns the entity. Multi-entity table: `DynamoDbIndex` |
| `KeysOnly` | Only key attributes | A read-only `{Index}KeysProjection` record nested in the table class (for example `StatusIndexKeysProjection`). The index property is a plain `DynamoDbIndex` |
| `Include` | Keys plus the properties in `ProjectedProperties` | The same index class as `All`: listing the properties does not change it. The index metadata and `CreateTableAsync` carry the listed attributes as `NonKeyAttributes` ([FDDB070](../diagnostics/FDDB/FDDB070.md) if none is listed) |

### Include Projections

An index with `ProjectionType.Include` projects its keys and the non-key attributes that you list in `ProjectedProperties`. The list holds the C# names of entity properties (use `nameof`). The generator maps them to the DynamoDB attribute names and `CreateTableAsync` creates the index with them as `NonKeyAttributes`.

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // Projects pk, status and the attributes of Total and CustomerName
    [GsiPartitionKey("status-index",
        ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.Include,
        ProjectedProperties = new[] { nameof(Total), nameof(CustomerName) })]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }

    [DynamoDbAttribute("customer_name")]
    public string CustomerName { get; set; } = string.Empty;
}
```

- `[GsiPartitionKey]`, `[GsiSortKey]` and `[LsiSortKey]` all accept `ProjectedProperties`. When `[GsiPartitionKey]` and `[GsiSortKey]` of the same index both set it, the `[GsiPartitionKey]` list is used and a different `[GsiSortKey]` list is reported by [DYNDB143](../diagnostics/DYNDB/DYNDB143.md).
- A name that is not a stored property of the entity is [DYNDB142](../diagnostics/DYNDB/DYNDB142.md).
- A list on an index that is not `Include` is ignored and reported by [DYNDB144](../diagnostics/DYNDB/DYNDB144.md).
- Key properties are projected automatically. They are left out of the `NonKeyAttributes`, as are repeated names.
- In a multi-entity table, the index definition of the first entity that declares the index is the one used for table creation.

**Important:** The `ProjectionType` property describes the index. It does not change which attributes a query requests: the result type of the query decides that (see [Which Attributes Are Requested](#which-attributes-are-requested)). It serves these purposes:
1. **Documentation**: Reflects the actual DynamoDB index configuration
2. **Schema Validation**: Enables validation that the index is configured as expected. A live index whose projection is not `ALL` is reported as a warning (an error in strict mode) unless the entity declares that index with `ProjectionType = KeysOnly`
3. **Keys Only Auto-Generation**: Triggers generation of a keys-only projection record
4. **Table Creation**: Used by `TableCreator` to configure the DynamoDB index projection

### GSI with Computed Keys

Combine GSIs with computed keys for advanced patterns:

```csharp
[DynamoDbTable("transactions")]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string TransactionId { get; set; } = string.Empty;
    
    // Source properties
    public string TenantId { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    
    // GSI partition key: "TENANT#tenant123#STATUS#pending"
    [GsiPartitionKey("TenantStatusIndex")]
    [Computed(nameof(TenantId), nameof(Status), Format = "TENANT#{0}#STATUS#{1}")]
    [DynamoDbAttribute("gsi1pk")]
    public string TenantStatusKey { get; set; } = string.Empty;
    
    // GSI sort key: ISO 8601 timestamp
    [GsiSortKey("TenantStatusIndex")]
    [Computed(nameof(CreatedAt), Format = "{0:o}")]
    [DynamoDbAttribute("gsi1sk")]
    public string CreatedAtKey { get; set; } = string.Empty;
}
```

**Use Case:** Query all pending transactions for a tenant, sorted by creation date.

## Generated GSI Field Constants

The source generator creates field constants for GSI attributes:

```csharp
// Generated: nested in the Order class (Order.g.cs)
public partial class Order
{
    public static partial class Fields
    {
        // Main table fields: one constant per mapped property, named after the property
        public const string CreatedAt = "createdAt";
        public const string CustomerId = "customerId";
        public const string OrderId = "pk";
        public const string Status = "status";
        public const string Total = "total";
        
        // GSI-specific nested class, named after the index
        public static partial class StatusIndex
        {
            public const string PartitionKey = "status";
            public const string SortKey = "createdAt";
        }
    }
}
```

**Usage:**
```csharp fixture=global-secondary-indexes
// Use main table fields with entity accessor
var order = await table.Orders.GetAsync("order123");

// Use the generated field constants for attribute names
var statusAttribute = Order.Fields.StatusIndex.PartitionKey;  // "status"

// Use GSI with index accessor (preferred)
var orders = await table.StatusIndex.Query<Order>()
    .Where(x => x.Status == "pending")
    .ToListAsync();
```


## Generated GSI Key Builders

The source generator creates key builder methods for GSI keys as nested classes of the entity's `Keys` class, one per index and named after the index. Builders exist only for keys that have a prefix, a constant value or a `[Computed]` format. A plain key such as `Order.Status` needs no builder, so `Order.Keys.StatusIndex` has no `Pk()` or `Sk()` and you pass the value directly:

```csharp fixture=global-secondary-indexes
// StatusIndex on Order has a plain partition key and sort key, so there is no
// Order.Keys.StatusIndex.Pk() or Sk(): use the values directly
var sevenDaysAgo = DateTime.UtcNow.AddDays(-7);

var orders = await table.StatusIndex.Query<Order>()
    .Where(x => x.Status == "pending" && x.CreatedAt > sevenDaysAgo)
    .ToListAsync();
```

### Computed GSI Keys

For computed GSI keys, the generator creates appropriate builder methods:

```csharp
[DynamoDbTable("events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string EventId { get; set; } = string.Empty;
    
    public string TenantId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    
    // Computed GSI key
    [GsiPartitionKey("TenantTypeIndex")]
    [Computed(nameof(TenantId), nameof(EventType), Format = "TENANT#{0}#TYPE#{1}")]
    [DynamoDbAttribute("gsi1pk")]
    public string TenantTypeKey { get; set; } = string.Empty;
}
```

**Generated** (abridged, nested in the `Event` class; `EventId` is a plain key, so there is no `Keys.Pk()`):
```csharp skip
public partial class Event
{
    public static partial class Keys
    {
        public static partial class TenantTypeIndex
        {
            public static string Pk(string tenantId, string eventType)
                => $"TENANT#{tenantId}#TYPE#{eventType}";
        }
    }
}
```

**Usage:**
```csharp fixture=global-secondary-indexes
// Build computed GSI key
var gsiKey = Event.Keys.TenantTypeIndex.Pk("tenant123", "LOGIN");
// Returns: "TENANT#tenant123#TYPE#LOGIN"

// Use in query with index accessor
var events = await eventTable.TenantTypeIndex.Query<Event>()
    .Where(x => x.TenantTypeKey == Event.Keys.TenantTypeIndex.Pk("tenant123", "LOGIN"))
    .ToListAsync();
```

## Querying GSIs with Expression Formatting

### Basic GSI Query

Query a GSI using expression formatting:

```csharp fixture=global-secondary-indexes
// Query orders by status using index accessor (preferred)
var orders = await table.StatusIndex.Query<Order>()
    .Where(x => x.Status == "pending")
    .ToListAsync();

foreach (var order in orders)
{
    Console.WriteLine($"Order {order.OrderId}: ${order.Total}");
}
```

### GSI Query with Sort Key Range

Query with sort key conditions:

```csharp
// Query pending orders created in the last 7 days using index accessor
var sevenDaysAgo = DateTime.UtcNow.AddDays(-7);

var orders = await table.StatusIndex.Query<Order>()
    .Where(x => x.Status == "pending" && x.CreatedAt > sevenDaysAgo)
    .ToListAsync();
```

### GSI Query with Filter Expression

Add filter expressions for additional filtering:

```csharp fixture=global-secondary-indexes
// Query pending orders over $100 using index accessor with filter
var orders = await table.StatusIndex.Query<Order>()
    .Where(x => x.Status == "pending")
    .WithFilter(x => x.Total > 100.00m)
    .ToListAsync();
```

**Note:** Filter expressions are applied after the query, so they don't reduce read capacity consumption.

### GSI Query with Pagination

Paginate through large result sets:

```csharp fixture=global-secondary-indexes
var allOrders = new List<Order>();
Dictionary<string, AttributeValue>? lastEvaluatedKey = null;

do
{
    var query = table.StatusIndex.Query<Order>()
        .Where(x => x.Status == "pending")
        .Take(100);
    
    if (lastEvaluatedKey != null)
    {
        query = query.StartAt(lastEvaluatedKey);
    }
    
    var orders = await query.ToListAsync();
    allOrders.AddRange(orders);
    
    // Access pagination key via builder.Response
    lastEvaluatedKey = query.Response?.LastEvaluatedKey;
    
} while (lastEvaluatedKey != null);

Console.WriteLine($"Found {allOrders.Count} pending orders");
```


## Projection Considerations

### Projection Types

DynamoDB GSIs support three projection types:

1. **KEYS_ONLY** - Only key attributes
2. **INCLUDE** - Keys plus specified attributes
3. **ALL** - All attributes (default)

A table that the library creates takes the projection type from the `ProjectionType` property of the index attributes ([GSI with ProjectionType](#gsi-with-projectiontype)). For a table created elsewhere, the projection type is part of the table definition in DynamoDB.

### Automatic Entity Projections for Single-Entity Tables

For single-entity tables (tables with only one entity type), the source generator automatically uses the entity type as the default projection for indexes. The generated index class then has non-generic `Query()` methods, and a query through it sends no projection expression, so it returns whole items as far as the index projects them:

```csharp
// Single-entity table
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    
    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}

// Generated: public StatusIndexIndex StatusIndex, a DynamoDbIndex subclass typed to Order
// Non-generic Query() returns Order entities
var orders = await table.StatusIndex.Query(x => x.Status == "pending").ToListAsync();
```

**Behavior by Table Type:**

| Index declaration | Single-entity table | Multi-entity table |
|-------------------|---------------------|--------------------|
| No `[UseProjection]`, `ProjectionType.All` | Generated `{Name}Index` class (a `DynamoDbIndex` subclass). Its non-generic `Query()` returns the entity and requests no attributes | `DynamoDbIndex`. The result type is chosen with `Query<T>()` |
| `[UseProjection(typeof(P))]` | Generated `{Name}Index` class. Its non-generic `Query()` returns `P` and requests the attributes of `P` | Generated `{Name}Index` class, the same |
| `ProjectionType.KeysOnly` | `DynamoDbIndex` and the keys-only record | `DynamoDbIndex` and the keys-only record |

The index class never adds an attribute list of its own: the next section lists what each query requests.

**Name of the generated class.** The nested class is named `{PropertyName}Index`, where `{PropertyName}` is the name of the index property: the `Name` of the index attribute, or the index name in PascalCase (`status-index` gives `StatusIndex`, `gsi1` gives `Gsi1`). A property whose name already ends in `Index` therefore has a class with a doubled suffix: the property `StatusIndex` is a `StatusIndexIndex`, and `Name = "OwnerIndex"` gives `OwnerIndexIndex`. The property keeps its name, so `table.StatusIndex.Query(...)` is not affected. The naming rule is the one of 1.1.1, where an index with `[UseProjection]` already generated `StatusIndexIndex`; what changed in 1.2 is that a plain index of a single-entity table also gets a typed class. It is tracked in [#432](https://github.com/oproto/fluent-dynamodb/issues/432).

### Which Attributes Are Requested

The result type of the query decides. This holds for single-entity and multi-entity tables alike:

| Query | Attributes requested |
|-------|----------------------|
| `Index.Query<TProjection>(...)`, or the non-generic `Query()` of a `[UseProjection]` index | `TProjection.ProjectedAttributeNames`, aliased (`#proj0`, `#proj1`, ...) |
| `Index.Query<TEntity>(...)` | None: whatever the index holds, mapped as `TEntity` |
| Non-generic `Query()` of a single-entity index without `[UseProjection]` | None: it returns the entity |
| Keys-only record | The key attributes of the index and the table, aliased |
| Any query with a manual `.WithProjection(...)` | The string as written. It wins over the result type |

A query on a GSI can only request attributes that the index projects ([Query API reference](https://docs.aws.amazon.com/amazondynamodb/latest/APIReference/API_Query.html)). DynamoDB rejects any other request, and the terminal reports it as a `DynamoDbMappingException` with the `AmazonDynamoDBException` inside. A projection class used with a `KEYS_ONLY` or `INCLUDE` index must therefore read only the projected attributes. See [Projection Models](../core-features/ProjectionModels.md#gsi-projection-enforcement) for `[UseProjection]` and the precedence rules.

### Keys Only Projection Auto-Generation

When `ProjectionType = KeysOnly` is specified on an index, the source generator automatically creates a read-only projection record containing only the key attributes. The record is nested in the table class and named after the index property:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    
    // Keys Only projection - auto-generates StatusIndexKeysProjection
    [GsiPartitionKey("StatusIndex", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
    [DynamoDbAttribute("gsi1pk")]
    public string Gsi1Pk { get; set; } = string.Empty;
    
    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("gsi1sk")]
    public string Gsi1Sk { get; set; } = string.Empty;
}
```

**Generated Keys Only Projection:**

```csharp skip
// Auto-generated nested record within table class (abridged: mapping methods omitted)
public sealed record StatusIndexKeysProjection : IProjectionModel<StatusIndexKeysProjection>, IReadOnlyEntity
{
    // GSI keys
    [DynamoDbAttribute("gsi1pk")]
    public string Gsi1Pk { get; init; } = string.Empty;
    
    [DynamoDbAttribute("gsi1sk")]
    public string Gsi1Sk { get; init; } = string.Empty;
    
    // Base table keys
    [DynamoDbAttribute("pk")]
    public string Pk { get; init; } = string.Empty;
    
    [DynamoDbAttribute("sk")]
    public string Sk { get; init; } = string.Empty;
    
    public static IReadOnlyList<string> ProjectedAttributeNames => new[] { "gsi1pk", "gsi1sk", "pk", "sk" };
    
    // FromDynamoDb method for deserialization
    // GetPartitionKey/GetSortKey return base table keys for entity lookup
}
```

**Usage Pattern:**

The record is queried through the index with the record type as the type argument, like any projection type:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [GsiPartitionKey("StatusIndex", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
    [DynamoDbAttribute("gsi1pk")]
    public string Gsi1Pk { get; set; } = string.Empty;
}

// Query returns keys-only projection. The request names exactly the key attributes (aliased).
var table = new OrdersTable(client, "orders");
var keys = await table.StatusIndex
    .Query<OrdersTable.StatusIndexKeysProjection>("gsi1pk = {0}", "STATUS#pending")
    .ToListAsync();
// The record carries the key metadata of the entity, so the lambda form works as well
var keysByLambda = await table.StatusIndex
    .Query<OrdersTable.StatusIndexKeysProjection>(x => x.Gsi1Pk == "STATUS#pending")
    .ToListAsync();

// Use keys to batch-get full entities
var batch = DynamoDbBatch.Get;
foreach (var key in keys)
{
    batch.Add(table.Orders.Get(key.Pk, key.Sk));
}
var response = await batch.ExecuteAsync();
```

**Keys Only Projection Contents:**

| Index Type | Included Keys |
|------------|---------------|
| GSI | GSI partition key, GSI sort key (if any), base table partition key, base table sort key |
| LSI | Base table partition key, LSI sort key, base table sort key (if different) |

The record property names are the names of the entity properties. A key of the index can have any type that an entity property can have: the record reads it with the same attribute value form as the entity (`Guid`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, `char`, enums, `Ulid`, every number type and their nullable forms). A base table partition key or sort key can have any type too: the record has it as a property of that type, and its `GetPartitionKey()` and `GetSortKey()` return the key text of the value (the text as it is for a `string`, the invariant text of `Keys.Pk` for another type). See [Keys-Only Records](../core-features/ProjectionModels.md#keys-only-records).

### Querying with Projections

An index that projects only some attributes (`KEYS_ONLY` or `INCLUDE`) holds only those attributes. A query with the entity type requests no attribute list and maps whatever the index returns. The attributes that the index does not project keep their default values:

```csharp
// GSI configured with KEYS_ONLY projection
// The index holds: pk, status, createdAt
var orders = await table.StatusIndex.Query<Order>()
    .Where(x => x.Status == "pending")
    .ToListAsync();

// order.OrderId, order.Status, order.CreatedAt are populated
// order.CustomerId and order.Total keep their default values
```

To read exactly the projected attributes, use a projection class that names only those properties. The request lists them (aliased) and the compiler checks the names against the entity:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("createdAt")]
    public string CreatedAt { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}

// The projection holds the key properties of the index and nothing else
[DynamoDbProjection(typeof(Order))]
public partial class OrderStatusRef
{
    public string Pk { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string CreatedAt { get; set; } = string.Empty;
}

var table = new OrdersTable(client, "orders");
var refs = await table.StatusIndex.Query<OrderStatusRef>(x => x.Status == "pending").ToListAsync();
```

### Fetching Full Items

To get full items when using sparse projections:

```csharp fixture=global-secondary-indexes
// Step 1: Query GSI for keys using index accessor
var orders = await table.StatusIndex.Query<Order>()
    .Where(x => x.Status == "pending")
    .ToListAsync();

// Step 2: Batch get full items using static entry point
var batch = DynamoDbBatch.Get;
foreach (var order in orders)
{
    batch.Add(table.Orders.Get(order.OrderId));
}
var fullItems = await batch.ExecuteAsync();
```

**Trade-off:** Two operations vs. larger GSI storage and throughput costs.

### Projection Best Practices

**✅ Use KEYS_ONLY when:**
- You only need to identify items
- You'll fetch full items in a second operation
- Minimizing GSI storage costs is important

**✅ Use INCLUDE when:**
- You need specific attributes for filtering/display
- You want to avoid a second query
- The included attributes are relatively small

**✅ Use ALL when:**
- You need all attributes in query results
- Storage cost is not a concern
- You want simplest query logic

```csharp
// Example: INCLUDE projection with commonly needed fields
// GSI projects: pk, status, createdAt, customerId, total
// Omits: large description field, metadata

var orders = await table.StatusIndex.Query<Order>()
    .Where(x => x.Status == "pending")
    .ToListAsync();

// All projected fields are available
// No need for second query in most cases
```

## GSI Design Patterns

### Pattern 1: Status-Based Queries

Query items by status with time-based sorting. The entity is called `WorkItem` because an entity named `Task` would clash with `System.Threading.Tasks.Task`:

```csharp
[DynamoDbTable("tasks")]
public partial class WorkItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string WorkItemId { get; set; } = string.Empty;
    
    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
    
    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("dueDate")]
    public DateTime DueDate { get; set; }
    
    [DynamoDbAttribute("title")]
    public string Title { get; set; } = string.Empty;
}
```

**Access Pattern:** Get all pending tasks due in the next week

```csharp fixture=global-secondary-indexes
var nextWeek = DateTime.UtcNow.AddDays(7);

var tasks = await taskTable.StatusIndex.Query<WorkItem>()
    .Where(x => x.Status == "pending" && x.DueDate < nextWeek)
    .ToListAsync();
```

### Pattern 2: Multi-Tenant Queries

Query items for a specific tenant:

```csharp
[DynamoDbTable("documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string DocumentId { get; set; } = string.Empty;
    
    // Source property for the computed GSI key
    public string TenantId { get; set; } = string.Empty;
    
    [GsiPartitionKey("TenantIndex")]
    [Computed(nameof(TenantId), Format = "TENANT#{0}")]
    [DynamoDbAttribute("gsi1pk")]
    public string TenantKey { get; set; } = string.Empty;
    
    [GsiSortKey("TenantIndex")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
    
    [DynamoDbAttribute("title")]
    public string Title { get; set; } = string.Empty;
}
```

**Access Pattern:** Get all documents for a tenant, newest first

```csharp fixture=global-secondary-indexes
var documents = await documentTable.TenantIndex.Query<Document>()
    .Where(x => x.TenantKey == Document.Keys.TenantIndex.Pk("tenant123"))
    .ScanIndexForward(false)  // Descending order
    .ToListAsync();
```

### Pattern 3: Sparse Indexes

Create GSIs that only index items with specific attributes:

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    
    // Only users with premium status are indexed
    [GsiPartitionKey("PremiumIndex")]
    [DynamoDbAttribute("premiumStatus")]
    public string? PremiumStatus { get; set; }  // null for non-premium users
    
    [GsiSortKey("PremiumIndex")]
    [DynamoDbAttribute("premiumSince")]
    public DateTime? PremiumSince { get; set; }
}
```

**Access Pattern:** Get all premium users

```csharp fixture=global-secondary-indexes
// Only items with premiumStatus != null are in the index
var premiumUsers = await userTable.PremiumIndex.Query<User>()
    .Where(x => x.PremiumStatus == "active")
    .ToListAsync();
```

**Benefits:**
- Reduced GSI storage costs (only premium users indexed)
- Faster queries (smaller index)
- Automatic filtering (non-premium users excluded)


### Pattern 4: Inverted Index

Create an inverted index for reverse lookups:

```csharp
[DynamoDbTable("relationships")]
public partial class Relationship
{
    // Source properties for the computed keys
    public string UserId { get; set; } = string.Empty;
    public string FollowerId { get; set; } = string.Empty;
    
    // Main table: User -> Followers
    [PartitionKey]
    [Computed(nameof(UserId), Format = "USER#{0}")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    
    [SortKey]
    [Computed(nameof(FollowerId), Format = "FOLLOWER#{0}")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    
    // GSI: Inverted index for Follower -> Following
    [GsiPartitionKey("InvertedIndex")]
    [Computed(nameof(FollowerId), Format = "USER#{0}")]
    [DynamoDbAttribute("gsi1pk")]
    public string InvertedPk { get; set; } = string.Empty;
    
    [GsiSortKey("InvertedIndex")]
    [Computed(nameof(UserId), Format = "FOLLOWING#{0}")]
    [DynamoDbAttribute("gsi1sk")]
    public string InvertedSk { get; set; } = string.Empty;
    
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
}
```

**Access Patterns:**

```csharp fixture=global-secondary-indexes
// Pattern 1: Get all followers of a user (main table)
var followers = await relationshipTable.Relationships.Query(x => x.Pk == Relationship.Keys.Pk("user123"))
    .ToListAsync();

// Pattern 2: Get all users that a user is following (GSI) using index accessor
var following = await relationshipTable.InvertedIndex.Query<Relationship>()
    .Where(x => x.InvertedPk == Relationship.Keys.InvertedIndex.Pk("user123"))
    .ToListAsync();
```

### Pattern 5: Composite GSI Keys for Filtering

Use composite GSI keys to enable efficient filtering:

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    
    public string Category { get; set; } = string.Empty;
    public string Status { get; set; } = "active";
    public decimal Price { get; set; }
    
    // Composite GSI key: "CATEGORY#electronics#STATUS#active"
    [GsiPartitionKey("CategoryStatusIndex")]
    [Computed(nameof(Category), nameof(Status), Format = "CATEGORY#{0}#STATUS#{1}")]
    [DynamoDbAttribute("gsi1pk")]
    public string CategoryStatusKey { get; set; } = string.Empty;
    
    [GsiSortKey("CategoryStatusIndex")]
    [DynamoDbAttribute("price")]
    public decimal PriceKey { get; set; }
}
```

**Access Pattern:** Get active products in a category, sorted by price

```csharp fixture=global-secondary-indexes
var products = await productTable.CategoryStatusIndex.Query<Product>()
    .Where(x => x.CategoryStatusKey == Product.Keys.CategoryStatusIndex.Pk("electronics", "active"))
    .ToListAsync();

// Results are automatically sorted by price (GSI sort key)
```

### Pattern 6: A GSI on a Blind Index

To find items by an `[Encrypted]` value, declare a `[BlindIndex]` property and make it the partition key of a GSI. The attribute holds a keyed hash, so the GSI never holds the plaintext.

```csharp fixture=searchable-encryption
// ssn_idx is the partition key of the ssn-index GSI (see the Employee entity of the Searchable Encryption guide)
var found = await employees.SsnIndex.Query<Employee>(x => x.Ssn == "123-45-6789").ToListAsync();
```

- The GSI must project the source property, because the library decrypts every returned item and compares it with the search value. `ProjectionType.All`, or `Include` with the source in `ProjectedProperties`, is allowed. `KeysOnly`, or `Include` without the source, is the build error [BIDX010](../diagnostics/BIDX/BIDX010.md).
- The GSI is sparse: an item whose source is `null`, or empty after normalization, has no index attribute and is not in the GSI.
- Use a high-cardinality field. Every item with the same value (inside one tenant) has the same hash, so a field with few values is a hot partition.
- A second GSI on a second index property is how a key rotation works (see [Key rotation](../core-features/searchable-encryption.md#key-rotation)).

See [Searchable Encryption](../core-features/searchable-encryption.md).

## Performance and Cost Considerations

### Read Capacity

GSI queries consume read capacity from the GSI, not the main table:

```csharp
// Consumes RCUs from StatusIndex
var orders = await table.StatusIndex.Query<Order>()
    .Where(x => x.Status == "pending")
    .ToListAsync();
```

**Capacity Calculation:**
- Eventually consistent: 1 RCU per 8KB
- Strongly consistent: Not supported on GSIs
- Query returns 40KB: 5 RCUs (40KB / 8KB, rounded up)

### Write Capacity

Every write to the main table that affects GSI keys consumes write capacity on both:

```csharp
// Consumes WCUs on:
// 1. Main table
// 2. StatusIndex (status or createdAt changed)
// 3. VendorIndex (vendorId or createdAt changed)
await table.Products.PutAsync(product);
```

**Best Practice:** Minimize GSI updates by:
- Using sparse indexes (null values not indexed)
- Avoiding frequently updated attributes as GSI keys
- Batching updates when possible

### Storage Costs

GSIs consume additional storage:

```csharp
// Main table item: 10KB
// GSI with ALL projection: Additional 10KB
// GSI with KEYS_ONLY: Additional ~1KB
// Total storage: 10KB + 10KB + 1KB = 21KB
```

**Optimization:**
- Use KEYS_ONLY or INCLUDE projections
- Use sparse indexes to reduce item count
- Remove unnecessary GSIs

### Query Performance

**✅ Efficient GSI Queries:**
```csharp
var sevenDaysAgo = DateTime.UtcNow.AddDays(-7);

// Good: Specific partition key using index accessor
var orders = await table.StatusIndex.Query<Order>()
    .Where(x => x.Status == "pending")
    .ToListAsync();

// Good: Partition key + sort key range
var recentOrders = await table.StatusIndex.Query<Order>()
    .Where(x => x.Status == "pending" && x.CreatedAt > sevenDaysAgo)
    .ToListAsync();
```

**❌ Inefficient GSI Queries:**
```csharp fixture=global-secondary-indexes
// Bad: Scan entire GSI (no partition key)
// Note: DynamoDbIndex has no Scan() method. Scan through the entity accessor and target the index.
// Requires [Scannable] attribute on the entity class
var scannedOrders = await table.Orders.Scan()
    .UsingIndex("StatusIndex")
    .WithFilter(x => x.Total > 100.00m)
    .ToListAsync();

// Bad: Filter expression does heavy lifting
var filteredOrders = await table.StatusIndex.Query<Order>()
    .Where(x => x.Status == "pending")
    .WithFilter(x => x.CustomerId == "customer123" && x.Total > 100.00m)
    .ToListAsync();
// Better: Create a GSI with CustomerId as partition key
```

## Best Practices

### 1. Design GSIs for Access Patterns

```csharp
// ✅ Good - GSI matches query pattern
// Access pattern: "Get all pending orders for a customer"
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    
    // Source properties for the computed GSI key
    public string CustomerId { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    
    [GsiPartitionKey("CustomerStatusIndex")]
    [Computed(nameof(CustomerId), nameof(Status), Format = "{0}#{1}")]
    [DynamoDbAttribute("gsi1pk")]
    public string CustomerStatusKey { get; set; } = string.Empty;
}

// Query efficiently using index accessor
var orders = await table.CustomerStatusIndex.Query<Order>()
    .Where(x => x.CustomerStatusKey == Order.Keys.CustomerStatusIndex.Pk("customer123", "pending"))
    .ToListAsync();
```

### 2. Use Sparse Indexes

```csharp
// ✅ Good - only index items that need it
[GsiPartitionKey("ErrorIndex")]
[DynamoDbAttribute("errorCode")]
public string? ErrorCode { get; set; }  // null for successful items

// Only failed items are indexed
// Reduces storage and improves query performance
```

### 3. Choose Appropriate Projections

```csharp fixture=global-secondary-indexes
// ✅ Good - KEYS_ONLY for lookup, then batch get using index accessor
var orders = await table.StatusIndex.Query<Order>()
    .Where(x => x.Status == "pending")
    .ToListAsync();

// Batch get full items
var batch = DynamoDbBatch.Get;
foreach (var order in orders)
{
    batch.Add(table.Orders.Get(order.OrderId));
}
var fullOrders = await batch.ExecuteAsync();

// ✅ Good - INCLUDE for common fields
// GSI includes: pk, status, createdAt, customerId, total
// Omits: large description, metadata
```

### 4. Avoid Hot Partitions

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    
    // Source properties for the computed GSI key
    public string Status { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; }
    
    // ❌ Avoid - all items have same GSI partition key
    [GsiPartitionKey("TypeIndex")]
    [DynamoDbAttribute("type")]
    public string Type { get; set; } = "ORDER";  // Same for all orders
    
    // ✅ Better - distribute across multiple partitions
    [GsiPartitionKey("StatusDateIndex")]
    [Computed(nameof(Status), nameof(CreatedDate), Format = "{0}#{1:yyyy-MM-dd}")]
    [DynamoDbAttribute("gsi1pk")]
    public string StatusDateKey { get; set; } = string.Empty;
    // Distributes items across dates
}
```

### 5. Monitor GSI Performance

```csharp
// Monitor consumed capacity using index accessor
var query = table.StatusIndex.Query<Order>()
    .Where(x => x.Status == "pending")
    .ReturnTotalConsumedCapacity();

var orders = await query.ToListAsync();

Console.WriteLine($"Consumed capacity: {query.Response?.ConsumedCapacity?.CapacityUnits} RCUs");
```

## Next Steps

- **[Composite Entities](CompositeEntities.md)** - Combine GSIs with multi-item entities
- **[Performance Optimization](PerformanceOptimization.md)** - Optimize GSI queries
- **[Querying Data](../core-features/QueryingData.md)** - Advanced query patterns
- **[Projection Models](../core-features/ProjectionModels.md)** - Read a subset of the attributes of an index, `[UseProjection]` and manual projections
- **[Entity Definition](../core-features/EntityDefinition.md)** - GSI attribute configuration

---

[Previous: Composite Entities](CompositeEntities.md) | [Next: Client Configuration](ClientConfiguration.md)

**See Also:**
- [Expression Formatting](../core-features/ExpressionFormatting.md)
- [Attribute Reference](../reference/AttributeReference.md)
- [Troubleshooting](../reference/Troubleshooting.md)
