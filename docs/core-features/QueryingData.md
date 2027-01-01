---
title: "Querying Data"
category: "core-features"
order: 3
keywords: ["query", "scan", "filter", "pagination", "GSI", "key condition", "expression formatting"]
related: ["BasicOperations.md", "ExpressionFormatting.md", "EntityDefinition.md", "ProjectionModels.md", "../advanced-topics/GlobalSecondaryIndexes.md"]
---

[Documentation](../README.md) > [Core Features](README.md) > Querying Data

# Querying Data

[Previous: Basic Operations](BasicOperations.md) | [Next: Expression Formatting](ExpressionFormatting.md)

---

This guide covers querying and scanning data in DynamoDB using Oproto.FluentDynamoDb with expression formatting. Query operations are the most efficient way to retrieve multiple items when you know the partition key.

> **Table Operation Patterns**: Examples in this guide use a source-generated table named `table` that holds several entities, so operations go through entity accessors such as `table.Orders.Query(...)`. Blocks that declare their own entity use the generated table class for it, for example `new UsersTable(client, "users")`.
> - **Single-entity tables**: Use table-level operations like `usersTable.Query(...)`, `usersTable.Get(...)`, etc.
> - **Multi-entity tables**: Use entity accessor operations like `table.Orders.Query(...)`, `table.OrderLines.Get(...)`, etc.
> - See [Single-Entity Tables](../getting-started/SingleEntityTables.md) and [Multi-Entity Tables](../advanced-topics/MultiEntityTables.md) for details.

## Query vs Scan

**Query Operations:**
- ✅ Efficient - only reads items with matching partition key
- ✅ Fast - uses table/index structure
- ✅ Cost-effective - consumes capacity only for matching items
- ✅ Preferred for most use cases

**Scan Operations:**
- ⚠️ Expensive - reads every item in the table
- ⚠️ Slow - examines all items sequentially
- ⚠️ High cost - consumes capacity for all items examined
- ⚠️ Use only when necessary (analytics, migrations)

**Rule of Thumb:** Always use Query when you know the partition key. Only use Scan when you truly need to examine every item.

## Three API Styles

FluentDynamoDb supports three approaches for writing queries. Choose based on your needs:

### 1. Lambda Expressions (PREFERRED)

Use C# lambda expressions for compile-time type safety and IntelliSense support:

```csharp
// PREFERRED: Type-safe with lambda expressions
var orders = await table.Orders
    .Query(x => x.CustomerId == customerId && x.OrderId.StartsWith("ORDER#"))
    .WithFilter(x => x.Status == "ACTIVE" && x.TotalAmount >= 100m)
    .ToListAsync();
```

**Advantages:**
- ✓ Compile-time type checking
- ✓ IntelliSense support
- ✓ Refactoring safety
- ✓ Automatic parameter generation

**See:** [LINQ Expressions Guide](LinqExpressions.md) for complete documentation.

### 2. Format Strings (ALTERNATIVE)

Use String.Format-style syntax for concise queries. `status` is a DynamoDB reserved word, so the format string aliases it with `#status`:

```csharp
// ALTERNATIVE: Format string - concise with placeholders
var orders = await table.Orders
    .Query("pk = {0} AND begins_with(sk, {1})", Order.Keys.Pk(customerId), "ORDER#")
    .WithFilter("#status = {0} AND totalAmount >= {1}", "ACTIVE", 100m)
    .WithAttribute("#status", "status")
    .ToListAsync();
```

**Advantages:**
- ✓ Concise syntax
- ✓ Automatic parameter generation
- ✓ Supports all DynamoDB features

**See:** [Expression Formatting Guide](ExpressionFormatting.md) for complete documentation.

### 3. Manual WithValue (EXPLICIT CONTROL)

Use explicit parameter binding for maximum control:

```csharp
// EXPLICIT CONTROL: Manual - for complex scenarios
var orders = await table.Orders
    .Query("#pk = :pk AND begins_with(#sk, :prefix)")
    .WithAttribute("#pk", "pk")
    .WithAttribute("#sk", "sk")
    .WithValue(":pk", Order.Keys.Pk(customerId))
    .WithValue(":prefix", "ORDER#")
    .WithFilter("#status = :status AND #total >= :total")
    .WithAttribute("#status", "status")
    .WithAttribute("#total", "totalAmount")
    .WithValue(":status", "ACTIVE")
    .WithValue(":total", 100m)
    .ToListAsync();
```

**Advantages:**
- ✓ Maximum control
- ✓ Explicit parameter management
- ✓ Good for dynamic queries

**When to Use Each Approach:**
- **Lambda expressions:** New code, type safety important, known properties
- **Format strings:** Balance of conciseness and flexibility
- **Manual parameters:** Dynamic queries, complex scenarios, existing code

See [Manual Patterns](../advanced-topics/ManualPatterns.md) for more details on the manual approach.

## Basic Query Operations

### Query by Partition Key

The simplest query retrieves all items with a specific partition key:

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}

var usersTable = new UsersTable(client, "users");

