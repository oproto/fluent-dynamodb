---
title: "Table Generation Customization"
category: "advanced-topics"
order: 3
keywords: ["customization", "entity accessors", "visibility modifiers", "partial classes", "code generation"]
related: ["MultiEntityTables.md", "../getting-started/SingleEntityTables.md", "../core-features/EntityDefinition.md"]
---

[Documentation](../README.md) > [Advanced Topics](README.md) > Table Generation Customization

# Table Generation Customization

[Previous: Multi-Entity Tables](MultiEntityTables.md) | [Next: Composite Entities](CompositeEntities.md)

---

This guide covers advanced customization options for controlling how table classes and entity accessors are generated. Use these features to create clean public APIs while hiding implementation details.

## Overview

The source generator provides fine-grained control over:

- **Entity accessor properties** - Customize names, visibility, and whether they're generated
- **Operation methods** - Control which operations are generated and their visibility
- **Partial classes** - Extend generated code with custom public methods

**Key Benefits:**
- Hide implementation details from consumers
- Create custom public APIs with validation and business logic
- Control what's exposed in your library's public surface
- Maintain clean separation between generated and custom code

## Customization Attributes

### GenerateEntityProperty Attribute

Controls how entity accessor properties are generated:

```csharp
[AttributeUsage(AttributeTargets.Class)]
public class GenerateEntityPropertyAttribute : Attribute
{
    // Custom name for the accessor property
    public string? Name { get; set; }
    
    // Whether to generate the accessor property
    public bool Generate { get; set; } = true;
    
    // Visibility modifier for the accessor property
    public AccessModifier Modifier { get; set; } = AccessModifier.Public;
}
```

The accessor property name must differ from the other members of the generated table class: `Name`, `Options`, `Logger`, `DynamoDbClient`, `Query`, `Get`, `Put`, `Update`, `Delete`, `Scan` and their `...Async` forms, the accessor property of every other entity of the table and the property of every index. The default name is the entity class name with an `s` appended, so an entity named `Option` has the accessor name `Options`. A name that is already taken is error [DYNDB146](../diagnostics/DYNDB/DYNDB146.md); set another name with `[GenerateEntityProperty(Name = "OptionItems")]`.

### GenerateAccessors Attribute

Controls which operation methods are generated and their visibility:

```csharp
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public class GenerateAccessorsAttribute : Attribute
{
    // Which operations to configure
    public TableOperation Operations { get; set; } = TableOperation.All;
    
    // Whether to generate the operations
    public bool Generate { get; set; } = true;
    
    // Visibility modifier for the operations: Public or Internal
    // (Private and Protected are error FDDB007)
    public AccessModifier Modifier { get; set; } = AccessModifier.Public;
}
```

### AccessModifier Enum

Defines visibility levels:

```csharp
public enum AccessModifier
{
    Public,      // Accessible everywhere
    Internal,    // Accessible within assembly
    Protected,   // Accessible in derived classes
    Private      // Accessible only within class
}
```
`[GenerateEntityProperty(Modifier = ...)]` accepts all four values. `[GenerateAccessors(Modifier = ...)]` accepts only `Public` and `Internal`. The operation methods are members of an accessor class nested in the table class, and C# does not let the table class call private or protected members of a nested class, so `Private` and `Protected` there are error [FDDB007](../diagnostics/FDDB/FDDB007.md).

### TableOperation Enum

Defines DynamoDB operations (flags enum):

```csharp
[Flags]
public enum TableOperation
{
    Get = 1,
    Query = 2,
    Scan = 4,
    Put = 8,
    Delete = 16,
    Update = 32,
    All = Get | Query | Scan | Put | Delete | Update
}
```

## Custom Entity Accessor Names

### Default Naming

By default, entity accessor properties are named by pluralizing the entity class name:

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

// Generated:
// public OrderAccessor Orders { get; }
// public OrderLineAccessor OrderLines { get; }
```

### Custom Names

Use the `Name` property to specify custom accessor names:

```csharp
[DynamoDbTable("ecommerce", IsDefault = true)]
[GenerateEntityProperty(Name = "CustomerOrders")]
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
}

[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Name = "Lines")]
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
}
```

**Generated code:**

```csharp skip
// Generated (abridged)
public partial class EcommerceTable : IDynamoDbTable
{
    public EcommerceTable(IAmazonDynamoDB client, string tableName);
    public EcommerceTable(IAmazonDynamoDB client, string tableName, FluentDynamoDbOptions? options);

