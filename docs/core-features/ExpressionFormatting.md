---
title: "Expression Formatting"
category: "core-features"
order: 4
keywords: ["expression", "formatting", "format strings", "placeholders", "datetime", "numeric", "parameters"]
related: ["BasicOperations.md", "QueryingData.md", "../reference/FormatSpecifiers.md"]
---

[Documentation](../README.md) > [Core Features](README.md) > Expression Formatting

# Expression Formatting

[Previous: Querying Data](QueryingData.md) | [Next: Batch Operations](BatchOperations.md)

---

Expression formatting provides a concise, type-safe way to build DynamoDB expressions using `string.Format`-style syntax. This approach reduces boilerplate and makes your code more readable compared to manual parameter binding.

## Overview

Expression formatting uses placeholders like `{0}`, `{1:format}` in your expressions. The library automatically:
1. Generates unique parameter names
2. Formats values according to the specifier
3. Adds parameters to the request
4. Replaces placeholders with parameter names

### Before and After

**Manual Parameter Binding (Still Supported):**

```csharp fixture=expression-formatting
await table.Users.Query()
    .Where("pk = :pk")
    .WithFilter("created_at > :date")
    .WithValue(":pk", "USER#123")
    .WithValue(":date", DateTime.UtcNow.AddDays(-7).ToString("o"))
    .ToListAsync();
```

**Expression Formatting (Recommended):**

```csharp fixture=expression-formatting
await table.Users.Query()
    .Where($"pk = {{0}}", "USER#123")
    .WithFilter($"created_at > {{0:o}}", DateTime.UtcNow.AddDays(-7))
    .ToListAsync();
```

## Benefits

1. **Less Boilerplate:** No need to manually create parameter names
2. **Type Safety:** Compile-time checking of parameter types
3. **Inline Formatting:** Format values directly in the expression
4. **Readability:** Expression and values are co-located
5. **Consistency:** Same syntax across all operations

## Basic Usage

The examples on this page use the entity accessors of the generated table (`table.Users`, `table.Orders`, and so on). `Where` takes the key condition of a query, and `WithFilter` takes conditions on other attributes. The `User.Fields`, `Order.Fields` and similar constants and the `User.Keys.Pk(...)` builders are generated for each entity.

### Simple Value Substitution

```csharp fixture=expression-formatting
// Single parameter
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .ToListAsync();

// Multiple parameters
await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = {{0}}", Order.Keys.Pk("customer123"))
    .WithFilter($"{Order.Fields.Status} = {{0}}", "pending")
    .ToListAsync();
```

**Important:** Use double braces `{{` and `}}` in interpolated strings to escape them, or use regular strings with single braces.

```csharp fixture=expression-formatting
// With string interpolation (double braces)
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"{User.Fields.Status} = {{0}}", "active")
    .ToListAsync();

// Without string interpolation (single braces)
await table.Users.Query()
    .Where(User.Fields.UserId + " = {0}", User.Keys.Pk("user123"))
    .WithFilter(User.Fields.Status + " = {0}", "active")
    .ToListAsync();
```

### Format Specifiers

Add format specifiers after a colon to control value formatting:

```csharp fixture=expression-formatting
// DateTime with ISO 8601 format
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"{User.Fields.CreatedAt} > {{0:o}}", DateTime.UtcNow.AddDays(-30))
    .ToListAsync();

// Decimal with 2 decimal places (sent as a DynamoDB number)
await table.Products.Query()
    .Where($"{Product.Fields.ProductId} = {{0}}", Product.Keys.Pk("prod123"))
    .WithFilter($"{Product.Fields.Price} > {{0:F2}}", 19.99m)
    .ToListAsync();

// Integer with zero-padding: numbers are sent as numbers, so pad the value yourself
// when the attribute is a string
await table.Orders.Update(Order.Keys.Pk("customer123"), "order123")
    .Set($"SET {Order.Fields.SequenceKey} = {{0}}", 42.ToString("D10"))
    .UpdateAsync();
```

## DateTime Formatting

DateTime formatting is crucial for sortable date comparisons in DynamoDB. The library formats values with the invariant culture, so the output does not depend on the culture of the machine.

### ISO 8601 Formats (Recommended)

