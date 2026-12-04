# LINQ Expression Support

## Overview

FluentDynamoDb provides LINQ-style expression support, allowing you to write type-safe queries using C# lambda expressions. This feature combines the power of compile-time type checking with the flexibility of DynamoDB's query language, eliminating common errors and improving developer productivity.

### Key Benefits

- **Type Safety**: Catch property name typos at compile time instead of runtime
- **IntelliSense Support**: Get autocomplete suggestions for properties and methods
- **Refactoring Safety**: Rename properties with confidence - expressions update automatically
- **Cleaner Code**: No manual parameter naming or attribute mapping required
- **Better Errors**: Clear, actionable error messages guide you to correct usage
- **AOT Compatible**: Works seamlessly in Native AOT environments

### Example Entities

The examples on this page use these three entities, which share one table. `table.Users`, `table.Orders` and `table.Products` are the generated entity accessors. Expressions are always written against the entity type of the accessor, so no type argument is needed on `Where()` or `WithFilter()`.

```csharp
using Oproto.FluentDynamoDb.Attributes;

public enum OrderPriority { Low, Normal, High }

[DynamoDbTable("app", IsDefault = true)]
[Scannable] // required for table.Users.Scan()
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("email")]
    [Sensitive]
    public string Email { get; set; } = string.Empty;

    [DynamoDbAttribute("ssn")]
    [Sensitive]
    public string SocialSecurityNumber { get; set; } = string.Empty;

    [DynamoDbAttribute("phoneNumber")]
    public string? PhoneNumber { get; set; }

    [DynamoDbAttribute("age")]
    public int Age { get; set; }

    [DynamoDbAttribute("score")]
    public int Score { get; set; }

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("type")]
    public string Type { get; set; } = string.Empty;

    [GsiPartitionKey("region-index")]
    [DynamoDbAttribute("region")]
    public string Region { get; set; } = string.Empty;

    [DynamoDbAttribute("active")]
    public bool Active { get; set; }

    [DynamoDbAttribute("premium")]
    public bool Premium { get; set; }

    [DynamoDbAttribute("deleted")]
    public bool Deleted { get; set; }

    [DynamoDbAttribute("emailVerified")]
    public bool EmailVerified { get; set; }

    [DynamoDbAttribute("deletedAt")]
    public DateTime? DeletedAt { get; set; }

    [DynamoDbAttribute("items")]
    public List<string> Items { get; set; } = new();
}

[DynamoDbTable("app")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    // ISO dates such as "2024-05-17" sort correctly as strings
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string OrderDate { get; set; } = string.Empty;

    [DynamoDbAttribute("orderId")]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("priority")]
    public OrderPriority Priority { get; set; }

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }

    [DynamoDbAttribute("items")]
    public List<string> Items { get; set; } = new();

    [DynamoDbAttribute("createdDate")]
    public DateTime CreatedDate { get; set; }

    [DynamoDbAttribute("archived")]
    public bool Archived { get; set; }
}

[DynamoDbTable("app")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CategoryId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string ProductId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
```

### Quick Example

```csharp fixture=linq-expressions
// Expression-based (type-safe, recommended)
await table.Users.Query()
    .Where(x => x.PartitionKey == userId && x.SortKey.StartsWith("ORDER#"))
    .WithFilter(x => x.Status == "ACTIVE" && x.Age >= 18)
    .ToListAsync();

// String-based equivalent (format strings)
await table.Users.Query()
    .Where("pk = {0} AND begins_with(sk, {1})", userId, "ORDER#")
    .WithFilter("#status = {0} AND #age >= {1}", "ACTIVE", 18)
    .WithAttribute("#status", "status")
    .WithAttribute("#age", "age")
    .ToListAsync();

// String-based equivalent (manual parameters)
await table.Users.Query()
    .Where("pk = :pk AND begins_with(sk, :prefix)")
    .WithValue(":pk", userId)
    .WithValue(":prefix", "ORDER#")
    .WithFilter("#status = :status AND #age >= :age")
    .WithAttribute("#status", "status")
    .WithAttribute("#age", "age")
    .WithValue(":status", "ACTIVE")
    .WithValue(":age", 18)
    .ToListAsync();
```

## Supported Operators

### Comparison Operators

All standard comparison operators are supported:

```csharp fixture=linq-expressions
// Equality
table.Users.Query().Where(x => x.PartitionKey == userId);
// Translates to: #attr0 = :p0

// Inequality
table.Users.Query(x => x.PartitionKey == userId).WithFilter(x => x.Status != "DELETED");
// Translates to: #attr0 <> :p0

// Less than
table.Users.Query(x => x.PartitionKey == userId).WithFilter(x => x.Age < 65);
// Translates to: #attr0 < :p0

// Greater than
table.Users.Query(x => x.PartitionKey == userId).WithFilter(x => x.Score > 100);
// Translates to: #attr0 > :p0

// Less than or equal
table.Users.Query(x => x.PartitionKey == userId).WithFilter(x => x.Age <= 18);
// Translates to: #attr0 <= :p0

// Greater than or equal
table.Users.Query(x => x.PartitionKey == userId).WithFilter(x => x.Score >= 50);
// Translates to: #attr0 >= :p0
```

### String Comparison Operators

C# doesn't support `<`, `>`, `<=`, `>=` operators on strings directly. Use `CompareTo()` for string range comparisons:

```csharp fixture=linq-expressions
// String greater than
table.Orders.Query().Where(x => x.CustomerId == customerId && x.OrderDate.CompareTo("2024-01-01") > 0);
// Translates to: #attr0 = :p0 AND #attr1 > :p1

// String greater than or equal
table.Orders.Query().Where(x => x.CustomerId == customerId && x.OrderDate.CompareTo("2024-01-01") >= 0);
// Translates to: #attr0 = :p0 AND #attr1 >= :p1

// String less than
table.Orders.Query().Where(x => x.CustomerId == customerId && x.OrderDate.CompareTo("2024-12-31") < 0);
// Translates to: #attr0 = :p0 AND #attr1 < :p1

// String less than or equal
table.Orders.Query().Where(x => x.CustomerId == customerId && x.OrderDate.CompareTo("2024-12-31") <= 0);
// Translates to: #attr0 = :p0 AND #attr1 <= :p1

// String range query (alternative to Between for strings)
table.Orders.Query().Where(x => 
    x.CustomerId == customerId && 
    x.OrderDate.CompareTo("2024-01-01") >= 0 && 
    x.OrderDate.CompareTo("2024-12-31") <= 0);
// Translates to: #attr0 = :p0 AND #attr1 >= :p1 AND #attr2 <= :p2
```

