# Format Strings Guide

## Overview

Format strings in Oproto.FluentDynamoDb allow you to control how property values are serialized to and deserialized from DynamoDB. By specifying a format string in the `DynamoDbAttribute`, you can ensure consistent data representation across all operations (PutItem, UpdateItem, Query, Scan, etc.).

## When to Use Format Strings

Format strings are particularly useful for:

- **DateTime values**: Store dates in a specific format (e.g., date-only, ISO 8601)
- **Decimal/Double values**: Control decimal precision (e.g., always 2 decimal places)
- **Integer values**: Apply zero-padding for sortable numeric strings
- **Consistency**: Ensure the same format is used across all DynamoDB operations

## Common Format Patterns

### DateTime Formats

```csharp
public class Event
{
    // ISO 8601 format with timezone (recommended for timestamps)
    [DynamoDbAttribute("created_at", Format = "o")]
    public DateTime CreatedAt { get; set; }
    
    // Date only (no time component)
    [DynamoDbAttribute("event_date", Format = "yyyy-MM-dd")]
    public DateTime EventDate { get; set; }
    
    // Custom date-time format
    [DynamoDbAttribute("scheduled", Format = "yyyy-MM-dd HH:mm:ss")]
    public DateTime ScheduledTime { get; set; }
    
    // Month and year only
    [DynamoDbAttribute("billing_period", Format = "yyyy-MM")]
    public DateTime BillingPeriod { get; set; }
}
```

**Common DateTime Format Strings:**
- `"o"` - ISO 8601 round-trip format (e.g., "2024-03-15T14:30:00.0000000Z")
- `"yyyy-MM-dd"` - Date only (e.g., "2024-03-15")
- `"yyyy-MM-ddTHH:mm:ss"` - ISO 8601 without milliseconds
- `"MM/dd/yyyy"` - US date format (e.g., "03/15/2024")
- `"yyyy-MM"` - Year and month (e.g., "2024-03")

### Literal Characters in a Format

The `Format` is the format string itself, however the C# string literal is written. In a custom date and time format a backslash makes the next character literal (`\Z` is a literal `Z`), and a character in single or double quotes is literal too. A regular string literal needs the backslash twice and a verbatim string once. Both give the same format, and it is used for the write, the read and the error messages.

```csharp
public class Heartbeat
{
    // Regular literal: the format is yyyy-MM-ddTHH:mm:ss\Z, written as 2024-03-15T14:30:00Z
    [DynamoDbAttribute("seen_at", Format = "yyyy-MM-ddTHH:mm:ss\\Z")]
    public DateTime SeenAt { get; set; }

    // Verbatim literal: the same format
    [DynamoDbAttribute("seen_again_at", Format = @"yyyy-MM-ddTHH:mm:ss\Z")]
    public DateTime SeenAgainAt { get; set; }

    // A quoted literal: written as 14h30
    [DynamoDbAttribute("seen_time", Format = "HH\"h\"mm")]
    public TimeOnly SeenTime { get; set; }
}
```

A key specifier takes the same text: `[Computed("DAY#{Day:yyyy-MM-ddTHH:mm:ss\\Z}#{Marker}")]`.

### Decimal and Double Formats

```csharp
public class Product
{
    // Fixed 2 decimal places (e.g., "19.99")
    [DynamoDbAttribute("price", Format = "F2")]
    public decimal Price { get; set; }
    
    // Fixed 4 decimal places for precision (e.g., "0.0025")
    [DynamoDbAttribute("tax_rate", Format = "F4")]
    public decimal TaxRate { get; set; }
    
    // Number format with thousand separators (e.g., "1,234.56")
    [DynamoDbAttribute("total", Format = "N2")]
    public decimal Total { get; set; }
    
    // Percentage format (e.g., "25.50 %")
    [DynamoDbAttribute("discount", Format = "P2")]
    public double DiscountRate { get; set; }
}
```

**Common Numeric Format Strings:**
- `"F2"` - Fixed-point with 2 decimal places
- `"F4"` - Fixed-point with 4 decimal places
- `"N2"` - Number format with thousand separators and 2 decimals
- `"P2"` - Percentage format with 2 decimal places
- `"E2"` - Scientific notation with 2 decimal places

