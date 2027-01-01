# PartiQL Support

PartiQL is a SQL-compatible query language for DynamoDB that allows you to query, insert, update, and delete data using familiar SQL syntax. Oproto.FluentDynamoDb provides full PartiQL support with entity hydration.

## Overview

PartiQL support in Oproto.FluentDynamoDb follows the same request builder pattern as other operations:

- `PartiQLRequestBuilder<TEntity>` for building and executing statements
- Format string placeholders for parameter substitution
- Entity hydration for SELECT results
- Response metadata access after execution
- Batch PartiQL via `DynamoDbBatch.PartiQL`

## Basic Usage

### SELECT Queries

```csharp
// Simple SELECT with parameter
var users = await table.ExecutePartiQL<User>(
    "SELECT * FROM Users WHERE pk = {0}",
    "USER#123")
    .ToListAsync();

// SELECT with multiple parameters
var orders = await table.ExecutePartiQL<Order>(
    "SELECT * FROM Orders WHERE pk = {0} AND sk BETWEEN {1} AND {2}",
    "TENANT#A", "ORDER#2024-01", "ORDER#2024-12")
    .ToListAsync();

// SELECT specific attributes
var names = await table.ExecutePartiQL<User>(
    "SELECT name, email FROM Users WHERE pk = {0}",
    "USER#123")
    .ToListAsync();
```

### INSERT Statements

```csharp
await table.ExecutePartiQL<User>(
    "INSERT INTO Users VALUE {'pk': {0}, 'sk': {1}, 'name': {2}, 'email': {3}}",
    "USER#456", "PROFILE", "Jane Doe", "jane@example.com")
    .ExecuteAsync();
```

### UPDATE Statements

```csharp
await table.ExecutePartiQL<User>(
    "UPDATE Users SET name = {0}, updated_at = {1:o} WHERE pk = {2} AND sk = {3}",
    "Jane Smith", DateTime.UtcNow, "USER#456", "PROFILE")
    .ExecuteAsync();
```

### DELETE Statements

```csharp
await table.ExecutePartiQL<User>(
    "DELETE FROM Users WHERE pk = {0} AND sk = {1}",
    "USER#456", "PROFILE")
    .ExecuteAsync();
```

## Format String Placeholders

PartiQL statements support format string placeholders with optional format specifiers. The builder replaces each `{n}` with a PartiQL `?` and sends the matching argument as a statement parameter, so write `{0}`, `{1}` in the statement and pass the values as arguments:

### Basic Placeholders

```csharp
// {0}, {1}, {2} - positional parameters
var users = await table.ExecutePartiQL<User>(
    "SELECT * FROM Users WHERE pk = {0} AND status = {1}",
    "USER#123", "active")
    .ToListAsync();
```

### DateTime Formatting

```csharp
// {0:o} - ISO 8601 format (recommended for DynamoDB)
var recentOrders = await table.ExecutePartiQL<Order>(
    "SELECT * FROM Orders WHERE pk = {0} AND created_at > {1:o}",
    "TENANT#A", DateTime.UtcNow.AddDays(-7))
    .ToListAsync();

// Other DateTime formats
// {0:s} - Sortable format
// {0:u} - Universal sortable format
// {0:yyyy-MM-dd} - Custom format
```

### Numeric Formatting

```csharp
// {0:F2} - Fixed-point with 2 decimal places
await table.ExecutePartiQL<Product>(
    "UPDATE Products SET price = {0:F2} WHERE pk = {1}",
    19.99m, "PROD#123")
    .ExecuteAsync();
```

## PartiQLRequestBuilder

### Builder Methods

```csharp
var builder = table.ExecutePartiQL<User>(
    "SELECT * FROM Users WHERE pk = {0}",
    "USER#123");

// Execute SELECT and get list
var users = await builder.ToListAsync();

// Execute SELECT for compound entity tables
var result = await builder.ToCompoundEntityAsync();
var compoundUsers = result.GetEntities<User>();
var profiles = result.GetEntities<UserProfile>();

// Execute INSERT/UPDATE/DELETE
await builder.ExecuteAsync();

// Get underlying SDK request
ExecuteStatementRequest request = builder.ToRequest();

// UserProfile shares the partition key of User
[DynamoDbTable("users")]
public partial class UserProfile
{
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("bio")]
    public string Bio { get; set; } = string.Empty;
}
```

### Response Metadata

Access response metadata after execution:

```csharp
using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using Oproto.FluentDynamoDb.Requests;

var builder = table.ExecutePartiQL<User>(
    "SELECT * FROM Users WHERE pk = {0}",
    "USER#123");

var users = await builder.ToListAsync();

// Access metadata after execution via the builder's properties
ResponseMetadata? metadata = builder.ResponseMetadata;
ConsumedCapacity? capacity = builder.ConsumedCapacity;

if (capacity != null)
{
    Console.WriteLine($"Read capacity consumed: {capacity.ReadCapacityUnits}");
}
```

