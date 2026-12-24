---
title: "Format Specifiers Reference"
category: "reference"
order: 2
keywords: ["format", "specifiers", "datetime", "numeric", "formatting", "expressions", "placeholders"]
related: ["AttributeReference.md", "ErrorHandling.md"]
---

[Documentation](../README.md) > [Reference](README.md) > Format Specifiers

# Format Specifiers Reference

---

This reference guide documents all format specifiers supported in expression formatting. Format specifiers allow you to format values inline when building DynamoDB expressions, making your code more concise and readable.

## Overview

Expression formatting uses a `string.Format`-style syntax with placeholders like `{0}`, `{1:format}`. The format specifier (the part after the colon) controls how the value is converted to a string before being sent to DynamoDB.

### Basic Syntax

```csharp fixture=format-specifiers
// Without format specifier
var active = await table.Users.Query(x => x.UserId == userId)
    .WithFilter($"{User.Fields.Status} = {{0}}", "active")
    .ToListAsync();

// With format specifier
var recent = await table.Users.Query(x => x.UserId == userId)
    .WithFilter($"{User.Fields.CreatedAt} > {{0:o}}", DateTime.UtcNow.AddDays(-7))
    .ToListAsync();
```

### How It Works

1. The library parses the format string and identifies placeholders
2. For each placeholder, it extracts the index and optional format specifier
3. The value at that index is formatted using the specifier
4. A parameter name is generated and the value is added to the request
5. The placeholder is replaced with the parameter name

## Standard .NET Format Specifiers

Format specifiers follow standard .NET formatting conventions. The library applies them with `CultureInfo.InvariantCulture`, so the output does not depend on the culture of the machine. The example outputs below are the invariant-culture results.

### DateTime Format Specifiers

| Specifier | Description | Example Input | Example Output |
|-----------|-------------|---------------|----------------|
| `o` or `O` | Round-trip (ISO 8601) | `DateTime.UtcNow` | `"2024-01-15T10:30:00.0000000Z"` |
| `s` | Sortable (ISO 8601) | `DateTime.UtcNow` | `"2024-01-15T10:30:00"` |
| `u` | Universal sortable | `DateTime.UtcNow` | `"2024-01-15 10:30:00Z"` |
| `d` | Short date | `new DateTime(2024, 1, 15)` | `"01/15/2024"` |
| `D` | Long date | `new DateTime(2024, 1, 15)` | `"Monday, 15 January 2024"` |
| `t` | Short time | `new DateTime(2024, 1, 15, 10, 30, 0)` | `"10:30"` |
| `T` | Long time | `new DateTime(2024, 1, 15, 10, 30, 0)` | `"10:30:00"` |
| `yyyy-MM-dd` | Custom format | `new DateTime(2024, 1, 15)` | `"2024-01-15"` |

#### DateTime Examples

```csharp fixture=format-specifiers
// ISO 8601 round-trip format (recommended for DynamoDB)
var users = await table.Users.Query(x => x.UserId == userId)
    .WithFilter($"{User.Fields.CreatedAt} > {{0:o}}", DateTime.UtcNow.AddDays(-30))
    .ToListAsync();

// Custom date format
await table.Users.Update(userId)
    .Set($"SET {User.Fields.LastLogin} = {{0:yyyy-MM-dd}}", DateTime.UtcNow)
    .UpdateAsync();

// Sortable format for range filters
var orders = await table.Orders.Query(x => x.CustomerId == customerId)
    .WithFilter($"{Order.Fields.CreatedAt} BETWEEN {{0:s}} AND {{1:s}}", startDate, endDate)
    .ToListAsync();
```

### DateOnly Format Specifiers

`DateOnly` is a .NET 6+ type representing a date without a time component. It serializes to a DynamoDB string attribute.

