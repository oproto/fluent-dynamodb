---
title: "Multi-Entity Tables"
category: "advanced-topics"
order: 2
keywords: ["multi-entity", "single-table design", "entity accessors", "default entity", "table consolidation"]
related: ["../getting-started/SingleEntityTables.md", "CompositeEntities.md", "../core-features/EntityDefinition.md"]
---

[Documentation](../README.md) > [Advanced Topics](README.md) > Multi-Entity Tables

# Multi-Entity Tables

[Previous: Composite Entities](CompositeEntities.md) | [Next: Global Secondary Indexes](GlobalSecondaryIndexes.md)

---

This guide covers single-table design patterns where multiple entity types share the same DynamoDB table. This is an advanced pattern that provides significant benefits for complex applications.

## Overview

In a multi-entity table design, multiple entity types coexist in a single DynamoDB table, differentiated by their partition and sort key patterns. This is a powerful pattern for:

- **Single-table design**: Minimize table count and optimize for access patterns
- **Related entities**: Store related data together for efficient queries
- **Cost optimization**: Reduce provisioned capacity costs
- **Transaction support**: Coordinate operations across entity types in a single transaction

**Key Benefits:**
- Efficient queries across related entities
- Reduced table management overhead
- Better support for complex access patterns
- Atomic transactions across entity types

**When to Use:**
- Multiple entities share access patterns
- Entities have hierarchical relationships
- You need to query related entities together
- Cost optimization is important


## Basic Multi-Entity Table

The simplest multi-entity table with a default entity:

```csharp
using Oproto.FluentDynamoDb.Attributes;

// Default entity - used for table-level operations
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    // Stored as "ORDER#<OrderId>"; OrderId is filled from it when an item is read
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}")]
    public string Sk { get; set; } = string.Empty;
    
    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
    
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Secondary entity - shares the same table
[DynamoDbTable("ecommerce")]
public partial class OrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    // Stored as "ORDER#<OrderId>#LINE#<LineNumber>"
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}#LINE#{LineNumber}")]
    public string Sk { get; set; } = string.Empty;
    
    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;
    
    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }
    
    [DynamoDbAttribute("productId")]
    public string ProductId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
    
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}
```

The sort key is a `[Computed]` attribute built from the `[Extracted]` properties next to it, so setting `OrderId` (and `LineNumber`) is enough to produce the `ORDER#...` sort key when the entity is written.


**What Gets Generated:**

The source generator creates a single table class named `EcommerceTable` with entity-specific accessors. This listing is abridged (signatures only, bodies omitted):

```csharp skip
// Generated: EcommerceTable.g.cs (abridged)
public partial class EcommerceTable : IDynamoDbTable
{
    public EcommerceTable(IAmazonDynamoDB client, string tableName);
    public EcommerceTable(IAmazonDynamoDB client, string tableName, FluentDynamoDbOptions? options);

    // Entity-specific accessors
    public OrderAccessor Orders { get; }
    public OrderLineAccessor OrderLines { get; }

    // Table-level operations use the default entity (Order)
    public GetItemRequestBuilder<Order> Get(string pk, string sk);
    public QueryRequestBuilder<Order> Query(Expression<Func<Order, bool>> keyCondition);
    public PutItemRequestBuilder<Order> Put(Order entity);
    // ... other table-level operations for Order

    // Nested accessor classes
    public class OrderAccessor
    {
        public GetItemRequestBuilder<Order> Get(string pk, string sk);
        public QueryRequestBuilder<Order> Query(Expression<Func<Order, bool>> keyCondition);
        public PutItemRequestBuilder<Order> Put(Order entity);
        // ... other operations
    }

    public class OrderLineAccessor
    {
        public GetItemRequestBuilder<OrderLine> Get(string pk, string sk);
        public QueryRequestBuilder<OrderLine> Query(Expression<Func<OrderLine, bool>> keyCondition);
        public PutItemRequestBuilder<OrderLine> Put(OrderLine entity);
        // ... other operations
    }
}
```


## Using Multi-Entity Tables

### Creating the Table Instance

```csharp fixture=multi-entity
using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb.Storage;

var client = new AmazonDynamoDBClient();
var ecommerceTable = new EcommerceTable(client, "ecommerce");
```

### Entity Accessor Usage

Access entity-specific operations through the accessor properties:

```csharp fixture=multi-entity
// Create an order using the Orders accessor
var order = new Order
{
    CustomerId = "customer123",
    OrderId = "order456",
    Total = 199.99m,
    Status = "pending"
};

await ecommerceTable.Orders.Put(order)
    .PutAsync();

// Create order lines using the OrderLines accessor
var line1 = new OrderLine
{
    CustomerId = "customer123",
    OrderId = "order456",
    LineNumber = 1,
    ProductId = "prod789",
    Quantity = 2,
    Price = 99.99m
};

await ecommerceTable.OrderLines.Put(line1)
    .PutAsync();

// Get a specific order
var fetchedOrder = await ecommerceTable.Orders
    .Get("customer123", Order.Keys.Sk("order456"))
    .GetItemAsync();

// Query all order lines for an order
var lines = await ecommerceTable.OrderLines
    .Query(x => x.CustomerId == "customer123" && x.Sk.StartsWith("ORDER#order456#LINE#"))
    .ToListAsync();

foreach (var line in lines)
{
    Console.WriteLine($"Line {line.LineNumber}: {line.ProductId} x {line.Quantity}");
}
```

**Notice:** Operations are called on entity accessors (`ecommerceTable.Orders.Get(...)`, `ecommerceTable.OrderLines.Query(...)`), not directly on the table.


### Table-Level Operations Using Default Entity

Since `Order` is marked as the default entity (`IsDefault = true`), table-level operations are available and use the `Order` type:

```csharp fixture=multi-entity
// These are equivalent:
var order1 = await ecommerceTable.Get("customer123", Order.Keys.Sk("order456"))
    .GetItemAsync();

var order2 = await ecommerceTable.Orders.Get("customer123", Order.Keys.Sk("order456"))
    .GetItemAsync();

// Both return the Order (or null when it does not exist)

// Query all orders for a customer (table-level)
var customerOrders = await ecommerceTable
    .Query(x => x.CustomerId == "customer123" && x.Sk.StartsWith("ORDER#"))
    .ToListAsync();

// This is equivalent to:
var customerOrders2 = await ecommerceTable.Orders
    .Query(x => x.CustomerId == "customer123" && x.Sk.StartsWith("ORDER#"))
    .ToListAsync();
```

**Convenience:** Table-level operations provide a shorthand for the default entity, making common operations more concise.


## Default Entity Selection

### IsDefault = true

When multiple entities share a table, you must mark exactly one as the default:

```csharp
// ✅ Correct - Order is the default entity
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    // ...
}

[DynamoDbTable("ecommerce")]
public partial class OrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    // ...
}

[DynamoDbTable("ecommerce")]
public partial class Payment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    // ...
}
```

### Compile-Time Validation

The source generator enforces default entity rules:

```csharp skip
// ❌ Error FDDB001: No default specified
[DynamoDbTable("ecommerce")]
public partial class Order { }

[DynamoDbTable("ecommerce")]
public partial class OrderLine { }

// Compiler error: Table 'ecommerce' has multiple entities but no default specified. 
// Mark one entity with IsDefault = true
```

```csharp skip
// ❌ Error FDDB002: Multiple defaults
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order { }

[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class OrderLine { }

// Compiler error: Table 'ecommerce' has multiple entities marked as default. 
// Only one entity can be marked with IsDefault = true
```

### Choosing the Default Entity

Select the entity that:
- Is most frequently accessed
- Represents the primary concept of the table
- Is used in the majority of operations

In an e-commerce table, `Order` is typically the default because most operations revolve around orders.


## Transaction Operations

Transaction and batch operations are always available at the table level and can coordinate operations across multiple entity types:

```csharp fixture=multi-entity
var ecommerceTable = new EcommerceTable(client, "ecommerce");

// Create order and order lines in a single transaction
var order = new Order
{
    CustomerId = "customer123",
    OrderId = "order456",
    Total = 199.98m,
    Status = "pending"
};

var line1 = new OrderLine
{
    CustomerId = "customer123",
    OrderId = "order456",
    LineNumber = 1,
    ProductId = "prod789",
    Quantity = 2,
    Price = 99.99m
};

var line2 = new OrderLine
{
    CustomerId = "customer123",
    OrderId = "order456",
    LineNumber = 2,
    ProductId = "prod101",
    Quantity = 1,
    Price = 99.99m
};

// Transaction across multiple entity types using static entry point
await DynamoDbTransactions.Write
    .Add(ecommerceTable.Orders.Put(order))
    .Add(ecommerceTable.OrderLines.Put(line1))
    .Add(ecommerceTable.OrderLines.Put(line2))
    .ExecuteAsync();

// All items are created atomically or none are created
```

### Batch Operations

```csharp fixture=multi-entity
// Batch write multiple entity types using static entry point
await DynamoDbBatch.Write
    .Add(ecommerceTable.Orders.Put(order1))
    .Add(ecommerceTable.Orders.Put(order2))
    .Add(ecommerceTable.OrderLines.Put(line1))
    .Add(ecommerceTable.OrderLines.Put(line2))
    .Add(ecommerceTable.OrderLines.Put(line3))
    .ExecuteAsync();

// Batch get items of different types
var batchResponse = await DynamoDbBatch.Get
    .Add(ecommerceTable.Orders.Get("customer123", Order.Keys.Sk("order456")))
    .Add(ecommerceTable.OrderLines.Get("customer123", OrderLine.Keys.Sk("order456", 1)))
    .Add(ecommerceTable.OrderLines.Get("customer123", OrderLine.Keys.Sk("order456", 2)))
    .ExecuteAsync();
```