## Batch PartiQL

Execute multiple PartiQL statements in a single batch using `DynamoDbBatch.PartiQL`:

### Basic Batch

```csharp
var response = await DynamoDbBatch.PartiQL
    .Add(table.ExecutePartiQL<User>(
        "SELECT * FROM Users WHERE pk = {0}",
        "USER#123"))
    .Add(table.ExecutePartiQL<Order>(
        "SELECT * FROM Orders WHERE pk = {0}",
        "ORDER#456"))
    .ExecuteAsync();

// Access results by index
var user = response.GetItem<User>(0);
var order = response.GetItem<Order>(1);
```

### Tuple Convenience Methods

```csharp
// Single result
var singleUser = await DynamoDbBatch.PartiQL
    .Add(table.ExecutePartiQL<User>("SELECT * FROM Users WHERE pk = {0}", "USER#123"))
    .ExecuteAndMapAsync<User>();

// Two results
var (user, order) = await DynamoDbBatch.PartiQL
    .Add(table.ExecutePartiQL<User>("SELECT * FROM Users WHERE pk = {0}", "USER#123"))
    .Add(table.ExecutePartiQL<Order>("SELECT * FROM Orders WHERE pk = {0}", "ORDER#456"))
    .ExecuteAndMapAsync<User, Order>();

// Up to 8 results supported
var (a, b, c, d) = await DynamoDbBatch.PartiQL
    .Add(table.ExecutePartiQL<User>("SELECT * FROM Users WHERE pk = {0}", "USER#123"))
    .Add(table.ExecutePartiQL<Order>("SELECT * FROM Orders WHERE pk = {0}", "ORDER#456"))
    .Add(table.ExecutePartiQL<OrderLine>("SELECT * FROM OrderLines WHERE pk = {0}", "LINE#789"))
    .Add(table.ExecutePartiQL<Product>("SELECT * FROM Products WHERE pk = {0}", "PRODUCT#1"))
    .ExecuteAndMapAsync<User, Order, OrderLine, Product>();
```

### Mixed Operations

Unlike `BatchGetItem`/`BatchWriteItem`, PartiQL batch can mix SELECT, INSERT, UPDATE, and DELETE:

```csharp
await DynamoDbBatch.PartiQL
    .Add(table.ExecutePartiQL<User>(
        "UPDATE Users SET last_login = {0:o} WHERE pk = {1}",
        DateTime.UtcNow, "USER#123"))
    .Add(table.ExecutePartiQL(
        "INSERT INTO AuditLogs VALUE {'pk': {0}, 'sk': {1}, 'action': {2}}",
        "AUDIT#123", DateTime.UtcNow.ToString("O"), "LOGIN"))
    .ExecuteAsync();
```

### Explicit Client Configuration

```csharp
// A client for a different region or account
var customClient = new AmazonDynamoDBClient();

// Client inferred from first builder added
var response = await DynamoDbBatch.PartiQL
    .Add(table.ExecutePartiQL<User>("SELECT * FROM Users WHERE pk = {0}", "USER#123"))
    .ExecuteAsync();

// Or explicitly set client
var responseWithClient = await DynamoDbBatch.PartiQL
    .WithClient(customClient)
    .Add(table.ExecutePartiQL<User>("SELECT * FROM Users WHERE pk = {0}", "USER#123"))
    .ExecuteAsync();

// Or pass client to ExecuteAsync
var responseWithExecuteClient = await DynamoDbBatch.PartiQL
    .Add(table.ExecutePartiQL<User>("SELECT * FROM Users WHERE pk = {0}", "USER#123"))
    .ExecuteAsync(customClient);
```

## DynamicTable PartiQL

Use PartiQL with DynamicTable for schema-less queries:

```csharp
var dynamicTable = new DynamicTable(client, "my-table");

// SELECT returns DynamicEntity instances
var items = await dynamicTable.ExecutePartiQL(
    "SELECT * FROM \"my-table\" WHERE pk = {0}",
    "ITEM#123")
    .ToListAsync();

foreach (var item in items)
{
    var name = item.DynamicFields.GetString("name");
    var age = item.DynamicFields.GetInt("age");
}
```

## Compound Entity Tables

For tables with multiple entity types, use `ToCompoundEntityAsync()`:

```csharp
// Query returns mixed entity types
var result = await table.ExecutePartiQL<Order>(
    "SELECT * FROM Orders WHERE pk = {0}",
    "ORDER#123")
    .ToCompoundEntityAsync();

// Extract each entity type
var orders = result.GetEntities<Order>();
var orderLines = result.GetEntities<OrderLine>();
var orderNotes = result.GetEntities<OrderNote>();

// OrderNote shares the partition key of Order
[DynamoDbTable("orders")]
public partial class OrderNote
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("note")]
    public string Note { get; set; } = string.Empty;
}
```

## Encrypted and Blob Entities

