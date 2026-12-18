---
title: "Developer Guide"
category: "guide"
order: 1
keywords: ["developer", "guide", "source generation", "entities", "operations"]
related: ["EntityDefinition.md", "BasicOperations.md", "QueryingData.md"]
---

[Documentation](README.md) > Developer Guide

# Developer Guide

Comprehensive guide to using Oproto.FluentDynamoDb with source generation and expression formatting.

> **Quick Links**: [Getting Started](getting-started/QuickStart.md) | [Configuration](core-features/Configuration.md) | [Entity Definition](core-features/EntityDefinition.md) | [Basic Operations](core-features/BasicOperations.md) | [Querying Data](core-features/QueryingData.md)

## Table of Contents
- [Overview](#overview)
- [Getting Started](#getting-started)
- [Entity Definition](#entity-definition)
- [Generated Code](#generated-code)
- [Expression Formatting](#expression-formatting)
- [Usage Patterns](#usage-patterns)
- [Configuration](#configuration)
- [Advanced Features](#advanced-features)
- [Best Practices](#best-practices)
- [Performance Considerations](#performance-considerations)

## Overview

The Oproto.FluentDynamoDb source generator automatically creates entity mapping code, field constants, key builders, table classes, and enhanced ExecuteAsync methods. This eliminates boilerplate code while maintaining AOT compatibility and providing an EF/LINQ-like developer experience.

### Key Benefits

- **Zero Runtime Reflection**: All mapping code generated at compile time
- **Type Safety**: Compile-time validation of entity configurations
- **AOT Compatible**: Works with Native AOT and trimming
- **Incremental Adoption**: Use alongside existing fluent API code
- **Performance**: Optimized generated code with minimal allocations
- **Single-Table Design Support**: Multi-entity tables with entity-specific accessors

### Table Generation Patterns

The source generator supports two table patterns:

- **Single-Entity Tables**: One entity per table with table-level operations (`usersTable.Get()`, `usersTable.Query()`, etc.)
- **Multi-Entity Tables**: Multiple entities sharing one table with entity accessors (`ordersTable.Orders.Get()`, `ordersTable.OrderLines.Query()`, etc.)

See [Single-Entity Tables](getting-started/SingleEntityTables.md) and [Multi-Entity Tables](advanced-topics/MultiEntityTables.md) for complete documentation.

## Getting Started

### Installation

```bash
dotnet add package Oproto.FluentDynamoDb
```

The source generator is automatically included as an analyzer and runs during compilation.

### Basic Entity Definition

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("created_at")]
    public DateTime CreatedAt { get; set; }
}
```

**Important Requirements:**
- Class must be marked as `partial`
- Must have exactly one `[PartitionKey]` property
- All mapped properties need `[DynamoDbAttribute]`

## Entity Definition

### Core Attributes

#### Table Definition
```csharp
[DynamoDbTable("table-name")]
public partial class MyEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;

    // Other entity properties
}
```

#### Property Mapping
```csharp
[DynamoDbAttribute("dynamodb_attribute_name")]
public string PropertyName { get; set; }
```

#### Key Attributes
```csharp
// Partition key (required, exactly one per entity)
[PartitionKey]
[DynamoDbAttribute("pk")]
public string Id { get; set; }

// Sort key (optional)
[SortKey]
[DynamoDbAttribute("sk")]
public string SortKey { get; set; }
```

### Global Secondary Indexes

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Category { get; set; } = string.Empty;

    // GSI partition key
    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    // GSI sort key
    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("created_date")]
    public DateTime CreatedDate { get; set; }

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}
```

### Computed and Composite Keys

#### Computed Keys
```csharp
[DynamoDbTable("customers")]
public partial class Customer
{
    // Source properties
    public string TenantId { get; set; } = string.Empty;
    public string CustomerId { get; set; } = string.Empty;

    // Computed composite key
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed(nameof(TenantId), nameof(CustomerId))]
    public string Pk { get; set; } = string.Empty;

    // Computed with custom format
    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("gsi1_pk")]
    [Computed(nameof(Status), Format = "STATUS#{0}")]
    public string StatusIndexPk { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}
```

#### Extracted Keys
```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    // Composite key from DynamoDB
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // Extracted components
    [Extracted(nameof(Pk), 0)]
    public string TenantId { get; set; } = string.Empty;

    [Extracted(nameof(Pk), 1)]
    public string OrderId { get; set; } = string.Empty;
}
```

## Generated Code

### Field Constants

For each entity, the generator creates a static `Fields` class nested in the entity, with field name constants (`User.Fields.Email`). The abridged output below shows the shape and is not code you write:

```csharp skip
// Abridged generated code (User.g.cs)
public partial class User
{
    public static partial class Fields
    {
        public const string CreatedAt = "created_at";
        public const string Email = "email";
        public const string Name = "name";
        public const string UserId = "pk";
    }
}
```

### Key Builders

For keys with a prefix or a `[Computed]` format, the generator creates a static `Keys` class nested in the entity, with `Pk()` and `Sk()` methods that build the key safely. A plain `[PartitionKey]` such as `User.UserId` gets no builder: pass the raw value. The abridged output below is for the `Customer` entity with the computed key shown earlier and is not code you write:

```csharp skip
// Abridged generated code (Customer.g.cs)
public partial class Customer
{
    public static partial class Keys
    {
        public static string Pk(string tenantId, string customerId)
            => $"{tenantId}#{customerId}";
    }
}
```

### Entity Implementation

The generator adds the `IDynamoDbEntity` interface to your `partial` entity class. Do not add it yourself. The abridged output below shows the shape of the generated members and is not code you write:

```csharp skip
// Abridged generated code (User.g.cs); the generator adds ": IDynamoDbEntity"
public partial class User : IDynamoDbEntity
{
    public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(
        TSelf entity, FluentDynamoDbOptions? options = null)
        where TSelf : IDynamoDbEntity
    {
        // Generated mapping logic
    }

    public static TSelf FromDynamoDb<TSelf>(
        IList<Dictionary<string, AttributeValue>> items, FluentDynamoDbOptions? options = null)
        where TSelf : IDynamoDbEntity
    {
        // Generated mapping logic
    }

    // Additional interface members (MatchesEntity, RequiresWriteTransaction, ...)
}
```

A class marked `[DynamoDbProjection(typeof(User))]` gets `IReadOnlyEntity` and `IProjectionModel<T>` instead. It can be queried and mapped but never written ([Projection Models](core-features/ProjectionModels.md)).

## Expression Formatting

The library supports string.Format-style parameter syntax for concise, readable expressions.

> **Detailed Guide**: See [Expression Formatting](core-features/ExpressionFormatting.md) for complete documentation.

### Quick Examples

```csharp fixture=developer-guide
// Basic query with format strings
var response = await table.Users
    .Query($"{User.Fields.UserId} = {{0}}", "user123")
    .ToListAsync();

// Date range query with format specifiers (CreatedAt is not a key, so the range goes in the filter)
var recent = await table.Users
    .Query($"{User.Fields.UserId} = {{0}}", "user123")
    .WithFilter($"{User.Fields.CreatedAt} BETWEEN {{0:o}} AND {{1:o}}",
                DateTime.UtcNow.AddDays(-30), DateTime.UtcNow)
    .ToListAsync();

// Update with format strings ("name" is a DynamoDB reserved word, so it is aliased)
await table.Users.Update("user123")
    .Set($"SET #name = {{0}}, {User.Fields.UpdatedAt} = {{1:o}}",
         "New Name", DateTime.UtcNow)
    .WithAttribute("#name", User.Fields.Name)
    .UpdateAsync();
```

See [Expression Formatting](core-features/ExpressionFormatting.md) for supported format specifiers and advanced usage.

## Usage Patterns

### Basic CRUD Operations

```csharp fixture=developer-guide
var client = new AmazonDynamoDBClient();

// Create table without options (uses defaults)
var table = new UsersTable(client, "users");

// Or with configuration options
var options = new FluentDynamoDbOptions()
    .WithLogger(loggerFactory.ToDynamoDbLogger<UsersTable>());
var tableWithLogging = new UsersTable(client, "users", options);

// Create
var newUser = new User
{
    UserId = "user123",
    Email = "user@example.com",
    Name = "John Doe",
    CreatedAt = DateTime.UtcNow
};

await table.Users.Put(newUser)
    .PutAsync();

// Read
var user = await table.Users.Get("user123")
    .GetItemAsync();

if (user != null)
{
    Console.WriteLine($"Found user: {user.Name}");
}

// Update with format strings ("name" is a DynamoDB reserved word, so it is aliased)
await table.Users.Update("user123")
    .Set("SET #name = {0}", "Jane Doe")
    .WithAttribute("#name", User.Fields.Name)
    .UpdateAsync();

// Delete
await table.Users.Delete("user123")
    .DeleteAsync();
```

### Query Operations

> **Detailed Guide**: See [Querying Data](core-features/QueryingData.md) for comprehensive query examples.

#### Basic Query
```csharp fixture=developer-guide
var queryResponse = await table.Users
    .Query(x => x.UserId == "user123")
    .ToListAsync();
```

#### GSI Query
```csharp fixture=developer-guide
var productsByStatus = await productsTable.StatusIndex
    .Query<Product>(x => x.Status == "active")
    .ToListAsync();
```

#### Range Queries
```csharp fixture=developer-guide
// The date range is a key condition on the StatusIndex sort key (CreatedDate)
var recentProducts = await productsTable.StatusIndex
    .Query<Product>(x => x.Status == "active" && x.CreatedDate > DateTime.UtcNow.AddDays(-30))
    .ToListAsync();
```

#### Projections

```csharp fixture=projection-models
// Query a projection: only the attributes the projection reads are requested
var summaries = await table.Transactions.Query(x => x.Id == transactionId)
    .ToListAsync<Transaction, TransactionSummary>();
```

> **Detailed Guide**: See [Projection Models](core-features/ProjectionModels.md) for declaring projections and querying them through an index.

### Batch Operations

> **Detailed Guide**: See [Batch Operations](core-features/BatchOperations.md) for comprehensive batch examples.

```csharp
// Batch get using static entry point
var batchResponse = await DynamoDbBatch.Get
    .Add(table.Users.Get("user1"))
    .Add(table.Users.Get("user2"))
    .ExecuteAsync();

// Batch write using static entry point
var user1 = new User { UserId = "user1", Name = "User 1", Email = "user1@example.com" };
var user2 = new User { UserId = "user2", Name = "User 2", Email = "user2@example.com" };

await DynamoDbBatch.Write
    .Add(table.Users.Put(user1))
    .Add(table.Users.Put(user2))
    .ExecuteAsync();
```

## Configuration

FluentDynamoDb uses `FluentDynamoDbOptions` as the central configuration object for optional features like logging, encryption, blob storage, and geospatial support.

> **Detailed Guide**: See [Configuration Guide](core-features/Configuration.md) for complete documentation.

### Quick Configuration Examples

```csharp fixture=configuration
// Basic usage - no optional features
var table = new UsersTable(client, "users");

// With logging
var loggingOptions = new FluentDynamoDbOptions()
    .WithLogger(loggerFactory.ToDynamoDbLogger<UsersTable>());
var tableWithLogging = new UsersTable(client, "users", loggingOptions);

// With geospatial support
var geospatialOptions = new FluentDynamoDbOptions()
    .AddGeospatial();
var locationsTable = new LocationsTable(client, "locations", geospatialOptions);

// Combining multiple features
var blobProvider = new S3BlobProvider(s3Client, "my-bucket");
var combinedOptions = new FluentDynamoDbOptions()
    .WithLogger(loggerFactory.ToDynamoDbLogger<MyTable>())
    .AddGeospatial()
    .WithBlobStorage(blobProvider)
    .WithEncryption(encryptor);
var myTable = new MyTable(client, "my-table", combinedOptions);
```

Each table instance has its own configuration, providing excellent test isolation and parallel test support.

## Advanced Features

> **Detailed Guides**: 
> - [Composite Entities](advanced-topics/CompositeEntities.md) - Multi-item and related entities
> - [Global Secondary Indexes](advanced-topics/GlobalSecondaryIndexes.md) - GSI patterns
> - [Scoped Security](advanced-topics/ScopedSecurity.md) - Multi-tenant patterns
> - [Performance Optimization](advanced-topics/PerformanceOptimization.md) - Performance tuning
> - [Configuration Guide](core-features/Configuration.md) - FluentDynamoDbOptions configuration

### Multi-Item Entities

Entities that span multiple DynamoDB items with the same partition key:

```csharp
[DynamoDbTable("transactions", IsDefault = true)]
public partial class TransactionWithEntries
{
    [PartitionKey(Prefix = "TXN")]
    [DynamoDbAttribute("pk")]
    public string TransactionId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = "SUMMARY";

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }

    // Collection mapped to separate DynamoDB items
    [RelatedEntity]
    public List<LedgerEntry> LedgerEntries { get; set; } = new();
}

[DynamoDbTable("transactions")]
public partial class LedgerEntry
{
    [PartitionKey(Prefix = "TXN")]
    [DynamoDbAttribute("pk")]
    public string TransactionId { get; set; } = string.Empty;

    [SortKey(Prefix = "ENTRY")]
    [DynamoDbAttribute("sk")]
    public string EntryId { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
}

// Query automatically groups items by partition key
var transactionsTable = new TransactionsTable(client, "transactions");

var transaction = await transactionsTable
    .Query(x => x.TransactionId == TransactionWithEntries.Keys.Pk("txn123"))
    .ToCompositeEntityAsync<TransactionWithEntries>();
```

See [Composite Entities](advanced-topics/CompositeEntities.md) for detailed documentation.

### Related Entities

Define related entities that are automatically populated:

```csharp
[DynamoDbTable("orders")]
public partial class OrderWithRelated
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }

    // Related entities populated based on sort key patterns
    [RelatedEntity(SortKeyPattern = "item#*")]
    public List<OrderItem>? Items { get; set; }

    [RelatedEntity(SortKeyPattern = "payment#*")]
    public List<Payment>? Payments { get; set; }

    [RelatedEntity(SortKeyPattern = "summary")]
    public OrderSummary? Summary { get; set; }
}

// Query brings back all related data
var order = await table.Query()
    .Where($"{OrderWithRelatedFields.OrderId} = {{0}}", 
           OrderWithRelatedKeys.Pk("order123"))
    .ToCompositeEntityAsync<OrderWithRelated>();
```

See [Composite Entities](advanced-topics/CompositeEntities.md) for detailed documentation.

### Conditional Operations

```csharp fixture=developer-guide
// Conditional put (only if item doesn't exist)
await table.Users.Put(newUser)
    .Where(x => x.UserId.AttributeNotExists())
    .PutAsync();

// Conditional update with version check
await table.Users.Update("user123")
    .Set(x => new UserUpdateModel { Name = "New Name" })
    .Where(x => x.Version == currentVersion)
    .UpdateAsync();
```

See [Basic Operations](core-features/BasicOperations.md) for more conditional examples.

### Transactions

> **Detailed Guide**: See [Transactions](core-features/Transactions.md) for comprehensive transaction examples.

```csharp fixture=developer-guide
await DynamoDbTransactions.Write
    .Add(table.Users.Put(newUser)
        .Where(x => x.UserId.AttributeNotExists()))
    .Add(table.Users.Update("existing-user")
        .Set(x => new UserUpdateModel { Name = "Updated Name" }))
    .Add(table.Users.Delete("user-to-delete"))
    .ExecuteAsync();
```

## Best Practices

### Entity Design

1. **Use Composite Keys Wisely**
   ```csharp
   // Good: Hierarchical access pattern
   public string TenantId { get; set; } = string.Empty;
   public string UserId { get; set; } = string.Empty;

   [Computed(nameof(TenantId), nameof(UserId))]
   public string Pk { get; set; } = string.Empty; // "tenant123#user456"
   
   // Good: Time-based sorting
   public DateTime Date { get; set; }
   public string EventType { get; set; } = string.Empty;

   [Computed(nameof(Date), nameof(EventType), Format = "{0:yyyy-MM-dd}#{1}")]
   public string Sk { get; set; } = string.Empty; // "2024-03-15#login"
   ```

2. **Leverage GSIs for Access Patterns**
   ```csharp
   // Support queries by status and date
   [GsiPartitionKey("StatusDateIndex")]
   public string Status { get; set; }
   
   [GsiSortKey("StatusDateIndex")]
   public DateTime CreatedDate { get; set; }
   ```

3. **Use Related Entities for Complex Data**
   ```csharp
   // Main entity with optional related data
   [RelatedEntity(SortKeyPattern = "metadata")]
   public EntityMetadata? Metadata { get; set; }
   
   [RelatedEntity(SortKeyPattern = "audit#*")]
   public List<AuditEntry>? AuditTrail { get; set; }
   ```

### Performance Optimization

1. **Minimize Attribute Count**
   ```csharp
   // Good: Only map necessary properties
   [DynamoDbAttribute("essential_data")]
   public string EssentialData { get; set; }
   
   // Avoid: Mapping large objects that aren't queried
   // public LargeObject Details { get; set; } // Don't map if not needed
   ```

2. **Read Only the Attributes You Need**

   Query a projection model instead of the entity (see [Projections](#projections) above), and give a GSI that only needs keys a keys-only projection type. See [Projection Models](core-features/ProjectionModels.md) for the details.

   ```csharp
   // Only project the keys to the GSI
   [GsiPartitionKey("StatusIndex", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
   public string Status { get; set; } = string.Empty;
   ```
   A keys-only index stores the table and index keys only. The generator adds a read-only record of those keys to the table class, which you query like any projection ([Keys-Only Records](core-features/ProjectionModels.md#keys-only-records)).

3. **Batch Operations When Possible**
   ```csharp fixture=developer-guide
   // Process multiple items in single request using static entry point
   var users = new List<User> { new User { UserId = "user1" }, new User { UserId = "user2" } };
   var batch = DynamoDbBatch.Write;
   foreach (var user in users)
   {
       batch.Add(table.Users.Put(user));
   }
   await batch.ExecuteAsync();
   ```

### Error Handling

1. **Use Conditional Expressions**
   ```csharp fixture=developer-guide
   try
   {
       await table.Users.Put(user)
           .Where(x => x.UserId.AttributeNotExists())
           .PutAsync();
   }
   catch (ConditionalCheckFailedException)
   {
       // Handle duplicate user
   }
   ```

2. **Validate Before Mapping**
   ```csharp
   if (string.IsNullOrEmpty(user.UserId))
   {
       throw new ArgumentException("UserId is required");
   }
   
   await table.Put().WithItem(user).PutAsync();
   ```

## Performance Considerations

### Generated Code Performance

- **Zero Reflection**: All type information resolved at compile time
- **Minimal Allocations**: Optimized object creation and mapping
- **Efficient String Operations**: Pre-computed format strings for keys
- **AOT Friendly**: No runtime code generation

### DynamoDB Best Practices

1. **Hot Partitions**: Use composite keys to distribute load
2. **Query Efficiency**: Design GSIs for your access patterns
3. **Batch Size**: Keep batch operations under 25 items or 16MB
4. **Consistent Reads**: Use only when necessary (costs 2x RCU)

### Monitoring and Debugging

```csharp fixture=developer-guide
// Enable request/response logging
var config = new AmazonDynamoDBConfig
{
    LogResponse = true,
    LogMetrics = true
};

// Monitor consumed capacity
var query = table.Users
    .Query(x => x.UserId == "user123")
    .ReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL);
var users = await query.ToListAsync();

Console.WriteLine($"Consumed RCU: {query.Response?.ConsumedCapacity?.ReadCapacityUnits}");
```

## See Also

- [Getting Started](getting-started/QuickStart.md) - Quick start guide
- [Configuration Guide](core-features/Configuration.md) - FluentDynamoDbOptions configuration
- [Entity Definition](core-features/EntityDefinition.md) - Complete entity definition guide
- [Basic Operations](core-features/BasicOperations.md) - CRUD operations
- [Querying Data](core-features/QueryingData.md) - Query and scan operations
- [Projection Models](core-features/ProjectionModels.md) - Read part of an entity
- [Expression Formatting](core-features/ExpressionFormatting.md) - Format string reference
- [Composite Entities](advanced-topics/CompositeEntities.md) - Multi-item entities
- [Troubleshooting](reference/Troubleshooting.md) - Common issues and solutions

---

[Back to Documentation Hub](README.md)