// 1. PREFERRED: Lambda expression - type-safe with IntelliSense
var byLambda = await usersTable
    .Query(x => x.UserId == "user123")
    .ToListAsync();

// 2. ALTERNATIVE: Format string - concise with placeholders
var byFormat = await usersTable
    .Query("pk = {0}", "user123")
    .ToListAsync();

// 3. EXPLICIT CONTROL: Manual - for complex scenarios
var byManual = await usersTable
    .Query("#pk = :pk")
    .WithAttribute("#pk", "pk")
    .WithValue(":pk", "user123")
    .ToListAsync();

// Process results: ToListAsync returns fully mapped entities
foreach (var found in byLambda)
{
    Console.WriteLine($"User: {found.Name}");
}
```

### Query with Sort Key Condition

Use sort key conditions to filter items within a partition:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}

var ordersTable = new OrdersTable(client, "orders");

// 1. PREFERRED: Lambda expression - type-safe with IntelliSense
// C# has no < or > operators on strings, so use CompareTo for string ranges
var byLambda = await ordersTable
    .Query(x => x.CustomerId == "customer123" && x.OrderId.CompareTo("ORDER#2024-01-01") > 0)
    .ToListAsync();

// 2. ALTERNATIVE: Format string - concise with placeholders
var byFormat = await ordersTable
    .Query("pk = {0} AND sk > {1}", "customer123", "ORDER#2024-01-01")
    .ToListAsync();

// 3. EXPLICIT CONTROL: Manual - for complex scenarios
var byManual = await ordersTable
    .Query("#pk = :pk AND #sk > :sk")
    .WithAttribute("#pk", "pk")
    .WithAttribute("#sk", "sk")
    .WithValue(":pk", "customer123")
    .WithValue(":sk", "ORDER#2024-01-01")
    .ToListAsync();
```

## Key Condition Expressions

Key condition expressions define which items to retrieve based on partition and sort keys. The examples in the rest of this guide use the multi-entity `table` with its `Orders` accessor. `Order` has the partition key prefix `CUSTOMER` and the sort key prefix `ORDER`, so `Order.Keys.Pk("customer123")` returns `CUSTOMER#customer123` and `Order.Keys.Sk("2024-01-01")` returns `ORDER#2024-01-01`.

### Partition Key (Required)

Every query must specify an equality condition on the partition key:

```csharp
// ✅ Valid - partition key equality
var valid = await table.Orders
    .Query(x => x.CustomerId == "customer123")
    .ToListAsync();

var validFormat = await table.Orders
    .Query("pk = {0}", Order.Keys.Pk("customer123"))
    .ToListAsync();

// ❌ Invalid - partition key must use equality. DynamoDB rejects this request with a ValidationException.
var invalid = await table.Orders
    .Query("pk > {0}", Order.Keys.Pk("customer123"))
    .ToListAsync();
```

### Sort Key Operators

Sort keys support various comparison operators:

#### Equality

```csharp
// Exact match on sort key
var byLambda = await table.Orders
    .Query(x => x.CustomerId == "customer123" && x.OrderId == "ORDER#001")
    .ToListAsync();

var byFormat = await table.Orders
    .Query("pk = {0} AND sk = {1}", Order.Keys.Pk("customer123"), Order.Keys.Sk("001"))
    .ToListAsync();
```

#### Comparison Operators

```csharp
// Greater than
var after = await table.Orders
    .Query("pk = {0} AND sk > {1}", Order.Keys.Pk("customer123"), Order.Keys.Sk("2024-01-01"))
    .ToListAsync();

// Less than
var before = await table.Orders
    .Query("pk = {0} AND sk < {1}", Order.Keys.Pk("customer123"), Order.Keys.Sk("2024-12-31"))
    .ToListAsync();

// Greater than or equal
var onOrAfter = await table.Orders
    .Query("pk = {0} AND sk >= {1}", Order.Keys.Pk("customer123"), Order.Keys.Sk("2024-01-01"))
    .ToListAsync();

// Less than or equal
var onOrBefore = await table.Orders
    .Query("pk = {0} AND sk <= {1}", Order.Keys.Pk("customer123"), Order.Keys.Sk("2024-12-31"))
    .ToListAsync();

// Lambda: use CompareTo for string comparisons
var afterLambda = await table.Orders
    .Query(x => x.CustomerId == "customer123" && x.OrderId.CompareTo("ORDER#2024-01-01") > 0)
    .ToListAsync();
```

#### Between

```csharp
// Query orders within a date range - lambda
var inRange = await table.Orders
    .Query(x => x.CustomerId == "customer123" && x.OrderId.Between("ORDER#2024-01-01", "ORDER#2024-12-31"))
    .ToListAsync();

// Query orders within a date range - format string
var inRangeFormat = await table.Orders
    .Query("pk = {0} AND sk BETWEEN {1} AND {2}",
           Order.Keys.Pk("customer123"),
           Order.Keys.Sk("2024-01-01"),
           Order.Keys.Sk("2024-12-31"))
    .ToListAsync();
```

#### Begins With