```csharp fixture=expression-formatting
// Round-trip format (most precise)
await table.Events.Query()
    .Where($"{Event.Fields.EventId} = {{0}}", Event.Keys.Pk("event123"))
    .WithFilter($"{Event.Fields.Timestamp} > {{0:o}}", DateTime.UtcNow.AddHours(-1))
    .ToListAsync();
// Result: "2024-01-15T10:30:00.0000000Z"

// Sortable format (no fractional seconds)
await table.Events.Query()
    .Where($"{Event.Fields.EventId} = {{0}}", Event.Keys.Pk("event123"))
    .WithFilter($"{Event.Fields.Timestamp} > {{0:s}}", DateTime.UtcNow.AddHours(-1))
    .ToListAsync();
// Result: "2024-01-15T10:30:00"

// Universal sortable
await table.Events.Query()
    .Where($"{Event.Fields.EventId} = {{0}}", Event.Keys.Pk("event123"))
    .WithFilter($"{Event.Fields.Timestamp} > {{0:u}}", DateTime.UtcNow.AddHours(-1))
    .ToListAsync();
// Result: "2024-01-15 10:30:00Z"
```

### Date Range Queries

```csharp fixture=expression-formatting
var startDate = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
var endDate = new DateTime(2024, 12, 31, 23, 59, 59, DateTimeKind.Utc);

// Query items within date range (the date range is a filter, because
// the sort key of Order is the order id)
await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = {{0}}", Order.Keys.Pk("customer123"))
    .WithFilter($"{Order.Fields.CreatedAt} BETWEEN {{0:o}} AND {{1:o}}",
                startDate,
                endDate)
    .ToListAsync();
```

### Custom Date Formats

```csharp fixture=expression-formatting
// Date only (for partitioning by day)
await table.Events.Update(Event.Keys.Pk("event123"))
    .Set($"SET {Event.Fields.DateKey} = {{0:yyyy-MM-dd}}", DateTime.UtcNow)
    .UpdateAsync();
// Result: "2024-01-15"

// Year-month (for partitioning by month)
await table.Events.Update(Event.Keys.Pk("event123"))
    .Set($"SET {Event.Fields.MonthKey} = {{0:yyyy-MM}}", DateTime.UtcNow)
    .UpdateAsync();
// Result: "2024-01"

// Custom format
await table.Users.Update(User.Keys.Pk("user123"))
    .Set($"SET {User.Fields.LastSeen} = {{0:MMM dd, yyyy HH:mm:ss}}", DateTime.UtcNow)
    .UpdateAsync();
// Result: "Jan 15, 2024 10:30:00"
```

### DateTime Best Practices

```csharp fixture=expression-formatting
// ✅ Good - ISO 8601 for sortable comparisons
await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = {{0}}", Order.Keys.Pk("customer123"))
    .WithFilter($"{Order.Fields.CreatedAt} > {{0:o}}", DateTime.UtcNow)
    .ToListAsync();

// ✅ Good - custom format for display/partitioning
await table.Orders.Update(Order.Keys.Pk("customer123"), "order123")
    .Set($"SET {Order.Fields.DisplayDate} = {{0:yyyy-MM-dd}}", DateTime.UtcNow)
    .UpdateAsync();

// ❌ Avoid - locale-style format (not sortable)
await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = {{0}}", Order.Keys.Pk("customer123"))
    .WithFilter($"{Order.Fields.CreatedAt} > {{0:d}}", DateTime.UtcNow)  // "01/15/2024"
    .ToListAsync();

// ❌ Avoid - ambiguous format
await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = {{0}}", Order.Keys.Pk("customer123"))
    .WithFilter($"{Order.Fields.CreatedAt} > {{0:MM/dd/yyyy}}", DateTime.UtcNow)
    .ToListAsync();
```

## Numeric Formatting

Numeric values (`int`, `long`, `decimal`, `double`, and so on) are sent to DynamoDB as the Number type, and the formatted text becomes the number. Use specifiers that produce a plain decimal number (`D`, `F`, `F0`, `F4`). DynamoDB trims leading zeros from a number, so padding such as `D10` has no effect on a stored number. Specifiers that add separators, symbols or letters (`N`, `C`, `P`, `X`) produce a value that is not a valid number. When you need that text, format the value yourself with `ToString(...)` and pass the resulting string, as in the examples below. See the [Format Specifiers Reference](../reference/FormatSpecifiers.md) for the full list.