### Integer Formats

```csharp
public class Order
{
    // Zero-padded to 8 digits (e.g., "00001234")
    [DynamoDbAttribute("order_id", Format = "D8")]
    public int OrderId { get; set; }
    
    // Zero-padded to 5 digits (e.g., "00042")
    [DynamoDbAttribute("sequence", Format = "D5")]
    public int SequenceNumber { get; set; }
    
    // Hexadecimal format (e.g., "FF")
    [DynamoDbAttribute("flags", Format = "X2")]
    public int Flags { get; set; }
}
```

**Common Integer Format Strings:**
- `"D5"` - Zero-padded to 5 digits
- `"D8"` - Zero-padded to 8 digits
- `"X"` - Hexadecimal (uppercase)
- `"x"` - Hexadecimal (lowercase)

A number with a `Format` is stored as a string (S), not as a number (N). This holds for a table key and an index key too: `CreateTableAsync` declares a key property that has a `Format` as `S`, and the key metadata of the entity, its projections and its keys-only records says `S`. Number keys without a `Format` are `N`.

## Type-Specific Formatting Examples

### DateTime Formatting

```csharp
public class Event
{
    [DynamoDbAttribute("created_at", Format = "o")]
    public DateTime CreatedAt { get; set; }

    [DynamoDbAttribute("event_date", Format = "yyyy-MM-dd")]
    public DateTime EventDate { get; set; }

    [DynamoDbAttribute("scheduled", Format = "yyyy-MM-dd HH:mm:ss")]
    public DateTime ScheduledTime { get; set; }
}

var entity = new Event
{
    CreatedAt = new DateTime(2024, 3, 15, 14, 30, 0, DateTimeKind.Utc),
    EventDate = new DateTime(2024, 3, 15),
    ScheduledTime = new DateTime(2024, 3, 15, 14, 30, 0)
};

// Stored in DynamoDB as:
// created_at: "2024-03-15T14:30:00.0000000Z"
// event_date: "2024-03-15"
// scheduled: "2024-03-15 14:30:00"
```

### Decimal Formatting

```csharp
public class Product
{
    [DynamoDbAttribute("price", Format = "F2")]
    public decimal Price { get; set; }

    [DynamoDbAttribute("tax_rate", Format = "F4")]
    public decimal TaxRate { get; set; }

    [DynamoDbAttribute("total", Format = "N2")]
    public decimal Total { get; set; }
}

var product = new Product
{
    Price = 19.99m,
    TaxRate = 0.0825m,
    Total = 1234.56m
};

// Stored in DynamoDB as:
// price: "19.99"
// tax_rate: "0.0825"
// total: "1,234.56"
```

### Integer Formatting

```csharp
public class Order
{
    [DynamoDbAttribute("order_id", Format = "D8")]
    public int OrderId { get; set; }

    [DynamoDbAttribute("sequence", Format = "D5")]
    public int SequenceNumber { get; set; }

    [DynamoDbAttribute("flags", Format = "X2")]
    public int Flags { get; set; }
}

var order = new Order
{
    OrderId = 1234,
    SequenceNumber = 42,
    Flags = 255
};

// Stored in DynamoDB as:
// order_id: "00001234"
// sequence: "00042"
// flags: "FF"
```

## Combining Format Strings with DateTime Kind

Format strings can be combined with `DateTimeKind` for complete control over timezone handling and string representation:

```csharp
public class Audit
{
    // Store as UTC with ISO 8601 format
    [DynamoDbAttribute("timestamp", DateTimeKind = DateTimeKind.Utc, Format = "o")]
    public DateTime Timestamp { get; set; }
    
    // Store as UTC date-only
    [DynamoDbAttribute("audit_date", DateTimeKind = DateTimeKind.Utc, Format = "yyyy-MM-dd")]
    public DateTime AuditDate { get; set; }
}
```