**CompareTo Pattern Reference:**

| Pattern | DynamoDB | Notes |
|---------|----------|-------|
| `.CompareTo(val) > 0` | `attr > val` | Greater than |
| `.CompareTo(val) >= 0` | `attr >= val` | Greater than or equal |
| `.CompareTo(val) < 0` | `attr < val` | Less than |
| `.CompareTo(val) <= 0` | `attr <= val` | Less than or equal |
| `.CompareTo(val) == 0` | `attr = val` | Equal (prefer `==` directly) |
| `.CompareTo(val) != 0` | `attr <> val` | Not equal (prefer `!=` directly) |

**Tip:** For inclusive string ranges, consider using the `Between()` extension method instead:
```csharp fixture=linq-expressions
// Equivalent to CompareTo >= and <= combined
table.Orders.Query().Where(x => x.CustomerId == customerId && x.OrderDate.Between("2024-01-01", "2024-12-31"));
```

### Logical Operators

Combine conditions with logical operators:

```csharp fixture=linq-expressions
// AND
table.Users.Query().Where(x => x.PartitionKey == userId && x.SortKey == "PROFILE");
// Translates to: (#attr0 = :p0) AND (#attr1 = :p1)

// OR
table.Users.Query(x => x.PartitionKey == userId).WithFilter(x => x.Type == "A" || x.Type == "B");
// Translates to: (#attr0 = :p0) OR (#attr0 = :p1)

// NOT
table.Users.Query(x => x.PartitionKey == userId).WithFilter(x => !x.Deleted);
// Translates to: NOT (#attr0)

// Complex combinations with parentheses
table.Users.Query(x => x.PartitionKey == userId).WithFilter(x => 
    (x.Active && x.Score > 50) || x.Premium);
// Translates to: ((#attr0) AND (#attr1 > :p0)) OR (#attr2)
```

## DynamoDB Functions

### StartsWith (begins_with)

Use `string.StartsWith()` for prefix matching on sort keys:

```csharp fixture=linq-expressions
table.Orders.Query()
    .Where(x => x.CustomerId == customerId && x.OrderId.StartsWith("ORDER#"))
    .ToListAsync();
// Translates to: #attr0 = :p0 AND begins_with(#attr1, :p1)
```

### Contains

Use `string.Contains()` for substring matching:

```csharp fixture=linq-expressions
table.Users.Query(x => x.PartitionKey == userId)
    .WithFilter(x => x.Email.Contains("@example.com"))
    .ToListAsync();
// Translates to: contains(#attr0, :p0)
```

### Between

Use the `Between()` extension method for range queries:

```csharp fixture=linq-expressions
table.Users.Query()
    .Where(x => x.PartitionKey == userId && x.SortKey.Between("2024-01", "2024-12"))
    .ToListAsync();
// Translates to: #attr0 = :p0 AND #attr1 BETWEEN :p1 AND :p2
```

### AttributeExists

Check if an attribute exists:

```csharp fixture=linq-expressions
table.Users.Query(x => x.PartitionKey == userId)
    .WithFilter(x => x.PhoneNumber.AttributeExists())
    .ToListAsync();
// Translates to: attribute_exists(#attr0)
```

### AttributeNotExists

Check if an attribute does not exist:

```csharp fixture=linq-expressions
table.Users.Scan()
    .WithFilter(x => x.DeletedAt.AttributeNotExists())
    .ToListAsync();
// Translates to: attribute_not_exists(#attr0)
```

### Size

Get the size of a collection attribute:

```csharp fixture=linq-expressions
table.Users.Query(x => x.PartitionKey == userId)
    .WithFilter(x => x.Items.Size() > 5)
    .ToListAsync();
// Translates to: size(#attr0) > :p0
```

## Value Capture

### Constants

Direct constant values are automatically captured:

```csharp fixture=linq-expressions
// String constant
table.Users.Query().Where(x => x.PartitionKey == "USER#123");

// Numeric constant
table.Users.Query(x => x.PartitionKey == userId).WithFilter(x => x.Age >= 18);

// Boolean constant
table.Users.Query(x => x.PartitionKey == userId).WithFilter(x => x.Active == true);

// Enum constant
table.Orders.Query(x => x.CustomerId == customerId).WithFilter(x => x.Priority == OrderPriority.High);
```

### Local Variables

Variables from the surrounding scope are captured:

```csharp fixture=linq-expressions
var userId = "USER#123";
var minAge = 18;
var status = "ACTIVE";

table.Users.Query()
    .Where(x => x.PartitionKey == userId)
    .WithFilter(x => x.Age >= minAge && x.Status == status)
    .ToListAsync();
```

### Closure Captures

Properties from captured objects are evaluated:

```csharp fixture=linq-expressions
// Objects loaded earlier, for example from authentication and configuration
var currentCustomer = new { Id = "CUSTOMER#123" };
var config = new { MinOrderAmount = 50m };

await table.Orders.Query()
    .Where(x => x.CustomerId == currentCustomer.Id)
    .WithFilter(x => x.Total > config.MinOrderAmount)
    .ToListAsync();
```

### Method Calls on Captured Values

You can call methods on captured values (but not on entity properties):

```csharp fixture=linq-expressions
// ✓ Valid: Method call on captured value
var userGuid = Guid.NewGuid();
table.Users.Query()
    .Where(x => x.PartitionKey == userGuid.ToString())
    .ToListAsync();

// ✓ Valid: Complex expression on captured value
var date = DateTime.Now;
table.Orders.Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.CreatedDate > date.AddDays(-30))
    .ToListAsync();

// ✗ Invalid: Method call on entity property
table.Users.Query(x => x.PartitionKey == userId)
    .WithFilter(x => x.Name.ToUpper() == "JOHN") // Error!
    .ToListAsync();
```