    // Custom names
    public OrderAccessor CustomerOrders { get; }
    public OrderLineAccessor Lines { get; }
}
```

**Usage:**

```csharp
// The entities from the example above, abbreviated
[DynamoDbTable("ecommerce", IsDefault = true)]
[GenerateEntityProperty(Name = "CustomerOrders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}

[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Name = "Lines")]
public partial class OrderLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}

var table = new EcommerceTable(client, "ecommerce");

// Use custom names - lambda (preferred)
var orders = await table.CustomerOrders.Query(x => x.CustomerId == "customer123").ToListAsync();

// Format string
var lines = await table.Lines.Query("pk = {0}", "customer123").ToListAsync();
```

## Disabling Entity Accessor Generation

### Generate = false

Use `Generate = false` to prevent accessor property generation:


```csharp
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}

[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Generate = false)]
public partial class InternalAuditLog
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("AUDIT#{Timestamp:yyyy-MM-ddTHH:mm:ss}")]
    public string Sk { get; set; } = string.Empty;
    
    [Extracted("Sk", 0)]
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    
    [DynamoDbAttribute("action")]
    public string Action { get; set; } = string.Empty;
    
    [DynamoDbAttribute("details")]
    public string Details { get; set; } = string.Empty;
}
```

**Generated code:**

```csharp skip
// Generated (abridged)
public partial class EcommerceTable : IDynamoDbTable
{
    public EcommerceTable(IAmazonDynamoDB client, string tableName);
    public EcommerceTable(IAmazonDynamoDB client, string tableName, FluentDynamoDbOptions? options);

    public OrderAccessor Orders { get; }
    // InternalAuditLog accessor is NOT generated
}
```

**Use Case:** Hide internal entities that shouldn't be exposed in the public API. You can still work with these entities through custom methods that create the request builders directly.

### Working with Hidden Entities

Even though the accessor isn't generated, you can still work with the entity by creating the request builder yourself:

```csharp
// The entities from the example above, abbreviated
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}

[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Generate = false)]
public partial class InternalAuditLog
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("AUDIT#{Timestamp:yyyy-MM-ddTHH:mm:ss}")]
    public string Sk { get; set; } = string.Empty;
    
    [Extracted("Sk", 0)]
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    
    [DynamoDbAttribute("action")]
    public string Action { get; set; } = string.Empty;
    
    [DynamoDbAttribute("details")]
    public string Details { get; set; } = string.Empty;
}

public partial class EcommerceTable
{
    // Custom internal method to work with audit logs
    internal async Task LogActionAsync(string customerId, string action, string details)
    {
        var auditLog = new InternalAuditLog
        {
            CustomerId = customerId,
            Timestamp = DateTime.UtcNow,
            Action = action,
            Details = details
        };
        
        // No accessor exists, so build the request on the table's client and name
        await new PutItemRequestBuilder<InternalAuditLog>(DynamoDbClient, Options)
            .ForTable(Name)
            .WithItem(auditLog)
            .PutAsync();
    }
}
```

## Entity Accessor Visibility Modifiers

### Internal Accessors

Make entity accessors internal to hide them from external assemblies:


```csharp
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}

[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Modifier = AccessModifier.Internal)]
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
    
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}
```

**Generated code:**

```csharp skip
// Generated (abridged)
public partial class EcommerceTable : IDynamoDbTable
{
    public EcommerceTable(IAmazonDynamoDB client, string tableName);
    public EcommerceTable(IAmazonDynamoDB client, string tableName, FluentDynamoDbOptions? options);

    public OrderAccessor Orders { get; }
    internal OrderLineAccessor OrderLines { get; }  // Internal visibility
}
```

**Use Case:** Hide low-level accessors and expose only custom public methods:

```csharp
// The entities from the example above, abbreviated
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}

[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Modifier = AccessModifier.Internal)]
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
    
    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
}

public partial class EcommerceTable
{
    // Public method that uses internal accessor
    public async Task<List<OrderLine>> GetOrderLinesAsync(string customerId, string orderId)
    {
        return await OrderLines.Query(x => x.CustomerId == customerId && x.Sk.StartsWith($"ORDER#{orderId}#LINE#"))  // Internal accessor
            .ToListAsync();
    }
    
    public async Task AddOrderLineAsync(string customerId, string orderId, OrderLine line)
    {
        // Validation logic
        if (line.Quantity <= 0)
            throw new ArgumentException("Quantity must be positive");
        
        // Use internal accessor
        await OrderLines.Put(line).PutAsync();
    }
}
```

**External usage:**

```csharp fixture=table-customization
// External assembly can only use public methods
var table = new EcommerceTable(client, "ecommerce");