A property with `Format = "o"` reads any ISO 8601 round-trip text, with any number of fraction digits, `Z` or an offset (the text that JavaScript, Python and Go write). Any other format is parsed exactly. See [What a stored text becomes](datetime-kind-guide.md#what-a-stored-text-becomes).

### Zone Behavior of DateTime Patterns
A `Format` runs after the declared kind has converted the value, and it decides whether any zone is written. Some patterns write a zone by themselves, and one converts the value. The stored text of a `Local` or `Unspecified` clock can then say something the value does not have. The table shows what each pattern writes for the clock 09:30 on a machine in UTC-6, where the `Local` value is the instant 15:30Z:
| Pattern | Writes | Truthful for |
|---------|--------|--------------|
| `o`, `O` | the zone of the value: `Z`, the offset, or nothing for `Unspecified` | every declared kind |
| `yyyy-MM-ddTHH:mm:ssK` | the same zone, in a custom pattern | every declared kind |
| `yyyy-MM-ddTHH:mm:sszzz` | an offset: the real one for `Utc` and `Local`, the offset of the machine for `Unspecified` | `Utc`, `Local` |
| `u` | the clock and a literal `Z`, with no conversion | `Utc` |
| `r`, `R` | the clock and a literal `GMT`, with no conversion | `Utc` |
| a literal `Z`, `GMT` or `UTC` word in a custom pattern (`yyyy-MM-ddTHH:mm:ssZ`, `'GMT'`) | the same word as written, with no conversion | `Utc` |
| `U` | the clock converted to UTC (an `Unspecified` value as local time), with no zone | `Utc` |
| `s`, `yyyy-MM-dd`, `yyyy-MM-ddTHH:mm:ss` and the other patterns without a zone | the clock | `Utc` by convention, and `Unspecified` |
With a declared `Local` property and `u`, the stored text is `2025-03-04 09:30:00Z` for the instant 15:30Z. A reader in another language takes it as 09:30 UTC and is six hours wrong, and the .NET read does not show it. A bare `Z` is not a .NET format specifier, so it is copied as a literal and is the same as `'Z'`.
In a custom pattern a literal counts as a zone claim only when a whole word of it (a run of letters) is `Z`, `GMT` or `UTC`, in any case: `'fizz'`, `'Butcher'`, `'Pizza'` and `'Zulu'` are not claims. A bare word is read by .NET as format specifiers: bare `fizz` is a fraction digit, a literal `i` and an offset. A literal that spells another zone name (`'CET'`) is not detected, and neither is `'ZZ'`.
`DateTimeEnforcement.Declared` reports the false claims as [DYNDB152](../diagnostics/DYNDB/DYNDB152.md) and a `Local` clock that loses its zone as [DYNDB154](../diagnostics/DYNDB/DYNDB154.md). The same rules apply to the specifier of a placeholder of a `[Computed]` key (`{Day:u}`), where the value is never converted. See the [DateTime Kind Guide](datetime-kind-guide.md#what-declared-reports).
```csharp
[DynamoDbTable("Readings", DateTimeEnforcement = DateTimeEnforcement.Declared)]
public partial class Reading
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ReadingId { get; set; } = string.Empty;
    // The zone is true for every kind: o and K write the zone of the value
    [DynamoDbAttribute("taken_at", DateTimeKind = DateTimeKind.Local, Format = "o")]
    public DateTime TakenAt { get; set; }
    // u writes a literal Z, which is true for a Utc value
    [DynamoDbAttribute("synced_at", DateTimeKind = DateTimeKind.Utc, Format = "u")]
    public DateTime SyncedAt { get; set; }
}
```
## Format Strings in Update Expressions

Format strings are automatically applied in update expressions, ensuring consistency across all operations:

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;

    [DynamoDbAttribute("price", Format = "F2")]
    public decimal Price { get; set; }

    [DynamoDbAttribute("updated_at", Format = "o")]
    public DateTime UpdatedAt { get; set; }
}

// Format is applied automatically
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel
    {
        Price = 29.99m,  // Formatted as "29.99" (F2)
        UpdatedAt = DateTime.UtcNow  // Formatted as ISO 8601 (o)
    })
    .UpdateAsync();