| Specifier | Description | Example Input | Example Output |
|-----------|-------------|---------------|----------------|
| `o` or `O` | Round-trip (ISO 8601) | `new DateOnly(2024, 12, 28)` | `"2024-12-28"` |
| `d` | Short date | `new DateOnly(2024, 12, 28)` | `"12/28/2024"` |
| `D` | Long date | `new DateOnly(2024, 12, 28)` | `"Saturday, 28 December 2024"` |
| `yyyy-MM-dd` | Custom format | `new DateOnly(2024, 12, 28)` | `"2024-12-28"` |
| `MM/dd/yyyy` | US format | `new DateOnly(2024, 12, 28)` | `"12/28/2024"` |

#### DateOnly Examples

```csharp
[DynamoDbTable("events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string EventId { get; set; } = string.Empty;

    // Default ISO 8601 format (recommended)
    [DynamoDbAttribute("eventDate")]
    public DateOnly EventDate { get; set; }
    // Serializes to: "2024-12-28"

    // Custom format
    [DynamoDbAttribute("displayDate", Format = "MM/dd/yyyy")]
    public DateOnly DisplayDate { get; set; }
    // Serializes to: "12/28/2024"
}
```

Using the entity in expressions:

```csharp fixture=format-specifiers
// In lambda expressions (the ISO 8601 default is applied automatically)
var events = await table.Events.Query(x => x.EventId == eventId)
    .WithFilter(x => x.EventDate > new DateOnly(2024, 1, 1))
    .ToListAsync();

// In format string expressions
var events2 = await table.Events.Query(x => x.EventId == eventId)
    .WithFilter($"{Event.Fields.EventDate} > {{0:o}}", new DateOnly(2024, 1, 1))
    .ToListAsync();
```

### TimeOnly Format Specifiers

`TimeOnly` is a .NET 6+ type representing a time of day without a date component. It serializes to a DynamoDB string attribute.

| Specifier | Description | Example Input | Example Output |
|-----------|-------------|---------------|----------------|
| `o` or `O` | Round-trip (ISO 8601) | `new TimeOnly(14, 30, 45)` | `"14:30:45.0000000"` |
| `t` | Short time | `new TimeOnly(14, 30, 0)` | `"14:30"` |
| `T` | Long time | `new TimeOnly(14, 30, 45)` | `"14:30:45"` |
| `HH:mm:ss` | 24-hour format | `new TimeOnly(14, 30, 45)` | `"14:30:45"` |
| `h:mm tt` | 12-hour format | `new TimeOnly(14, 30, 0)` | `"2:30 PM"` |

#### TimeOnly Examples

```csharp
[DynamoDbTable("schedules")]
public partial class Schedule
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ScheduleId { get; set; } = string.Empty;

    // Default ISO 8601 format (recommended)
    [DynamoDbAttribute("startTime")]
    public TimeOnly StartTime { get; set; }
    // Serializes to: "14:30:45.0000000"

    // Custom format
    [DynamoDbAttribute("displayTime", Format = "h:mm tt")]
    public TimeOnly DisplayTime { get; set; }
    // Serializes to: "2:30 PM"
}
```

Using the entity in expressions:

```csharp fixture=format-specifiers
// In lambda expressions
var schedules = await table.Schedules.Query(x => x.ScheduleId == scheduleId)
    .WithFilter(x => x.StartTime > new TimeOnly(9, 0, 0))
    .ToListAsync();

// In format string expressions
var schedules2 = await table.Schedules.Query(x => x.ScheduleId == scheduleId)
    .WithFilter($"{Schedule.Fields.StartTime} > {{0:o}}", new TimeOnly(9, 0, 0))
    .ToListAsync();
```


### char and TimeSpan Values

A `char` and a `TimeSpan` do not use a format specifier. They are converted to the stored form of an entity property:

| Value | Sent as | Example |
|-------|---------|---------|
| `char` | S (string), one character | `'A'` is `"A"` |
| `TimeSpan` | N (number), the tick count | `TimeSpan.FromMinutes(5)` is `3000000000` |

`[DynamoDbAttribute(Format = ...)]` on a `char` or `TimeSpan` property is a build error, see [DYNDB128](../diagnostics/DYNDB/DYNDB128.md). A `TimeSpan` argument with a specifier (`{0:c}`) is sent as the formatted text, which does not match a `TimeSpan` entity property. Leave the specifier out. The tick count compares and sorts in time order, including negative values and values of a day or more.