**Important:** Transaction and batch operations use static entry points (`DynamoDbTransactions.Write`, `DynamoDbBatch.Write`, `DynamoDbBatch.Get`) and can coordinate operations across multiple tables and entity types.


## Complete Example: E-Commerce Application

Here's a complete example showing a multi-entity table for an e-commerce application:

```csharp
// Orders - Default entity
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}")]
    public string Sk { get; set; } = string.Empty;
    
    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
    
    // Partition key of the StatusIndex GSI
    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
    
    // Sort key of the StatusIndex GSI
    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Order Lines
[DynamoDbTable("ecommerce")]
public partial class OrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}#LINE#{LineNumber:D3}")]
    public string Sk { get; set; } = string.Empty;
    
    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;
    
    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }
    
    [DynamoDbAttribute("productId")]
    public string ProductId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("productName")]
    public string ProductName { get; set; } = string.Empty;
    
    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
    
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}

// Payments
[DynamoDbTable("ecommerce")]
public partial class Payment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}#PAYMENT")]
    public string Sk { get; set; } = string.Empty;
    
    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("paymentId")]
    public string PaymentId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
    
    [DynamoDbAttribute("method")]
    public string Method { get; set; } = string.Empty;
    
    // Same StatusIndex configuration as Order, so both entities share one index
    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
    
    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    
    [DynamoDbAttribute("processedAt")]
    public DateTime? ProcessedAt { get; set; }
}

// Shipments
[DynamoDbTable("ecommerce")]
public partial class Shipment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}#SHIPMENT")]
    public string Sk { get; set; } = string.Empty;
    
    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("trackingNumber")]
    public string TrackingNumber { get; set; } = string.Empty;
    
    [DynamoDbAttribute("carrier")]
    public string Carrier { get; set; } = string.Empty;
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "preparing";
    
    [DynamoDbAttribute("shippedAt")]
    public DateTime? ShippedAt { get; set; }
    
    [DynamoDbAttribute("deliveredAt")]
    public DateTime? DeliveredAt { get; set; }
}
```


### Usage Example

```csharp fixture=multi-entity
var client = new AmazonDynamoDBClient();
var ecommerceTable = new EcommerceTable(client, "ecommerce");

// Create a complete order with all related entities in a transaction
var order = new Order
{
    CustomerId = "customer123",
    OrderId = "order456",
    Total = 299.97m,
    Status = "pending"
};

var line1 = new OrderLine
{
    CustomerId = "customer123",
    OrderId = "order456",
    LineNumber = 1,
    ProductId = "prod789",
    ProductName = "Widget Pro",
    Quantity = 2,
    Price = 99.99m
};

var line2 = new OrderLine
{
    CustomerId = "customer123",
    OrderId = "order456",
    LineNumber = 2,
    ProductId = "prod101",
    ProductName = "Gadget Plus",
    Quantity = 1,
    Price = 99.99m
};

var payment = new Payment
{
    CustomerId = "customer123",
    OrderId = "order456",
    PaymentId = "pay789",
    Amount = 299.97m,
    Method = "credit_card",
    Status = "pending"
};

// Create everything atomically using static entry point
await DynamoDbTransactions.Write
    .Add(ecommerceTable.Orders.Put(order))
    .Add(ecommerceTable.OrderLines.Put(line1))
    .Add(ecommerceTable.OrderLines.Put(line2))
    .Add(ecommerceTable.Payments.Put(payment))
    .ExecuteAsync();

// Query the order and everything stored under its sort key prefix.
// One request reads all of it, but ToListAsync() on the Order query maps
// only the items that match Order (see Pattern 1 below).
var orderItems = await ecommerceTable
    .Query(x => x.CustomerId == "customer123" && x.Sk.StartsWith("ORDER#order456"))
    .ToListAsync();

// Query just order lines
var orderLines = await ecommerceTable.OrderLines
    .Query(x => x.CustomerId == "customer123" && x.Sk.StartsWith("ORDER#order456#LINE#"))
    .ToListAsync();

// Get specific payment
var fetchedPayment = await ecommerceTable.Payments
    .Get("customer123", Payment.Keys.Sk("order456"))
    .GetItemAsync();

// Query orders by status using the StatusIndex GSI
var pendingOrders = await ecommerceTable.StatusIndex
    .Query<Order>(x => x.Status == "pending")
    .ToListAsync();

// Update order status and create shipment atomically using static entry point
await DynamoDbTransactions.Write
    .Add(ecommerceTable.Orders.Update("customer123", Order.Keys.Sk("order456"))
        .Set(x => new OrderUpdateModel { Status = "shipped" }))
    .Add(ecommerceTable.Shipments.Put(new Shipment
    {
        CustomerId = "customer123",
        OrderId = "order456",
        TrackingNumber = "TRACK123",
        Carrier = "UPS",
        Status = "in_transit",
        ShippedAt = DateTime.UtcNow
    }))
    .ExecuteAsync();
```