// ✅ Public method works
var lines = await table.GetOrderLinesAsync("customer123", "order456");

// ❌ Compile error - OrderLines is internal
// var response = await table.OrderLines.Query()...
```

### Protected and Private Accessors

Use `Protected` or `Private` on `[GenerateEntityProperty]` to hide the accessor property (`table.OrderMetrics`) from other code while the table's partial class can still use it. This is the supported way to make an accessor private or protected. `[GenerateAccessors(Modifier = ...)]` cannot do this and rejects `Private` and `Protected` ([FDDB007](../diagnostics/FDDB/FDDB007.md)).

```csharp
[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Modifier = AccessModifier.Protected)]
public partial class OrderMetrics
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    // Accessible in derived classes only
}
```

## Operation Method Customization

### Selective Operation Generation

Generate only specific operations:


```csharp
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
}

[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Name = "ReadOnlyEntities")]
[GenerateAccessors(Operations = TableOperation.Get | TableOperation.Query)]
public partial class ReadOnlyEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
    
    [DynamoDbAttribute("data")]
    public string Data { get; set; } = string.Empty;
}
```

**Generated code (abridged, signatures only):**

The generator emits an accessor with only the requested operations. The listing shows the shape of that accessor, not the literal generator output, which also has overloads for key-condition lambdas, format strings and typed keys.

```csharp skip
public class ReadOnlyEntityAccessor
{
    // Only Get and Query are generated
    public GetItemRequestBuilder<ReadOnlyEntity> Get(string pk, KeyInputMode mode = KeyInputMode.Default);
    public QueryRequestBuilder<ReadOnlyEntity> Query();
    public QueryRequestBuilder<ReadOnlyEntity> Query(Expression<Func<ReadOnlyEntity, bool>> keyCondition);

    // No Put(), Delete(), Update(), or Scan() methods
}
```

**Usage:**

```csharp
// The entities from the example above, abbreviated
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
}

[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Name = "ReadOnlyEntities")]
[GenerateAccessors(Operations = TableOperation.Get | TableOperation.Query)]
public partial class ReadOnlyEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
}

var table = new EcommerceTable(client, "ecommerce");

// ✅ Read operations work
var item = await table.ReadOnlyEntities.Get("id123").GetItemAsync();

// Lambda (preferred)
var items = await table.ReadOnlyEntities.Query(x => x.Id == "id123").ToListAsync();

// Format string
var sameItems = await table.ReadOnlyEntities.Query("pk = {0}", "id123").ToListAsync();

// ❌ Compile error - Put() not generated
// await table.ReadOnlyEntities.Put(item).PutAsync();
```

### Disabling Specific Operations

Use `Generate = false` to disable specific operations:

```csharp
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}

[DynamoDbTable("ecommerce")]
[GenerateAccessors(Operations = TableOperation.Delete, Generate = false)]
public partial class ImmutableEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
    
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    
    [DynamoDbAttribute("data")]
    public string Data { get; set; } = string.Empty;
}
```

**Generated code:**

```csharp skip
// Generated (abridged, signatures only)
public class ImmutableEntityAccessor
{
    // All operations except Delete()
    public GetItemRequestBuilder<ImmutableEntity> Get(string pk);
    public QueryRequestBuilder<ImmutableEntity> Query(Expression<Func<ImmutableEntity, bool>> keyCondition);
    public ScanRequestBuilder<ImmutableEntity> Scan();  // only for entities marked [Scannable]
    public PutItemRequestBuilder<ImmutableEntity> Put(ImmutableEntity entity);
    public UpdateItemRequestBuilder<ImmutableEntity> Update(string pk);
    // No Delete() method
}
```

### Operation Visibility Modifiers

Control visibility of specific operations:


```csharp
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}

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
}
```

Each operation can be configured by only one `[GenerateAccessors]` attribute per entity (FDDB003 otherwise), so list the internal operations explicitly instead of combining `TableOperation.All` with a second attribute for `Query`.

`[GenerateAccessors]` accepts `Public` and `Internal`. `Private` and `Protected` are error [FDDB007](../diagnostics/FDDB/FDDB007.md), because the table class cannot call private or protected members of the nested accessor class. To hide the whole accessor property from other code, use `[GenerateEntityProperty(Modifier = AccessModifier.Private)]`.

**Generated code (abridged, signatures only):**

```csharp skip
public class OrderLineAccessor
{
    // Internal operations
    internal GetItemRequestBuilder<OrderLine> Get(string pk, string sk);
    internal ScanRequestBuilder<OrderLine> Scan();  // only for entities marked [Scannable]
    internal PutItemRequestBuilder<OrderLine> Put(OrderLine entity);
    internal DeleteItemRequestBuilder<OrderLine> Delete(string pk, string sk);
    internal UpdateItemRequestBuilder<OrderLine> Update(string pk, string sk);
    