```csharp
// Expression-based (type-safe)
var byLambda = await table.Orders
    .Query(x => x.CustomerId == customerId && x.OrderId.StartsWith("ORDER#"))
    .ToListAsync();

// Format string approach
var byFormat = await table.Orders
    .Query("pk = {0} AND begins_with(sk, {1})", Order.Keys.Pk("customer123"), "ORDER#")
    .ToListAsync();

// Query orders from a specific month (expression-based)
var marchLambda = await table.Orders
    .Query(x => x.CustomerId == customerId && x.OrderId.StartsWith("ORDER#2024-03"))
    .ToListAsync();

// Query orders from a specific month (format string)
var marchFormat = await table.Orders
    .Query("pk = {0} AND begins_with(sk, {1})", Order.Keys.Pk("customer123"), "ORDER#2024-03")
    .ToListAsync();
```

**Use Case:** `begins_with` is perfect for hierarchical data or time-based queries with formatted sort keys.

## Filter Expressions

Filter expressions apply additional filtering after items are retrieved by the key condition. They reduce data transfer but don't reduce consumed capacity.

### Basic Filters

```csharp
// 1. PREFERRED: Lambda expression - type-safe with IntelliSense
var byLambda = await table.Orders
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.Status == "pending")
    .ToListAsync();

// 2. ALTERNATIVE: Format string - concise with placeholders
var byFormat = await table.Orders
    .Query("pk = {0}", Order.Keys.Pk("customer123"))
    .WithFilter("#status = {0}", "pending")
    .WithAttribute("#status", "status")
    .ToListAsync();

// 3. EXPLICIT CONTROL: Manual - for complex scenarios
var byManual = await table.Orders
    .Query("#pk = :pk")
    .WithAttribute("#pk", "pk")
    .WithValue(":pk", Order.Keys.Pk("customer123"))
    .WithFilter("#status = :status")
    .WithAttribute("#status", "status")
    .WithValue(":status", "pending")
    .ToListAsync();
```

### Multiple Filter Conditions

**AND Conditions (all three styles):**

```csharp
// 1. PREFERRED: Lambda expression - type-safe with IntelliSense
var byLambda = await table.Orders
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.Status == "pending" && x.TotalAmount > 100.00m)
    .ToListAsync();

// 2. ALTERNATIVE: Format string - concise with placeholders
var byFormat = await table.Orders
    .Query("pk = {0}", Order.Keys.Pk("customer123"))
    .WithFilter("#status = {0} AND totalAmount > {1}", "pending", 100.00m)
    .WithAttribute("#status", "status")
    .ToListAsync();

// 3. EXPLICIT CONTROL: Manual - for complex scenarios
var byManual = await table.Orders
    .Query("#pk = :pk")
    .WithAttribute("#pk", "pk")
    .WithValue(":pk", Order.Keys.Pk("customer123"))
    .WithFilter("#status = :status AND #total > :total")
    .WithAttribute("#status", "status")
    .WithAttribute("#total", "totalAmount")
    .WithValue(":status", "pending")
    .WithValue(":total", 100.00m)
    .ToListAsync();
```

**OR Conditions (all three styles):**

```csharp
// 1. PREFERRED: Lambda expression - type-safe with IntelliSense
var byLambda = await table.Orders
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.Status == "pending" || x.Status == "processing")
    .ToListAsync();

// 2. ALTERNATIVE: Format string - concise with placeholders
var byFormat = await table.Orders
    .Query("pk = {0}", Order.Keys.Pk("customer123"))
    .WithFilter("#status = {0} OR #status = {1}", "pending", "processing")
    .WithAttribute("#status", "status")
    .ToListAsync();

// 3. EXPLICIT CONTROL: Manual - for complex scenarios
var byManual = await table.Orders
    .Query("#pk = :pk")
    .WithAttribute("#pk", "pk")
    .WithValue(":pk", Order.Keys.Pk("customer123"))
    .WithFilter("#status = :status1 OR #status = :status2")
    .WithAttribute("#status", "status")
    .WithValue(":status1", "pending")
    .WithValue(":status2", "processing")
    .ToListAsync();
```

### Filter Functions

DynamoDB provides several functions for filter expressions. The lambda forms `AttributeExists()`, `AttributeNotExists()`, `Size()` and `Between()` are extension methods in `Oproto.FluentDynamoDb.Expressions`.

#### attribute_exists / attribute_not_exists

```csharp
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Expression-based: Only return items with a discount attribute
var discounted = await table.Orders
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.Discount.AttributeExists())
    .ToListAsync();

// Format string: Only return items with a discount attribute
var discountedFormat = await table.Orders
    .Query("pk = {0}", Order.Keys.Pk("customer123"))
    .WithFilter("attribute_exists(discount)")
    .ToListAsync();

// Expression-based: Only return items without a cancellation reason
var active = await table.Orders
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.CancellationReason.AttributeNotExists())
    .ToListAsync();

// Format string: Only return items without a cancellation reason
var activeFormat = await table.Orders
    .Query("pk = {0}", Order.Keys.Pk("customer123"))
    .WithFilter("attribute_not_exists(cancellationReason)")
    .ToListAsync();
```

#### attribute_type