### Decimal Precision

```csharp fixture=expression-formatting
// Fixed-point with 2 decimal places (for prices)
await table.Products.Update(Product.Keys.Pk("prod123"))
    .Set($"SET {Product.Fields.Price} = {{0:F2}}", 19.99m)
    .UpdateAsync();
// Result: the number 19.99

// Fixed-point with 4 decimal places (for precise measurements)
await table.Sensors.Update(Sensor.Keys.Pk("sensor123"))
    .Set($"SET {Sensor.Fields.Reading} = {{0:F4}}", 98.7654m)
    .UpdateAsync();
// Result: the number 98.7654

// No decimal places
await table.Products.Update(Product.Keys.Pk("prod123"))
    .Set($"SET {Product.Fields.Quantity} = {{0:F0}}", 42.7)
    .UpdateAsync();
// Result: the number 43 (rounded)
```

### Zero-Padding for Sortable Numbers

DynamoDB sorts a Number numerically and trims its leading zeros, so `{0:D10}` on a number changes nothing. When the attribute is a string that must sort lexicographically, pad the value yourself and pass the text:

```csharp fixture=expression-formatting
// Pad to 10 digits (for sequence numbers stored as strings)
var sequenceKey = sequenceNumber.ToString("D10");
await table.Orders.Update(Order.Keys.Pk("customer123"), "order123")
    .Set($"SET {Order.Fields.SequenceKey} = {{0}}", sequenceKey)
    .UpdateAsync();
// Result: "0000000042"

// Pad to 5 digits
await table.Invoices.Update(Invoice.Keys.Pk("inv123"))
    .Set($"SET {Invoice.Fields.InvoiceNumber} = {{0}}", 123.ToString("D5"))
    .UpdateAsync();
// Result: "00123"
```

**Why Zero-Padding?** DynamoDB sorts strings lexicographically. Without padding, "10" comes before "2". With padding, "0002" correctly comes before "0010".

### Number Formatting with Separators

Separators are text, so format the number yourself:

```csharp fixture=expression-formatting
using System.Globalization;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Thousands separator
await table.Accounts.Update(Account.Keys.Pk("acct123"))
    .Set($"SET {Account.Fields.BalanceDisplay} = {{0}}", 1234567.ToString("N0", CultureInfo.InvariantCulture))
    .UpdateAsync();
// Result: "1,234,567"

// With decimal places
await table.Accounts.Update(Account.Keys.Pk("acct123"))
    .Set($"SET {Account.Fields.BalanceDisplay} = {{0}}", 1234567.89m.ToString("N2", CultureInfo.InvariantCulture))
    .UpdateAsync();
// Result: "1,234,567.89"
```

### Currency Formatting

```csharp fixture=expression-formatting
using System.Globalization;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Currency format (culture-dependent, so pass the culture you want)
await table.Orders.Update(Order.Keys.Pk("customer123"), "order123")
    .Set($"SET {Order.Fields.TotalDisplay} = {{0}}", 1234.56m.ToString("C", CultureInfo.GetCultureInfo("en-US")))
    .UpdateAsync();
// Result: "$1,234.56"
```

### Percentage Formatting

```csharp fixture=expression-formatting
using System.Globalization;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Store the fraction as a number
await table.Metrics.Update(Metric.Keys.Pk("metric123"))
    .Set($"SET {Metric.Fields.SuccessRate} = {{0:F4}}", 0.9567m)
    .UpdateAsync();
// Result: the number 0.9567

// Percentage text: format the value yourself (multiplies by 100 and adds %)
await table.Metrics.Update(Metric.Keys.Pk("metric123"))
    .Set($"SET {Metric.Fields.SuccessRateDisplay} = {{0}}", 0.9567m.ToString("P2", CultureInfo.InvariantCulture))
    .UpdateAsync();
// Result: "95.67 %"

// Percentage with no decimals
await table.Metrics.Update(Metric.Keys.Pk("metric123"))
    .Set($"SET {Metric.Fields.SuccessRateDisplay} = {{0}}", 0.9567m.ToString("P0", CultureInfo.InvariantCulture))
    .UpdateAsync();
// Result: "96 %" (rounded)
```

## Enum Handling

Enums are converted to their string representation:

```csharp fixture=expression-formatting
public enum OrderStatus
{
    Pending,
    Processing,
    Shipped,
    Delivered,
    Cancelled
}

// Enum to string
await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = {{0}}", Order.Keys.Pk("customer123"))
    .WithFilter($"{Order.Fields.Status} = {{0}}", OrderStatus.Shipped)
    .ToListAsync();
// Result: "Shipped"

// Multiple enum values
await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = {{0}}", Order.Keys.Pk("customer123"))
    .WithFilter($"{Order.Fields.Status} IN ({{0}}, {{1}}, {{2}})",
                OrderStatus.Processing,
                OrderStatus.Shipped,
                OrderStatus.Delivered)
    .ToListAsync();
```

**Note:** Enums don't support format specifiers. To use numeric values, cast to int first:

```csharp fixture=expression-formatting
// ❌ Invalid - enums don't support format specifiers (throws FormatException)
await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = {{0}}", Order.Keys.Pk("customer123"))
    .WithFilter($"{Order.Fields.StatusCode} = {{0:D}}", OrderStatus.Shipped)
    .ToListAsync();

// ✅ Valid - cast to int for numeric value
await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = {{0}}", Order.Keys.Pk("customer123"))
    .WithFilter($"{Order.Fields.StatusCode} = {{0}}", (int)OrderStatus.Shipped)
    .ToListAsync();
// Result: the number 2
```
The `(int)` cast is for a property of type `int`, which is stored in an `N` attribute. An enum property with `Format = "D"` stores the number as text in an `S` attribute, so pass the text: `OrderStatus.Shipped.ToString("D")`. An enum property without a `Format` stores the name, which is what the enum argument above sends.

## Boolean Values

Booleans are sent as DynamoDB `BOOL` values:

```csharp fixture=expression-formatting
// Boolean value
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"{User.Fields.IsActive} = {{0}}", true)
    .ToListAsync();
// Result: BOOL true

await table.Users.Update(User.Keys.Pk("user123"))
    .Set($"SET {User.Fields.IsVerified} = {{0}}, {User.Fields.IsActive} = {{1}}",
         true, false)
    .UpdateAsync();
// Results: BOOL true, BOOL false
```

**Note:** Booleans don't support format specifiers.

## Reserved Word Handling

Combine expression formatting with attribute name placeholders for reserved DynamoDB words:

```csharp fixture=expression-formatting
// "status" is a reserved word in DynamoDB
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"#status = {{0}} AND {User.Fields.CreatedAt} > {{1:o}}",
                "active",
                DateTime.UtcNow.AddDays(-30))
    .WithAttribute("#status", "status")
    .ToListAsync();

// Multiple reserved words
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"#status = {{0}} AND #name = {{1}} AND #data = {{2}}",
                "active", "John", "metadata")
    .WithAttribute("#status", "status")
    .WithAttribute("#name", "name")
    .WithAttribute("#data", "data")
    .ToListAsync();
```

**Common Reserved Words:** `status`, `name`, `data`, `timestamp`, `date`, `year`, `month`, `day`, `value`, `size`, `type`, `order`, `comment`, `group`, `user`

See [DynamoDB Reserved Words](https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/ReservedWords.html) for the complete list.

## Complex Expressions

### Multiple Parameters with Different Types

```csharp fixture=expression-formatting
// Mix of string, DateTime, and numeric parameters
await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = {{0}}", Order.Keys.Pk("customer123"))
    .WithFilter($"{Order.Fields.CreatedAt} BETWEEN {{0:o}} AND {{1:o}} AND " +
                $"{Order.Fields.Total} > {{2:F2}}",
                startDate,
                endDate,
                100.00m)
    .ToListAsync();
```

### Conditional Expressions

```csharp fixture=expression-formatting
// Optimistic locking with version check
await table.Users.Update(User.Keys.Pk("user123"))
    .Set($"SET {User.Fields.Name} = {{0}}, " +
         $"{User.Fields.Version} = {User.Fields.Version} + {{1}}, " +
         $"{User.Fields.UpdatedAt} = {{2:o}}",
         "Jane Doe",
         1,
         DateTime.UtcNow)
    .Where($"{User.Fields.Version} = {{0}}", currentVersion)
    .UpdateAsync();
```

### Filter Expressions