    // Public operation (configured by its own attribute)
    public QueryRequestBuilder<OrderLine> Query(Expression<Func<OrderLine, bool>> keyCondition);
}
```

**Use Case:** Expose only safe query operations publicly while keeping write operations internal:

```csharp
// The entities from the example above, abbreviated
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}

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
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderId}#LINE#{LineNumber:D3}")]
    public string Sk { get; set; } = string.Empty;
    
    [Extracted("Sk", 0)]
    public string OrderId { get; set; } = string.Empty;
    
    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }
    
    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
    
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}

public partial class EcommerceTable
{
    // Public method using public Query operation
    public async Task<List<OrderLine>> GetOrderLinesAsync(string customerId, string orderId)
    {
        return await OrderLines.Query(x => x.CustomerId == customerId && x.Sk.StartsWith($"ORDER#{orderId}#LINE#"))  // Public
            .ToListAsync();
    }
    
    // Public method using internal Put operation
    public async Task AddOrderLineAsync(OrderLine line)
    {
        // Validation
        if (line.Quantity <= 0)
            throw new ArgumentException("Quantity must be positive");
        
        if (line.Price < 0)
            throw new ArgumentException("Price cannot be negative");
        
        // Use internal operation
        await OrderLines.Put(line).PutAsync();  // Internal
    }
}
```

### Multiple GenerateAccessors Attributes

Combine multiple `[GenerateAccessors]` attributes for fine-grained control. Each operation can appear in only one attribute per entity (FDDB003 otherwise), so split the operations between the attributes instead of combining `TableOperation.All` with a more specific attribute:

```csharp
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
}

[DynamoDbTable("ecommerce")]
[GenerateAccessors(Operations = TableOperation.Scan | TableOperation.Put | TableOperation.Update, Modifier = AccessModifier.Internal)]
[GenerateAccessors(Operations = TableOperation.Get | TableOperation.Query, Modifier = AccessModifier.Public)]
[GenerateAccessors(Operations = TableOperation.Delete, Generate = false)]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}
```

**Generated code:**

```csharp skip
// Generated (abridged, signatures only)
public class ProductAccessor
{
    // Public read operations
    public GetItemRequestBuilder<Product> Get(string pk);
    public QueryRequestBuilder<Product> Query(Expression<Func<Product, bool>> keyCondition);
    
    // Internal operations
    internal ScanRequestBuilder<Product> Scan();  // only for entities marked [Scannable]
    internal PutItemRequestBuilder<Product> Put(Product entity);
    internal UpdateItemRequestBuilder<Product> Update(string pk);
    
    // Delete() not generated at all
}
```

## Partial Class Pattern for Custom Public Methods

### Basic Pattern

Use partial classes to add custom public methods that call internal generated methods:


**Step 1: Define entities with internal operations**

```csharp
// Entities.cs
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
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
}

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
    
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}
```

**Step 2: Create custom public methods in a partial class**

```csharp
// The entities from Step 1, abbreviated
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
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
}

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
    
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}

// EcommerceTable.Custom.cs
public partial class EcommerceTable
{
    /// <summary>
    /// Gets all order lines for a specific order with validation.
    /// </summary>
    public async Task<List<OrderLine>> GetOrderLinesAsync(string customerId, string orderId)
    {
        if (string.IsNullOrWhiteSpace(customerId))
            throw new ArgumentException("Customer ID is required", nameof(customerId));
        
        if (string.IsNullOrWhiteSpace(orderId))
            throw new ArgumentException("Order ID is required", nameof(orderId));
        
        return await OrderLines.Query(x => x.CustomerId == customerId && x.Sk.StartsWith($"ORDER#{orderId}#LINE#"))  // Internal accessor
            .ToListAsync();
    }
    