## Access Pattern Design

Multi-entity tables excel when entities share access patterns. Here's how to design effective access patterns:

### Pattern 1: Hierarchical Data

Store parent and child entities together:

```
PK: customer123
SK: ORDER#order456              → Order
SK: ORDER#order456#LINE#001     → OrderLine
SK: ORDER#order456#LINE#002     → OrderLine
SK: ORDER#order456#PAYMENT      → Payment
SK: ORDER#order456#SHIPMENT     → Shipment
```

**Query:** Read the order and all related items with one query. `ToListAsync()` on an `Order` query maps only the items that match `Order`; the other items under the prefix are read but not mapped (use [Composite Entities](CompositeEntities.md) to map related items onto the parent):
```csharp fixture=multi-entity
var allItems = await ecommerceTable
    .Query(x => x.CustomerId == "customer123" && x.Sk.StartsWith("ORDER#order456"))
    .ToListAsync();
```

### Pattern 2: Time-Series Data

Store events with timestamps:

```
PK: customer123
SK: ORDER#order456                      → Order
SK: ORDER#order456#EVENT#2024-01-15     → OrderEvent
SK: ORDER#order456#EVENT#2024-01-16     → OrderEvent
SK: ORDER#order456#EVENT#2024-01-17     → OrderEvent
```

**Query:** Get order events for a date range. The `OrderEvent` entity shares the `ecommerce` table and keeps the date in its sort key:
```csharp
[DynamoDbTable("ecommerce")]
public partial class OrderEvent
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}#EVENT#{EventDate:yyyy-MM-dd}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;

    [Extracted("Sk", 1)]
    public DateTime EventDate { get; set; }

    [DynamoDbAttribute("description")]
    public string Description { get; set; } = string.Empty;
}

var ecommerceTable = new EcommerceTable(client, "ecommerce");

var recentActivity = await ecommerceTable.OrderEvents
    .Query(x => x.CustomerId == "customer123" &&
                x.Sk.Between("ORDER#order456#EVENT#2024-01-15", "ORDER#order456#EVENT#2024-01-20"))
    .ToListAsync();
```

### Pattern 3: Status-Based Queries

Use GSI for status queries across entity types:

```csharp fixture=multi-entity
// Query all pending orders
var pendingOrders = await ecommerceTable.StatusIndex
    .Query<Order>(x => x.Status == "pending")
    .ToListAsync();

// Query pending payments (Payment declares the same StatusIndex)
var pendingPayments = await ecommerceTable.StatusIndex
    .Query<Payment>(x => x.Status == "pending")
    .ToListAsync();
```


## Customizing Entity Accessors

You can customize how entity accessors are generated using attributes. For complete details and advanced patterns, see [Table Generation Customization](TableGenerationCustomization.md).

### Custom Accessor Names

Use `[GenerateEntityProperty]` to customize the accessor property name:

```csharp
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    // ...
}

[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Name = "Lines")]  // Custom name
public partial class OrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    // ...
}

// Usage: the accessor is named Lines instead of OrderLines
var ecommerceTable = new EcommerceTable(client, "ecommerce");
var lines = await ecommerceTable.Lines
    .Query(x => x.CustomerId == "customer123")
    .ToListAsync();
```

### Hiding Entity Accessors

Use `Generate = false` to hide entity accessors:

```csharp
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}

[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Generate = false)]  // No accessor generated
public partial class InternalAuditLog
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    // ...
}
```

This is useful for internal entities that you don't want exposed in the public API.

### Accessor Visibility

Control accessor visibility with the `Modifier` property:

```csharp
[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Modifier = AccessModifier.Internal)]
public partial class OrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    // ...
}
```

**Generated code:**
```csharp skip
// Generated (abridged)
public partial class EcommerceTable
{
    // Internal accessor - not visible outside assembly
    internal OrderLineAccessor OrderLines { get; }
}
```

This allows you to create custom public methods that call internal generated methods.

**For more customization options, see [Table Generation Customization](TableGenerationCustomization.md).**


## Customizing Operation Methods

Control which operations are generated and their visibility using `[GenerateAccessors]`. For complete details and advanced patterns, see [Table Generation Customization](TableGenerationCustomization.md).

### Selective Operation Generation

Generate only specific operations:

```csharp
[DynamoDbTable("ecommerce")]
[GenerateAccessors(Operations = TableOperation.Get | TableOperation.Query)]
public partial class ReadOnlyEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // Only Get() and Query() methods are generated
    // No Put(), Delete(), or Update() methods
}
```

### Disabling Operations

Disable specific operations:

```csharp
[DynamoDbTable("ecommerce")]
[GenerateAccessors(Operations = TableOperation.Delete, Generate = false)]
public partial class ImmutableEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // All operations except Delete() are generated
}
```

### Operation Visibility

Control visibility of specific operations:

```csharp
[DynamoDbTable("ecommerce")]
[GenerateAccessors(
    Operations = TableOperation.Get | TableOperation.Scan | TableOperation.Put | TableOperation.Delete | TableOperation.Update,
    Modifier = AccessModifier.Internal)]
[GenerateAccessors(Operations = TableOperation.Query, Modifier = AccessModifier.Public)]
public partial class OrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    // All operations are internal except Query() which is public
}
```

Each operation can be configured by only one `[GenerateAccessors]` attribute per entity (FDDB003 otherwise), so list the internal operations explicitly instead of combining `TableOperation.All` with a second attribute for `Query`.

`[GenerateAccessors]` accepts `Public` and `Internal`. `Private` and `Protected` are error [FDDB007](../diagnostics/FDDB/FDDB007.md). To hide the accessor property from other code, use `[GenerateEntityProperty(Modifier = AccessModifier.Private)]`.

**Generated code:**
```csharp skip
// Generated (abridged)
public class OrderLineAccessor
{
    internal GetItemRequestBuilder<OrderLine> Get(string pk, string sk);
    public QueryRequestBuilder<OrderLine> Query(Expression<Func<OrderLine, bool>> keyCondition);  // Public
    internal PutItemRequestBuilder<OrderLine> Put(OrderLine entity);
    internal DeleteItemRequestBuilder<OrderLine> Delete(string pk, string sk);
    internal UpdateItemRequestBuilder<OrderLine> Update(string pk, string sk);
}
```

### Creating Custom Public APIs

Use internal generated methods to create custom public APIs:

```csharp
// Generated accessor with internal operations
[DynamoDbTable("ecommerce")]
[GenerateAccessors(Operations = TableOperation.All, Modifier = AccessModifier.Internal)]
public partial class OrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}#LINE#{LineNumber:D3}")]
    public string Sk { get; set; } = string.Empty;
    
    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;
    
    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }
    
    [DynamoDbAttribute("productId")]
    public string ProductId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
}

// Custom partial class with public methods
public partial class EcommerceTable
{
    // Custom public method that calls internal generated method
    public async Task<List<OrderLine>> GetOrderLinesAsync(string customerId, string orderId)
    {
        return await OrderLines.Query(x => x.CustomerId == customerId && x.Sk.StartsWith($"ORDER#{orderId}#LINE#"))  // Internal accessor
            .ToListAsync();
    }
    
    // Custom public method with validation
    public async Task AddOrderLineAsync(OrderLine line)
    {
        if (line.Quantity <= 0)
            throw new ArgumentException("Quantity must be positive", nameof(line));
        
        if (string.IsNullOrEmpty(line.ProductId))
            throw new ArgumentException("ProductId is required", nameof(line));
        
        await OrderLines.Put(line)  // Internal accessor
            .PutAsync();
    }
}

// Usage
var table = new EcommerceTable(client, "ecommerce");

// Use custom public API
var lines = await table.GetOrderLinesAsync("customer123", "order456");

// Internal accessor not accessible from another assembly
// var response = await table.OrderLines.Query(); // Compile error
```

**For complete examples including business logic encapsulation and library design patterns, see [Table Generation Customization](TableGenerationCustomization.md).**


## Index Consolidation

In multi-entity tables, indexes defined on any entity are consolidated onto the generated table class. This means you can define indexes on different entities and they will all be available on the table.

### How Index Consolidation Works

When multiple entities share a table, the source generator:
1. Collects all index definitions from all entities
2. Merges indexes with the same name if they have identical configurations
3. Reports errors for conflicting index configurations
4. Generates index properties on the table class for all valid indexes

```csharp
// Order entity with status index
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;
    
    [GsiPartitionKey("status-index")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}

// Customer entity with email index
[DynamoDbTable("ecommerce")]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;
    
    [GsiPartitionKey("email-index")]
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
}

// Both indexes are available on the generated table class
var ordersByStatus = await table.StatusIndex.Query<Order>(x => x.Status == "pending").ToListAsync();
var customersByEmail = await table.EmailIndex.Query<Customer>(x => x.Email == "user@example.com").ToListAsync();
```

### Index Consolidation Rules

