---
title: "Composite Entities"
category: "advanced-topics"
order: 1
keywords: ["composite", "multi-item", "related entities", "collections", "relationships", "sort key patterns"]
related: ["GlobalSecondaryIndexes.md", "../core-features/EntityDefinition.md", "../core-features/QueryingData.md"]
---

[Documentation](../README.md) > [Advanced Topics](README.md) > Composite Entities

# Composite Entities

[Next: Global Secondary Indexes](GlobalSecondaryIndexes.md)

---

Composite entities are DynamoDB entities that span multiple items in a table, allowing you to model complex relationships and collections efficiently. This pattern is essential for single-table design and enables powerful query patterns.

## Concept and Use Cases

### What Are Composite Entities?

A composite entity is a C# object that represents data stored across multiple DynamoDB items sharing the same partition key but with different sort keys. This pattern allows you to:

- Store collections as separate items (one-to-many relationships)
- Model hierarchical data structures
- Implement efficient query patterns
- Maintain data consistency within a partition

### Common Use Cases

**1. Order with Line Items**
```
PK: ORDER#123          SK: METADATA        → Order header
PK: ORDER#123          SK: ITEM#001        → Line item 1
PK: ORDER#123          SK: ITEM#002        → Line item 2
PK: ORDER#123          SK: ITEM#003        → Line item 3
```

**2. Customer with Addresses**
```
PK: CUSTOMER#456       SK: PROFILE         → Customer profile
PK: CUSTOMER#456       SK: ADDRESS#HOME    → Home address
PK: CUSTOMER#456       SK: ADDRESS#WORK    → Work address
```

**3. Transaction with Audit Trail**
```
PK: TXN#789            SK: SUMMARY         → Transaction summary
PK: TXN#789            SK: AUDIT#001       → Audit entry 1
PK: TXN#789            SK: AUDIT#002       → Audit entry 2
```


## Multi-Item Entities (Collections)

Multi-item entities store collections as separate DynamoDB items, where each collection element becomes its own item with a unique sort key.

### Defining Multi-Item Entities

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("orders")]
public partial class Order
{
    // Partition key - groups all related items ("ORDER#" prefix)
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    
    // Sort key - differentiates item types
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = "METADATA";
    
    // Order header data
    [DynamoDbAttribute("customerId")]
    public string CustomerId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("orderDate")]
    public DateTime OrderDate { get; set; }
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
    
    // Collection stored as separate items (not mapped to an attribute)
    public List<OrderItem> Items { get; set; } = new();
}

public class OrderItem
{
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Subtotal => Quantity * UnitPrice;
}
```

### Storing Multi-Item Entities

When storing an order with items, each item becomes a separate DynamoDB item:

```csharp fixture=composite-entities
var order = new Order
{
    OrderId = "order123",
    CustomerId = "customer456",
    OrderDate = DateTime.UtcNow,
    Status = "pending",
    Items = new List<OrderItem>
    {
        new() { ProductId = "prod1", ProductName = "Widget", Quantity = 2, UnitPrice = 10.00m },
        new() { ProductId = "prod2", ProductName = "Gadget", Quantity = 1, UnitPrice = 25.00m }
    }
};

// Store order header
await table.Put<Order>()
    .WithItem(new Dictionary<string, AttributeValue>
    {
        [Order.Fields.OrderId] = new AttributeValue { S = Order.Keys.Pk(order.OrderId) },
        [Order.Fields.SortKey] = new AttributeValue { S = "METADATA" },
        [Order.Fields.CustomerId] = new AttributeValue { S = order.CustomerId },
        [Order.Fields.OrderDate] = new AttributeValue { S = order.OrderDate.ToString("o") },
        [Order.Fields.Status] = new AttributeValue { S = order.Status }
    })
    .PutAsync();

// Store each item separately
foreach (var (item, index) in order.Items.Select((item, i) => (item, i)))
{
    await table.Put<Order>()
        .WithItem(new Dictionary<string, AttributeValue>
        {
            [Order.Fields.OrderId] = new AttributeValue { S = Order.Keys.Pk(order.OrderId) },
            [Order.Fields.SortKey] = new AttributeValue { S = $"ITEM#{index:D3}" },
            ["productId"] = new AttributeValue { S = item.ProductId },
            ["productName"] = new AttributeValue { S = item.ProductName },
            ["quantity"] = new AttributeValue { N = item.Quantity.ToString() },
            ["price"] = new AttributeValue { N = item.UnitPrice.ToString() }
        })
        .PutAsync();
}
```


### Querying Multi-Item Entities

Query all items for an order using the partition key:

```csharp fixture=composite-entities
// Query all items for the order (raw items, so the header and the line items come back together)
var response = await table.Orders
    .Query(x => x.OrderId == Order.Keys.Pk("order123"))
    .ToDynamoDbResponseAsync();

// Group items by sort key pattern
var orderHeader = response.Items
    .FirstOrDefault(item => item[Order.Fields.SortKey].S == "METADATA");