```csharp
// Filter by attribute type: "M" = map, "L" = list, "N" = number
var lists = await table.Orders
    .Query("pk = {0}", Order.Keys.Pk("customer123"))
    .WithFilter("attribute_type(tags, {0})", "L")
    .ToListAsync();

var numbers = await table.Orders
    .Query("pk = {0}", Order.Keys.Pk("customer123"))
    .WithFilter("attribute_type(totalAmount, {0})", "N")
    .ToListAsync();
```

#### begins_with

```csharp
// Filter items where the category starts with a specific prefix
var books = await table.Orders
    .Query("pk = {0}", Order.Keys.Pk("customer123"))
    .WithFilter("begins_with(category, {0})", "books/")
    .ToListAsync();
```

#### contains

```csharp
// Expression-based: Filter items where tags contain a specific value
var priority = await table.Orders
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.Tags.Contains("priority"))
    .ToListAsync();

// Format string: Filter items where tags contain a specific value
var priorityFormat = await table.Orders
    .Query("pk = {0}", Order.Keys.Pk("customer123"))
    .WithFilter("contains(tags, {0})", "priority")
    .ToListAsync();

// Expression-based: Filter items where the category contains text
var premium = await table.Orders
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.Category.Contains("premium"))
    .ToListAsync();

// Format string: Filter items where the category contains text
var premiumFormat = await table.Orders
    .Query("pk = {0}", Order.Keys.Pk("customer123"))
    .WithFilter("contains(category, {0})", "premium")
    .ToListAsync();
```

#### size

```csharp
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Expression-based: Filter items where a list has a specific size
var manyTags = await table.Orders
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.Tags.Size() > 5)
    .ToListAsync();

// Format string: Filter items where a list has a specific size
var manyTagsFormat = await table.Orders
    .Query("pk = {0}", Order.Keys.Pk("customer123"))
    .WithFilter("size(tags) > {0}", 5)
    .ToListAsync();

// Expression-based: Filter items where string length is within range
var shortCategory = await table.Orders
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.Category.Size().Between(3, 50))
    .ToListAsync();

// Format string: Filter items where string length is within range
var shortCategoryFormat = await table.Orders
    .Query("pk = {0}", Order.Keys.Pk("customer123"))
    .WithFilter("size(category) BETWEEN {0} AND {1}", 3, 50)
    .ToListAsync();
```

### Filter Expression Best Practices

```csharp
// ✅ Good - use key condition for primary filtering (expression-based)
var goodLambda = await table.Orders
    .Query(x => x.CustomerId == customerId && x.OrderId.CompareTo("ORDER#2024-01-01") > 0)
    .WithFilter(x => x.Status == "pending")
    .ToListAsync();

// ✅ Good - use key condition for primary filtering (format string)
var goodFormat = await table.Orders
    .Query("pk = {0} AND sk > {1}", Order.Keys.Pk("customer123"), Order.Keys.Sk("2024-01-01"))
    .WithFilter("#status = {0}", "pending")
    .WithAttribute("#status", "status")
    .ToListAsync();

// ❌ Avoid - using filter for what should be a key condition
var avoid = await table.Orders
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.OrderId.CompareTo("ORDER#2024-01-01") > 0)  // Should be in key condition
    .ToListAsync();
```

**Important:** Filter expressions are applied after items are read, so you still consume read capacity for filtered-out items. Design your key schema to minimize filtering.

## Pagination

DynamoDB limits query responses to 1MB of data. Use pagination to retrieve all results.

### Basic Pagination

```csharp
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

var allOrders = new List<Order>();
Dictionary<string, AttributeValue>? lastKey = null;

do
{
    var query = table.Orders
        .Query(x => x.CustomerId == "customer123");
    
    // Add pagination token if we have one
    if (lastKey != null)
    {
        query = query.StartAt(lastKey);
    }
    
    var orders = await query.ToListAsync();
    
    // Process this page of results
    allOrders.AddRange(orders);
    
    // Get the key for the next page via builder.Response
    lastKey = query.Response?.LastEvaluatedKey;
    
} while (lastKey != null && lastKey.Count > 0);

Console.WriteLine($"Retrieved {allOrders.Count} total orders");
```

### Pagination with Limit

Control how many items are evaluated per request:

```csharp
var query = table.Orders
    .Query(x => x.CustomerId == "customer123")
    .Take(25);  // Evaluate up to 25 items per request

var orders = await query.ToListAsync();

// Check if there are more results via builder.Response
if (query.Response?.HasMorePages == true)
{
    Console.WriteLine("More results available");
}
```

**Note:** `Take(n)` limits items *evaluated*, not items *returned*. If you have a filter expression, you may get fewer than n items back.

### Page-Based Pagination Pattern

`Paginate` applies the page size and decodes a pagination token for you, and `GetEncodedPaginationToken()` produces the token for the next page. The token is a base64 string that is safe to hand to a client.