```

## Performance Considerations

### Formatting Overhead

Format string application has minimal performance impact:

- **Serialization**: <1% overhead compared to default ToString()
- **Deserialization**: <2% overhead compared to default parsing
- **Memory**: No additional allocations beyond the formatted string

### Best Practices

1. **Use InvariantCulture**: All formatting uses `CultureInfo.InvariantCulture` automatically for consistency. A `DateOnly` or `TimeOnly` without a specifier is written as `yyyy-MM-dd` or `HH:mm:ss.fffffff`, in a format string and in a PartiQL parameter. A specifier such as `{0:dd.MM.yyyy}` requests another text and is applied with the invariant culture. A string that you formatted yourself is stored as it is, so format it with `CultureInfo.InvariantCulture`. An entity property that is read through the mapper needs the same text as its declared `Format`.
2. **Cache Format Strings**: Format strings are compile-time constants, so no runtime caching is needed
3. **Avoid Complex Formats**: Simple format strings (e.g., "F2", "yyyy-MM-dd") are faster than complex ones
4. **Consider Storage Size**: Formatted strings may be longer than binary representations

### Benchmarks

```
Operation                    | Without Format | With Format | Overhead
-----------------------------|----------------|-------------|----------
DateTime Serialization       | 125 ns         | 130 ns      | 4%
Decimal Serialization        | 85 ns          | 88 ns       | 3.5%
Integer Serialization        | 45 ns          | 47 ns       | 4.4%
DateTime Deserialization     | 180 ns         | 195 ns      | 8.3%
Decimal Deserialization      | 120 ns         | 128 ns      | 6.7%
```

## Troubleshooting Format Errors

### Invalid Format String

**Error:**
```
FormatException: Invalid format string 'DD-MM-YYYY' for property 'CreatedDate' 
(DynamoDB attribute: 'created_date') of type 'DateTime'.
```

**Solution:**
- Use lowercase for day/month/year: `"dd-MM-yyyy"` instead of `"DD-MM-YYYY"`
- Refer to [.NET DateTime format strings](https://learn.microsoft.com/en-us/dotnet/standard/base-types/standard-date-and-time-format-strings)

### Parsing Failure

**Error:**
```
DynamoDbMappingException: Failed to parse DateTime value '2024-13-45' for property 
'CreatedDate' using format 'yyyy-MM-dd'.
```

**Solution:**
- Verify the stored value matches the format string
- Check for data corruption or manual edits to DynamoDB items
- Ensure all code paths use the same format string

### Type Mismatch

**Error:**
```
error DYNDB145: Property 'Name' of type 'string' has Format 'F2', but a string has no format string; remove the Format
```

**Solution:**
- A format string applies to numbers, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly` and enums. A `string`, `Guid`, `Ulid`, `bool` and `byte[]` have none ([DYNDB145](../diagnostics/DYNDB/DYNDB145.md)), and neither do `char` and `TimeSpan` ([DYNDB128](../diagnostics/DYNDB/DYNDB128.md))
- Remove the `Format` parameter from those properties

## Migration from Unformatted Data

If you're adding format strings to existing properties with data already in DynamoDB:

### Option 1: Gradual Migration

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;

    // Add format string but handle both formats during deserialization
    [DynamoDbAttribute("price", Format = "F2")]
    public decimal Price { get; set; }

    // Custom deserialization logic to handle old format
    public static Product FromDynamoDbWithMigration(Dictionary<string, AttributeValue> item)
    {
        var product = FromDynamoDb<Product>(item);

        // Handle old format if needed
        if (item.TryGetValue("price", out var priceAttr))
        {
            if (decimal.TryParse(priceAttr.S, out var price))
            {
                product.Price = price;
            }
        }

        return product;
    }
}
```

### Option 2: Data Migration Script

```csharp
[DynamoDbTable("products")]
[Scannable]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;

    [DynamoDbAttribute("price", Format = "F2")]
    public decimal Price { get; set; }
}