| Scenario | Behavior |
|----------|----------|
| Same index name, same configuration | Single index property generated |
| Same index name, different partition key | FDDB053 diagnostic error |
| Same index name, different sort key | FDDB054 diagnostic error |
| Same index name, different type (GSI vs LSI) | FDDB055 diagnostic error |
| Index on non-default entity only | Index property generated normally |

### Shared Indexes Across Entities

When multiple entities use the same index with identical configuration, a single index property is generated:

```csharp
// Both entities use the same GSI with identical configuration
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [GsiPartitionKey("gsi1")]
    [DynamoDbAttribute("gsi1pk")]
    public string Gsi1Pk { get; set; } = string.Empty;
}

[DynamoDbTable("ecommerce")]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [GsiPartitionKey("gsi1")]
    [DynamoDbAttribute("gsi1pk")]
    public string Gsi1Pk { get; set; } = string.Empty;
}

// Single index property generated, can query either entity type
var orders = await table.Gsi1.Query<Order>(x => x.Gsi1Pk == "STATUS#pending").ToListAsync();
var customers = await table.Gsi1.Query<Customer>(x => x.Gsi1Pk == "REGION#us-west").ToListAsync();
```

### Resolving Index Conflicts

If you see FDDB053, FDDB054, or FDDB055 errors, ensure all entities using the same index name have:
- The same partition key attribute
- The same sort key attribute (if any)
- The same index type (GSI or LSI)

```csharp skip
// ❌ Error FDDB053: Conflicting partition keys
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [GsiPartitionKey("gsi1")]
    [DynamoDbAttribute("status")]  // Different attribute
    public string Status { get; set; } = string.Empty;
}

[DynamoDbTable("ecommerce")]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [GsiPartitionKey("gsi1")]
    [DynamoDbAttribute("email")]  // Different attribute - conflict!
    public string Email { get; set; } = string.Empty;
}
```

```csharp
// ✅ Fix: Use different index names or same attribute
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [GsiPartitionKey("status-index")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}

[DynamoDbTable("ecommerce")]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [GsiPartitionKey("email-index")]
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
}
```


## Best Practices

### 1. Choose the Right Default Entity

Select the entity that:
- Is most frequently accessed
- Represents the primary concept
- Is used in most operations

```csharp
// ✅ Good - Order is the primary entity
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}

[DynamoDbTable("ecommerce")]
public partial class OrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}
```

### 2. Use Consistent Key Patterns

Establish clear patterns for sort keys:

```
// ✅ Good - Clear hierarchical pattern
SK: ORDER#order456              → Order
SK: ORDER#order456#LINE#001     → OrderLine
SK: ORDER#order456#PAYMENT      → Payment
SK: ORDER#order456#SHIPMENT     → Shipment

// ❌ Bad - Inconsistent patterns
SK: order456                    → Order
SK: line-001-order456           → OrderLine
SK: payment_order456            → Payment
```

### 3. Design for Query Efficiency

Store related entities together for efficient queries:

```csharp fixture=multi-entity
// ✅ Good - Single query reads the order and all its lines
var allItems = await ecommerceTable
    .Query(x => x.CustomerId == "customer123" && x.Sk.StartsWith("ORDER#order456"))
    .ToListAsync();

// ❌ Bad - Multiple queries needed
var order = await ecommerceTable.Orders.GetAsync("customer123", Order.Keys.Sk("order456"));
var line1 = await ecommerceTable.OrderLines.GetAsync("customer123", OrderLine.Keys.Sk("order456", 1));
var line2 = await ecommerceTable.OrderLines.GetAsync("customer123", OrderLine.Keys.Sk("order456", 2));
```

### 4. Use Transactions for Consistency

Ensure related entities are created/updated atomically:

```csharp fixture=multi-entity
// ✅ Good - Atomic creation using static entry point
await DynamoDbTransactions.Write
    .Add(ecommerceTable.Orders.Put(order))
    .Add(ecommerceTable.OrderLines.Put(line1))
    .Add(ecommerceTable.OrderLines.Put(line2))
    .ExecuteAsync();

// ❌ Bad - Non-atomic, can leave partial data
await ecommerceTable.Orders.Put(order).PutAsync();
await ecommerceTable.OrderLines.Put(line1).PutAsync();
await ecommerceTable.OrderLines.Put(line2).PutAsync();
```

### 5. Leverage GSIs for Alternative Access Patterns

Use GSIs for queries that don't fit the primary key pattern:

```csharp
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}")]
    public string Sk { get; set; } = string.Empty;
    
    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;
    
    // GSI for status-based queries
    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    
    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
}
```

### 6. Use Internal Accessors for Encapsulation

Hide implementation details with internal accessors:

```csharp
[DynamoDbTable("ecommerce")]
[GenerateAccessors(Operations = TableOperation.All, Modifier = AccessModifier.Internal)]
public partial class OrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}

// Create custom public API
public partial class EcommerceTable
{
    public async Task<List<OrderLine>> GetOrderLinesAsync(string customerId, string orderId)
    {
        // Implementation uses internal accessor
        return await OrderLines
            .Query(x => x.CustomerId == customerId && x.Sk.StartsWith($"ORDER#{orderId}#LINE#"))
            .ToListAsync();
    }
}
```

### 7. Always Configure Discriminators

> **Important:** Without a discriminator, the generated `MatchesEntity()` method only checks key attribute presence (partition key and sort key). On a multi-entity table, this means items from *any* entity type with matching key structure will pass the filter, potentially causing wrong-type hydration or unexpected data in query results.

Always configure discriminators on multi-entity tables to ensure correct entity type filtering:

```csharp
// ✅ CORRECT: Discriminator ensures only Order items are returned
[DynamoDbTable("ecommerce", IsDefault = true,
    DiscriminatorProperty = "entity_type",
    DiscriminatorValue = "ORDER")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    // ...
}

[DynamoDbTable("ecommerce",
    DiscriminatorProperty = "entity_type",
    DiscriminatorValue = "ORDER_LINE")]
public partial class OrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    // ...
}
```

See [Discriminators](Discriminators.md) for configuration options including attribute-based, sort key pattern, and partition key pattern strategies.


## Migration from Single-Entity Tables

If you're migrating from single-entity tables to multi-entity tables:

### Step 1: Update Entity Definitions

Add `IsDefault = true` to the primary entity:

Before, each entity has its own table:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}

[DynamoDbTable("order_lines")]
public partial class OrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}
```

After, both share the `ecommerce` table and `Order` is the default entity:

```csharp
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}

[DynamoDbTable("ecommerce")]
public partial class OrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}
```

### Step 2: Update Key Patterns

Ensure sort keys differentiate entity types:

```csharp
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}")]  // Add prefix
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;
}

[DynamoDbTable("ecommerce")]
public partial class OrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}#LINE#{LineNumber:D3}")]  // Hierarchical pattern
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;

    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }
}
```

### Step 3: Update Code to Use Entity Accessors

Before (separate tables), the generated table classes are `OrdersTable` and `OrderLinesTable`:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}

[DynamoDbTable("order_lines")]
public partial class OrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}

var ordersTable = new OrdersTable(client, "orders");
var orderLinesTable = new OrderLinesTable(client, "order-lines");

var order = new Order { CustomerId = "customer123" };
var line = new OrderLine { CustomerId = "customer123" };

await ordersTable.Put(order).PutAsync();
await orderLinesTable.Put(line).PutAsync();
```

After (multi-entity table):

```csharp fixture=multi-entity
var ecommerceTable = new EcommerceTable(client, "ecommerce");

await ecommerceTable.Orders.Put(order).PutAsync();
await ecommerceTable.OrderLines.Put(line).PutAsync();

// Or use table-level operations for default entity
await ecommerceTable.Put(order).PutAsync();
await ecommerceTable.OrderLines.Put(line).PutAsync();
```

### Step 4: Migrate Data

Use DynamoDB's data migration tools or write a migration script:

The legacy entities (`LegacyOrder`, `LegacyOrderLine`) describe the old single-entity tables. `Order` and `OrderLine` are the multi-entity entities from the earlier steps:

```csharp fixture=multi-entity
// Legacy entities for the old tables (plain sort keys, one table each)
[DynamoDbTable("orders")]
[Scannable]
public partial class LegacyOrder
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}

[DynamoDbTable("order_lines")]
[Scannable]
public partial class LegacyOrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string LineNumber { get; set; } = string.Empty;

    [DynamoDbAttribute("customerId")]
    public string CustomerId { get; set; } = string.Empty;

    [DynamoDbAttribute("productId")]
    public string ProductId { get; set; } = string.Empty;

    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
}

// Migration script example
var sourceOrdersTable = new OrdersTable(client, "orders");
var sourceOrderLinesTable = new OrderLinesTable(client, "order-lines");
var targetTable = new EcommerceTable(client, "ecommerce");

// Scan source tables
var orders = await sourceOrdersTable.Scan().ToListAsync();
var orderLines = await sourceOrderLinesTable.Scan().ToListAsync();

// Write to target table with new key patterns
foreach (var legacyOrder in orders)
{
    await targetTable.Orders.Put(new Order
    {
        CustomerId = legacyOrder.CustomerId,
        OrderId = legacyOrder.OrderId,
        Total = legacyOrder.Total
    }).PutAsync();
}

foreach (var legacyLine in orderLines)
{
    await targetTable.OrderLines.Put(new OrderLine
    {
        CustomerId = legacyLine.CustomerId,
        OrderId = legacyLine.OrderId,
        LineNumber = int.Parse(legacyLine.LineNumber),
        ProductId = legacyLine.ProductId,
        Quantity = legacyLine.Quantity
    }).PutAsync();
}
```