    /// <summary>
    /// Adds a new order line with validation and automatic line numbering.
    /// </summary>
    public async Task<OrderLine> AddOrderLineAsync(
        string customerId, 
        string orderId, 
        string productId, 
        int quantity, 
        decimal price)
    {
        // Validation
        if (quantity <= 0)
            throw new ArgumentException("Quantity must be positive", nameof(quantity));
        
        if (price < 0)
            throw new ArgumentException("Price cannot be negative", nameof(price));
        
        // Get existing lines to determine next line number
        var existingLines = await GetOrderLinesAsync(customerId, orderId);
        var nextLineNumber = existingLines.Any() 
            ? existingLines.Max(l => l.LineNumber) + 1 
            : 1;
        
        var line = new OrderLine
        {
            CustomerId = customerId,
            OrderId = orderId,
            LineNumber = nextLineNumber,
            ProductId = productId,
            Quantity = quantity,
            Price = price
        };
        
        await OrderLines.Put(line).PutAsync();  // Internal accessor
        
        return line;
    }
    
    /// <summary>
    /// Updates the quantity of an order line with validation.
    /// </summary>
    public async Task UpdateOrderLineQuantityAsync(
        string customerId, 
        string orderId, 
        int lineNumber, 
        int newQuantity)
    {
        if (newQuantity <= 0)
            throw new ArgumentException("Quantity must be positive", nameof(newQuantity));
        
        await OrderLines.Update(customerId, OrderLine.Keys.Sk(orderId, lineNumber))  // Internal accessor
            .Set(x => new OrderLineUpdateModel { Quantity = newQuantity })
            .UpdateAsync();
    }
    
    /// <summary>
    /// Removes an order line.
    /// </summary>
    public async Task RemoveOrderLineAsync(string customerId, string orderId, int lineNumber)
    {
        await OrderLines.Delete(customerId, OrderLine.Keys.Sk(orderId, lineNumber))  // Internal accessor
            .DeleteAsync();
    }
}
```

**Step 3: Use the clean public API**

```csharp fixture=table-customization
var table = new EcommerceTable(client, "ecommerce");

// ✅ Clean public API with validation
var lines = await table.GetOrderLinesAsync("customer123", "order456");

var newLine = await table.AddOrderLineAsync(
    "customer123", 
    "order456", 
    "prod789", 
    quantity: 2, 
    price: 99.99m);

await table.UpdateOrderLineQuantityAsync("customer123", "order456", 1, newQuantity: 3);

await table.RemoveOrderLineAsync("customer123", "order456", 1);

// ❌ Compile error - internal accessor not accessible
// await table.OrderLines.Put(line).PutAsync();
```

### Advanced Pattern: Business Logic Encapsulation

Create a rich domain API with business rules:

```csharp
// The entities from Step 1, abbreviated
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
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
}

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
    
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}

// EcommerceTable.OrderManagement.cs
public partial class EcommerceTable
{
    /// <summary>
    /// Creates a complete order with lines in a single transaction.
    /// </summary>
    public async Task<Order> CreateOrderAsync(
        string customerId, 
        string orderId, 
        List<(string ProductId, int Quantity, decimal Price)> items)
    {
        if (!items.Any())
            throw new ArgumentException("Order must have at least one item", nameof(items));
        
        // Calculate total
        var total = items.Sum(i => i.Quantity * i.Price);
        
        // Create order
        var order = new Order
        {
            CustomerId = customerId,
            OrderId = orderId,
            Total = total,
            Status = "pending"
        };
        
        // Create order lines
        var lines = items.Select((item, index) => new OrderLine
        {
            CustomerId = customerId,
            OrderId = orderId,
            LineNumber = index + 1,
            ProductId = item.ProductId,
            Quantity = item.Quantity,
            Price = item.Price
        }).ToList();
        
        // Create everything atomically
        var transaction = DynamoDbTransactions.Write
            .Add(Orders.Put(order));
        
        foreach (var line in lines)
        {
            transaction.Add(OrderLines.Put(line));  // Internal accessor
        }
        
        await transaction.ExecuteAsync();
        
        return order;
    }
    
    /// <summary>
    /// Cancels an order and removes all associated lines.
    /// </summary>
    public async Task CancelOrderAsync(string customerId, string orderId)
    {
        // Get all order lines
        var lines = await QueryOrderLinesAsync(customerId, orderId);
        
        // Mark the order cancelled and delete the lines atomically
        var transaction = DynamoDbTransactions.Write
            .Add(Orders.Update(customerId, Order.Keys.Sk(orderId))
                .Set(x => new OrderUpdateModel { Status = "cancelled" }));
        
        foreach (var line in lines)
        {
            transaction.Add(OrderLines.Delete(customerId, OrderLine.Keys.Sk(orderId, line.LineNumber)));  // Internal accessor
        }
        
        await transaction.ExecuteAsync();
    }
    