var orderItems = response.Items
    .Where(item => item[Order.Fields.SortKey].S.StartsWith("ITEM#"))
    .Select(item => new OrderItem
    {
        ProductId = item["productId"].S,
        ProductName = item["productName"].S,
        Quantity = int.Parse(item["quantity"].N),
        UnitPrice = decimal.Parse(item["price"].N)
    })
    .ToList();

// Reconstruct the composite entity
var order = new Order
{
    OrderId = "order123",
    CustomerId = orderHeader?["customerId"]?.S ?? string.Empty,
    OrderDate = DateTime.Parse(orderHeader?["orderDate"]?.S ?? DateTime.UtcNow.ToString("o")),
    Status = orderHeader?["status"]?.S ?? "unknown",
    Items = orderItems
};
```

## Related Entities with [RelatedEntity] Attribute

The `[RelatedEntity]` attribute enables automatic population of related data based on sort key patterns. This is a more declarative approach than manual grouping.

A composite read (`ToCompositeEntityAsync`, `ToCompositeEntityListAsync`, `FromDynamoDb` of several items) takes every attribute-mapped property of the entity from the primary item, the one whose sort key is the parent's own, exactly as a read of that item alone does, and builds the `[RelatedEntity]` properties from the other items. A `List<string>`, a `HashSet<int>`, a `Dictionary<string, string>` or a `[DynamoDbMap]` list that has `[DynamoDbAttribute]` is therefore one `L`, `SS`, `NS` or `M` attribute of the primary item and is never spread over the related items. Items that a collection should be spread over are related entities.

### Bare RelatedEntity (Recommended)

The simplest way to define a related entity relationship is with a bare `[RelatedEntity]` attribute — no pattern string required. The source generator automatically infers the sort key matching pattern from the child entity's key structure, keeping your parent entity definition clean and eliminating pattern duplication.

```csharp
[DynamoDbTable("invoices", IsDefault = true)]
public partial class Invoice
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "INVOICE")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("invoiceNumber")]
    public string InvoiceNumber { get; set; } = string.Empty;

    // Recommended: pattern inferred from InvoiceLine's key structure
    [RelatedEntity]
    public List<InvoiceLine> Lines { get; set; } = new();
}

[DynamoDbTable("invoices")]
public partial class InvoiceLine
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // Sort key with computed format — the generator reads this structure
    // to produce the matching pattern "INVOICE#*#LINE#*"
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("INVOICE#{InvoiceId}#LINE#{LineNumber}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string InvoiceId { get; set; } = string.Empty;

    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
}
```

**How it works:** The source generator inspects `InvoiceLine`'s sort key definition and derives its `DerivedDiscriminatorPattern` (e.g., `INVOICE#*#LINE#*`). That pattern is then used for sort key matching when assembling the composite entity — identical to what you would write manually with `[RelatedEntity("INVOICE#*#LINE#*")]`.

**Requirements for bare inference:**
- The child entity must be annotated with `[DynamoDbTable]` on the same table as the parent
- The child entity's sort key must have a distinguishing structure (a prefix, computed format, or constant value — not a bare `{0}` key)
- The child entity type is inferred from the property's generic type argument (e.g., `List<InvoiceLine>` → `InvoiceLine`)

### Fallback: Explicit Pattern

If the child entity has a bare sort key with no prefix or computed structure, or if you need a custom matching pattern, provide the pattern string explicitly:

```csharp
[DynamoDbTable("invoices", IsDefault = true)]
public partial class Invoice
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "INVOICE")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("invoiceNumber")]
    public string InvoiceNumber { get; set; } = string.Empty;

    // Explicit pattern — required when inference isn't possible
    [RelatedEntity("INVOICE#*#LINE#*", EntityType = typeof(InvoiceLine))]
    public List<InvoiceLine> Lines { get; set; } = new();
}
```

### Pattern Approach Comparison

| Approach | Syntax | Description | When to Use |
|----------|--------|-------------|-------------|
| Bare (recommended) | `[RelatedEntity]` | Pattern inferred from child entity's `DerivedDiscriminatorPattern` | Default choice — use when child entity has a prefixed or computed sort key |
| Explicit pattern | `[RelatedEntity("INVOICE#*#LINE#*")]` | Pattern specified manually as constructor argument | When child entity has a bare sort key or you need a custom matching pattern |
| Named placeholder | `[RelatedEntity("{InvoiceNumber}#LINE#*")]` | Pattern with property-value references resolved at compile time | When matching requires runtime values from the parent entity |

> **Tip:** Start with bare `[RelatedEntity]` — the source generator will emit a clear compile-time error (FDDB130, FDDB131, or FDDB132) if inference isn't possible, telling you exactly what to fix or suggesting you fall back to an explicit pattern.

### Single Related Entity

Use `[RelatedEntity]` on a property of an entity type, not a list, for a one-to-one relationship. The related type is an entity of the same table:

```csharp
[DynamoDbTable("transactions", IsDefault = true)]
public partial class Transaction
{
    [PartitionKey(Prefix = "TXN")]
    [DynamoDbAttribute("pk")]
    public string TransactionId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = "TXN";

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }

    [DynamoDbAttribute("description")]
    public string Description { get; set; } = string.Empty;

    // Populated from the item with SK = "SUMMARY"
    [RelatedEntity("SUMMARY")]
    public TransactionSummary? Summary { get; set; }
}

[DynamoDbTable("transactions")]
public partial class TransactionSummary
{
    [PartitionKey(Prefix = "TXN")]
    [DynamoDbAttribute("pk")]
    public string TransactionId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = "SUMMARY";

    [DynamoDbAttribute("total_amount")]
    public decimal TotalAmount { get; set; }

    [DynamoDbAttribute("item_count")]
    public int ItemCount { get; set; }

    [DynamoDbAttribute("last_updated")]
    public DateTime LastUpdated { get; set; }
}
```

**How It Works:**

1. Query returns multiple items with the same partition key
2. Source generator identifies items matching the sort key pattern
3. The property is set from the first matching item, and stays `null` when no item matches (a property with an initializer keeps it)

### Collection Related Entities

Use `[RelatedEntity]` with wildcard patterns for one-to-many relationships:

```csharp
[DynamoDbTable("transactions", IsDefault = true)]
public partial class TransactionWithAudit
{
    [PartitionKey(Prefix = "TXN")]
    [DynamoDbAttribute("pk")]
    public string TransactionId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = "SUMMARY";
    
    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
    
    // Automatically populated from items with SK starting with "audit#"
    [RelatedEntity("audit#*")]
    public List<AuditEntry>? AuditEntries { get; set; }
}

// A related entity is an entity of the same table, with its own keys
[DynamoDbTable("transactions")]
public partial class AuditEntry
{
    [PartitionKey(Prefix = "TXN")]
    [DynamoDbAttribute("pk")]
    public string TransactionId { get; set; } = string.Empty;
    
    [SortKey(Prefix = "audit")]
    [DynamoDbAttribute("sk")]
    public string AuditId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("action")]
    public string Action { get; set; } = string.Empty;
    
    [DynamoDbAttribute("timestamp")]
    public DateTime Timestamp { get; set; }
    
    [DynamoDbAttribute("userId")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("details")]
    public string Details { get; set; } = string.Empty;
}
```

The related type must be a `[DynamoDbTable]` entity on the same table as the parent. The generated mapper calls the related type's `FromDynamoDb`, so a plain class (without the attribute) does not compile.


## Sort Key Pattern Matching

Sort key patterns define how related entities are identified and grouped.

### Exact Match Patterns

Match a specific sort key value:

```csharp fixture=composite-entities
// Matches SK = "summary" and sort keys that start with "summary#"
[RelatedEntity("summary")]
public TransactionSummary? Summary { get; set; }

// Matches SK = "PROFILE" and sort keys that start with "PROFILE#"
[RelatedEntity("PROFILE")]
public UserProfile? Profile { get; set; }
```

An exact pattern also matches a sort key that starts with the pattern and `#` (`summary#2024`).

### Wildcard Patterns

Match multiple items using wildcards:

```csharp fixture=composite-entities
// Matches all items with SK starting with "audit#"
// Examples: "audit#001", "audit#002", "audit#abc"
[RelatedEntity("audit#*")]
public List<AuditEntry>? AuditEntries { get; set; }

// Matches all items with SK starting with "ITEM#"
// Examples: "ITEM#001", "ITEM#002", "ITEM#999"
[RelatedEntity("ITEM#*")]
public List<OrderItem>? Items { get; set; }

// Matches all items with SK starting with "ADDRESS#"
// Examples: "ADDRESS#HOME", "ADDRESS#WORK", "ADDRESS#BILLING"
[RelatedEntity("ADDRESS#*")]
public List<Address>? Addresses { get; set; }
```

### Named Placeholder Patterns

You can use `{PropertyName}` tokens in sort key patterns to reference entity properties by name. Named placeholders are resolved at compile time and make patterns self-documenting:

```csharp fixture=composite-entities
// Named placeholder — references the OrderId property by name
// Matches items like "INV-001#LINE#001", "INV-001#LINE#002"
[RelatedEntity("{OrderId}#LINE#*")]
public List<OrderLine>? Lines { get; set; }
```

The equivalent wildcard-only pattern:

```csharp fixture=composite-entities
// Equivalent wildcard-only pattern
[RelatedEntity("*#LINE#*")]
public List<OrderLine>? Lines { get; set; }
```

Named placeholders can be combined with wildcards. The `{PropertyName}` tokens are resolved against entity properties at compile time, while `*` continues to match any segment:

```csharp
[DynamoDbTable("invoices")]
public partial class Invoice
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "INVOICE")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("invoiceNumber")]
    public string InvoiceNumber { get; set; } = string.Empty;

    // Named placeholder resolves InvoiceNumber at compile time
    // Matches: "INVOICE#INV-001#LINE#1", "INVOICE#INV-001#LINE#2"
    [RelatedEntity("{InvoiceNumber}#LINE#*", EntityType = typeof(InvoiceLine))]
    public List<InvoiceLine> Lines { get; set; } = new();
}
```