```csharp
[DynamoDbTable("workouts")]
public partial class Workout
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string WorkoutId { get; set; } = string.Empty;

    [DynamoDbAttribute("grade")]
    public char Grade { get; set; }

    [DynamoDbAttribute("elapsed")]
    public TimeSpan Elapsed { get; set; }
}

var table = new WorkoutsTable(client, "workouts");
var workoutId = "workout-1";
var longRun = TimeSpan.FromMinutes(5);

// PREFERRED: Lambda expression
var found = await table.Workouts.Query(x => x.WorkoutId == workoutId)
    .WithFilter(x => x.Grade == 'A' && x.Elapsed > longRun)
    .ToListAsync();

// ALTERNATIVE: Format string
var found2 = await table.Workouts.Query(x => x.WorkoutId == workoutId)
    .WithFilter("grade = {0} AND elapsed > {1}", 'A', longRun)
    .ToListAsync();
```

### Numeric Format Specifiers

Numeric values (`int`, `long`, `decimal`, `double`, and so on) are sent to DynamoDB as the Number type, and the formatted text becomes the number. Use specifiers that produce a plain decimal number (`D`, `F`, `F0`, `F4`). DynamoDB trims leading zeros from a number, so padding such as `D3` has no effect on a stored number. Specifiers that add separators, symbols or letters (`N`, `C`, `P`, `X`) or custom formats with literal text produce a value that is not a valid number. When you need that text, format the value yourself with `ToString(...)` and pass the resulting string, as in the examples below.

| Specifier | Description | Example Input | Example Output |
|-----------|-------------|---------------|----------------|
| `D` or `d` | Decimal (integers) | `42` | `"42"` |
| `D3` | Decimal with padding | `42` | `"042"` |
| `F` or `f` | Fixed-point | `123.456` | `"123.46"` |
| `F0` | No decimal places | `123.456` | `"123"` |
| `F4` | Four decimal places | `123.456` | `"123.4560"` |
| `N` or `n` | Number with separators | `1234567.89` | `"1,234,567.89"` |
| `N0` | Integer with separators | `1234567` | `"1,234,567"` |
| `C` or `c` | Currency | `123.45` | `"¤123.45"` |
| `P` or `p` | Percent | `0.1234` | `"12.34 %"` |
| `E` or `e` | Exponential | `1234.5` | `"1.234500E+003"` |
| `X` or `x` | Hexadecimal | `255` | `"FF"` |

#### Numeric Examples

```csharp fixture=format-specifiers
using System.Globalization;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Fixed-point for prices: sent as the DynamoDB number 19.99
await table.Products.Update(productId)
    .Set($"SET {Product.Fields.Price} = {{0:F2}}", 19.99m)
    .UpdateAsync();

// Percentages are stored as fractions: F2 sends the number 0.95
var metrics = await table.Metrics.Query(x => x.MetricId == metricId)
    .WithFilter($"{Metric.Fields.SuccessRate} > {{0:F2}}", 0.95)
    .ToListAsync();

// Padding, separators and symbols are text. Format the value yourself and pass the string
var sequenceKey = sequenceNumber.ToString("D10");                                // "0000000042"
var totalFormatted = 1234.56m.ToString("C", CultureInfo.GetCultureInfo("en-US")); // "$1,234.56"

await table.Orders.Update(customerId, orderId)
    .Set($"SET {Order.Fields.SequenceKey} = {{0}}, {Order.Fields.TotalFormatted} = {{1}}", sequenceKey, totalFormatted)
    .UpdateAsync();
```

### String Format Specifiers

Strings don't typically use format specifiers, but you can use standard string formatting:

```csharp fixture=format-specifiers
// Strings are used as-is (no format specifier needed)
var users = await table.Users.Query(x => x.UserId == userId)
    .WithFilter($"{User.Fields.Status} = {{0}}", "active")
    .ToListAsync();

// Case conversion (not a format specifier, but useful)
var status = "ACTIVE";
var usersLower = await table.Users.Query(x => x.UserId == userId)
    .WithFilter($"{User.Fields.Status} = {{0}}", status.ToLower())
    .ToListAsync();
```