    /// <summary>
    /// Gets the complete order with all lines.
    /// </summary>
    public async Task<(Order Order, List<OrderLine> Lines)> GetCompleteOrderAsync(
        string customerId, 
        string orderId)
    {
        var order = await Orders.Get(customerId, Order.Keys.Sk(orderId)).GetItemAsync();
        if (order == null)
            throw new InvalidOperationException($"Order {orderId} not found");
        
        // Lines are a different entity type, so they are queried separately
        var lines = await QueryOrderLinesAsync(customerId, orderId);
        
        return (order, lines);
    }
    
    /// <summary>
    /// Recalculates and updates the order total based on current lines.
    /// </summary>
    public async Task RecalculateOrderTotalAsync(string customerId, string orderId)
    {
        var lines = await QueryOrderLinesAsync(customerId, orderId);
        var newTotal = lines.Sum(l => l.Quantity * l.Price);
        
        await Orders.Update(customerId, Order.Keys.Sk(orderId))
            .Set(x => new OrderUpdateModel { Total = newTotal })
            .UpdateAsync();
    }
    
    private async Task<List<OrderLine>> QueryOrderLinesAsync(string customerId, string orderId)
    {
        return await OrderLines.Query(x => x.CustomerId == customerId && x.Sk.StartsWith($"ORDER#{orderId}#LINE#"))
            .ToListAsync();
    }
}
```

**Usage:**

```csharp fixture=table-customization
var table = new EcommerceTable(client, "ecommerce");

// Create order with items
var order = await table.CreateOrderAsync(
    "customer123",
    "order456",
    new List<(string, int, decimal)>
    {
        ("prod789", 2, 99.99m),
        ("prod101", 1, 149.99m)
    });

// Get complete order
var (orderData, lines) = await table.GetCompleteOrderAsync("customer123", "order456");
Console.WriteLine($"Order total: ${orderData.Total}");
Console.WriteLine($"Line count: {lines.Count}");

// Update line quantity and recalculate total
await table.UpdateOrderLineQuantityAsync("customer123", "order456", 1, 3);
await table.RecalculateOrderTotalAsync("customer123", "order456");

// Cancel order
await table.CancelOrderAsync("customer123", "order456");
```

## Complete Example: Library with Clean Public API

Here's a complete example showing how to build a library with a clean public API:

**Step 1: Entity definitions with internal operations**

```csharp
// Entities/Order.cs
namespace MyEcommerce.Data;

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
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
    
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Entities/OrderLine.cs
[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Modifier = AccessModifier.Internal)]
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
    
    [DynamoDbAttribute("productName")]
    public string ProductName { get; set; } = string.Empty;
    
    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
    
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}

// Entities/Payment.cs
[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Modifier = AccessModifier.Internal)]
[GenerateAccessors(Operations = TableOperation.All, Modifier = AccessModifier.Internal)]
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
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
}
```

**Step 2: Custom public API**

```csharp
// EcommerceTable.Public.cs
namespace MyEcommerce.Data;

// The entities from Step 1, abbreviated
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
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
    
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Modifier = AccessModifier.Internal)]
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
    
    [DynamoDbAttribute("productName")]
    public string ProductName { get; set; } = string.Empty;
    
    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
    
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}

[DynamoDbTable("ecommerce")]
[GenerateEntityProperty(Modifier = AccessModifier.Internal)]
[GenerateAccessors(Operations = TableOperation.All, Modifier = AccessModifier.Internal)]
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
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
}

public partial class EcommerceTable
{
    // Public DTOs
    public class OrderLineDto
    {
        public int LineNumber { get; set; }
        public string ProductId { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public decimal Price { get; set; }
        public decimal LineTotal => Quantity * Price;
    }
    
    public class CompleteOrderDto
    {
        public string OrderId { get; set; } = string.Empty;
        public string CustomerId { get; set; } = string.Empty;
        public decimal Total { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public List<OrderLineDto> Lines { get; set; } = new();
        public PaymentInfo? Payment { get; set; }
    }
    