```csharp
using Oproto.FluentDynamoDb.Pagination;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

public async Task<(List<Order> Orders, string? NextPageToken)> GetOrdersPage(
    string customerId,
    string? pageToken = null,
    int pageSize = 25)
{
    // An empty token starts at the first page
    var query = table.Orders
        .Query(x => x.CustomerId == customerId)
        .Paginate(new PaginationRequest(pageSize, pageToken ?? string.Empty));
    
    var orders = await query.ToListAsync();
    
    // The token is empty when there are no more pages
    var token = query.Response?.GetEncodedPaginationToken();
    var nextToken = string.IsNullOrEmpty(token) ? null : token;
    
    return (orders, nextToken);
}
```

## Query Ordering

Control the sort order of query results using the sort key.

### Ascending Order (Default)

```csharp
// Returns items in ascending order by sort key
var orders = await table.Orders
    .Query(x => x.CustomerId == "customer123")
    .OrderAscending()  // Optional - this is the default
    .ToListAsync();
```

### Descending Order

```csharp
// Returns items in descending order by sort key
// Useful for getting most recent items first
var orders = await table.Orders
    .Query(x => x.CustomerId == "customer123")
    .OrderDescending()  // Same as ScanIndexForward(false)
    .ToListAsync();
```

**Use Case:** When your sort key represents timestamps, use `OrderDescending()` to get the most recent items first.

### Limit with Ordering

```csharp
// Get the 10 most recent orders
var recent = await table.Orders
    .Query(x => x.CustomerId == "customer123")
    .OrderDescending()
    .Take(10)
    .ToListAsync();
```

## Projection Expressions

Retrieve only specific attributes to reduce data transfer and improve performance. A [projection model](ProjectionModels.md) does this with a typed result. `WithProjection` does it with a string of DynamoDB attribute names (the names in `[DynamoDbAttribute]`), not C# property names.

### Projection Models

A projection model is a `partial class` with `[DynamoDbProjection(typeof(Source))]` that lists the properties you need. Use it as the result type of the query. The result type decides which attributes are requested:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("totalAmount")]
    public decimal TotalAmount { get; set; }

    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;
}

[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public string CustomerId { get; set; } = string.Empty;
    public string OrderId { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
}

var ordersTable = new OrdersTable(client, "orders");

// PREFERRED: Lambda expression, the filter is optional
var byLambda = await ordersTable
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.Status == "ACTIVE")
    .ToListAsync<Order, OrderSummary>();

// ALTERNATIVE: Format string
var byFormat = await ordersTable
    .Query("pk = {0}", customerId)
    .ToListAsync<Order, OrderSummary>();

// EXPLICIT CONTROL: Manual
var byManual = await ordersTable
    .Query("#pk = :pk")
    .WithAttribute("#pk", "pk")
    .WithValue(":pk", customerId)
    .ToListAsync<Order, OrderSummary>();
```

- **Request**: the query asks for the attribute names of `OrderSummary` only (`pk`, `sk`, `totalAmount`). Each name is sent as an alias (`#proj0`, `#proj1`, ...), so a name that is a DynamoDB reserved word works.
- **Result**: each item is mapped to `OrderSummary`. The properties of `Order` that the projection leaves out do not exist on the result.
- **`WithProjection` wins**: a string given to `WithProjection` is sent as written and replaces the attribute names of the projection model. The projection model still has to find the attributes it maps in the response, so the string must list them.
- **Encrypted and blob properties**: a projection can include them. See [Encrypted Properties in Projections](encryption-guide.md#encrypted-properties-in-projections) and [Named Blob Providers](NamedBlobProviders.md#projections).

See [Projection Models](ProjectionModels.md) for the mapping rules, index queries and discriminated projections.

### Basic Projection

```csharp
// Get only specific fields
var orders = await table.Orders
    .Query(x => x.CustomerId == "customer123")
    .WithProjection("pk, sk, totalAmount")
    .ToListAsync();

// Note: Other properties will have default values
foreach (var order in orders)
{
    Console.WriteLine($"Order {order.OrderId}: ${order.TotalAmount}");
    // order.Category and other properties that were not projected keep their default values
}
```

`WithProjection` on an entity query sends the string as written, with no aliasing. Include the key attributes (and the discriminator attribute, if the entity has one) in the string. The query recognizes an entity by its key attributes, and an item that lacks them is dropped without an error, so the list can come back empty.

### Projection with Nested Attributes

```csharp
// Project nested attributes with a dotted path
var customers = await table.Customers
    .Query(x => x.CustomerId == "customer123")
    .WithProjection("pk, address.city, address.street")
    .ToListAsync();
```

### Projection Benefits

- **Reduced Network Transfer:** Only requested attributes are sent
- **Lower Costs:** Smaller response size means less data transfer
- **Improved Performance:** Faster response times for large items

**Trade-off:** You still consume the same read capacity (based on item size), but you save on network transfer.

## Global Secondary Index Queries

Query alternative access patterns using Global Secondary Indexes (GSIs).

### Query GSI by Partition Key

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
}

var ordersTable = new OrdersTable(client, "orders");

// Query all pending orders (lambda)
var pending = await ordersTable.StatusIndex
    .Query<Order>(x => x.Status == "pending")
    .ToListAsync();

// Format string
var samePending = await ordersTable.StatusIndex
    .Query<Order>("status = {0}", "pending")
    .ToListAsync();
