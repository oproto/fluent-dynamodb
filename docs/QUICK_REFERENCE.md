---
title: "Quick Reference"
category: "reference"
order: 99
keywords: ["quick reference", "cheat sheet", "syntax", "common operations", "lookup"]
---

[Documentation](README.md) > Quick Reference

# Quick Reference

Quick lookup for common Oproto.FluentDynamoDb operations and syntax patterns.

---

## Table of Contents

- [Entity Definition](#entity-definition)
- [Advanced Types](#advanced-types)
- [Basic Operations](#basic-operations)
- [Query Operations](#query-operations)
- [Expression Formatting](#expression-formatting)
- [Batch Operations](#batch-operations)
- [Transactions](#transactions)
- [GSI Operations](#gsi-operations)
- [Projection Models](#projection-models)
- [Composite Entities](#composite-entities)
- [Searchable Encryption (Blind Index)](#searchable-encryption-blind-index)
- [Error Handling](#error-handling)

---

## Entity Definition

### Basic Entity

```csharp
[DynamoDbTable("table-name")]
public partial class EntityName
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
    
    [DynamoDbAttribute("attribute-name")]
    public string Property { get; set; } = string.Empty;
}
```

**Details:** [Entity Definition](core-features/EntityDefinition.md)

### Entity with Sort Key

```csharp
[DynamoDbTable("table-name")]
public partial class EntityName
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;
}
```

**Details:** [Entity Definition](core-features/EntityDefinition.md#sort-key)

### Computed Keys

```csharp
[DynamoDbTable("users")]
public partial class User
{
    // Stored as "USER#123"; Keys.Pk("123") builds the same value
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("USER#{UserId}")]
    public string Pk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public string UserId { get; set; } = string.Empty;
}
```

**Details:** [Entity Definition](core-features/EntityDefinition.md#computed-keys-with-format-strings)

### Extracted Keys

```csharp
[DynamoDbTable("invoices")]
public partial class InvoiceLine
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // "INVOICE#INV-001#LINE#1"
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("INVOICE#{InvoiceId}#LINE#{LineNumber}")]
    public string Sk { get; set; } = string.Empty;

    // Populated from the sort key when the item is read
    [Extracted("Sk", 0)]
    public string InvoiceId { get; set; } = string.Empty;

    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }
}
```

**Details:** [Entity Definition](core-features/EntityDefinition.md#extracted-keys)

### Global Secondary Index

```csharp
[GsiPartitionKey("IndexName")]
[DynamoDbAttribute("gsi-pk")]
public string GsiPartitionKey { get; set; } = string.Empty;

[GsiSortKey("IndexName")]
[DynamoDbAttribute("gsi-sk")]
public string GsiSortKey { get; set; } = string.Empty;
```

**Details:** [Global Secondary Indexes](advanced-topics/GlobalSecondaryIndexes.md)

### Discriminators

```csharp
// Attribute-based discriminator
[DynamoDbTable("entities", IsDefault = true,
    DiscriminatorProperty = "entity_type",
    DiscriminatorValue = "USER")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;
}
```

```csharp
// Sort key pattern discriminator
[DynamoDbTable("entities",
    DiscriminatorProperty = "SK",
    DiscriminatorPattern = "USER#*")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;
}
```

```csharp
// GSI-specific discriminator
[DynamoDbTable("entities")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [GsiPartitionKey("StatusIndex",
        DiscriminatorProperty = "GSI1SK",
        DiscriminatorPattern = "USER#*")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}
```

**Pattern Matching:**
- `USER#*` - Starts with "USER#"
- `*#USER` - Ends with "#USER"
- `*#USER#*` - Contains "#USER#"
- `USER` - Exact match

**Details:** [Entity Definition](core-features/EntityDefinition.md#flexible-discriminator-configuration)

---

## Advanced Types

### Maps (Dictionary)

```csharp
[DynamoDbAttribute("metadata")]
public Dictionary<string, string> Metadata { get; set; }
```

**Details:** [Advanced Types - Maps](advanced-topics/AdvancedTypes.md#maps)

### Maps (Nested Object)

```csharp
[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("street")]
    public string Street { get; set; } = string.Empty;
}

[DynamoDbTable("customers")]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [DynamoDbAttribute("address")]
    [DynamoDbMap]
    public Address ShippingAddress { get; set; } = new();
}
```

**Details:** [Advanced Types - Maps](advanced-topics/AdvancedTypes.md#custom-objects-with-dynamodbmap)

### Sets

```csharp
// String set
[DynamoDbAttribute("tags")]
public HashSet<string> Tags { get; set; }

// Number set
[DynamoDbAttribute("category_ids")]
public HashSet<int> CategoryIds { get; set; }

// Binary set
[DynamoDbAttribute("checksums")]
public HashSet<byte[]> Checksums { get; set; }
```

**Details:** [Advanced Types - Sets](advanced-topics/AdvancedTypes.md#sets)

### Lists

```csharp
[DynamoDbAttribute("item_ids")]
public List<string> ItemIds { get; set; }

[DynamoDbAttribute("quantities")]
public List<int> Quantities { get; set; }
```

**Details:** [Advanced Types - Lists](advanced-topics/AdvancedTypes.md#lists)

### Time-To-Live (TTL)

```csharp
[DynamoDbTable("sessions")]
public partial class Session
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string SessionId { get; set; } = string.Empty;

    [DynamoDbAttribute("ttl")]
    [TimeToLive]
    public DateTime? ExpiresAt { get; set; }
}

// Usage
var session = new Session { SessionId = "session-1", ExpiresAt = DateTime.UtcNow.AddHours(1) };
```

**Details:** [Advanced Types - TTL](advanced-topics/AdvancedTypes.md#time-to-live-ttl-fields)

### JSON Blob

```csharp
using System.Text.Json;
using System.Text.Json.Serialization;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.SystemTextJson; // or NewtonsoftJson

// 1. Define entity with [JsonBlob] property
[DynamoDbTable("documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("content")]
    [JsonBlob]
    public ComplexObject Content { get; set; } = new();
}

public class ComplexObject
{
    public string Title { get; set; } = string.Empty;
}

// 2. Configure FluentDynamoDbOptions with JSON serializer
var options = new FluentDynamoDbOptions()
    .WithSystemTextJson();  // or .WithNewtonsoftJson()

// 3. Create table with options
var documentsTable = new DocumentsTable(client, "documents", options);

// Custom serializer options
var jsonOptions = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase
};
var camelCaseOptions = new FluentDynamoDbOptions()
    .WithSystemTextJson(jsonOptions);

// AOT-compatible: pass the JsonSerializerContext that System.Text.Json generates for your types,
// for example CreateAotOptions(MyJsonContext.Default) with [JsonSerializable(typeof(ComplexObject))] on MyJsonContext
static FluentDynamoDbOptions CreateAotOptions(JsonSerializerContext context) =>
    new FluentDynamoDbOptions().WithSystemTextJson(context);
```

**Details:** [Advanced Types - JSON Blobs](advanced-topics/AdvancedTypes.md#json-blob-serialization)

### Blob Storage (S3)

```csharp
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.BlobStorage.S3;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Entity: the property is BlobData<T>, only a reference key is stored in DynamoDB
[DynamoDbTable("attachments")]
public partial class Attachment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AttachmentId { get; set; } = string.Empty;

    [BlobStorage]
    [DynamoDbAttribute("data_ref")]
    public BlobData<byte[]> Data { get; set; } = BlobData<byte[]>.Create(Array.Empty<byte>());
}

// Setup: register the provider on the options
var options = new FluentDynamoDbOptions()
    .WithBlobStorage(new S3BlobProvider(s3Client, "my-bucket"));
var attachmentsTable = new AttachmentsTable(client, "attachments", options);

// Save: the blob is uploaded to S3 when the item is written
var attachment = new Attachment
{
    AttachmentId = "attachment-1",
    Data = BlobData<byte[]>.Create(new byte[] { 1, 2, 3 })
};
await attachmentsTable.Put(attachment).PutAsync();

// Load: the blob is downloaded when the item is read (or on LoadAsync() with LazyLoad = true)
var loaded = await attachmentsTable.Get("attachment-1").GetItemAsync();
```

**Details:** [Advanced Types - Blob Storage](advanced-topics/AdvancedTypes.md#external-blob-storage)

---

## Basic Operations

> **Table Operation Patterns:**
> - **Single-entity tables:** Use table-level operations like `usersTable.Get(...)`, `usersTable.Query(...)`, etc.
> - **Multi-entity tables:** Use entity accessor operations like `ordersTable.Orders.Get(...)`, `ordersTable.OrderLines.Query(...)`, etc.
> - See [Single-Entity Tables](getting-started/SingleEntityTables.md) and [Multi-Entity Tables](advanced-topics/MultiEntityTables.md) for details.

The examples below use a `User` entity on a single-entity `users` table (partition key `UserId`), a `Product` entity on a single-entity `products` table (partition key `ProductId`, sort key `Sku`, a `category-index` GSI on `Category`), and `Order`/`OrderLine` entities that share one multi-entity `orders` table.

### Setup

```csharp fixture=quick-reference
using Amazon.DynamoDBv2;

var dynamoDbClient = new AmazonDynamoDBClient();

// The source generator creates a table class from each [DynamoDbTable] entity.
// The table name is configurable at runtime for different environments.
var usersTable = new UsersTable(dynamoDbClient, "users");       // Single-entity table
var ordersTable = new OrdersTable(dynamoDbClient, "orders");    // Multi-entity table with accessors
```

**Details:** [Quick Start](getting-started/QuickStart.md#setup-dynamodb-client) | [Single-Entity Tables](getting-started/SingleEntityTables.md) | [Multi-Entity Tables](advanced-topics/MultiEntityTables.md)

### Put (Create/Update)

```csharp fixture=quick-reference
// Single-entity table: table-level operations
await usersTable.Put(user).PutAsync();
await usersTable.PutAsync(user);  // Convenience

// Multi-entity table: entity accessor operations
await ordersTable.Orders.Put(order).PutAsync();

// Conditional put - Lambda (preferred)
await usersTable.Put(user)
    .Where(x => x.Status == "draft")
    .PutAsync();

// Conditional put - Format string
await usersTable.Put(user)
    .Where("#status = {0}", "draft")
    .WithAttribute("#status", "status")
    .PutAsync();

// Create only (fail if the item already exists)
await usersTable.Put(user).IfNotExists().PutAsync();
```

**Details:** [Basic Operations](core-features/BasicOperations.md#put-operations)

### Get (Retrieve)

```csharp fixture=quick-reference
// Single-entity table: partition key only
var found = await usersTable.Get(userId).GetItemAsync();

// Single-entity table: partition key and sort key
var productVersion = await productsTable.Get("product-1", "v1").GetItemAsync();

// Convenience method
var sameUser = await usersTable.GetAsync(userId);

// Multi-entity table: the generated Keys class adds the key prefixes
var foundOrder = await ordersTable.Orders
    .Get(Order.Keys.Pk("customer123"), Order.Keys.Sk("order456"))
    .GetItemAsync();

// Check if found
if (found != null)
{
    // Use found
}
```

**Details:** [Basic Operations](core-features/BasicOperations.md#get-operations)

### Update

```csharp fixture=quick-reference
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Expression-based (type-safe, recommended)
await usersTable.Update(userId)
    .Set(x => new UserUpdateModel
    {
        Name = "New Name",
        UpdatedAt = DateTime.UtcNow,
        ViewCount = x.ViewCount.Add(1)
    })
    .UpdateAsync();

// Advanced features: sets, arithmetic, DynamoDB functions
await usersTable.Update(userId)
    .Set(x => new UserUpdateModel
    {
        // HashSet<string> property
        Tags = x.Tags.Add("premium"),

        // Arithmetic operations
        Score = x.Score + 10,

        // DynamoDB functions
        ViewCount = x.ViewCount.IfNotExists(0),
        History = x.History.ListAppend("event"),

        // REMOVE
        TempData = x.TempData.Remove()
    })
    .UpdateAsync();

// String-based SET expression
await usersTable.Update(userId)
    .Set("SET #name = {0}, updatedAt = {1:o}", "New Name", DateTime.UtcNow)
    .WithAttribute("#name", "name")
    .UpdateAsync();

// String-based ADD expression (increment)
await usersTable.Update(userId)
    .Set("ADD viewCount {0}", 1)
    .UpdateAsync();

// String-based REMOVE expression
await usersTable.Update(userId)
    .Set("REMOVE tempData")
    .UpdateAsync();
```

**Details:** [Expression-Based Updates](core-features/ExpressionBasedUpdates.md) | [Basic Operations](core-features/BasicOperations.md#update-operations)

### Delete

```csharp fixture=quick-reference
// Simple delete
await usersTable.Delete(userId).DeleteAsync();

// Conditional delete - Lambda (preferred)
await usersTable.Delete(userId)
    .Where(x => x.Status == "inactive")
    .DeleteAsync();

// Conditional delete - Format string
await usersTable.Delete(userId)
    .Where("#status = {0}", "inactive")
    .WithAttribute("#status", "status")
    .DeleteAsync();

// Delete only if the item exists
await usersTable.Delete(userId).IfExists().DeleteAsync();
```

**Details:** [Basic Operations](core-features/BasicOperations.md#delete-operations)

---

## Query Operations

### Three Approaches

FluentDynamoDb supports three approaches for writing queries:

```csharp fixture=quick-reference
// 1. Expression-based (type-safe, recommended)
var lambdaItems = await productsTable.Query()
    .Where(x => x.ProductId == pk && x.Sku == sk)
    .WithFilter(x => x.Category == "electronics")
    .ToListAsync();

// 2. Format strings (concise)
var formatItems = await productsTable.Query()
    .Where("pk = {0} AND sk = {1}", pk, sk)
    .WithFilter("category = {0}", "electronics")
    .ToListAsync();

// 3. Manual parameters (maximum control)
var manualItems = await productsTable.Query()
    .Where("pk = :pk AND sk = :sk")
    .WithValue(":pk", pk)
    .WithValue(":sk", sk)
    .WithFilter("category = :category")
    .WithValue(":category", "electronics")
    .ToListAsync();
```

**Details:** [Querying Data](core-features/QueryingData.md#three-api-styles)

### Basic Query

```csharp fixture=quick-reference
// Single-entity table: query by partition key (shorthand for Query().Where(...))
var byPartition = await productsTable.Query(x => x.ProductId == pk).ToListAsync();

// Multi-entity table: entity accessor query
var customerOrders = await ordersTable.Orders
    .Query(x => x.CustomerId == customerId)
    .ToListAsync();

// Format string: query by partition key
var byPartitionFormat = await productsTable.Query("pk = {0}", pk).ToListAsync();

// Expression-based: partition key and sort key condition
var byPartitionAndSort = await productsTable
    .Query(x => x.ProductId == pk && x.Sku.StartsWith("v"))
    .ToListAsync();

// Format string: partition key and sort key condition
var byPartitionAndSortFormat = await productsTable
    .Query("pk = {0} AND begins_with(sk, {1})", pk, "v")
    .ToListAsync();
```

**Details:** [Querying Data](core-features/QueryingData.md#basic-query-operations)

### Query with Filter

```csharp fixture=quick-reference
// Expression-based
var filtered = await productsTable
    .Query(x => x.ProductId == pk, x => x.Category == "electronics")
    .ToListAsync();

// Format string
var filteredFormat = await productsTable.Query("pk = {0}", pk)
    .WithFilter("category = {0}", "electronics")
    .ToListAsync();
```

**Details:** [Querying Data](core-features/QueryingData.md#filter-expressions)

### Query with Pagination

```csharp fixture=quick-reference
var query = productsTable.Query(x => x.ProductId == pk).Take(20);

var items = await query.ToListAsync();

// Access pagination metadata via query.Response
if (query.Response?.HasMorePages == true)
{
    var nextItems = await productsTable.Query(x => x.ProductId == pk)
        .Take(20)
        .StartAt(query.Response.LastEvaluatedKey!)
        .ToListAsync();
}
```

**Details:** [Querying Data](core-features/QueryingData.md#pagination)

### Query GSI

```csharp fixture=quick-reference
// The generated property name is the PascalCase index name (category-index -> CategoryIndex)
var items = await productsTable.CategoryIndex
    .Query<Product>(x => x.Category == "electronics")
    .ToListAsync();
```

**Details:** [Global Secondary Indexes](advanced-topics/GlobalSecondaryIndexes.md#querying-gsis-with-expression-formatting)

### Scan (Use Sparingly)

Scan requires the `[Scannable]` attribute on the entity.

```csharp fixture=quick-reference
var items = await productsTable.Products.Scan()
    .WithFilter(x => x.Category == "electronics")
    .ToListAsync();
```

**Details:** [Querying Data](core-features/QueryingData.md#scan-operations)

---

## Expression-Based Updates

The update examples use the generated `UserUpdateModel`, which has a property for each mapped, non-key attribute of `User`.

### SET Operations

```csharp fixture=quick-reference
await usersTable.Update(userId)
    .Set(x => new UserUpdateModel
    {
        Name = "John Doe",
        Email = "john@example.com",
        Status = "active"
    })
    .UpdateAsync();
```

**Details:** [Expression-Based Updates](core-features/ExpressionBasedUpdates.md#set-operations)

### ADD Operations (Atomic Increment)

```csharp fixture=quick-reference
await usersTable.Update(userId)
    .Set(x => new UserUpdateModel
    {
        LoginCount = x.LoginCount.Add(1),
        Credits = x.Credits.Add(-10)  // Decrement
    })
    .UpdateAsync();
```

**Details:** [Expression-Based Updates](core-features/ExpressionBasedUpdates.md#add-operations)

### REMOVE Operations

```csharp fixture=quick-reference
await usersTable.Update(userId)
    .Set(x => new UserUpdateModel
    {
        TempData = x.TempData.Remove()
    })
    .UpdateAsync();
```

**Details:** [Expression-Based Updates](core-features/ExpressionBasedUpdates.md#remove-operations)

### DELETE Operations (Remove Set Elements)

```csharp fixture=quick-reference
await usersTable.Update(userId)
    .Set(x => new UserUpdateModel
    {
        Tags = x.Tags.Delete("old-tag", "deprecated")
    })
    .UpdateAsync();
```

**Details:** [Expression-Based Updates](core-features/ExpressionBasedUpdates.md#delete-operations)

### DynamoDB Functions

```csharp fixture=quick-reference
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;

await usersTable.Update(userId)
    .Set(x => new UserUpdateModel
    {
        // if_not_exists
        ViewCount = x.ViewCount.IfNotExists(0),

        // list_append
        History = x.History.ListAppend("new-event"),

        // list_prepend
        RecentActivity = x.RecentActivity.ListPrepend("latest-event")
    })
    .UpdateAsync();
```

**Details:** [Expression-Based Updates](core-features/ExpressionBasedUpdates.md#dynamodb-functions)

### Arithmetic Operations

```csharp fixture=quick-reference
await usersTable.Update(userId)
    .Set(x => new UserUpdateModel
    {
        Score = x.Score + 10,
        Balance = x.Balance - 5.00m
    })
    .UpdateAsync();
```

**Details:** [Expression-Based Updates](core-features/ExpressionBasedUpdates.md#arithmetic-operations)

### Combined Operations

```csharp fixture=quick-reference
await usersTable.Update(userId)
    .Set(x => new UserUpdateModel
    {
        // SET
        Name = "John Doe",
        Status = "active",

        // ADD
        LoginCount = x.LoginCount.Add(1),

        // Arithmetic
        Score = x.Score + 10,

        // Functions
        ViewCount = x.ViewCount.IfNotExists(0),

        // REMOVE
        TempData = x.TempData.Remove()
    })
    .UpdateAsync();
```

**Details:** [Expression-Based Updates](core-features/ExpressionBasedUpdates.md#combined-operations)

---

## Expression Formatting

### Format Specifiers

| Type | Specifier | Example | Result |
|------|-----------|---------|--------|
| DateTime | `{0:o}` | `DateTime.UtcNow` | `2024-03-15T10:30:00.000Z` |
| DateTime | `{0:yyyy-MM-dd}` | `DateTime.UtcNow` | `2024-03-15` |
| DateTime | `{0:yyyy-MM}` | `DateTime.UtcNow` | `2024-03` |
| Integer | `{0:D3}` | `5` | `005` |
| Decimal | `{0:F2}` | `10.5` | `10.50` |
| Number | `{0:N0}` | `1000` | `1,000` |

**Details:** [Format Specifiers](reference/FormatSpecifiers.md)

### Common Expressions

Filter conditions as lambda expressions:

```csharp fixture=quick-reference
using System.Linq.Expressions;
using Oproto.FluentDynamoDb.Expressions;

// Equality
Expression<Func<Product, bool>> equality = x => x.Category == "electronics";

// Comparison
Expression<Func<Product, bool>> comparison = x => x.Price > 100 && x.Price < 1000;

// Between
Expression<Func<Product, bool>> between = x => x.Price.Between(100, 1000);

// Begins with
Expression<Func<Product, bool>> beginsWith = x => x.Name.StartsWith("Product");

// Contains
Expression<Func<Product, bool>> contains = x => x.Tags.Contains("featured");

// Attribute exists
Expression<Func<Product, bool>> exists = x => x.OptionalField.AttributeExists();

// Attribute not exists
Expression<Func<Product, bool>> notExists = x => x.DeletedAt.AttributeNotExists();

// Multiple conditions AND
Expression<Func<Product, bool>> and = x => x.Category == "electronics" && x.Price > 100;

// Multiple conditions OR
Expression<Func<Product, bool>> or = x => x.Category == "electronics" || x.Category == "books";
```

The same filters as format strings:

```csharp fixture=quick-reference
// Equality
productsTable.Query(x => x.ProductId == pk).WithFilter("category = {0}", "electronics");

// Comparison
productsTable.Query(x => x.ProductId == pk).WithFilter("price > {0} AND price < {1}", 100, 1000);

// Between
productsTable.Query(x => x.ProductId == pk).WithFilter("price BETWEEN {0} AND {1}", 100, 1000);

// Begins with
productsTable.Query(x => x.ProductId == pk).WithFilter("begins_with(#name, {0})", "Product")
    .WithAttribute("#name", "name");

// Contains
productsTable.Query(x => x.ProductId == pk).WithFilter("contains(tags, {0})", "featured");

// Attribute exists
productsTable.Query(x => x.ProductId == pk).WithFilter("attribute_exists(optionalField)");

// Attribute not exists
productsTable.Query(x => x.ProductId == pk).WithFilter("attribute_not_exists(deletedAt)");

// Multiple conditions AND
productsTable.Query(x => x.ProductId == pk).WithFilter("category = {0} AND price > {1}", "electronics", 100);

// Multiple conditions OR
productsTable.Query(x => x.ProductId == pk).WithFilter("category = {0} OR category = {1}", "electronics", "books");
```

**Details:** [LINQ Expressions](core-features/LinqExpressions.md) | [Expression Formatting](core-features/ExpressionFormatting.md)

---

## Batch Operations

### Batch Get

```csharp fixture=quick-reference
// Using static entry point with the generated table's methods
var response = await DynamoDbBatch.Get
    .Add(usersTable.Get("user1"))
    .Add(usersTable.Get("user2"))
    .ExecuteAsync();
```

**Details:** [Batch Operations](core-features/BatchOperations.md#batch-get-operations)

### Batch Write

```csharp fixture=quick-reference
// Add puts and deletes using static entry point
var response = await DynamoDbBatch.Write
    .Add(usersTable.Put(user))
    .Add(usersTable.Put(new User { UserId = "user2" }))
    .Add(usersTable.Delete("user3"))
    .ExecuteAsync();

// Check for unprocessed items
if (response.UnprocessedItems.Count > 0)
{
    // Handle retry logic for unprocessed items
}
```

**Details:** [Batch Operations](core-features/BatchOperations.md#batch-write-operations)

---

## Transactions

### Write Transaction

```csharp fixture=quick-reference
// Put with condition
await DynamoDbTransactions.Write
    .Add(usersTable.Put(user)
        .Where(x => x.UserId.AttributeNotExists()))
    // Update
    .Add(usersTable.Update("user123")
        .Set(x => new UserUpdateModel { Status = "completed" }))
    // Delete with condition
    .Add(usersTable.Delete("user456")
        .Where(x => x.Status == "inactive"))
    // Condition check
    .Add(usersTable.ConditionCheck("user789")
        .Where(x => x.Balance >= 100))
    // Execute (up to 100 items)
    .ExecuteAsync();
```

**Details:** [Transactions](core-features/Transactions.md#write-transactions)

### Read Transaction

```csharp fixture=quick-reference
var response = await DynamoDbTransactions.Get
    .Add(usersTable.Get("user1"))
    .Add(usersTable.Get("user2"))
    .ExecuteAsync();
```

**Details:** [Transactions](core-features/Transactions.md#read-transactions)

---

## GSI Operations

### Define GSI

```csharp
[GsiPartitionKey("StatusIndex")]
[DynamoDbAttribute("status")]
public string Status { get; set; } = string.Empty;

[GsiSortKey("StatusIndex")]
[DynamoDbAttribute("createdAt")]
public DateTime CreatedAt { get; set; }
```

**Details:** [Entity Definition](core-features/EntityDefinition.md#global-secondary-indexes)

### Query GSI

```csharp fixture=quick-reference
// A property named after the index is generated on the table class
var items = await productsTable.CategoryIndex
    .Query<Product>(x => x.Category == "electronics")
    .ToListAsync();
```

**Details:** [Global Secondary Indexes](advanced-topics/GlobalSecondaryIndexes.md#querying-gsis-with-expression-formatting)

---

## Projection Models

A projection model reads some of the attributes of one entity. A query whose result type is the projection requests only those attributes.

### Define a Projection

```csharp
[DynamoDbTable("Transactions")]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }

    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("description")]
    public string Description { get; set; } = string.Empty;
}

// Properties are named like the entity's properties and take their attribute names from them
[DynamoDbProjection(typeof(Transaction))]
public partial class TransactionSummary
{
    public string Id { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Status { get; set; } = string.Empty;
}
```

**Details:** [Projection Models](core-features/ProjectionModels.md#defining-projection-models)

### Query a Projection

```csharp fixture=projection-models
// 1. Expression-based (recommended): the result type decides what is requested
var summaries = await table.Transactions.Query(x => x.Id == transactionId)
    .ToListAsync<Transaction, TransactionSummary>();

// 2. Format string
var byFormat = await table.Transactions.Query("id = {0}", transactionId)
    .ToListAsync<Transaction, TransactionSummary>();

// 3. Manual parameters
var manual = await table.Transactions.Query()
    .Where("#id = :id")
    .WithAttribute("#id", "id")
    .WithValue(":id", transactionId)
    .ToListAsync<Transaction, TransactionSummary>();

// Builder typed on the projection (index query, lambda key condition)
var active = await table.StatusIndex.Query<TransactionSummary>(x => x.Status == "ACTIVE")
    .ToListAsync();
```

**Details:** [Projection Models](core-features/ProjectionModels.md#querying-projections)

### Projection Rules

- A projection is read-only. Use the entity for `Put`, `Update` and `Delete`.
- The attribute names a projection requests are aliased for you, so reserved words such as `status` work.
- A manual `.WithProjection("...")` is sent as written and wins over the projection. Alias reserved words yourself with `WithAttribute`.
- Encrypted, blob and JSON blob properties of the source entity work in a projection. See [Projection Models](core-features/ProjectionModels.md#encrypted-blob-and-json-blob-properties).
- `ProjectionType.KeysOnly` on a GSI key generates a record with the index and table keys. See [Projection Models](core-features/ProjectionModels.md#keys-only-records).

---

## Composite Entities

### Multi-Item Entity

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

    // Populated from the items of the same partition whose sort key matches
    // the pattern of the InvoiceLine entity
    [RelatedEntity]
    public List<InvoiceLine> Lines { get; set; } = new();
}

[DynamoDbTable("invoices")]
public partial class InvoiceLine
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // "INVOICE#INV-001#LINE#1": extends the parent's sort key
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("INVOICE#{InvoiceId}#LINE#{LineNumber}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string InvoiceId { get; set; } = string.Empty;

    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }
}
```

**Details:** [Composite Entities](advanced-topics/CompositeEntities.md#multi-item-entities-collections)

### Related Entities

```csharp
[DynamoDbTable("customers", IsDefault = true)]
public partial class Customer
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = "PROFILE";

    // Automatically populated from items with SK starting with "ADDRESS#"
    [RelatedEntity("ADDRESS#*", EntityType = typeof(CustomerAddress))]
    public List<CustomerAddress>? Addresses { get; set; }
}

[DynamoDbTable("customers")]
public partial class CustomerAddress
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey(Prefix = "ADDRESS")]
    [DynamoDbAttribute("sk")]
    public string Label { get; set; } = string.Empty;
}
```

**Details:** [Composite Entities](advanced-topics/CompositeEntities.md#related-entities-with-relatedentity-attribute)

### Query Composite Entity

```csharp fixture=quick-reference
// Query all items for the partition key: the Invoice and its InvoiceLine items
var invoice = await invoicesTable.Invoices
    .Query(x => x.Pk == Invoice.Keys.Pk("customer123") && x.Sk.StartsWith("INVOICE#INV-001"))
    .ToCompositeEntityAsync<Invoice>();

// Related entities are automatically populated
if (invoice != null)
{
    Console.WriteLine($"Invoice has {invoice.Lines.Count} lines");
}
```

**Details:** [Composite Entities](advanced-topics/CompositeEntities.md#querying-multi-item-entities)

---

## Searchable Encryption (Blind Index)

Search an `[Encrypted]` `string` property by equality. The index is a keyed hash in its own attribute, written on every put and update of the source.

```csharp
[DynamoDbTable("employees")]
public partial class Employee
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string TenantId { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string EmployeeId { get; set; } = string.Empty;
    [Encrypted] [Sensitive] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }

    // Written from Ssn, never assigned, reads back null. The key of a GSI, so a search is a key condition.
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}

IFieldEncryptor fieldEncryptor = null!;   // for example the AwsEncryptionSdkFieldEncryptor
var masterKey = new byte[32];             // load the real key from your secret store
var options = new FluentDynamoDbOptions()
    .WithEncryption(fieldEncryptor)
    .WithBlindIndex(new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [1] = masterKey }));
var employees = new EmployeesTable(client, "employees", options);
DynamoDbOperationContext.EncryptionContextId = "tenant-a";   // the tenant of the hash, read when the operation runs

await employees.Employees.Put(new Employee { TenantId = "tenant-a", EmployeeId = "e1", Ssn = "123-45-6789" }).PutAsync();
var found = await employees.SsnIndex.Query<Employee>(x => x.Ssn == "123-45-6789").ToListAsync();
```

| Rule | Detail |
|------|--------|
| What is searched | `x.Ssn == value` or `x.SsnIndex == value`, the plain value. `!=`, ranges, `StartsWith` and `Contains` throw. |
| Every item is re-checked | After decryption, at every `Bits` value. A page can be short; continue with `StartAt(query.Response.LastEvaluatedKey)`. |
| Rotation | A second index with another `KeyVersion` and its own GSI. `x.Ssn == value` throws while two exist: search by an index property. |
| Writes that do not maintain it | `WithItem`, `WithRequest`, manual `Set("SET ...")`, PartiQL and non-.NET writers write the index themselves. |

**Details:** [Searchable Encryption](core-features/searchable-encryption.md)

---

## Error Handling

### Try-Catch Pattern

```csharp fixture=quick-reference
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests.Extensions;

try
{
    await usersTable.Put(user)
        .Where(x => x.UserId.AttributeNotExists())
        .PutAsync();
}
catch (DynamoDbMappingException ex) when (ex.InnerException is ConditionalCheckFailedException)
{
    // Item already exists
    Console.WriteLine("Item already exists");
}
catch (ProvisionedThroughputExceededException)
{
    // Throughput exceeded, retry with backoff
    await Task.Delay(1000);
    // Retry logic
}
catch (ResourceNotFoundException)
{
    // Table doesn't exist
    Console.WriteLine("Table not found");
}
```

**Details:** [Error Handling](reference/ErrorHandling.md)

### Common Exceptions

| Exception | Cause | Solution |
|-----------|-------|----------|
| `ConditionalCheckFailedException` | Condition expression failed | Check condition logic, handle gracefully |
| `ProvisionedThroughputExceededException` | Too many requests | Implement exponential backoff retry |
| `ResourceNotFoundException` | Table/index doesn't exist | Verify table name, create table |
| `ValidationException` | Invalid request parameters | Check attribute names, expression syntax |
| `ItemCollectionSizeLimitExceededException` | Partition too large (>10GB) | Redesign partition key strategy |

**Details:** [Error Handling](reference/ErrorHandling.md)

---

## Custom Client (STS)

### Create Custom Client

```csharp
using Amazon.DynamoDBv2;
using Amazon.SecurityToken;
using Amazon.SecurityToken.Model;

var stsClient = new AmazonSecurityTokenServiceClient();

var assumeRoleResponse = await stsClient.AssumeRoleAsync(new AssumeRoleRequest
{
    RoleArn = "arn:aws:iam::123456789012:role/TenantRole",
    RoleSessionName = "tenant-session",
    DurationSeconds = 3600
});

var credentials = assumeRoleResponse.Credentials;
var scopedClient = new AmazonDynamoDBClient(
    credentials.AccessKeyId,
    credentials.SecretAccessKey,
    credentials.SessionToken
);
```

**Details:** [Client Configuration](advanced-topics/ClientConfiguration.md#custom-client-settings)

### Use Custom Client

```csharp fixture=quick-reference
var found = await usersTable.Get(userId)
    .WithClient(scopedClient)
    .GetItemAsync();
```

**Details:** [Scoped Security](advanced-topics/ScopedSecurity.md#using-withclient-in-operations)

---

## Performance Tips

### Use Batch Operations

```csharp fixture=quick-reference
var newUsers = new List<User> { new() { UserId = "user1" }, new() { UserId = "user2" } };

// ✅ Good - single batch request
var builder = DynamoDbBatch.Write;
foreach (var newUser in newUsers)
{
    builder = builder.Add(usersTable.Put(newUser));
}
await builder.ExecuteAsync();

// ❌ Avoid - multiple individual requests
foreach (var newUser in newUsers)
{
    await usersTable.Put(newUser).PutAsync();
}
```

**Details:** [Performance Optimization](advanced-topics/PerformanceOptimization.md#batch-operations-vs-individual-calls)

### Use Projection Models or Projection Expressions

A projection model requests only the attributes it reads, and the query builder aliases them.

```csharp fixture=projection-models
// ✅ Good - the projection type decides which attributes are retrieved
var summaries = await table.Transactions.Query(x => x.Id == transactionId)
    .ToListAsync<Transaction, TransactionSummary>();
```

`WithProjection` takes DynamoDB attribute names (the names in `[DynamoDbAttribute]`), not C# property names.

```csharp fixture=quick-reference
// ✅ Good - only retrieve needed attributes
var items = await productsTable.Query(x => x.ProductId == pk)
    .WithProjection("pk, sk, price")
    .ToListAsync();
```

**Details:** [Projection Models](core-features/ProjectionModels.md), [Performance Optimization](advanced-topics/PerformanceOptimization.md#projection-expressions)

### Use Eventually Consistent Reads

```csharp fixture=quick-reference
// Eventually consistent (default) - uses half the RCUs
var eventual = await usersTable.Get(userId).GetItemAsync();

// Strongly consistent - uses double the RCUs
var consistent = await usersTable.Get(userId)
    .UsingConsistentRead()
    .GetItemAsync();
```

**Details:** [Performance Optimization](advanced-topics/PerformanceOptimization.md#consistent-reads-vs-eventual-consistency)

---

## Useful Links

### Getting Started
- [Quick Start Guide](getting-started/QuickStart.md)
- [Installation](getting-started/Installation.md)
- [First Entity](getting-started/FirstEntity.md)

### Core Features
- [Entity Definition](core-features/EntityDefinition.md)
- [Basic Operations](core-features/BasicOperations.md)
- [Querying Data](core-features/QueryingData.md)
- [Projection Models](core-features/ProjectionModels.md)
- [LINQ Expressions](core-features/LinqExpressions.md)
- [Expression Formatting](core-features/ExpressionFormatting.md)

### Advanced Topics
- [Composite Entities](advanced-topics/CompositeEntities.md)
- [Global Secondary Indexes](advanced-topics/GlobalSecondaryIndexes.md)
- [Performance Optimization](advanced-topics/PerformanceOptimization.md)

### Reference
- [Attribute Reference](reference/AttributeReference.md)
- [Format Specifiers](reference/FormatSpecifiers.md)
- [Error Handling](reference/ErrorHandling.md)
- [Troubleshooting](reference/Troubleshooting.md)

---

[Back to Documentation Home](README.md)

**See Also:**
- [Documentation Index](INDEX.md)
- [Complete Documentation](README.md)