```csharp fixture=expression-formatting
// Complex filter with multiple conditions
await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = {{0}}", Order.Keys.Pk("customer123"))
    .WithFilter($"({Order.Fields.Status} = {{0}} OR {Order.Fields.Status} = {{1}}) AND " +
                $"{Order.Fields.Total} BETWEEN {{2:F2}} AND {{3:F2}} AND " +
                $"{Order.Fields.CreatedAt} > {{4:o}}",
                "pending",
                "processing",
                50.00m,
                500.00m,
                DateTime.UtcNow.AddDays(-30))
    .ToListAsync();
```

### DynamoDB Functions

```csharp fixture=expression-formatting
// begins_with function
await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = {{0}} AND begins_with({Order.Fields.OrderId}, {{1}})",
           Order.Keys.Pk("customer123"),
           "ORDER#2024")
    .ToListAsync();

// contains function
await table.Products.Query()
    .Where($"{Product.Fields.ProductId} = {{0}}", Product.Keys.Pk("prod123"))
    .WithFilter($"contains({Product.Fields.Tags}, {{0}})", "premium")
    .ToListAsync();

// attribute_not_exists function
await table.Users.Put(user)
    .Where($"attribute_not_exists({User.Fields.UserId})")
    .PutAsync();

// size function
await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = {{0}}", Order.Keys.Pk("customer123"))
    .WithFilter($"size({Order.Fields.Items}) > {{0}}", 5)
    .ToListAsync();
```

## Update Expressions

Expression formatting works in update expressions too:

### SET Operations

```csharp fixture=expression-formatting
// Simple SET
await table.Users.Update(User.Keys.Pk("user123"))
    .Set($"SET {User.Fields.Name} = {{0}}, {User.Fields.UpdatedAt} = {{1:o}}",
         "Jane Doe",
         DateTime.UtcNow)
    .UpdateAsync();

// SET with if_not_exists
await table.Users.Update(User.Keys.Pk("user123"))
    .Set($"SET {User.Fields.Name} = if_not_exists({User.Fields.Name}, {{0}})",
         "Default Name")
    .UpdateAsync();
```

### ADD Operations

```csharp fixture=expression-formatting
// Increment counter
await table.Users.Update(User.Keys.Pk("user123"))
    .Set($"ADD {User.Fields.LoginCount} {{0}}", 1)
    .UpdateAsync();

// Add to set
await table.Users.Update(User.Keys.Pk("user123"))
    .Set($"ADD {User.Fields.Tags} {{0}}", new HashSet<string> { "premium", "verified" })
    .UpdateAsync();
```

### Combined Operations

```csharp fixture=expression-formatting
// SET, ADD, and REMOVE in one expression
await table.Users.Update(User.Keys.Pk("user123"))
    .Set($"SET {User.Fields.Name} = {{0}}, {User.Fields.UpdatedAt} = {{1:o}} " +
         $"ADD {User.Fields.LoginCount} {{2}} " +
         $"REMOVE {User.Fields.TempData}",
         "Jane Doe",
         DateTime.UtcNow,
         1)
    .UpdateAsync();
```

## Error Handling and Debugging

### Common Errors

#### Missing Arguments

```csharp fixture=expression-formatting
// ❌ Error: references {2} but only provides 2 arguments (throws ArgumentException)
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"{User.Fields.Status} = {{0}} AND {User.Fields.Type} = {{1}} AND {User.Fields.Level} = {{2}}",
                "active", "premium")
    .ToListAsync();

// ✅ Correct: provide all arguments
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"{User.Fields.Status} = {{0}} AND {User.Fields.Type} = {{1}} AND {User.Fields.Level} = {{2}}",
                "active", "premium", "gold")
    .ToListAsync();
```

#### Invalid Format Specifier

```csharp fixture=expression-formatting
// ❌ Error: booleans don't support format specifiers (throws FormatException)
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"{User.Fields.IsActive} = {{0:D}}", true)
    .ToListAsync();

// ✅ Correct: no format specifier for booleans
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"{User.Fields.IsActive} = {{0}}", true)
    .ToListAsync();
```

#### Unmatched Braces

```csharp fixture=expression-formatting
// ❌ Error: missing closing brace (throws FormatException)
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"{User.Fields.Status} = {{0", "active")
    .ToListAsync();

// ✅ Correct: properly closed braces
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"{User.Fields.Status} = {{0}}", "active")
    .ToListAsync();
```