## Query vs Filter Expressions

Understanding the difference between `Where()` and `WithFilter()` is crucial for efficient queries.

### Where() - Key Condition Expression

Use `Where()` for partition key and sort key conditions. These are applied **before** reading items from DynamoDB:

```csharp fixture=linq-expressions
// Efficient: Only reads matching items
table.Users.Query()
    .Where(x => x.PartitionKey == userId && x.SortKey.StartsWith("ORDER#"))
    .ToListAsync();
```

**Restrictions:**
- Only partition key and sort key properties allowed
- Reduces consumed read capacity
- Most efficient way to query

### WithFilter() - Filter Expression

Use `WithFilter()` for non-key attributes. These are applied **after** reading items:

```csharp fixture=linq-expressions
// Less efficient: Reads all items for userId, then filters
table.Users.Query()
    .Where(x => x.PartitionKey == userId)
    .WithFilter(x => x.Status == "ACTIVE")
    .ToListAsync();
```

**Characteristics:**
- Any property allowed
- Applied after items are read
- Reduces data transfer but not read capacity
- Still more efficient than filtering in application code

### Common Mistake

```csharp fixture=linq-expressions
// ✗ Error: Non-key property in Where()
table.Users.Query()
    .Where(x => x.PartitionKey == userId && x.Status == "ACTIVE")
    .ToListAsync();
// Throws: InvalidKeyExpressionException
// "Property 'Status' is not a key attribute and cannot be used in Query().Where(). 
//  Use WithFilter() instead."

// ✓ Correct: Move non-key condition to WithFilter()
table.Users.Query()
    .Where(x => x.PartitionKey == userId)
    .WithFilter(x => x.Status == "ACTIVE")
    .ToListAsync();
```

## Three Approaches Comparison

FluentDynamoDb supports three approaches for writing queries. Choose based on your needs:

### 1. Expression-Based (Recommended)

**Best for:** Type-safe queries with known properties

```csharp fixture=linq-expressions
await table.Users.Query()
    .Where(x => x.PartitionKey == userId && x.SortKey.StartsWith("ORDER#"))
    .WithFilter(x => x.Status == "ACTIVE" && x.Age >= 18)
    .ToListAsync();
```

**Advantages:**
- ✓ Compile-time type checking
- ✓ IntelliSense support
- ✓ Refactoring safety
- ✓ Automatic parameter generation
- ✓ Clear error messages

**Disadvantages:**
- ✗ Not suitable for dynamic queries
- ✗ Limited to supported operators and functions

### 2. Format Strings

**Best for:** Simpler than manual parameters, more flexible than expressions

```csharp fixture=linq-expressions
await table.Users.Query()
    .Where("pk = {0} AND begins_with(sk, {1})", userId, "ORDER#")
    .WithFilter("#status = {0} AND #age >= {1}", "ACTIVE", 18)
    .WithAttribute("#status", "status")
    .WithAttribute("#age", "age")
    .ToListAsync();
```

**Advantages:**
- ✓ Simpler than manual parameters
- ✓ Supports all DynamoDB features
- ✓ Good for dynamic queries

**Disadvantages:**
- ✗ No compile-time type checking
- ✗ Manual attribute name mapping required

### 3. Manual Parameters

**Best for:** Maximum control and complex scenarios

```csharp fixture=linq-expressions
await table.Users.Query()
    .Where("pk = :pk AND begins_with(sk, :prefix)")
    .WithValue(":pk", userId)
    .WithValue(":prefix", "ORDER#")
    .WithFilter("#status = :status AND #age >= :age")
    .WithAttribute("#status", "status")
    .WithAttribute("#age", "age")
    .WithValue(":status", "ACTIVE")
    .WithValue(":age", 18)
    .ToListAsync();
```

**Advantages:**
- ✓ Maximum control
- ✓ Supports all DynamoDB features
- ✓ Explicit parameter management

**Disadvantages:**
- ✗ Most verbose
- ✗ Manual parameter naming
- ✗ No compile-time checking

## Migration Guide

### From Manual Parameters to Expressions

```csharp fixture=linq-expressions
// Before: Manual parameters (most verbose)
await table.Users.Query()
    .Where("pk = :pk AND begins_with(sk, :prefix)")
    .WithFilter("#status = :status AND #age >= :minAge")
    .WithAttribute("#status", "status")
    .WithAttribute("#age", "age")
    .WithValue(":pk", userId)
    .WithValue(":prefix", "ORDER#")
    .WithValue(":status", "ACTIVE")
    .WithValue(":minAge", 18)
    .ToListAsync();

// After: Expression-based (type-safe, concise)
await table.Users.Query()
    .Where(x => x.PartitionKey == userId && x.SortKey.StartsWith("ORDER#"))
    .WithFilter(x => x.Status == "ACTIVE" && x.Age >= 18)
    .ToListAsync();

// Benefits:
// - Less code
// - No manual parameter naming
// - No manual attribute mapping
// - Compile-time type checking
// - IntelliSense support
```

### Gradual Migration Strategy

You can mix approaches in the same query:

```csharp fixture=linq-expressions
// Step 1: Migrate Where() to expression-based
await table.Users.Query()
    .Where(x => x.PartitionKey == userId)
    .WithFilter("#status = {0}", "ACTIVE")
    .WithAttribute("#status", "status")
    .ToListAsync();

// Step 2: Migrate WithFilter() to expression-based
await table.Users.Query()
    .Where(x => x.PartitionKey == userId)
    .WithFilter(x => x.Status == "ACTIVE")
    .ToListAsync();
```

### When to Keep String-Based

Keep string-based expressions for:

1. **Dynamic queries built at runtime**
```csharp fixture=linq-expressions
var includeActive = true;
var conditions = new List<string>();
var values = new List<object>();

if (includeActive)
{
    conditions.Add($"#status = {{{values.Count}}}");
    values.Add("ACTIVE");
}

var query = table.Users.Query(x => x.PartitionKey == userId);
if (conditions.Count > 0)
{
    query = query
        .WithFilter(string.Join(" AND ", conditions), values.ToArray())
        .WithAttribute("#status", "status");
}

var users = await query.ToListAsync();
```