    public class PaymentInfo
    {
        public string PaymentId { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Method { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
    }
    
    // Public methods
    public async Task<string> CreateOrderAsync(
        string customerId,
        List<OrderLineDto> items)
    {
        var orderId = Guid.NewGuid().ToString();
        var total = items.Sum(i => i.LineTotal);
        
        var order = new Order
        {
            CustomerId = customerId,
            OrderId = orderId,
            Total = total,
            Status = "pending",
            CreatedAt = DateTime.UtcNow
        };
        
        var transaction = DynamoDbTransactions.Write.Add(Orders.Put(order));
        
        foreach (var (item, index) in items.Select((i, idx) => (i, idx)))
        {
            var line = new OrderLine
            {
                CustomerId = customerId,
                OrderId = orderId,
                LineNumber = index + 1,
                ProductId = item.ProductId,
                ProductName = item.ProductName,
                Quantity = item.Quantity,
                Price = item.Price
            };
            transaction.Add(OrderLines.Put(line));
        }
        
        await transaction.ExecuteAsync();
        return orderId;
    }
    
    public async Task<CompleteOrderDto?> GetOrderAsync(string customerId, string orderId)
    {
        var order = await Orders.Get(customerId, Order.Keys.Sk(orderId)).GetItemAsync();
        
        if (order == null)
            return null;
        
        var lines = await OrderLines
            .Query(x => x.CustomerId == customerId && x.Sk.StartsWith($"ORDER#{orderId}#LINE#"))
            .ToListAsync();
        
        var payment = await Payments.Get(customerId, Payment.Keys.Sk(orderId)).GetItemAsync();
        
        return new CompleteOrderDto
        {
            OrderId = order.OrderId,
            CustomerId = order.CustomerId,
            Total = order.Total,
            Status = order.Status,
            CreatedAt = order.CreatedAt,
            Lines = lines.Select(l => new OrderLineDto
            {
                LineNumber = l.LineNumber,
                ProductId = l.ProductId,
                ProductName = l.ProductName,
                Quantity = l.Quantity,
                Price = l.Price
            }).ToList(),
            Payment = payment != null ? new PaymentInfo
            {
                PaymentId = payment.PaymentId,
                Amount = payment.Amount,
                Method = payment.Method,
                Status = payment.Status
            } : null
        };
    }
    
    public async Task ProcessPaymentAsync(
        string customerId,
        string orderId,
        string paymentMethod,
        decimal amount)
    {
        var paymentId = Guid.NewGuid().ToString();
        
        var payment = new Payment
        {
            CustomerId = customerId,
            OrderId = orderId,
            PaymentId = paymentId,
            Amount = amount,
            Method = paymentMethod,
            Status = "completed"
        };
        
        await DynamoDbTransactions.Write
            .Add(Payments.Put(payment))
            .Add(Orders.Update(customerId, Order.Keys.Sk(orderId))
                .Set(x => new OrderUpdateModel { Status = "paid" }))
            .ExecuteAsync();
    }
}
```

**Step 3: Clean external usage**

```csharp fixture=table-customization
// Consumer code
var client = new AmazonDynamoDBClient();
var ecommerce = new EcommerceTable(client, "ecommerce");

// Create order
var orderId = await ecommerce.CreateOrderAsync(
    "customer123",
    new List<EcommerceTable.OrderLineDto>
    {
        new() { ProductId = "prod1", ProductName = "Widget", Quantity = 2, Price = 99.99m },
        new() { ProductId = "prod2", ProductName = "Gadget", Quantity = 1, Price = 149.99m }
    });

// Get order
var order = await ecommerce.GetOrderAsync("customer123", orderId);
if (order != null)
{
    Console.WriteLine($"Order {order.OrderId}: ${order.Total}");
    Console.WriteLine($"Status: {order.Status}");
    Console.WriteLine($"Lines: {order.Lines.Count}");
}

// Process payment
await ecommerce.ProcessPaymentAsync("customer123", orderId, "credit_card", order!.Total);

// Internal accessors are not accessible
// ❌ Compile error
// await ecommerce.OrderLines.Put(line).PutAsync();
// await ecommerce.Payments.Query()...
```

## Best Practices

### 1. Use Internal Accessors for Implementation Details

Hide low-level DynamoDB operations:

```csharp
// ✅ Good - Internal accessor, public methods
[DynamoDbTable("app")]
[GenerateAccessors(Operations = TableOperation.All, Modifier = AccessModifier.Internal)]
public partial class InternalNote
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
}

public partial class AppTable
{
    public async Task DoSomethingAsync(InternalNote item)
    {
        // Use internal accessor
        await InternalNotes.Put(item).PutAsync();
    }
}
```

```csharp skip
// ❌ Bad - Public accessor exposes implementation
[DynamoDbTable("app")]
public partial class InternalNote { }
// Consumers can call table.InternalNotes.Put() directly
```

### 2. Validate in Public Methods

Add validation and business logic in custom methods:

```csharp
// The entities from Step 1, abbreviated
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
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
}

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
    
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}

public partial class EcommerceTable
{
    public async Task AddOrderLineAsync(OrderLine line)
    {
        // ✅ Good - Validation before database operation
        if (line.Quantity <= 0)
            throw new ArgumentException("Quantity must be positive");
        
        if (line.Price < 0)
            throw new ArgumentException("Price cannot be negative");
        
        await OrderLines.Put(line).PutAsync();
    }
}
```

### 3. Use DTOs for Public APIs

Don't expose entity classes directly:

```csharp skip
// ✅ Good - Public DTO
public class OrderDto
{
    public string OrderId { get; set; }
    public decimal Total { get; set; }
    public List<OrderLineDto> Lines { get; set; }
}

public async Task<OrderDto> GetOrderAsync(string id)
{
    var entity = await Orders.Get()...
    return MapToDto(entity);
}

// ❌ Bad - Exposing entity class
public async Task<Order> GetOrderAsync(string id)
{
    return await Orders.Get()...
}
```

### 4. Group Related Operations

Organize custom methods by feature:

```csharp skip
// EcommerceTable.OrderManagement.cs
public partial class EcommerceTable
{
    public async Task<string> CreateOrderAsync(...) { }
    public async Task CancelOrderAsync(...) { }
    public async Task GetOrderAsync(...) { }
}

// EcommerceTable.PaymentManagement.cs
public partial class EcommerceTable
{
    public async Task ProcessPaymentAsync(...) { }
    public async Task RefundPaymentAsync(...) { }
}
```

### 5. Document Public Methods

Add XML documentation to public methods:

```csharp
public record OrderLineDto(string ProductId, int Quantity, decimal Price);

/// <summary>
/// Creates a new order with the specified items.
/// </summary>
/// <param name="customerId">The customer ID.</param>
/// <param name="items">The order items.</param>
/// <returns>The created order ID.</returns>
/// <exception cref="ArgumentException">Thrown when items list is empty.</exception>
public async Task<string> CreateOrderAsync(string customerId, List<OrderLineDto> items)
{
    if (items.Count == 0)
        throw new ArgumentException("Order must have at least one item", nameof(items));

    var orderId = Guid.NewGuid().ToString();
    // Persist the order and its lines here
    return orderId;
}
```

## Summary

Table generation customization provides powerful control over generated code:

1. **Entity Accessor Names** - Use `[GenerateEntityProperty(Name = "...")]` for custom names
2. **Disable Accessors** - Use `Generate = false` to hide entity accessors
3. **Accessor Visibility** - Use `[GenerateEntityProperty(Modifier = ...)]` to control the visibility of the accessor property (Public, Internal, Protected, Private)
4. **Selective Operations** - Use `[GenerateAccessors(Operations = ...)]` to generate only specific operations
5. **Operation Visibility** - Use `[GenerateAccessors(Modifier = ...)]` with `Public` or `Internal` for fine-grained control of the operation methods
6. **Partial Classes** - Extend generated code with custom public methods

**Key Pattern:**
```csharp
// Internal generated operations
[DynamoDbTable("app")]
[GenerateAccessors(Operations = TableOperation.All, Modifier = AccessModifier.Internal)]
public partial class Note
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
}

// Custom public API
public partial class AppTable
{
    public async Task PublicMethodAsync(Note item)
    {
        // Use internal accessor
        await Notes.Put(item).PutAsync();
    }
}
```

This approach provides:
- Clean public APIs with validation and business logic
- Hidden implementation details
- Type-safe operations
- Maintainable code structure

## Next Steps

- **[Multi-Entity Tables](MultiEntityTables.md)** - Learn about multi-entity table patterns
- **[Single-Entity Tables](../getting-started/SingleEntityTables.md)** - Understand single-entity basics
- **[Entity Definition](../core-features/EntityDefinition.md)** - Complete entity configuration
- **[Attribute Reference](../reference/AttributeReference.md)** - All available attributes

---

[Previous: Multi-Entity Tables](MultiEntityTables.md) | [Next: Composite Entities](CompositeEntities.md)

**See Also:**
- [Basic Operations](../core-features/BasicOperations.md)
- [Transactions](../core-features/Transactions.md)
- [Source Generator Guide](../SourceGeneratorGuide.md)