```

### Query GSI with Sort Key Condition

A GSI with a sort key supports the same sort key operators as the base table. `Product` has the index `gsi1` with partition key `CategoryId` and sort key `CategorySort`, which the generated table exposes as `table.Gsi1`:

```csharp
// 1. PREFERRED: Lambda expression - type-safe with IntelliSense
var byLambda = await table.Gsi1
    .Query<Product>(x => x.CategoryId == "electronics" && x.CategorySort.StartsWith("PRICE#"))
    .ToListAsync();

// 2. ALTERNATIVE: Format string - concise with placeholders
var byFormat = await table.Gsi1
    .Query<Product>("gsi1pk = {0} AND begins_with(gsi1sk, {1})", "electronics", "PRICE#")
    .ToListAsync();

// 3. EXPLICIT CONTROL: Manual - for complex scenarios
var byManual = await table.Gsi1
    .Query<Product>("#pk = :pk AND begins_with(#sk, :prefix)")
    .WithAttribute("#pk", "gsi1pk")
    .WithAttribute("#sk", "gsi1sk")
    .WithValue(":pk", "electronics")
    .WithValue(":prefix", "PRICE#")
    .ToListAsync();
```

### GSI Query Limitations

```csharp
// ❌ Cannot use consistent reads on a GSI. DynamoDB rejects this request with a ValidationException.
var rejected = await table.StatusIndex
    .Query<Order>(x => x.Status == "pending")
    .UsingConsistentRead()
    .ToListAsync();

// ✅ GSI queries are always eventually consistent
var pending = await table.StatusIndex
    .Query<Order>(x => x.Status == "pending")
    .ToListAsync();
```

**Important:** GSIs only support eventually consistent reads. Strongly consistent reads will throw a `ValidationException`.

### GSI Projection Considerations

If your GSI uses a projection (not ALL), only projected attributes are available:

```csharp
// If the GSI projects only: status, createdAt, pk, sk, totalAmount
var orders = await table.StatusIndex
    .Query<Order>(x => x.Status == "pending")
    .ToListAsync();

foreach (var order in orders)
{
    // order.Status, order.CreatedAt, order.CustomerId, order.OrderId, order.TotalAmount are available
    // Attributes that are not projected into the index will be default/empty
    Console.WriteLine($"{order.OrderId}: {order.Status} {order.TotalAmount}");
}
```

An attribute that the index does not project cannot be requested. A projection model that names one makes DynamoDB reject the query. Query with a projection model whose properties the index projects, or see [Global Secondary Indexes](../advanced-topics/GlobalSecondaryIndexes.md) for the typed index classes and the keys-only record.

See [Global Secondary Indexes](../advanced-topics/GlobalSecondaryIndexes.md) for advanced GSI patterns.

### Querying a GSI on a Blind Index

A `[BlindIndex]` property that is the partition key of a GSI is searched by equality on the encrypted source, with the plain value on the right. The library hashes the value, sends one query to the index and returns only the items whose decrypted source equals the value:

```csharp fixture=searchable-encryption
var found = await employees.SsnIndex.Query<Employee>(x => x.Ssn == "123-45-6789").ToListAsync();
```

The index must project the source property. See [Searchable Encryption](searchable-encryption.md) for the declaration, the filter form for an index without a GSI, short pages and the rejected terminals.

## Scan Operations

**⚠️ Warning:** Scan operations are expensive and should be used sparingly.

### When to Use Scan

Use Scan only for:
- Data migration or ETL processes
- Analytics on small tables (< 1000 items)
- Admin operations that truly need all items
- One-time data cleanup tasks

### Basic Scan

Scan is only generated for entities marked with `[Scannable]`:

```csharp
[DynamoDbTable("logs")]
[Scannable]
public partial class LogEntry
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string LogId { get; set; } = string.Empty;

    [DynamoDbAttribute("level")]
    public string Level { get; set; } = string.Empty;

    [DynamoDbAttribute("message")]
    public string Message { get; set; } = string.Empty;
}

var logsTable = new LogsTable(client, "logs");

var logs = await logsTable.Scan().ToListAsync();

foreach (var entry in logs)
{
    Console.WriteLine($"Log: {entry.Message}");
}
```

The examples below use the multi-entity `table`, where `LogEntry` is `[Scannable]` and exposed as `table.Logs`.

### Scan with Filter

```csharp
// Filter reduces data transfer but NOT consumed capacity
// Lambda (preferred)
var errors = await table.Logs
    .Scan()
    .WithFilter(x => x.Level == "ERROR")
    .ToListAsync();

// Format string
var errorsFormat = await table.Logs
    .Scan("#level = {0}", "ERROR")
    .WithAttribute("#level", "level")
    .ToListAsync();
```

**Important:** Filters don't reduce the cost of a scan. You still pay for reading every item in the table.

### Scan with Pagination

```csharp
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

var allLogs = new List<LogEntry>();
Dictionary<string, AttributeValue>? lastKey = null;