An entity with `[Encrypted]` or `[BlobStorage]` properties is read through PartiQL with the table's field encryptor and blob storage provider. `ToListAsync()` and `ExecuteAndMapAsync` do this with no change in your code. For a compound result or a batch response, use the async twins:

```csharp
// ToListAsync decrypts and loads blobs
var users = await table.ExecutePartiQL<User>(
    "SELECT * FROM Users WHERE pk = {0}",
    "USER#123")
    .ToListAsync();
// Compound result
var result = await table.ExecutePartiQL<User>(
    "SELECT * FROM Users WHERE pk = {0}",
    "USER#123")
    .ToCompoundEntityAsync();
var compoundUsers = await result.GetEntitiesAsync<User>();
var firstUser = await result.GetFirstEntityAsync<User>();
// Batch response
var response = await DynamoDbBatch.PartiQL
    .Add(table.ExecutePartiQL<User>("SELECT * FROM Users WHERE pk = {0}", "USER#123"))
    .ExecuteAsync();
var batchUser = await response.GetItemAsync<User>(0);
```

| Sync method | Async twin |
|-------------|------------|
| `CompoundEntityResult.GetEntities<T>()` | `GetEntitiesAsync<T>(cancellationToken)` |
| `CompoundEntityResult.GetFirstEntity<T>()` | `GetFirstEntityAsync<T>(cancellationToken)` |
| `BatchPartiQLResponse.GetItem<T>(index)` | `GetItemAsync<T>(index, cancellationToken)` |
| `BatchPartiQLResponse.GetItems<T>(index)` | `GetItemsAsync<T>(index, cancellationToken)` |

The sync methods still serve entities without encrypted or blob properties. For an entity that needs the async twin, the sync method throws an exception whose message names the twin. A batch PartiQL response reads each result with the options of the table of its statement. The analyzer `DYNDB147` reports a call of a sync method with such an entity at build time and names the twin: see [DYNDB147](../diagnostics/DYNDB/DYNDB147.md).

## PartiQL vs Query/Scan

| Feature | PartiQL | Query/Scan Builders |
|---------|---------|---------------------|
| Syntax | SQL-like | Fluent methods |
| Learning curve | Familiar to SQL users | DynamoDB-specific |
| Type safety | String-based | Lambda expressions |
| Complex joins | Limited support | Not supported |
| Performance | Same as Query/Scan | Same as PartiQL |
| Batch operations | Yes (BatchExecuteStatement) | Yes (BatchGetItem, etc.) |

### When to Use PartiQL

- Migrating from SQL databases
- Complex queries that are easier to express in SQL
- Ad-hoc queries in admin tools
- When SQL syntax is more readable for your team

### When to Use Query/Scan Builders

- Type-safe queries with compile-time checking
- IntelliSense support for entity properties
- Consistent API across all operations
- When lambda expressions are preferred

## Error Handling

### Syntax Errors

```csharp
try
{
    await table.ExecutePartiQL<User>(
        "SELEC * FROM Users", // Typo in SELECT
        "USER#123")
        .ToListAsync();
}
catch (AmazonDynamoDBException ex)
{
    // PartiQL syntax error from DynamoDB
    Console.WriteLine($"PartiQL error: {ex.Message}");
}
```

### Hydration Errors

```csharp
try
{
    // Query returns data that doesn't match User entity
    var users = await table.ExecutePartiQL<User>(
        "SELECT * FROM DifferentTable WHERE pk = {0}",
        "ITEM#123")
        .ToListAsync();
}
catch (DynamoDbMappingException ex)
{
    Console.WriteLine($"Hydration error: {ex.Message}");
}
```

## Best Practices

### Use Parameterized Queries

Always use format placeholders instead of string concatenation:

```csharp
// ✅ Good - parameterized
var users = await table.ExecutePartiQL<User>(
    "SELECT * FROM Users WHERE pk = {0}",
    userId)
    .ToListAsync();

// ❌ Bad - string concatenation (SQL injection risk)
var unsafeUsers = await table.ExecutePartiQL<User>(
    $"SELECT * FROM Users WHERE pk = '{userId}'")
    .ToListAsync();
```

### Quote Table Names with Special Characters

```csharp
// Table names with hyphens need quotes
var items = await table.ExecutePartiQL<Product>(
    "SELECT * FROM \"my-table-name\" WHERE pk = {0}",
    "ITEM#123")
    .ToListAsync();
```

### Use ISO 8601 for Dates

```csharp
// Use {0:o} format specifier for consistent date handling
var orders = await table.ExecutePartiQL<Order>(
    "SELECT * FROM Orders WHERE created_at > {0:o}",
    DateTime.UtcNow.AddDays(-30))
    .ToListAsync();
```

## See Also

- [DynamicTable](DynamicTable.md) - Schema-less table access
- [Basic Operations](../core-features/BasicOperations.md) - Standard CRUD operations
- [Batch Operations](../core-features/BatchOperations.md) - Batch get and write
- [AWS PartiQL Documentation](https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/ql-reference.html)