2. **Complex expressions not yet supported**
```csharp fixture=linq-expressions
await table.Users.Query(x => x.PartitionKey == userId)
    .WithFilter("attribute_type(#data, {0})", "S")
    .WithAttribute("#data", "data")
    .ToListAsync();
```

3. **Existing code that works well**
- No need to migrate if string-based code is working
- Focus migration efforts on new code

## Conditional Expressions

Conditional expressions (ternary operators) allow you to dynamically include or exclude filter conditions based on runtime flags. This is useful when building queries with optional filters.

### Basic Conditional Filter

Use a ternary expression to conditionally apply a filter:

```csharp fixture=linq-expressions
var includeStatusFilter = true;
var status = "ACTIVE";

// When includeStatusFilter is true, applies the status filter
// When false, the filter is omitted entirely
await table.Users.Query()
    .Where(x => x.PartitionKey == userId)
    .WithFilter(x => includeStatusFilter ? x.Status == status : true)
    .ToListAsync();
```

**How It Works:**
- The condition (`includeStatusFilter`) is evaluated at translation time
- When `true`: The true branch (`x.Status == status`) is included in the filter
- When `false` with `true` as the false branch: The filter is omitted entirely

### Partial Filter Inclusion

Combine conditional expressions with other conditions:

```csharp fixture=linq-expressions
var filterByAge = false;
var minAge = 18;

await table.Users.Query()
    .Where(x => x.PartitionKey == tenantId)
    .WithFilter(x => 
        x.Active && 
        (filterByAge ? x.Age >= minAge : true))
    .ToListAsync();

// When filterByAge is false:
// Filter: #active
// (The age condition is omitted)

// When filterByAge is true:
// Filter: #active AND #age >= :p0
```

### Multiple Conditional Filters

Chain multiple conditional filters:

```csharp fixture=linq-expressions
var filterByStatus = true;
var filterByRegion = false;
var status = "ACTIVE";
var region = "US-WEST";

await table.Users.Query()
    .Where(x => x.PartitionKey == tenantId)
    .WithFilter(x => 
        (filterByStatus ? x.Status == status : true) &&
        (filterByRegion ? x.Region == region : true))
    .ToListAsync();

// Only the status filter is applied (filterByRegion is false)
// Filter: #status = :p0
```

### Important Rules for Conditional Expressions

1. **Condition must not reference entity properties**
   ```csharp fixture=linq-expressions
   using System.Linq.Expressions;

   // ✗ Invalid: Condition references entity property (fails when the expression is translated)
   Expression<Func<User, bool>> invalid = x => x.Premium ? x.Status == "ACTIVE" : true;

   // ✓ Valid: Condition uses captured variable
   var isPremium = true;
   Expression<Func<User, bool>> valid = x => isPremium ? x.Status == "ACTIVE" : true;
   ```

2. **Use `true` as the false branch to omit the filter**
   ```csharp fixture=linq-expressions
   using System.Linq.Expressions;

   // ✓ Correct: Filter omitted when flag is false
   var flag = false;
   var region = "US-WEST";
   Expression<Func<User, bool>> filter = x => flag ? x.Region == region : true;
   ```

3. **Constant `false` throws an exception**
   ```csharp fixture=linq-expressions
   using System.Linq.Expressions;

   // ✗ Throws UnsupportedExpressionException
   var region = "US-WEST";
   Expression<Func<User, bool>> filter = x => false ? x.Region == region : false;
   // Error: "Filter expression evaluates to constant false, 
   //         which would return no results."
   ```

## Conditional Filter Patterns (OR/AND with Local Conditions)

In addition to ternary expressions, you can use natural `||` and `&&` operators with local boolean conditions to conditionally include or skip filter clauses. This provides a more intuitive syntax for optional filters.

### Pattern Overview

| Pattern | Local Value | Behavior |
|---------|-------------|----------|
| `localCondition \|\| x.Prop == val` | `true` | Skip filter (return all) |
| `localCondition \|\| x.Prop == val` | `false` | Apply filter |
| `localCondition && x.Prop == val` | `true` | Apply filter |
| `localCondition && x.Prop == val` | `false` | Skip filter (return all) |

### OR Pattern - Skip Filter When Condition is True

Use `||` when you want to skip a filter when a local condition is true:

```csharp fixture=linq-expressions
var status = "ACTIVE";

// When status is null/empty, skip the filter entirely
// When status has a value, apply the filter
await table.Orders.Query()
    .Where(x => x.CustomerId == customerId)
    .WithFilter(x => string.IsNullOrWhiteSpace(status) || x.Status == status)
    .ToListAsync();

// If status is empty: No filter applied (returns all orders for customer)
// If status is "ACTIVE": Filter: #status = :p0
```

### AND Pattern - Include Filter When Condition is True

Use `&&` when you want to include a filter only when a local condition is true:

```csharp fixture=linq-expressions
var enableDateFilter = true;
var minDate = DateTime.UtcNow.AddDays(-30);

// Only apply date filter when enableDateFilter is true
await table.Orders.Query()
    .Where(x => x.CustomerId == customerId)
    .WithFilter(x => enableDateFilter && x.CreatedDate > minDate)
    .ToListAsync();

// If enableDateFilter is false: No filter applied
// If enableDateFilter is true: Filter: #createdDate > :p0
```

### Multiple Optional Filters

Combine multiple conditional filters in a single expression:

```csharp fixture=linq-expressions
var skipStatusFilter = false;
var skipDateFilter = true;
var status = "SHIPPED";
var minDate = DateTime.UtcNow.AddDays(-7);

await table.Orders.Query()
    .Where(x => x.CustomerId == customerId)
    .WithFilter(x => 
        (skipStatusFilter || x.Status == status) && 
        (skipDateFilter || x.CreatedDate > minDate))
    .ToListAsync();

// skipStatusFilter=false, skipDateFilter=true:
// Filter: #status = :p0
// (Only status filter applied, date filter skipped)
```

### When Every Clause Is Skipped

If every clause of the expression is skipped, the expression is empty and the library leaves it out of the request. The query or scan runs without a filter and returns every item that matches the key condition. A write condition is left out the same way. DynamoDB is never sent an empty `FilterExpression` or `ConditionExpression`, so no `Invalid FilterExpression: The expression can not be empty` error occurs. This lets you pass optional search parameters straight into `WithFilter()` without checking them first:

```csharp fixture=linq-expressions
string? status = null;
var filterByDate = false;
var minDate = DateTime.UtcNow.AddDays(-30);

// Both clauses are skipped, so the query has no filter and returns all orders of the customer
var orders = await table.Orders.Query()
    .Where(x => x.CustomerId == customerId)
    .WithFilter(x =>
        (string.IsNullOrWhiteSpace(status) || x.Status == status) &&
        (!filterByDate || x.CreatedDate > minDate))
    .ToListAsync();
```

If your code needs to know that no filter was applied (for example to reject a search with no criteria), check the local conditions before you run the query. The empty-filter error no longer signals that case.

### Negated Conditions

Use negation for more readable expressions:

```csharp fixture=linq-expressions
var excludeArchived = true;

await table.Orders.Query()
    .Where(x => x.CustomerId == customerId)
    .WithFilter(x => !excludeArchived || x.Archived == false)
    .ToListAsync();

// If excludeArchived is true: Filter: #archived = :p0 (false)
// If excludeArchived is false: No filter applied
```

### Method Calls in Local Conditions

Local conditions can include method calls that don't reference the entity:

```csharp fixture=linq-expressions
var searchTerm = "   ";  // Whitespace only

await table.Products.Query()
    .Where(x => x.CategoryId == categoryId)
    .WithFilter(x => string.IsNullOrWhiteSpace(searchTerm) || x.Name.Contains(searchTerm.Trim()))
    .ToListAsync();

// string.IsNullOrWhiteSpace("   ") returns true
// Filter is skipped entirely
```

### Compound Local Conditions

Local conditions can be compound boolean expressions:

```csharp fixture=linq-expressions
var hasStatusFilter = true;
var hasDateFilter = false;
var status = "ACTIVE";
var minDate = DateTime.UtcNow.AddDays(-30);

// Compound condition: both flags must be true to apply both filters
await table.Orders.Query()
    .Where(x => x.CustomerId == customerId)
    .WithFilter(x => 
        ((hasStatusFilter && hasDateFilter) && (x.Status == status && x.CreatedDate > minDate)) ||
        (hasStatusFilter && !hasDateFilter && x.Status == status) ||
        (!hasStatusFilter && hasDateFilter && x.CreatedDate > minDate) ||
        (!hasStatusFilter && !hasDateFilter))
    .ToListAsync();

// Simpler approach - use separate conditional patterns:
await table.Orders.Query()
    .Where(x => x.CustomerId == customerId)
    .WithFilter(x => 
        (!hasStatusFilter || x.Status == status) && 
        (!hasDateFilter || x.CreatedDate > minDate))
    .ToListAsync();
```

### Important Rules for Conditional Filter Patterns

1. **A local condition must not reference the entity parameter**

   A condition is only treated as a local condition when it is evaluated from captured values. A condition that uses the entity (`x.Active || ...`) is not skipped. It becomes an ordinary OR between two entity conditions in the filter.

   ```csharp fixture=linq-expressions
   using System.Linq.Expressions;

   // Condition uses a captured variable: evaluated at translation time, the filter is skipped when true
   var skipFilter = true;
   Expression<Func<User, bool>> local = x => skipFilter || x.Status == "PENDING";

   // Condition uses an entity property: both sides become part of the filter
   // Translates to: (#attr0) OR (#attr1 = :p0)
   Expression<Func<User, bool>> entityOr = x => x.Active || x.Status == "PENDING";
   ```

2. **OR between two entity conditions is supported in filters, not in key conditions**

   ```csharp fixture=linq-expressions
   // ✓ Filter expression: OR between two entity conditions is translated
   await table.Users.Query(x => x.PartitionKey == userId)
       .WithFilter(x => x.Status == "ACTIVE" || x.Status == "PENDING")
       .ToListAsync();

   // ✗ Key condition: throws UnsupportedExpressionException when the expression is translated
   // Error: "OR operator between two entity property conditions is not supported in
   //         DynamoDB key expressions. Use separate queries or restructure your data model."
   await table.Users.Query()
       .Where(x => x.PartitionKey == userId || x.PartitionKey == "USER#456")
       .ToListAsync();
   ```

3. **Local conditions are evaluated at translation time**
   - The condition is evaluated once when the expression is translated
   - The result determines whether the filter is included or omitted
   - No runtime evaluation occurs in DynamoDB

### Comparison: Ternary vs OR/AND Patterns

Both approaches achieve the same result. Choose based on readability:

```csharp fixture=linq-expressions
using System.Linq.Expressions;

var hasFilter = true;
var status = "ACTIVE";

// Ternary pattern
Expression<Func<User, bool>> ternary = x => hasFilter ? x.Status == status : true;

// OR pattern - more natural for "skip when true"
Expression<Func<User, bool>> skipWhenTrue = x => !hasFilter || x.Status == status;

// AND pattern - more natural for "include when true"
Expression<Func<User, bool>> includeWhenTrue = x => hasFilter && x.Status == status;
```

**When to use each:**
- **Ternary**: When you need different filters for true/false cases
- **OR pattern**: When you want to skip a filter when a condition is true
- **AND pattern**: When you want to include a filter only when a condition is true

## Method Evaluation

Methods that don't reference the entity parameter are evaluated at translation time and their result is captured as a value. Use static methods, or methods on a captured object:

```csharp fixture=linq-expressions
await table.Users.Query()
    .Where(x => x.PartitionKey == tenantId)
    .WithFilter(x => x.Score > QueryDefaults.GetMinScore())
    .ToListAsync();

// GetMinScore() is called once at translation time
// The result is captured as a constant value

public static class QueryDefaults
{
    public static int GetMinScore() => DateTime.Now.Hour > 12 ? 100 : 50;
}
```

C# does not allow local functions inside expression trees (compiler error CS8110), and the library does not translate delegate invocations (`Func<>` variables). Move the logic into a static method or a method of a captured object.

### Valid Method Patterns