### Boolean Values

Boolean values are converted to strings without format specifiers:

```csharp fixture=format-specifiers
// Booleans don't support format specifiers; the value is sent as a DynamoDB BOOL
var users = await table.Users.Query(x => x.UserId == userId)
    .WithFilter($"{User.Fields.IsActive} = {{0}}", true)
    .ToListAsync();

// Note: attempting to use a format specifier with a boolean throws a FormatException
// .WithFilter($"{User.Fields.IsActive} = {{0:X}}", true) // ❌ FormatException
```

### Enum Values

Enum values are converted to their string representation:

```csharp fixture=format-specifiers
public enum OrderStatus
{
    Pending,
    Processing,
    Shipped,
    Delivered
}

// Enums are converted to string names
var orders = await table.Orders.Query(x => x.CustomerId == customerId)
    .WithFilter($"{Order.Fields.Status} = {{0}}", OrderStatus.Shipped) // "Shipped"
    .ToListAsync();

// Enums don't support format specifiers
// .WithFilter($"{Order.Fields.Status} = {{0:D}}", OrderStatus.Shipped) // ❌ FormatException

// To use numeric values, cast to int first
var ordersByCode = await table.Orders.Query(x => x.CustomerId == customerId)
    .WithFilter($"{Order.Fields.StatusCode} = {{0}}", (int)OrderStatus.Shipped) // the number 2
    .ToListAsync();
```

## Custom Format Strings

You can use any valid .NET custom format string for DateTime and numeric types.

### Custom DateTime Formats

```csharp fixture=format-specifiers
using System.Globalization;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Year-month for partitioning
await table.Events.Update(eventId)
    .Set($"SET {Event.Fields.YearMonth} = {{0:yyyy-MM}}", DateTime.UtcNow) // "2024-01"
    .UpdateAsync();

// Full custom format
await table.Users.Update(userId)
    .Set($"SET {User.Fields.LastSeen} = {{0:MMM dd, yyyy HH:mm:ss}}", DateTime.UtcNow)
    // "Jan 15, 2024 10:30:00"
    .UpdateAsync();

// Unix timestamp (seconds since epoch), sent as a number
var unixTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
await table.Users.Update(userId)
    .Set($"SET {User.Fields.LastSeenUnix} = {{0}}", unixTime)
    .UpdateAsync();
```

### Custom Numeric Formats

```csharp fixture=format-specifiers
using System.Globalization;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Custom decimal places: sent as the number 1.235
await table.Products.Update(productId)
    .Set($"SET {Product.Fields.Weight} = {{0:0.000}}", 1.2345)
    .UpdateAsync();

// Leading zeros and literal text make a string, so format the value yourself
var formattedNumber = 42.ToString("INV-000000"); // "INV-000042"
await table.Invoices.Update(invoiceId)
    .Set($"SET {Invoice.Fields.FormattedNumber} = {{0}}", formattedNumber)
    .UpdateAsync();

// Conditional (sectioned) formatting also produces text
var balanceText = (-1234.56).ToString("#,##0.00;(#,##0.00);Zero", CultureInfo.InvariantCulture);
// Positive: "1,234.56", Negative: "(1,234.56)", Zero: "Zero"
await table.Accounts.Update(accountId)
    .Set($"SET {Account.Fields.BalanceText} = {{0}}", balanceText)
    .UpdateAsync();
```


## Multiple Parameters

You can use multiple parameters with different format specifiers in a single expression:

```csharp fixture=format-specifiers
// Multiple parameters with different formats
var orders = await table.Orders.Query(x => x.CustomerId == customerId)
    .WithFilter($"{Order.Fields.CreatedAt} BETWEEN {{0:o}} AND {{1:o}} AND {Order.Fields.Total} > {{2:F2}}",
                startDate, endDate, 100.00m)
    .ToListAsync();

// Complex update with multiple formats
await table.Users.Update(userId)
    .Set($"SET {User.Fields.LastLogin} = {{0:o}}, " +
         $"{User.Fields.LoginCount} = {User.Fields.LoginCount} + {{1}}, " +
         $"{User.Fields.LastIp} = {{2}}",
         DateTime.UtcNow, 1, "192.168.1.1")
    .UpdateAsync();
```