> **Note:** Existing wildcard-only patterns (e.g., `"ITEM#*"`, `"INVOICE#*#LINE#*"`) continue to work without changes. Named placeholders are an optional alternative syntax.

### Pattern Matching Rules

1. **Exact match**: No wildcard, matches SK exactly (or starts with pattern followed by `#`)
2. **Wildcard match**: `*` matches any single segment between delimiters — the pattern is split by its delimiter and each segment is compared individually
3. **Case sensitive**: Patterns are case-sensitive
4. **Order matters**: Items are returned in sort key order

### How Pattern Matching Works

The source generator emits AOT-safe pattern matching code at compile time. Wildcard patterns are split by their delimiter (inferred from the character before the first `*`, defaulting to `#`), and the generated code checks the sort key segment-by-segment.

For example, `[RelatedEntity("INVOICE#*#LINE#*")]` generates:

```csharp
var sortKey = "INVOICE#INV-001#LINE#1";

var _seg = sortKey.Split('#');
if (_seg.Length == 4 && _seg[0] == "INVOICE" && _seg[2] == "LINE")
{
    // map related entity
}
```

This approach uses only plain string operations (`Split`, `Length`, equality) with zero dependency on `System.Text.RegularExpressions`, making it fully compatible with Native AOT deployment.

**Supported delimiters**: The delimiter is automatically inferred from the pattern. Standard delimiters (`#`, `_`, `:`, `|`) are all supported.

**Known limitation**: Wildcard patterns where `*` is directly adjacent to a literal without a delimiter between them (e.g., `"PREFIX#*SUFFIX"`) are not supported — the delimiter inference treats the character before `*` as the sole delimiter, so `*` always represents an entire segment between delimiters. This is not an issue for standard DynamoDB key patterns which use delimiter-separated segments.

### Multiple Related Entities

Define multiple related entity patterns on the same entity:

```csharp
[DynamoDbTable("customers")]
public partial class Customer
{
    [PartitionKey]
    [Computed(nameof(CustomerId), Format = "CUSTOMER#{0}")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = "PROFILE";
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    
    // Multiple related entity patterns
    [RelatedEntity("ADDRESS#*")]
    public List<Address>? Addresses { get; set; }
    
    [RelatedEntity("ORDER#*")]
    public List<OrderSummary>? RecentOrders { get; set; }
    
    [RelatedEntity("PREFERENCE")]
    public CustomerPreferences? Preferences { get; set; }
}
```

**DynamoDB Items:**
```
PK: CUSTOMER#123       SK: PROFILE           → Customer profile
PK: CUSTOMER#123       SK: ADDRESS#HOME      → Home address
PK: CUSTOMER#123       SK: ADDRESS#WORK      → Work address
PK: CUSTOMER#123       SK: ORDER#001         → Recent order 1
PK: CUSTOMER#123       SK: ORDER#002         → Recent order 2
PK: CUSTOMER#123       SK: PREFERENCE        → Preferences
```

## Single vs Collection Relationships

### Single Related Entity (One-to-One)

Use a nullable property for optional one-to-one relationships:

```csharp
// Single related entity - expects 0 or 1 matching item
[RelatedEntity("summary")]
public TransactionSummary? Summary { get; set; }

[RelatedEntity("PROFILE")]
public UserProfile? Profile { get; set; }
```

**Behavior:**
- If no matching item found: Property is `null`
- If one matching item found: Property is populated
- If multiple matching items found: The first item in the query result is used

### Collection Related Entities (One-to-Many)

Use a `List<T>` for one-to-many relationships:

```csharp fixture=composite-entities
// Collection related entity - expects 0 or more matching items
[RelatedEntity("audit#*")]
public List<AuditEntry>? AuditEntries { get; set; }

[RelatedEntity("ITEM#*")]
public List<OrderItem>? Items { get; set; }
```

**Behavior:**
- If no matching items found: Property is `null` or empty list
- If matching items found: All matching items are added to the list
- Items are ordered by sort key


## Performance Considerations

### Query Efficiency

**✅ Efficient: Single Query for Composite Entity**
```csharp fixture=composite-entities
// One query retrieves all related items and assembles them into the order
var order = await table.Orders
    .Query(x => x.OrderId == Order.Keys.Pk("order123"))
    .ToCompositeEntityAsync<Order>();

// All related entities populated automatically
Console.WriteLine($"Order has {order?.Items?.Count ?? 0} items");
```

**❌ Inefficient: Multiple Queries**
```csharp fixture=composite-entities
// Avoid: Multiple round trips to DynamoDB
var orderHeader = await table.Orders
    .Get(Order.Keys.Pk("order123"), "METADATA")
    .GetItemAsync();

// Separate query for each item type
var items = await table.OrderItems
    .Query(x => x.OrderId == OrderItem.Keys.Pk("order123") && x.SortKey.StartsWith("ITEM#"))
    .ToListAsync();
```