// Scan all items and update with new format
var items = await table.Products.Scan().ToListAsync();
foreach (var item in items)
{
    await table.Products.Update(item.ProductId)
        .Set(x => new ProductUpdateModel
        {
            Price = item.Price  // Will be reformatted automatically
        })
        .UpdateAsync();
}
```

### Option 3: Accept Both Formats

For read-heavy workloads, you can accept both formats during deserialization and gradually migrate data as items are updated.

## Format Strings in Computed Keys

Computed keys combine multiple source properties into a single DynamoDB attribute. You can use .NET format specifiers inside the `[Computed]` attribute's format string to control how each source value is rendered in the resulting key.

### Named Placeholders (Recommended)

Named placeholders reference source properties by name directly in the format string, making the key definition self-documenting:

```csharp
[DynamoDbTable("Events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("ENTRY#{Date:yyyy-MM-dd}")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("SEQ#{Sequence:D4}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted(nameof(Pk), 0)]
    public DateOnly Date { get; set; }

    [Extracted(nameof(Sk), 0)]
    public int Sequence { get; set; }
}

// Date = 2024-03-15, Sequence = 7
// Pk: "ENTRY#2024-03-15"
// Sk: "SEQ#0007"
```

Named placeholders support the same format specifiers as positional placeholders. The source generator resolves property names at compile time, providing immediate feedback on typos.

For multi-property keys, named placeholders eliminate the need to correlate positional indices with property names:

```csharp
// Named — each placeholder is self-documenting
[Computed("INVOICE#{InvoiceNumber}#LINE#{LineNumber}")]
public string Sk { get; set; } = string.Empty;
```

### Positional Placeholders (Also Supported)

Positional placeholders use zero-based indices with source properties listed separately in the constructor:

```csharp
[DynamoDbTable("Events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed(nameof(Date), Format = "ENTRY#{0:yyyy-MM-dd}")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed(nameof(Sequence), Format = "SEQ#{0:D4}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted(nameof(Pk), 0)]
    public DateOnly Date { get; set; }

    [Extracted(nameof(Sk), 0)]
    public int Sequence { get; set; }
}
```

Both named and positional syntax produce identical output. Existing code using positional placeholders continues to work without changes.

### Named vs Positional Comparison

| Syntax | Example | Pros |
|--------|---------|------|
| Named (Recommended) | `[Computed("INVOICE#{InvoiceNumber}#LINE#{LineNumber}")]` | Self-documenting, no index bookkeeping |
| Positional | `[Computed("InvoiceNumber", "LineNumber", Format = "INVOICE#{0}#LINE#{1}")]` | Familiar to users of `string.Format` |

### Common Format Specifiers in Computed Keys

| Type | Specifier | Input | Output |
|------|-----------|-------|--------|
| DateOnly / DateTime | `{Date:yyyy-MM-dd}` | `2024-03-15` | `2024-03-15` |
| DateTime | `{Time:HH:mm:ss}` | `14:30:00` | `14:30:00` |
| int | `{Seq:D4}` | `7` | `0007` |
| int | `{Id:D8}` | `42` | `00000042` |
| decimal | `{Amount:F2}` | `3.5` | `3.50` |

> **See Also:** [Computed Field Format Specifiers](ComputedFieldFormatSpecifiers.md) for detailed coverage of format specifier behavior, precedence rules, and source property format fallback.

---

## Advanced Scenarios

### Custom Format Providers

Currently, only `CultureInfo.InvariantCulture` is supported. Custom format providers may be added in a future version.

### Conditional Formatting

Format strings are applied unconditionally. For conditional formatting, use computed properties:

```csharp
using System.Globalization;
using Oproto.FluentDynamoDb.Attributes;

public class Product
{
    [DynamoDbAttribute("price_display")]
    public string PriceDisplay => Price.ToString("C2", CultureInfo.CurrentCulture);
    
    [DynamoDbAttribute("price", Format = "F2")]
    public decimal Price { get; set; }
}
```

### Format Validation at Compile Time

The source generator validates format strings at compile time where possible, but some invalid formats may only be detected at runtime.

## See Also

- [Computed Field Format Specifiers](ComputedFieldFormatSpecifiers.md) - Detailed coverage of format specifiers in computed keys
- [DateTime Kind Guide](datetime-kind-guide.md) - Timezone handling for DateTime properties
- [DynamoDbAttribute API Reference](../reference/AttributeReference.md#dynamodbattribute) - Complete attribute documentation
- [.NET Format Strings](https://learn.microsoft.com/en-us/dotnet/standard/base-types/formatting-types) - Official .NET formatting documentation