```csharp fixture=linq-expressions
using System.Linq.Expressions;

// ✓ Valid: Static method that doesn't reference the entity
Expression<Func<User, bool>> byPrefix = x => x.SortKey.StartsWith(FilterHelpers.GetPrefix());

// ✓ Valid: Static method with arguments from the captured scope
var baseValue = 50;
Expression<Func<User, bool>> byScore = x => x.Score > FilterHelpers.ComputeThreshold(baseValue);

// ✓ Valid: Method on a captured object
var settings = new OrderSettings();
Expression<Func<Order, bool>> byTotal = x => x.Total > settings.GetMinimumOrder();

public static class FilterHelpers
{
    public static string GetPrefix() => "USER#";
    public static int ComputeThreshold(int baseValue) => baseValue * 2;
}

public class OrderSettings
{
    public decimal GetMinimumOrder() => 50m;
}
```

### Invalid Method Patterns

```csharp skip
// ✗ Invalid: Method references the entity parameter
static bool IsHighValue(Order o) => o.Total > 1000;
Expression<Func<Order, bool>> filter = x => IsHighValue(x);
// Error: "Method 'IsHighValue' cannot reference the entity parameter or its properties."

// ✗ Invalid: Local function inside an expression tree
int GetMinScore() => 100;
Expression<Func<User, bool>> localFunction = x => x.Score > GetMinScore();
// Compiler error CS8110: An expression tree may not contain a reference to a local function

// ✗ Invalid: Delegate invocation with the entity parameter
Func<User, bool> isActive = u => u.Active;
Expression<Func<User, bool>> delegateCall = x => isActive(x);
```

### AOT Safety Note

The entity expression is inspected, never executed. Captured values and method results are computed once, at translation time, by evaluating a small value-only expression with `Expression.Compile()`. The entity property access itself is never compiled or run, and nothing is evaluated per item on the DynamoDB side.

## Valid vs Invalid Patterns

### ✓ Valid Patterns

```csharp fixture=linq-expressions
using System.Linq.Expressions;

var userId = "USER#123";
var user = new User { PartitionKey = "USER#123" };
var date = DateTime.UtcNow;

// Property access
Expression<Func<User, bool>> active = x => x.Active;

// Constant values
Expression<Func<User, bool>> constant = x => x.PartitionKey == "USER#123";

// Local variables
Expression<Func<User, bool>> local = x => x.PartitionKey == userId;

// Closure captures
Expression<Func<User, bool>> closure = x => x.PartitionKey == user.PartitionKey;

// Method calls on captured values
Expression<Func<User, bool>> methodOnCapture = x => x.PartitionKey == userId.ToString();
Expression<Func<Order, bool>> dateMath = x => x.CreatedDate > date.AddDays(-30);

// Complex conditions
Expression<Func<User, bool>> complex = x => (x.Active && x.Score > 50) || x.Premium;

// DynamoDB functions
Expression<Func<User, bool>> startsWith = x => x.Name.StartsWith("John");
Expression<Func<User, bool>> between = x => x.Age.Between(18, 65);
Expression<Func<User, bool>> exists = x => x.Email.AttributeExists();
Expression<Func<User, bool>> size = x => x.Items.Size() > 0;
```

### ✗ Invalid Patterns

These compile, except where noted, and fail when the expression is translated:

```csharp fixture=linq-expressions
using System.Linq.Expressions;

// Method calls on entity properties
Expression<Func<User, bool>> upper = x => x.Name.ToUpper() == "JOHN"; // ✗ Error

// Methods referencing the entity parameter
Expression<Func<User, bool>> usesEntity = x => x.PartitionKey == Helpers.Describe(x); // ✗ Error

// LINQ operations on entity properties
Expression<Func<User, bool>> linq = x => x.Items.Select(i => i.ToUpper()).Contains("TEST"); // ✗ Error

// Unsupported operators
Expression<Func<User, bool>> modulo = x => x.Age % 2 == 0; // ✗ Error (modulo not supported)
// Filter in application code after retrieval instead

// Complex transformations
Expression<Func<User, bool>> count = x => x.Items.Where(i => i.StartsWith("A")).Count() > 0; // ✗ Error

public static class Helpers
{
    public static string Describe(User u) => u.PartitionKey;
}
```

Assignment inside an expression is a compiler error, so there is nothing to translate:

```csharp skip
Expression<Func<User, bool>> assignment = x => x.PartitionKey = "123"; // ✗ CS0832: An expression tree may not contain an assignment operator
```

The corrected versions:

```csharp fixture=linq-expressions
using System.Linq.Expressions;

// Compare with ==
Expression<Func<User, bool>> equals = x => x.PartitionKey == "123"; // ✓ Correct

// Transform the value before the query instead of the property
var upperName = "JOHN";
Expression<Func<User, bool>> byName = x => x.Name == upperName; // ✓ Correct

// Evaluate the method before the query
var user = new User { PartitionKey = "USER#123" };
var computedId = Helpers.Describe(user);
Expression<Func<User, bool>> byId = x => x.PartitionKey == computedId; // ✓ Correct

// Use Contains and Size on collection properties
Expression<Func<User, bool>> contains = x => x.Items.Contains("test"); // ✓ Correct
Expression<Func<User, bool>> notEmpty = x => x.Items.Size() > 0; // ✓ Correct

public static class Helpers
{
    public static string Describe(User u) => u.PartitionKey;
}
```

## Troubleshooting Common Issues

### Issue: InvalidKeyExpressionException

**Error:**
```
Property 'Status' is not a key attribute and cannot be used in Query().Where(). 
Use WithFilter() to filter on non-key attributes.
```

**Solution:**
Move non-key properties to `WithFilter()`:

```csharp fixture=linq-expressions
// ✗ Wrong: Status is not a key attribute
await table.Users.Query()
    .Where(x => x.PartitionKey == userId && x.Status == "ACTIVE")
    .ToListAsync();

// ✓ Correct
await table.Users.Query()
    .Where(x => x.PartitionKey == userId)
    .WithFilter(x => x.Status == "ACTIVE")
    .ToListAsync();
```

### Issue: UnmappedPropertyException

**Error:**
```
Property 'Email' on type 'User' does not map to a DynamoDB attribute. 
Ensure the property has a [DynamoDbAttribute] or is included in entity configuration.
```