## Reserved Words and Attribute Names

When using reserved DynamoDB words, combine format specifiers with attribute name placeholders:

```csharp fixture=format-specifiers
// Alias the attribute name with a placeholder and bind it with WithAttribute
var users = await table.Users.Query(x => x.UserId == userId)
    .WithFilter($"#status = {{0}} AND {User.Fields.CreatedAt} > {{1:o}}",
                "active", DateTime.UtcNow.AddDays(-30))
    .WithAttribute("#status", User.Fields.Status)
    .ToListAsync();
```

## Error Messages and Troubleshooting

### Common Errors

#### Invalid Format Specifier

**Error Message:**
```
FormatException: Invalid format specifier 'D' for parameter at index 0. 
Boolean values do not support format strings. Format 'D' is not valid for boolean type.
```

**Cause:** Using a format specifier with a type that doesn't support it (e.g., boolean, enum).

**Solution:** Remove the format specifier or convert the value to a compatible type first.

```csharp fixture=format-specifiers
var users = await table.Users.Query(x => x.UserId == userId)
    // ❌ Wrong - boolean values do not support format specifiers
    // .WithFilter($"{User.Fields.IsActive} = {{0:D}}", true)

    // ✅ Correct
    .WithFilter($"{User.Fields.IsActive} = {{0}}", true)
    .ToListAsync();
```

#### Invalid Parameter Index

**Error Message:**
```
FormatException: Format string contains invalid parameter indices: -1. 
Parameter indices must be non-negative integers.
```

**Cause:** Using negative or non-numeric parameter indices.

**Solution:** Use zero-based positive integers for parameter indices.

```csharp fixture=format-specifiers
var users = await table.Users.Query(x => x.UserId == userId)
    // ❌ Wrong - negative index
    // .WithFilter($"{User.Fields.Status} = {{-1}}", "active")

    // ✅ Correct
    .WithFilter($"{User.Fields.Status} = {{0}}", "active")
    .ToListAsync();
```

#### Not Enough Arguments

**Error Message:**
```
ArgumentException: Format string references parameter index 2 but only 2 arguments were provided. 
Ensure you have enough arguments for all parameter placeholders.
```

**Cause:** Format string references more parameters than provided.

**Solution:** Ensure the number of arguments matches the highest parameter index + 1.

```csharp fixture=format-specifiers
var users = await table.Users.Query(x => x.UserId == userId)
    // ❌ Wrong - references {0}, {1}, {2} but only provides 2 arguments
    // .WithFilter($"{User.Fields.Status} = {{0}} AND {User.Fields.LastIp} = {{1}} AND {User.Fields.LoginCount} = {{2}}",
    //             "active", "192.168.1.1")

    // ✅ Correct
    .WithFilter($"{User.Fields.Status} = {{0}} AND {User.Fields.LastIp} = {{1}} AND {User.Fields.LoginCount} = {{2}}",
                "active", "192.168.1.1", 5)
    .ToListAsync();
```


#### Unmatched Braces

**Error Message:**
```
FormatException: Format string contains unmatched braces. 
Each '{' must have a corresponding '}'.
```

**Cause:** Missing opening or closing brace in the format string.

**Solution:** Ensure all braces are properly paired. The library has no escape for literal braces: every `{...}` in the format string is read as a placeholder, so pass text that contains braces as an argument value.

```csharp fixture=format-specifiers
var users = await table.Users.Query(x => x.UserId == userId)
    // ❌ Wrong - missing closing brace
    // .WithFilter($"{User.Fields.LastIp} = {{0", "192.168.1.1")

    // ✅ Correct
    .WithFilter($"{User.Fields.LastIp} = {{0}}", "192.168.1.1")
    .ToListAsync();
```

#### Invalid Custom Format

**Error Message:**
```
FormatException: Input string was not in a correct format.
```