## When to Use Multi-Entity Tables

### Use Multi-Entity Tables When:

✅ **Multiple entities share access patterns**
- Order and OrderLines are always queried together
- Customer and CustomerAddresses need to be retrieved in one query

✅ **Entities have hierarchical relationships**
- Parent-child relationships (Order → OrderLines)
- Aggregation relationships (Invoice → LineItems)

✅ **You need efficient related entity queries**
- Get order and all related items in a single query
- Retrieve user profile with all associated data

✅ **Cost optimization is important**
- Reduce table count to minimize provisioned capacity costs
- Consolidate related data for better throughput utilization

✅ **Atomic transactions across entity types**
- Create order, lines, and payment atomically
- Update multiple related entities consistently

### Use Single-Entity Tables When:

❌ **Entities have completely independent access patterns**
- Users and Products are never queried together
- Separate microservices own different entities

❌ **Entities have different scaling characteristics**
- One entity has high write volume, another has high read volume
- Different entities need different capacity settings

❌ **Simplicity is more important than optimization**
- Small application with few entities
- Team is new to DynamoDB patterns

❌ **Entities belong to different bounded contexts**
- Clear domain boundaries between entities
- Different teams own different entities

### Comparison

| Aspect | Single-Entity Tables | Multi-Entity Tables |
|--------|---------------------|---------------------|
| **Complexity** | Simple | More complex |
| **Query Efficiency** | Multiple queries needed | Single query for related data |
| **Table Count** | One per entity | One per logical grouping |
| **Cost** | Higher (more tables) | Lower (fewer tables) |
| **Transactions** | Across tables | Within table |
| **Access Patterns** | Independent | Shared |
| **Learning Curve** | Easy | Moderate |
| **Best For** | Simple apps, microservices | Complex apps, single-table design |


## Summary

Multi-entity tables enable powerful single-table design patterns:

1. **Table Consolidation** - Multiple entities share one DynamoDB table
2. **Default Entity** - Mark one entity with `IsDefault = true` for table-level operations
3. **Entity Accessors** - Access entity-specific operations via `table.EntityName.Operation()`
4. **Table-Level Operations** - Convenient shortcuts using the default entity type
5. **Transactions** - Coordinate operations across entity types atomically
6. **Customization** - Control accessor generation and visibility with attributes

**Key Attributes:**
- `[DynamoDbTable(TableName, IsDefault = true)]` - Mark default entity
- `[GenerateEntityProperty(Name, Generate, Modifier)]` - Customize accessor properties
- `[GenerateAccessors(Operations, Generate, Modifier)]` - Customize operation methods (`Modifier` is `Public` or `Internal`)

**Generated Structure (abridged):**
```csharp skip
// Generated (abridged)
public partial class MyAppTable : IDynamoDbTable
{
    // Table-level operations (default entity)
    public GetItemRequestBuilder<Order> Get(string pk, string sk);
    public QueryRequestBuilder<Order> Query(Expression<Func<Order, bool>> keyCondition);

    // Entity accessors
    public OrderAccessor Orders { get; }
    public OrderLineAccessor OrderLines { get; }
}
```

Transaction and batch operations use static entry points:

```csharp fixture=multi-entity
await DynamoDbTransactions.Write
    .Add(ecommerceTable.Orders.Put(order))
    .Add(ecommerceTable.OrderLines.Put(line))
    .ExecuteAsync();

await DynamoDbBatch.Write
    .Add(ecommerceTable.Orders.Put(order1))
    .Add(ecommerceTable.Orders.Put(order2))
    .ExecuteAsync();
```

For simpler scenarios with one entity per table, see [Single-Entity Tables](../getting-started/SingleEntityTables.md).

## Next Steps

- **[Table Generation Customization](TableGenerationCustomization.md)** - Advanced customization patterns
- **[Composite Entities](CompositeEntities.md)** - Multi-item entities and related entities
- **[Global Secondary Indexes](GlobalSecondaryIndexes.md)** - Alternative access patterns
- **[Transactions](../core-features/Transactions.md)** - Atomic operations across entities
- **[Entity Definition](../core-features/EntityDefinition.md)** - Complete entity configuration guide

---

[Previous: Composite Entities](CompositeEntities.md) | [Next: Table Generation Customization](TableGenerationCustomization.md)

**See Also:**
- [Single-Entity Tables](../getting-started/SingleEntityTables.md)
- [Basic Operations](../core-features/BasicOperations.md)
- [Querying Data](../core-features/QueryingData.md)
- [Attribute Reference](../reference/AttributeReference.md)