**Solution:**
Add `[DynamoDbAttribute]` to the property:

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("email")] // Add this
    public string Email { get; set; } = string.Empty;
}
```

### Issue: UnsupportedExpressionException

**Error:**
```
Method 'ToUpper' cannot reference the entity parameter or its properties. 
DynamoDB expressions cannot execute C# methods with entity data. ...
```

**Solution:**
Transform values before the query:

```csharp fixture=linq-expressions
// ✗ Wrong
await table.Users.Query(x => x.PartitionKey == userId)
    .WithFilter(x => x.Name.ToUpper() == "JOHN")
    .ToListAsync();

// ✓ Correct
var upperName = "JOHN";
await table.Users.Query(x => x.PartitionKey == userId)
    .WithFilter(x => x.Name == upperName)
    .ToListAsync();
```

### Issue: Method References Entity Parameter

**Error:**
```
Method 'MyFunction' cannot reference the entity parameter or its properties.
```

**Solution:**
Evaluate the method before the query:

```csharp fixture=linq-expressions
var someValue = "abc";

// ✗ Wrong
await table.Users.Query()
    .Where(x => x.PartitionKey == MyFunctions.Compute(x))
    .ToListAsync();

// ✓ Correct
var computedId = MyFunctions.Compute(someValue);
await table.Users.Query()
    .Where(x => x.PartitionKey == computedId)
    .ToListAsync();

public static class MyFunctions
{
    public static string Compute(User user) => user.PartitionKey;
    public static string Compute(string value) => "USER#" + value;
}
```

## Performance Considerations

### Expression Caching

Expression translation is cached automatically:

```csharp fixture=linq-expressions
var userId1 = "USER#1";
var userId2 = "USER#2";

// First call - translates and caches
await table.Users.Query()
    .Where(x => x.PartitionKey == userId1)
    .ToListAsync();

// Second call - uses cached translation
await table.Users.Query()
    .Where(x => x.PartitionKey == userId2)
    .ToListAsync();
// Same expression structure, different value
// Translation is cached, only parameter values differ
```

### Overhead

Expression-based queries have minimal overhead:
- Expression tree is built by compiler (zero runtime allocation)
- Translation uses StringBuilder (minimal allocations)
- Caching eliminates repeated translation cost
- Typically < 5% overhead vs string-based

### When Performance Matters

For performance-critical paths:
- Use expression-based for frequently-used patterns (benefits from caching)
- Use string-based for one-off dynamic queries
- Profile your specific use case

## Complete Examples

### E-commerce Order Query

```csharp fixture=linq-expressions
var customerId = "CUSTOMER#123";
// The sort key holds ISO dates, so the range bounds are strings
var from = DateTime.UtcNow.AddDays(-30).ToString("yyyy-MM-dd");
var to = DateTime.UtcNow.ToString("yyyy-MM-dd");
var minAmount = 50.00m;

var orders = await table.Orders.Query()
    .Where(x => 
        x.CustomerId == customerId && 
        x.OrderDate.Between(from, to))
    .WithFilter(x => 
        x.Status == "SHIPPED" && 
        x.Total >= minAmount && 
        x.Items.Size() > 0)
    .ToListAsync();
```

### User Search with Multiple Criteria

```csharp fixture=linq-expressions
var region = "US-WEST";
var minAge = 18;

// Region is the partition key of the "region-index" GSI declared on User
var users = await table.RegionIndex.Query<User>(x => x.Region == region)
    .WithFilter(x => 
        x.Active && 
        x.Age >= minAge && 
        x.Email.AttributeExists() && 
        x.EmailVerified)
    .ToListAsync();
```

### Conditional Put

```csharp fixture=linq-expressions
var newUser = new User
{
    PartitionKey = "USER#123",
    SortKey = "PROFILE",
    Name = "John Doe"
};

// Condition expression: only create the item when it does not exist yet
await table.Users.Put(newUser)
    .Where(x => x.PartitionKey.AttributeNotExists())
    .PutAsync();
```

### Scan with Complex Filter

```csharp fixture=linq-expressions
var minScore = 1000;

var users = await table.Users.Scan()
    .WithFilter(x => 
        x.Premium || 
        (x.Score >= minScore && x.Active))
    .ToListAsync();
```

## Additional Resources

- **[EXPRESSION_EXAMPLES.md](../../Oproto.FluentDynamoDb/Expressions/EXPRESSION_EXAMPLES.md)** - Comprehensive examples and patterns
- **[Querying Data Guide](QueryingData.md)** - General querying documentation
- **[Expression Formatting Guide](ExpressionFormatting.md)** - Format string approach
- **[Troubleshooting Guide](../reference/Troubleshooting.md)** - Common issues and solutions

## Sensitive Data Redaction

### Overview

Properties marked with `[Sensitive]` are automatically redacted from log output when used in LINQ expressions. This prevents sensitive data from appearing in logs while preserving property names for debugging.

### Basic Usage

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    
    [DynamoDbAttribute("email")]
    [Sensitive]  // Redacted from logs
    public string Email { get; set; } = string.Empty;
    
    [DynamoDbAttribute("ssn")]
    [Sensitive]  // Redacted from logs
    public string SocialSecurityNumber { get; set; } = string.Empty;
}
```

### Logging Behavior

When logging is enabled, sensitive values are replaced with `[REDACTED]`:

```csharp fixture=linq-expressions
var email = "user@example.com";
var ssn = "123-45-6789";

await table.Users.Query()
    .Where(x => x.PartitionKey == userId)
    .WithFilter(x => x.Email == email && x.SocialSecurityNumber == ssn)
    .ToListAsync();

// Log output:
// Filter expression: email = :p0 AND ssn = :p1
// Parameters: { :p0 = [REDACTED], :p1 = [REDACTED] }
// Note: Property names preserved, values redacted
```

### Mixed Sensitive and Non-Sensitive Properties