### Debugging Tips

1. **Log the Generated Expression:**

```csharp fixture=expression-formatting
var request = table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"{User.Fields.Status} = {{0}}", "active")
    .ToQueryRequest();

Console.WriteLine($"Key condition: {request.KeyConditionExpression}");
Console.WriteLine($"Filter: {request.FilterExpression}");
Console.WriteLine($"Values: {string.Join(", ", request.ExpressionAttributeValues.Select(kv => $"{kv.Key}={kv.Value.S}"))}");
```

2. **Test Format Specifiers Separately:**

```csharp fixture=expression-formatting
var date = DateTime.UtcNow;
Console.WriteLine($"Formatted: {date:o}");  // Test the format first
```

3. **Use Simple Expressions First:**

```csharp fixture=expression-formatting
// Start simple
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"{User.Fields.Status} = {{0}}", "active")
    .ToListAsync();

// Then add complexity
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"{User.Fields.Status} = {{0}} AND {User.Fields.CreatedAt} > {{1:o}}",
                "active", DateTime.UtcNow.AddDays(-30))
    .ToListAsync();
```

## Mixing with Manual Parameters

You can combine expression formatting with manual parameter binding:

```csharp fixture=expression-formatting
// Mix both approaches
await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = {{0}}", Order.Keys.Pk("customer123"))
    .WithFilter($"{Order.Fields.CreatedAt} > {{0:o}} AND " +
                $"{Order.Fields.Status} = :status",
                DateTime.UtcNow.AddDays(-30))
    .WithValue(":status", "pending")
    .ToListAsync();
```

**When to Mix:**
- Dynamic query building where some parameters are conditional
- Reusing parameter values multiple times in the expression
- Gradual migration from manual to expression formatting

## Performance Considerations

Expression formatting has minimal performance impact:

1. **Parsing:** Format strings are parsed once per operation
2. **Parameter Generation:** Parameter names are generated sequentially
3. **Memory:** Slightly more allocations than manual binding, but negligible

**Benchmark Results:**
- Expression formatting: ~50-100 nanoseconds overhead
- Manual parameter binding: baseline
- Difference: < 0.1% of total request time

**Recommendation:** Use expression formatting for better code readability. The performance difference is negligible compared to network I/O.

## Best Practices

### 1. Use ISO 8601 for Dates

```csharp fixture=expression-formatting
// ✅ Recommended
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"{User.Fields.CreatedAt} > {{0:o}}", DateTime.UtcNow)
    .ToListAsync();

// ❌ Avoid
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"{User.Fields.CreatedAt} > {{0:d}}", DateTime.UtcNow)
    .ToListAsync();
```

### 2. Specify Decimal Precision for Money

```csharp fixture=expression-formatting
// ✅ Recommended
await table.Orders.Update(Order.Keys.Pk("customer123"), "order123")
    .Set($"SET {Order.Fields.Total} = {{0:F2}}", 19.99m)
    .UpdateAsync();

// ❌ Avoid
await table.Orders.Update(Order.Keys.Pk("customer123"), "order123")
    .Set($"SET {Order.Fields.Total} = {{0}}", 19.99m)
    .UpdateAsync();
```

### 3. Pad Numbers Yourself When a String Must Sort

```csharp fixture=expression-formatting
// ✅ Recommended - pad before sending, so the string sorts correctly
await table.Orders.Update(Order.Keys.Pk("customer123"), "order123")
    .Set($"SET {Order.Fields.SequenceKey} = {{0}}", sequenceNumber.ToString("D10"))
    .UpdateAsync();

// ❌ Avoid - an unpadded number sent as a string sorts incorrectly ("1", "10", "2")
await table.Orders.Update(Order.Keys.Pk("customer123"), "order123")
    .Set($"SET {Order.Fields.SequenceKey} = {{0}}", sequenceNumber.ToString())
    .UpdateAsync();
```

### 4. Handle Reserved Words

```csharp fixture=expression-formatting
// ✅ Recommended
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"#status = {{0}}", "active")
    .WithAttribute("#status", "status")
    .ToListAsync();

// ❌ Avoid (may fail if the attribute name is a reserved word such as "status")
await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"{User.Fields.Status} = {{0}}", "active")
    .ToListAsync();
```

### 5. Keep Expressions Readable