### Item Size Limits

DynamoDB has a 400KB item size limit. For composite entities:

**Best Practices:**
1. **Keep individual items small** - Each item (header, line item, audit entry) should be well under 400KB
2. **Use pagination for large collections** - If you have hundreds of line items, consider pagination
3. **Monitor item sizes** - Use CloudWatch metrics to track item sizes

```
// Good: Each item is small
PK: ORDER#123    SK: METADATA     → 5KB order header
PK: ORDER#123    SK: ITEM#001     → 1KB line item
PK: ORDER#123    SK: ITEM#002     → 1KB line item
// ... 100 more items, each 1KB

// Total: 105KB across 102 items (well within limits)
```

### Read Capacity Considerations

Querying composite entities consumes read capacity based on:
- Number of items returned
- Size of items
- Consistency level (eventually consistent vs strongly consistent)

**Example:**
```csharp fixture=composite-entities
// Query returns 10 items totaling 40KB
// Eventually consistent: 5 RCUs (40KB / 8KB, rounded up)
// Strongly consistent: 10 RCUs (40KB / 4KB, rounded up)

var order = await table.Orders
    .Query(x => x.OrderId == Order.Keys.Pk("order123"))
    .UsingConsistentRead()  // Optional: Use strongly consistent reads
    .ToCompositeEntityAsync<Order>();
```

### Pagination for Large Collections

For entities with many related items, use pagination:

```csharp fixture=composite-entities
var allItems = new List<OrderItem>();
Dictionary<string, AttributeValue>? lastEvaluatedKey = null;

do
{
    var query = table.OrderItems
        .Query(x => x.OrderId == OrderItem.Keys.Pk("order123"))
        .Take(100);  // Limit items per page
    
    if (lastEvaluatedKey != null)
    {
        query = query.StartAt(lastEvaluatedKey);
    }
    
    var items = await query.ToListAsync();
    
    // Process items
    var pageItems = items
        .Where(item => item.SortKey.StartsWith("ITEM#"))
        .ToList();
    
    allItems.AddRange(pageItems);
    
    // Access pagination key via builder.Response
    lastEvaluatedKey = query.Response?.LastEvaluatedKey;
    
} while (lastEvaluatedKey != null);
```

### Batch Operations

Use batch operations for efficient writes:

```csharp fixture=composite-entities
var order = new Order
{
    OrderId = "order123",
    Items = new List<OrderItem>
    {
        new() { OrderId = "order123", SortKey = "001", ProductId = "prod1" },
        new() { OrderId = "order123", SortKey = "002", ProductId = "prod2" }
    }
};

// Batch write for composite entity using static entry point
var batchBuilder = DynamoDbBatch.Write
    .WithClient(client);

// Add order header
batchBuilder.Add(table.Orders.Put(order));

// Add all line items in batch
foreach (var item in order.Items)
{
    batchBuilder.Add(table.OrderItems.Put(item));
}

// Execute batch (up to 25 items per batch)
await batchBuilder.ExecuteAsync();
```


## Limitations

### ToCompositeEntityAsync Pagination Limitation

The `ToCompositeEntityAsync()` and `ToCompositeEntityListAsync()` methods execute a single DynamoDB Query operation and **do not handle pagination automatically**. This means:

1. **All items for a composite entity must fit in a single response** (up to 1MB of data)
2. **If your composite entity spans more items than can fit in one response**, the related entity collections will be incomplete
3. **Each page of results is processed independently** - composite entities are assembled only from items within the same response page

**Example of the limitation:**

```csharp fixture=composite-entities
// This works well for small composite entities
var order = await table.Orders
    .Query(x => x.OrderId == Order.Keys.Pk("order123"))
    .ToCompositeEntityAsync<Order>();

// ⚠️ WARNING: If the order has thousands of line items that exceed 1MB,
// only the items from the first page will be included in order.Items
```

### Recommended Alternatives

For composite entities that may exceed the 1MB response limit, consider these alternatives:

**1. Manual Pagination with Assembly**

```csharp fixture=composite-entities
var allItems = new List<Dictionary<string, AttributeValue>>();
Dictionary<string, AttributeValue>? lastKey = null;

do
{
    var query = table.Orders
        .Query(x => x.OrderId == Order.Keys.Pk("order123"))
        .Take(100);
    
    if (lastKey != null)
    {
        query = query.StartAt(lastKey);
    }
    
    // Use the raw response to collect the items of every type
    var response = await query.ToDynamoDbResponseAsync();
    allItems.AddRange(response.Items);
    
    // Check for more pages
    lastKey = response.LastEvaluatedKey is { Count: > 0 } ? response.LastEvaluatedKey : null;
    
} while (lastKey != null);

// Manually assemble the composite entity from all pages
var order = Order.FromDynamoDb<Order>(allItems);
```

**2. Design Smaller Composite Entities**

Instead of storing thousands of related items, consider:
- Aggregating data (e.g., store summary counts instead of individual items)
- Using separate queries for large collections
- Implementing lazy loading for related entities