```csharp fixture=linq-expressions
await table.Users.Query()
    .Where(x => x.PartitionKey == userId)
    .WithFilter(x => 
        x.Name == "John Doe" &&           // Not sensitive - logged normally
        x.Email == "user@example.com" &&  // Sensitive - redacted
        x.Age >= 18)                      // Not sensitive - logged normally
    .ToListAsync();

// Log output:
// Filter expression: name = :p0 AND email = :p1 AND age >= :p2
// Parameters: { :p0 = "John Doe", :p1 = [REDACTED], :p2 = 18 }
```

### Important Notes

- Redaction only affects logging, not actual query values sent to DynamoDB
- Property names are preserved for debugging
- No performance impact when logging is disabled
- Works with all LINQ expression types (`Where()` on queries and writes, `WithFilter()`)

## Manual Encryption in Queries

### Overview

> **Note:** `table.Encrypt()` and `table.EncryptValue()` were members of `DynamoDbTableBase`, which was removed in v1.0. The current library has no equivalent on the generated table classes, so the examples in this section do not compile today. Set the ambient `DynamoDbOperationContext.EncryptionContextId` for the encryption context of Put, Get, Query and Update operations (see the [Field-Level Security Guide](../advanced-topics/FieldLevelSecurity.md)). This section is kept until the intended way to query encrypted equality values is decided.

For properties marked with `[Encrypted]`, you can manually encrypt query parameters using the `table.Encrypt()` method or `table.EncryptValue()` helper. This is necessary because automatic encryption would break non-equality operations like range queries and `begins_with`.

### When to Use Manual Encryption

**Use manual encryption for:**
- ✅ Equality comparisons (`==`)
- ✅ IN queries

**Do NOT use manual encryption for:**
- ❌ Range queries (`>`, `<`, `>=`, `<=`, `BETWEEN`)
- ❌ String operations (`begins_with`, `contains`)
- ❌ Numeric operations

**Why?** Encrypted values are opaque ciphertext - they don't preserve ordering or string relationships.

### Encrypt Method (LINQ Expressions)

Use `table.Encrypt()` directly in LINQ expressions:

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("ssn")]
    [Encrypted]
    [Sensitive]
    public string SocialSecurityNumber { get; set; } = string.Empty;
}

// Set ambient encryption context (same pattern as Put/Get operations)
DynamoDbOperationContext.EncryptionContextId = "tenant-123";

// Encrypt value in LINQ expression
var ssn = "123-45-6789";
var users = await table.Query<User>()
    .Where(x => x.UserId == userId)
    .WithFilter<User>(x => x.SocialSecurityNumber == table.Encrypt(ssn, "SocialSecurityNumber"))
    .ToListAsync();
```

### EncryptValue Helper (Pre-Encryption)

Use `table.EncryptValue()` to encrypt values before the query:

```csharp
// Set ambient encryption context
DynamoDbOperationContext.EncryptionContextId = "tenant-123";

// Pre-encrypt the value
var ssn = "123-45-6789";
var encryptedSsn = table.EncryptValue(ssn, "SocialSecurityNumber");

// Use encrypted value in query
var users = await table.Query<User>()
    .Where(x => x.UserId == userId)
    .WithFilter<User>(x => x.SocialSecurityNumber == encryptedSsn)
    .ToListAsync();
```

### Encryption Context

Manual encryption uses the same ambient `DynamoDbOperationContext.EncryptionContextId` pattern as Put/Get operations:

```csharp
// Set context before encryption
DynamoDbOperationContext.EncryptionContextId = "tenant-123";

// All encryption operations in this async flow use the context
var encryptedValue = table.Encrypt(value, fieldName);
await table.Put(entity).PutAsync();
await table.Query<User>()
    .WithFilter<User>(x => x.EncryptedField == table.Encrypt(value, "EncryptedField"))
    .ToListAsync();

// Context automatically cleared when async flow completes
```

### String-Based Expressions

Manual encryption also works with string-based expressions:

```csharp
// With format strings
DynamoDbOperationContext.EncryptionContextId = "tenant-123";
await table.Query()
    .Where("pk = {0}", userId)
    .WithFilter("ssn = {0}", table.Encrypt(ssn, "SocialSecurityNumber"))
    .ExecuteAsync();

// With named parameters
DynamoDbOperationContext.EncryptionContextId = "tenant-123";
await table.Query()
    .Where("pk = :pk")
    .WithValue(":pk", userId)
    .WithFilter("ssn = :ssn")
    .WithValue(":ssn", table.Encrypt(ssn, "SocialSecurityNumber"))
    .ExecuteAsync();
```

### Error Handling

If encryption is not configured, a clear error is thrown:

```csharp
try
{
    var encrypted = table.Encrypt(value, "FieldName");
}
catch (InvalidOperationException ex)
{
    // "Cannot encrypt value: IFieldEncryptor not configured. 
    //  Pass an IFieldEncryptor instance to the table constructor."
}
```

### Important Notes

- Manual encryption is explicit - you control when encryption happens
- Use ambient `DynamoDbOperationContext.EncryptionContextId` for context (same as Put/Get)
- Only use for equality comparisons
- Encrypted values cannot be used in range queries or string operations
- Combine with `[Sensitive]` to redact encrypted values from logs

### See Also

- [Field-Level Security Guide](../advanced-topics/FieldLevelSecurity.md) - Complete encryption documentation
- [Encryption.Kms Package](../../Oproto.FluentDynamoDb.Encryption.Kms/README.md) - Setup and configuration

## Summary

LINQ expression support provides a type-safe, intuitive way to write DynamoDB queries:

- Use `Where()` for key conditions (partition key and sort key)
- Use `WithFilter()` for non-key attributes
- Supported operators: `==`, `!=`, `<`, `>`, `<=`, `>=`, `&&`, `||`, `!`
- Supported functions: `StartsWith`, `Contains`, `Between`, `AttributeExists`, `AttributeNotExists`, `Size`
- Value capture works for constants, variables, closures, and method calls on captured values
- Method calls on entity properties are not supported
- Expression translation is cached for performance
- Clear error messages guide you to correct usage
- String-based expressions remain available for complex scenarios
- You can mix expression-based and string-based in the same query
- Properties marked `[Sensitive]` are automatically redacted from logs
- Use `table.Encrypt()` or `table.EncryptValue()` for manual encryption in queries
- Format property on `[DynamoDbAttribute]` ensures consistent value formatting