```csharp fixture=expression-formatting
// ✅ Recommended - split long expressions
await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = {{0}}", Order.Keys.Pk(customerId))
    .WithFilter($"{Order.Fields.CreatedAt} BETWEEN {{0:o}} AND {{1:o}} AND " +
                $"{Order.Fields.Total} > {{2:F2}}",
                startDate, endDate, minTotal)
    .ToListAsync();

// ❌ Avoid - hard to read
await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = {{0}}", Order.Keys.Pk(customerId))
    .WithFilter($"{Order.Fields.CreatedAt} BETWEEN {{0:o}} AND {{1:o}} AND {Order.Fields.Total} > {{2:F2}}", startDate, endDate, minTotal)
    .ToListAsync();
```

### 6. Use Constants for Common Formats

```csharp fixture=expression-formatting
public static class DateFormats
{
    public const string Timestamp = "o";
    public const string DateOnly = "yyyy-MM-dd";
    public const string MonthOnly = "yyyy-MM";
}

// Usage
await table.Events.Query()
    .Where($"{Event.Fields.EventId} = {{0}}", Event.Keys.Pk("event123"))
    .WithFilter($"{Event.Fields.Timestamp} > {{{0}:{DateFormats.Timestamp}}}", DateTime.UtcNow)
    .ToListAsync();
```

## Complete Example

Here's a comprehensive example using expression formatting. `OrderStatus` is the enum from the [Enum Handling](#enum-handling) section:

```csharp fixture=expression-formatting
public async Task<List<Order>> GetCustomerOrders(
    string customerId,
    DateTime? startDate = null,
    DateTime? endDate = null,
    OrderStatus? status = null,
    decimal? minTotal = null,
    int pageSize = 25)
{
    // Build key condition
    var keyCondition = $"{Order.Fields.CustomerId} = {{0}}";
    var parameters = new List<object> { Order.Keys.Pk(customerId) };

    // Build query
    var query = table.Orders.Query()
        .Where(keyCondition, parameters.ToArray())
        .ScanIndexForward(false)
        .Take(pageSize);

    // Add filters if provided
    var filters = new List<string>();

    // Add date range if provided
    if (startDate.HasValue && endDate.HasValue)
    {
        filters.Add($"{Order.Fields.CreatedAt} BETWEEN {{{parameters.Count}:o}} AND {{{parameters.Count + 1}:o}}");
        parameters.Add(startDate.Value);
        parameters.Add(endDate.Value);
    }

    if (status.HasValue)
    {
        filters.Add($"{Order.Fields.Status} = {{{parameters.Count}}}");
        parameters.Add(status.Value);
    }

    if (minTotal.HasValue)
    {
        filters.Add($"{Order.Fields.Total} > {{{parameters.Count}:F2}}");
        parameters.Add(minTotal.Value);
    }

    if (filters.Count > 0)
    {
        query = query.WithFilter(string.Join(" AND ", filters), parameters.ToArray());
    }

    // Execute query and map the results to Order entities
    return await query.ToListAsync();
}
```

## Manual Patterns

For scenarios where you need more control, you can use manual parameter binding:

```csharp fixture=expression-formatting
// Manual approach
await table.Orders.Query()
    .Where($"{Order.Fields.CustomerId} = :pk")
    .WithFilter($"{Order.Fields.CreatedAt} > :date")
    .WithValue(":pk", Order.Keys.Pk("customer123"))
    .WithValue(":date", DateTime.UtcNow.AddDays(-30).ToString("o"))
    .ToListAsync();
```

See [Manual Patterns](../advanced-topics/ManualPatterns.md) for more details on lower-level approaches.

## Next Steps

- **[Format Specifiers Reference](../reference/FormatSpecifiers.md)** - Complete format specifier documentation
- **[Batch Operations](BatchOperations.md)** - Batch operations with expression formatting
- **[Transactions](Transactions.md)** - Transactions with expression formatting
- **[Error Handling](../reference/ErrorHandling.md)** - Handling expression errors

---

[Previous: Querying Data](QueryingData.md) | [Next: Batch Operations](BatchOperations.md)

**See Also:**
- [Basic Operations](BasicOperations.md)
- [Entity Definition](EntityDefinition.md)
- [Manual Patterns](../advanced-topics/ManualPatterns.md)
- [Troubleshooting](../reference/Troubleshooting.md)