```csharp fixture=composite-entities
// Instead of loading all line items with the order
var order = await table.Orders.Get(Order.Keys.Pk(orderId), "METADATA").GetItemAsync();

// Load line items separately, one page at a time (see "Pagination for Large Collections")
var lineItems = await table.OrderItems
    .Query(x => x.OrderId == OrderItem.Keys.Pk(orderId))
    .Take(100)
    .ToListAsync();
order!.Items = lineItems;
```

**3. Use ToListAsync for Individual Items**

If you need to process items individually rather than as a composite entity:

```csharp fixture=composite-entities
// ToListAsync maps one entity type per query (supports pagination via builder.Response.LastEvaluatedKey)
var headers = await table.Orders
    .Query(x => x.OrderId == Order.Keys.Pk("order123"))
    .ToListAsync();

var lineItems = await table.OrderItems
    .Query(x => x.OrderId == OrderItem.Keys.Pk("order123"))
    .ToListAsync();

// Process items individually
var orderHeader = headers.FirstOrDefault(i => i.SortKey == "METADATA");
var expensiveItems = lineItems.Where(i => i.Subtotal > 100m).ToList();
```

### When ToCompositeEntityAsync Works Well

`ToCompositeEntityAsync()` is ideal for:

- **Small to medium composite entities** - Orders with up to ~100 line items
- **Bounded collections** - Entities with a known maximum number of related items
- **Summary data** - Composite entities with aggregated/summary related data
- **Read-heavy workloads** - When you frequently need the complete entity

### Monitoring for Pagination Issues

Check `builder.Response.LastEvaluatedKey` after calling `ToCompositeEntityAsync()` to detect if pagination occurred:

```csharp fixture=composite-entities
using Microsoft.Extensions.Logging;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

var query = table.Orders
    .Query(x => x.OrderId == Order.Keys.Pk("order123"));

var order = await query.ToCompositeEntityAsync<Order>();

// Check if there were more items that weren't included
if (query.Response?.LastEvaluatedKey != null)
{
    // WARNING: The composite entity may be incomplete
    _logger.LogWarning(
        "Composite entity for order {OrderId} may be incomplete - pagination occurred",
        orderId);
}
```

## Real-World Examples

### Example 1: E-Commerce Order with Line Items

Complete implementation of an order with line items:

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [Computed(nameof(OrderId), Format = "ORDER#{0}")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = "METADATA";
    
    // Order header fields
    [DynamoDbAttribute("customerId")]
    public string CustomerId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("orderDate")]
    public DateTime OrderDate { get; set; }
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
    
    [DynamoDbAttribute("shippingAddress")]
    public string ShippingAddress { get; set; } = string.Empty;
    
    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
    
    // Related entities
    [RelatedEntity("ITEM#*")]
    public List<OrderItem>? Items { get; set; }
    
    [RelatedEntity("PAYMENT")]
    public PaymentInfo? Payment { get; set; }
}