**Cause:** Using a format string that .NET rejects for the value type (for example `Q` for a `DateTime`). The message comes from .NET. Most letters outside the format tables are accepted as literal text or as other specifiers (for example `xyz` is valid for a `DateTime`), so check the output rather than relying on an exception.

**Solution:** Use valid .NET format strings for the value type.

```csharp fixture=format-specifiers
var users = await table.Users.Query(x => x.UserId == userId)
    // ❌ Wrong - 'Q' is not a valid DateTime format
    // .WithFilter($"{User.Fields.CreatedAt} > {{0:Q}}", DateTime.UtcNow)

    // ✅ Correct - use a valid format
    .WithFilter($"{User.Fields.CreatedAt} > {{0:yyyy-MM-dd}}", DateTime.UtcNow)
    .ToListAsync();
```

## Best Practices

### 1. Use ISO 8601 for Dates

For sortable date comparisons, use ISO 8601 formats:

```csharp fixture=format-specifiers
// ✅ Recommended - ISO 8601 round-trip format
var recent = await table.Users.Query(x => x.UserId == userId)
    .WithFilter($"{User.Fields.CreatedAt} > {{0:o}}", DateTime.UtcNow)
    .ToListAsync();

// ✅ Also good - sortable format
var recentSortable = await table.Users.Query(x => x.UserId == userId)
    .WithFilter($"{User.Fields.CreatedAt} > {{0:s}}", DateTime.UtcNow)
    .ToListAsync();

// ❌ Avoid - not sortable ("01/15/2024")
var recentShortDate = await table.Users.Query(x => x.UserId == userId)
    .WithFilter($"{User.Fields.CreatedAt} > {{0:d}}", DateTime.UtcNow)
    .ToListAsync();
```

### 2. Use Fixed Decimal Places for Money

Always specify decimal places for monetary values:

```csharp fixture=format-specifiers
// ✅ Recommended
await table.Orders.Update(customerId, orderId)
    .Set($"SET {Order.Fields.Total} = {{0:F2}}", 19.99m)
    .UpdateAsync();

// ❌ Avoid - inconsistent precision
await table.Orders.Update(customerId, orderId)
    .Set($"SET {Order.Fields.Total} = {{0}}", 19.99m)
    .UpdateAsync();
```

### 3. Pad Numbers Yourself When a String Must Sort

A number stored as a DynamoDB Number sorts numerically and DynamoDB trims leading zeros, so padding a number has no effect. Zero-pad only values that are stored as strings, and pad them before passing them to the expression:

```csharp fixture=format-specifiers
// ✅ Recommended - pad before sending, so the string sorts correctly
var sequenceKey = sequenceNumber.ToString("D10");
await table.Orders.Update(customerId, orderId)
    .Set($"SET {Order.Fields.SequenceKey} = {{0}}", sequenceKey)
    .UpdateAsync();
// Results: "0000000001", "0000000002", "0000000010"

// ❌ Avoid - an unpadded number sent as a string sorts incorrectly
await table.Orders.Update(customerId, orderId)
    .Set($"SET {Order.Fields.SequenceKey} = {{0}}", sequenceNumber.ToString())
    .UpdateAsync();
// Results: "1", "10", "2" (wrong order)
```

### 4. Be Consistent with Formats

Use the same format specifier throughout your application for the same type of data:

```csharp fixture=format-specifiers
// ✅ Recommended - consistent timestamp format
public static class DateFormats
{
    public const string Timestamp = "o"; // ISO 8601
}

var recent = await table.Users.Query(x => x.UserId == userId)
    .WithFilter($"{User.Fields.CreatedAt} > {{0:{DateFormats.Timestamp}}}", date)
    .ToListAsync();

await table.Users.Update(userId)
    .Set($"SET {User.Fields.LastLogin} = {{0:{DateFormats.Timestamp}}}", DateTime.UtcNow)
    .UpdateAsync();
```

## Mixing with Manual Parameters

You can mix expression formatting with manual parameter binding:

```csharp fixture=format-specifiers
// Combine both approaches
var users = await table.Users.Query(x => x.UserId == userId)
    .WithFilter($"{User.Fields.CreatedAt} > {{0:o}} AND {User.Fields.Status} = :status",
                DateTime.UtcNow.AddDays(-30))
    .WithValue(":status", "active")
    .ToListAsync();
```