do
{
    var scan = table.Logs.Scan().Take(100);
    
    if (lastKey != null)
    {
        scan = scan.StartAt(lastKey);
    }
    
    var logs = await scan.ToListAsync();
    allLogs.AddRange(logs);
    
    // Access pagination key via builder.Response
    lastKey = scan.Response?.LastEvaluatedKey;
    
} while (lastKey != null && lastKey.Count > 0);
```

### Parallel Scan

Improve scan throughput on large tables by scanning in parallel:

```csharp
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

public async Task<List<LogEntry>> ParallelScanAsync(int segments = 4)
{
    var tasks = new List<Task<List<LogEntry>>>();
    
    // Create a scan task for each segment
    for (int i = 0; i < segments; i++)
    {
        int segment = i;  // Capture for closure
        tasks.Add(ScanSegmentAsync(segment, segments));
    }
    
    // Wait for all segments to complete
    var results = await Task.WhenAll(tasks);
    
    // Combine results
    return results.SelectMany(r => r).ToList();
}

private async Task<List<LogEntry>> ScanSegmentAsync(int segment, int totalSegments)
{
    var logs = new List<LogEntry>();
    Dictionary<string, AttributeValue>? lastKey = null;
    
    do
    {
        var scan = table.Logs
            .Scan()
            .WithSegment(segment, totalSegments)
            .Take(100);
        
        if (lastKey != null)
        {
            scan = scan.StartAt(lastKey);
        }
        
        var pageLogs = await scan.ToListAsync();
        logs.AddRange(pageLogs);
        
        // Access pagination key via builder.Response
        lastKey = scan.Response?.LastEvaluatedKey;
        
    } while (lastKey != null && lastKey.Count > 0);
    
    return logs;
}
```

**Parallel Scan Benefits:**
- Faster completion time for large tables
- Better throughput utilization
- Each segment can run independently

**Parallel Scan Considerations:**
- Consumes more read capacity simultaneously
- May trigger throttling if not careful
- Results are not ordered

### Scan Cost Example

```csharp
// Monitor consumed capacity
var scan = table.Logs
    .Scan()
    .ReturnTotalConsumedCapacity();

var items = await scan.ToListAsync();

// Access response metadata via builder.Response
Console.WriteLine($"Items returned: {items.Count}");
Console.WriteLine($"Items scanned: {scan.Response?.ScannedCount}");
Console.WriteLine($"Capacity consumed: {scan.Response?.ConsumedCapacity?.CapacityUnits} RCUs");
```

**Example Output:**
```
Items returned: 50
Items scanned: 10000
Capacity consumed: 2500 RCUs
```

This shows why Scan is expensive: you pay for all 10,000 items scanned, even though only 50 matched your filter.

## Query Optimization Tips

### 1. Design Keys for Query Patterns

```csharp
// ✅ Good - can query by customer efficiently
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("CUSTOMER#{CustomerId}")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("ORDER#{OrderDate:yyyy-MM-dd}#{OrderId}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public string CustomerId { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public DateTime OrderDate { get; set; }

    [Extracted("Sk", 1)]
    public string OrderId { get; set; } = string.Empty;
}

// Can query: all orders for customer, orders in date range, etc.
```

### 2. Use Projection Expressions

```csharp
// ✅ Good - only retrieve needed attributes
var slim = await table.Orders
    .Query(x => x.CustomerId == customerId)
    .WithProjection("pk, sk, totalAmount")
    .ToListAsync();

// ❌ Avoid - retrieves all attributes without projection
var full = await table.Orders
    .Query(x => x.CustomerId == customerId)
    .ToListAsync();
```

A [projection model](#projection-models) as the result type does the same without a string of attribute names to maintain.

### 3. Prefer Key Conditions Over Filters

```csharp
// ✅ Good - uses sort key condition
var good = await table.Orders
    .Query("pk = {0} AND sk > {1}", Order.Keys.Pk("customer123"), Order.Keys.Sk("2024-01-01"))
    .ToListAsync();

// ❌ Avoid - uses filter (less efficient)
var avoid = await table.Orders
    .Query("pk = {0}", Order.Keys.Pk("customer123"))
    .WithFilter("createdAt > {0}", new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc))
    .ToListAsync();
```

### 4. Use GSIs for Alternative Access Patterns

```csharp
// ✅ Good - GSI designed for this query
var pending = await table.StatusIndex
    .Query<Order>(x => x.Status == "pending")
    .ToListAsync();

// ❌ Avoid - scanning entire table
var scanned = await table.Logs
    .Scan()
    .WithFilter(x => x.Level == "ERROR")
    .ToListAsync();
```

### 5. Implement Pagination

```csharp
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

// ✅ Good - handles large result sets
var query = table.Orders.Query(x => x.CustomerId == customerId);
Dictionary<string, AttributeValue>? lastKey = null;
do
{
    var page = lastKey == null ? query : query.StartAt(lastKey);
    var items = await page.ToListAsync();
    // Process page
    lastKey = page.Response?.LastEvaluatedKey;
} while (lastKey != null && lastKey.Count > 0);