public class OrderItem
{
    public string ProductId { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Discount { get; set; }
    public decimal Subtotal => (UnitPrice * Quantity) - Discount;
}

public class PaymentInfo
{
    public string PaymentMethod { get; set; } = string.Empty;
    public string TransactionId { get; set; } = string.Empty;
    public DateTime PaymentDate { get; set; }
    public decimal Amount { get; set; }
}
```

**Usage:**

```csharp fixture=composite-entities
// Create order with items
var order = new Order
{
    OrderId = Order.Keys.Pk(Guid.NewGuid().ToString()),
    CustomerId = "customer123",
    OrderDate = DateTime.UtcNow,
    Status = "pending",
    ShippingAddress = "123 Main St, City, State 12345",
    Items = new List<OrderItem>
    {
        new() { ProductId = "prod1", ProductName = "Widget", Quantity = 2, UnitPrice = 10.00m, Discount = 0 },
        new() { ProductId = "prod2", ProductName = "Gadget", Quantity = 1, UnitPrice = 25.00m, Discount = 2.50m }
    }
};

order.Total = order.Items.Sum(i => i.Subtotal);

// Store order (header + items)
await table.Orders.PutAsync(order);

for (var i = 0; i < order.Items.Count; i++)
{
    var item = order.Items[i];
    item.OrderId = order.OrderId;
    item.SortKey = OrderItem.Keys.Sk($"{i + 1:D3}");
    await table.OrderItems.PutAsync(item);
}

// Retrieve complete order
var retrievedOrder = await table.Orders
    .Query(x => x.OrderId == order.OrderId)
    .ToCompositeEntityAsync<Order>();

Console.WriteLine($"Order {retrievedOrder?.OrderId} has {retrievedOrder?.Items?.Count} items");
Console.WriteLine($"Total: ${retrievedOrder?.Total}");
```

### Example 2: Customer with Addresses and Preferences

Multi-relationship composite entity:

```csharp
[DynamoDbTable("customers")]
public partial class Customer
{
    [PartitionKey]
    [Computed(nameof(CustomerId), Format = "CUSTOMER#{0}")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = "PROFILE";
    
    // Customer profile fields
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    
    [DynamoDbAttribute("phone")]
    public string Phone { get; set; } = string.Empty;
    
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
    
    // Related entities
    [RelatedEntity("ADDRESS#*")]
    public List<Address>? Addresses { get; set; }
    
    [RelatedEntity("PREFERENCES")]
    public CustomerPreferences? Preferences { get; set; }
}

public class Address
{
    public string Type { get; set; } = string.Empty;  // HOME, WORK, BILLING
    public string Street { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string ZipCode { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
}

public class CustomerPreferences
{
    public string Theme { get; set; } = "light";
    public string Language { get; set; } = "en";
    public bool EmailNotifications { get; set; } = true;
    public bool SmsNotifications { get; set; } = false;
}
```

**DynamoDB Structure:**
```
PK: CUSTOMER#123       SK: PROFILE           → Customer profile
PK: CUSTOMER#123       SK: ADDRESS#HOME      → Home address
PK: CUSTOMER#123       SK: ADDRESS#WORK      → Work address
PK: CUSTOMER#123       SK: ADDRESS#BILLING   → Billing address
PK: CUSTOMER#123       SK: PREFERENCES       → Preferences
```

**Usage:**

```csharp
// Query customer with all related data
var response = await table.Query<Customer>()
    .Where($"{CustomerFields.CustomerId} = {{0}}", CustomerKeys.Pk("customer123"))
    .ToListAsync();

var customer = response.Items.First();

// Access related entities
Console.WriteLine($"Customer: {customer.Name}");
Console.WriteLine($"Addresses: {customer.Addresses?.Count ?? 0}");
Console.WriteLine($"Theme: {customer.Preferences?.Theme ?? "default"}");

// Find default address
var defaultAddress = customer.Addresses?.FirstOrDefault(a => a.IsDefault);
if (defaultAddress != null)
{
    Console.WriteLine($"Default: {defaultAddress.Street}, {defaultAddress.City}");
}
```


### Example 3: Transaction with Ledger Entries and Audit Trail

Financial transaction with multiple related collections:

```csharp
[DynamoDbTable("transactions", IsDefault = true)]
public partial class Transaction
{
    [PartitionKey]
    [Computed("TENANT#{TenantId}#TXN#{TransactionId}")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    
    [Extracted("Pk", 0)]
    public string TenantId { get; set; } = string.Empty;
    
    [Extracted("Pk", 1)]
    public string TransactionId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = "SUMMARY";
    
    // Transaction summary fields
    [DynamoDbAttribute("description")]
    public string Description { get; set; } = string.Empty;
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "draft";
    
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
    
    [DynamoDbAttribute("createdBy")]
    public string CreatedBy { get; set; } = string.Empty;
    
    // Related entities
    [RelatedEntity("LEDGER#*")]
    public List<LedgerEntry>? LedgerEntries { get; set; }
    
    [RelatedEntity("AUDIT#*")]
    public List<AuditEntry>? AuditTrail { get; set; }
}

// Related entities are entities of the same table; they share the transaction's partition key
[DynamoDbTable("transactions")]
public partial class LedgerEntry
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    
    [SortKey(Prefix = "LEDGER")]
    [DynamoDbAttribute("sk")]
    public string LedgerId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("accountId")]
    public string AccountId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("debitAmount")]
    public decimal DebitAmount { get; set; }
    
    [DynamoDbAttribute("creditAmount")]
    public decimal CreditAmount { get; set; }
    
    [DynamoDbAttribute("description")]
    public string Description { get; set; } = string.Empty;
}

[DynamoDbTable("transactions")]
public partial class AuditEntry
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    
    [SortKey(Prefix = "AUDIT")]
    [DynamoDbAttribute("sk")]
    public string AuditId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("action")]
    public string Action { get; set; } = string.Empty;
    
    [DynamoDbAttribute("timestamp")]
    public DateTime Timestamp { get; set; }
    
    [DynamoDbAttribute("userId")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("details")]
    public string Details { get; set; } = string.Empty;
    
    [DynamoDbAttribute("changes")]
    public Dictionary<string, string> Changes { get; set; } = new();
}
```

**DynamoDB Structure:**
```
PK: TENANT#abc#TXN#123    SK: SUMMARY        → Transaction summary
PK: TENANT#abc#TXN#123    SK: LEDGER#001     → Ledger entry 1
PK: TENANT#abc#TXN#123    SK: LEDGER#002     → Ledger entry 2
PK: TENANT#abc#TXN#123    SK: AUDIT#001      → Audit entry 1
PK: TENANT#abc#TXN#123    SK: AUDIT#002      → Audit entry 2
PK: TENANT#abc#TXN#123    SK: AUDIT#003      → Audit entry 3
```

**Usage:**

```csharp fixture=composite-entities
// Create transaction with ledger entries
var transaction = new Transaction
{
    TenantId = "tenant123",
    TransactionId = Guid.NewGuid().ToString(),
    Description = "Payment received",
    Status = "draft",
    CreatedAt = DateTime.UtcNow,
    CreatedBy = "user456",
    LedgerEntries = new List<LedgerEntry>
    {
        new() { LedgerId = "ledger1", AccountId = "cash", DebitAmount = 100.00m, CreditAmount = 0 },
        new() { LedgerId = "ledger2", AccountId = "revenue", DebitAmount = 0, CreditAmount = 100.00m }
    }
};