## Format Property on DynamoDbAttribute

### Overview

You can specify a default format for a property using the `Format` property on `[DynamoDbAttribute]`. This format is automatically applied when the property is used in LINQ expressions, ensuring consistent formatting without repeating format specifiers.

### Basic Usage

```csharp
[DynamoDbTable("transactions")]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string TransactionId { get; set; } = string.Empty;
    
    // Format applied automatically in LINQ expressions
    [DynamoDbAttribute("created_at", Format = "o")]
    public DateTime CreatedAt { get; set; }
    
    [DynamoDbAttribute("amount", Format = "F2")]
    public decimal Amount { get; set; }
    
    [DynamoDbAttribute("sequence", Format = "D10")]
    public int Sequence { get; set; }
}
```

### Automatic Format Application

When you use a property with a Format in a LINQ expression, the format is automatically applied:

```csharp fixture=format-specifiers
// Format "o" is automatically applied to CreatedAt
var transactions = await table.Transactions.Query(x => x.TransactionId == txId)
    .WithFilter(x => x.CreatedAt > DateTime.UtcNow.AddDays(-30))
    .ToListAsync();
// Generates: created_at > "2024-01-15T10:30:00.0000000Z"

// Format "F2" is automatically applied to Amount
var highValue = await table.Transactions.Query(x => x.TransactionId == txId)
    .WithFilter(x => x.Amount > 1000.00m)
    .ToListAsync();
// Generates: amount > "1000.00"
```

### When Format is Applied

The Format property is applied:
- ✅ In lambda expressions (`Query(x => ...)`, `Where(x => ...)`, `WithFilter(x => ...)`)
- ❌ NOT in string-based expressions (use format specifiers instead)
- ❌ NOT during serialization/deserialization (only in query expressions)

### Format vs Format Specifiers

```csharp fixture=format-specifiers
// LINQ expression - the Format = "o" declared on Transaction.CreatedAt is applied automatically
var viaLambda = await table.Transactions.Query(x => x.TransactionId == txId)
    .WithFilter(x => x.CreatedAt > date)
    .ToListAsync();

// String expression - use a format specifier
var viaFormatString = await table.Transactions.Query(x => x.TransactionId == txId)
    .WithFilter($"{Transaction.Fields.CreatedAt} > {{0:o}}", date)
    .ToListAsync();
```

### Benefits

1. **Consistency**: Format is defined once and applied everywhere
2. **Less Repetition**: No need to specify format in every query
3. **Early Failure**: An invalid format string throws a `FormatException` when the expression is translated, before the request is sent
4. **Maintainability**: Change format in one place

### Migration Example

```csharp fixture=format-specifiers
// Before - format specifier in every query
await table.Transactions.Query(x => x.TransactionId == txId)
    .WithFilter($"{Transaction.Fields.CreatedAt} > {{0:o}}", date)
    .ToListAsync();

await table.Transactions.Query(x => x.TransactionId == txId)
    .WithFilter($"{Transaction.Fields.CreatedAt} BETWEEN {{0:o}} AND {{1:o}}", startDate, endDate)
    .ToListAsync();

// After - the format is declared once on the attribute (see the Transaction entity above)
// and applied automatically in LINQ expressions
await table.Transactions.Query(x => x.TransactionId == txId)
    .WithFilter(x => x.CreatedAt > date)
    .ToListAsync();

await table.Transactions.Query(x => x.TransactionId == txId)
    .WithFilter(x => x.CreatedAt.Between(startDate, endDate))
    .ToListAsync();
```

## See Also

- [Expression Formatting Guide](../core-features/ExpressionFormatting.md)
- [LINQ Expressions](../core-features/LinqExpressions.md)
- [Attribute Reference](AttributeReference.md)
- [Basic Operations](../core-features/BasicOperations.md)
- [Querying Data](../core-features/QueryingData.md)
- [Manual Patterns](../advanced-topics/ManualPatterns.md)