// ❌ Avoid - may hit 1MB limit without pagination
var firstPageOnly = await table.Orders.Query(x => x.CustomerId == customerId).ToListAsync();
```

### 6. Use Consistent Reads Sparingly

```csharp
// ✅ Good - eventually consistent (default)
var eventual = await table.Orders
    .Query(x => x.CustomerId == customerId)
    .ToListAsync();

// ⚠️ Use only when necessary - 2x cost
var consistent = await table.Orders
    .Query(x => x.CustomerId == customerId)
    .UsingConsistentRead()
    .ToListAsync();
```

### 7. Monitor Consumed Capacity

```csharp
var query = table.Orders
    .Query("pk = {0}", Order.Keys.Pk("customer123"))
    .ReturnTotalConsumedCapacity();

var orders = await query.ToListAsync();

// Access consumed capacity via builder.Response
Console.WriteLine($"Consumed: {query.Response?.ConsumedCapacity?.CapacityUnits} RCUs");
```

## Complete Query Example

Here's a comprehensive example combining multiple techniques. The key condition is built from a format string and a parameter list, so the sort key range is only added when the caller supplies dates:

```csharp
using Oproto.FluentDynamoDb.Pagination;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

public async Task<(List<Order> Orders, string? NextPageToken)> GetCustomerOrders(
    string customerId,
    DateTime? startDate = null,
    DateTime? endDate = null,
    string? status = null,
    string? pageToken = null,
    int pageSize = 25)
{
    // Build key condition
    var keyCondition = "pk = {0}";
    var parameters = new List<object> { Order.Keys.Pk(customerId) };
    
    // Add date range to key condition if provided. Order ids start with an ISO date,
    // so a range on the sort key selects a date range.
    if (startDate.HasValue && endDate.HasValue)
    {
        keyCondition += " AND sk BETWEEN {1} AND {2}";
        parameters.Add(Order.Keys.Sk(startDate.Value.ToString("yyyy-MM-dd")));
        // "~" sorts after every character used in an order id, so the end date is inclusive
        parameters.Add(Order.Keys.Sk(endDate.Value.ToString("yyyy-MM-dd") + "~"));
    }
    else if (startDate.HasValue)
    {
        keyCondition += " AND sk >= {1}";
        parameters.Add(Order.Keys.Sk(startDate.Value.ToString("yyyy-MM-dd")));
    }
    
    // Build query
    var query = table.Orders
        .Query(keyCondition, parameters.ToArray())
        .OrderDescending()  // Most recent first
        .WithProjection("pk, sk, totalAmount, #status")
        .WithAttribute("#status", "status")
        .ReturnTotalConsumedCapacity()
        .Paginate(new PaginationRequest(pageSize, pageToken ?? string.Empty));
    
    // Add status filter if provided
    if (!string.IsNullOrEmpty(status))
    {
        query = query.WithFilter("#status = {0}", status);
    }
    
    // Execute query: results are mapped entities
    var orders = await query.ToListAsync();
    
    // Log capacity consumption
    Console.WriteLine($"Query consumed {query.Response?.ConsumedCapacity?.CapacityUnits} RCUs");
    
    // Encode next page token (empty when there are no more pages)
    var token = query.Response?.GetEncodedPaginationToken();
    var nextToken = string.IsNullOrEmpty(token) ? null : token;
    
    return (orders, nextToken);
}
```

## Manual Patterns

While **lambda expressions are preferred** and **format strings are a good alternative**, you can use manual parameter binding for complex or dynamic scenarios:

```csharp
// Manual parameter approach - use when you need explicit control
var orders = await table.Orders
    .Query("#pk = :pk AND #sk > :sk")
    .WithAttribute("#pk", "pk")
    .WithAttribute("#sk", "sk")
    .WithValue(":pk", Order.Keys.Pk("customer123"))
    .WithValue(":sk", Order.Keys.Sk("2024-01-01"))
    .WithFilter("#status = :status")
    .WithAttribute("#status", "status")
    .WithValue(":status", "pending")
    .ToListAsync();
```

> **Recommendation**: Use lambda expressions (preferred) or format strings (alternative) for most queries. Reserve manual patterns for dynamic queries, complex scenarios, or legacy code migration.

See [Manual Patterns](../advanced-topics/ManualPatterns.md) for more details on lower-level approaches.

## Next Steps

- **[LINQ Expressions](LinqExpressions.md)** - Type-safe lambda expressions
- **[Expression Formatting](ExpressionFormatting.md)** - Complete format specifier reference
- **[Batch Operations](BatchOperations.md)** - Batch get operations
- **[Projection Models](ProjectionModels.md)** - Typed results that request only the attributes you need
- **[Global Secondary Indexes](../advanced-topics/GlobalSecondaryIndexes.md)** - Advanced GSI patterns
- **[Performance Optimization](../advanced-topics/PerformanceOptimization.md)** - Query optimization strategies

---

[Previous: Basic Operations](BasicOperations.md) | [Next: Expression Formatting](ExpressionFormatting.md)

**See Also:**
- [Entity Definition](EntityDefinition.md)
- [Composite Entities](../advanced-topics/CompositeEntities.md)
- [Error Handling](../reference/ErrorHandling.md)
- [Troubleshooting](../reference/Troubleshooting.md)