// Store transaction: the summary item, then one item per ledger entry
var pk = Transaction.Keys.Pk(transaction.TenantId, transaction.TransactionId);
await transactionTable.Transactions.PutAsync(transaction);

foreach (var ledgerEntry in transaction.LedgerEntries)
{
    ledgerEntry.Pk = pk;
    ledgerEntry.LedgerId = LedgerEntry.Keys.Sk(ledgerEntry.LedgerId);
    await transactionTable.LedgerEntries.PutAsync(ledgerEntry);
}

// Add audit entry
await transactionTable.AuditEntries.PutAsync(new AuditEntry
{
    Pk = pk,
    AuditId = AuditEntry.Keys.Sk("001"),
    Action = "CREATED",
    Timestamp = DateTime.UtcNow,
    UserId = "user456",
    Details = "Transaction created"
});

// Retrieve complete transaction with audit trail
var fullTransaction = await transactionTable.Transactions
    .Query(x => x.Pk == pk)
    .ToCompositeEntityAsync<Transaction>();

Console.WriteLine($"Transaction has {fullTransaction?.LedgerEntries?.Count} ledger entries");
Console.WriteLine($"Audit trail has {fullTransaction?.AuditTrail?.Count} entries");
```

## Best Practices

### 1. Use Consistent Sort Key Prefixes

```
// ✅ Good - consistent prefix pattern
METADATA          → Main entity
ITEM#001          → Collection items
ITEM#002
ADDRESS#HOME      → Related entities
ADDRESS#WORK
AUDIT#001         → Audit trail
AUDIT#002

// ❌ Avoid - inconsistent patterns
MAIN              → Hard to distinguish
item_1            → Inconsistent casing
addr-home         → Different separator
audit001          → No separator
```

### 2. Order Sort Keys for Efficient Queries

```
// ✅ Good - sortable format with zero-padding
ITEM#001
ITEM#002
ITEM#010
ITEM#100

// ❌ Avoid - not sortable
ITEM#1
ITEM#2
ITEM#10
ITEM#100
// Results in: ITEM#1, ITEM#10, ITEM#100, ITEM#2 (wrong order)
```

### 3. Keep Related Entity Types Separate

```csharp fixture=composite-entities
// ✅ Good - clear separation
[RelatedEntity("ITEM#*")]
public List<OrderItem>? Items { get; set; }

[RelatedEntity("PAYMENT#*")]
public List<Payment>? Payments { get; set; }

// ❌ Avoid - overlapping patterns
[RelatedEntity("*")]  // Matches everything
public List<object>? AllRelated { get; set; }
```

### 4. Use Transactions for Consistency

```csharp fixture=composite-entities
// ✅ Good - atomic write of composite entity
var txnBuilder = DynamoDbTransactions.Write;

// Add order header
txnBuilder = txnBuilder.Add(table.Orders.Put(order));

// Add all items in same transaction
foreach (var item in order.Items!)
{
    txnBuilder = txnBuilder.Add(table.OrderItems.Put(item));
}

await txnBuilder.ExecuteAsync();
```

### 5. Consider Item Count Limits

DynamoDB queries return up to 1MB of data. For large composite entities:

```csharp fixture=composite-entities
// ✅ Good - paginate large collections
var allItems = new List<OrderItem>();
Dictionary<string, AttributeValue>? lastKey = null;

do
{
    var query = table.OrderItems
        .Query(x => x.OrderId == OrderItem.Keys.Pk("order123"))
        .Take(100);
    
    if (lastKey != null)
    {
        query = query.StartAt(lastKey);
    }
    
    var items = await query.ToListAsync();
    
    // Process page
    allItems.AddRange(items);
    
    // Access pagination key via builder.Response
    lastKey = query.Response?.LastEvaluatedKey;
    
} while (lastKey != null);
```

## Next Steps

- **[Global Secondary Indexes](GlobalSecondaryIndexes.md)** - Query composite entities by different attributes
- **[Performance Optimization](PerformanceOptimization.md)** - Optimize composite entity queries
- **[Querying Data](../core-features/QueryingData.md)** - Advanced query patterns
- **[Batch Operations](../core-features/BatchOperations.md)** - Efficient batch writes

---

[Previous: Advanced Topics](README.md) | [Next: Global Secondary Indexes](GlobalSecondaryIndexes.md)

**See Also:**
- [Entity Definition](../core-features/EntityDefinition.md)
- [Expression Formatting](../core-features/ExpressionFormatting.md)
- [Transactions](../core-features/Transactions.md)
- [Attribute Reference](../reference/AttributeReference.md)
