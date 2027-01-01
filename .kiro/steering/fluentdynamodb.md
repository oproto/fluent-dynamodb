# FluentDynamoDb API Reference
# Updated 2026-08-18
Compact reference for Oproto.FluentDynamoDb API patterns.

## Setup & DI

```csharp
// ASP.NET Core DI
services.AddSingleton<IAmazonDynamoDB>(new AmazonDynamoDBClient());
services.AddSingleton(sp => new MyTable(
    sp.GetRequiredService<IAmazonDynamoDB>(), "TableName", 
    new FluentDynamoDbOptions().WithLogger(new MicrosoftExtensionsLoggingAdapter(sp.GetRequiredService<ILoggerFactory>()))));

// Manual instantiation
var table = new MyTable(new AmazonDynamoDBClient(), "TableName", new FluentDynamoDbOptions());

// Options
var options = new FluentDynamoDbOptions()
    .WithLogger(logger)
    .WithBlobStorage(new S3BlobProvider(...))                    // Default provider
    .WithBlobStorage("images", new S3BlobProvider(...))          // Named provider for [BlobStorage(Provider = "images")]
    .WithEncryption(new AwsEncryptionSdkFieldEncryptor(...))
    .UseConsistentRead(true);

// Per-property blob provider: use [BlobStorage(Provider = "name")] to route
// individual properties to specific named providers registered above.
```

## Entity Definition

```csharp
// Basic entity (PK only)
[DynamoDbTable("Users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}

// Composite key (PK + SK)
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;
}

// Constant key — expression-body syntax (fixed value, no parameter needed)
[DynamoDbTable("Customers")]
public partial class Customer
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk => "PROFILE";  // Constant key: Keys.Sk returns "PROFILE", Get(pk) omits SK param
}

// Constant key — read-only auto-property syntax
[DynamoDbTable("Config")]
public partial class AppConfig
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; } = "APP_CONFIG";  // Constant key: parameterless Get()/Delete()/Update()
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; } = "SETTINGS";
}

// GSI/LSI
[GsiPartitionKey("gsi1")]
[DynamoDbAttribute("gsi1pk")]
public string CategoryId { get; set; }

[GsiSortKey("gsi1")]
[DynamoDbAttribute("gsi1sk")]
public string CategorySort { get; set; }

[LsiSortKey("lsi1")]
[DynamoDbAttribute("createdAt")]
public DateTime CreatedAt { get; set; }

// GSI/LSI with custom property names
[GsiPartitionKey("status-index", Name = "StatusIndex")]
[DynamoDbAttribute("status")]
public string Status { get; set; }

// Type-based table reference (compile-time safe)
[DynamoDbTable(typeof(MyCustomTable))]
public partial class Order { ... }

// Define the table class as partial
public partial class MyCustomTable { }

// Scannable (required for Scan operations)
[DynamoDbTable("Logs")]
[Scannable]
public partial class LogEntry { ... }

// DateOnly and TimeOnly types (.NET 6+)
[DynamoDbTable("Events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    
    // Default ISO 8601 format: "2024-12-28"
    [DynamoDbAttribute("eventDate")]
    public DateOnly EventDate { get; set; }
    
    // Custom format: "12/28/2024"
    [DynamoDbAttribute("displayDate", Format = "MM/dd/yyyy")]
    public DateOnly DisplayDate { get; set; }
    
    // Default ISO 8601 format: "14:30:45.0000000"
    [DynamoDbAttribute("startTime")]
    public TimeOnly StartTime { get; set; }
    
    // Custom format: "2:30 PM"
    [DynamoDbAttribute("displayTime", Format = "h:mm tt")]
    public TimeOnly DisplayTime { get; set; }
    
    // Collections supported
    [DynamoDbAttribute("availableDates")]
    public List<DateOnly> AvailableDates { get; set; } = new();
}
```

`char`, `TimeSpan` (also nullable, and `List<char>`/`List<TimeSpan>`): `char` is stored as a one-character `S`, `TimeSpan` as its tick count in an `N`, so a `TimeSpan` sort key, `Between`, `<` and `>` follow time order. No `Format` (DYNDB128) and no key `Prefix` (DYNDB129, see Key Handling & Prefixes). `HashSet<char>` and `HashSet<TimeSpan>` are not supported (DYNDB106). In a computed key a `TimeSpan` component is its tick count as text, which sorts as text; use a bare `TimeSpan` key when order matters. A key part cannot be nullable: a bare `int?`, `Guid?` or `DateTime?` partition or sort key, a nullable value-type component of a computed key and a `string?` component of a computed pk/sk are error DYNDB132 (`string?` in a computed index key, and a `string?` bare key, still compile).

A `Format` is applied to a number, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly` or enum property; on a `string`, `Guid`, `Ulid`, `bool` or `byte[]` property it is error DYNDB145. The `Format` text is the format string itself: a backslash, a quote or a brace in it works in a regular or verbatim literal and in a computed key specifier (`"yyyy-MM-ddTHH:mm:ss\\Z"` and `@"yyyy-MM-ddTHH:mm:ss\Z"` are one format). A number key with a `Format` is stored as text, so its key attribute type is `S` (`CreateTableAsync` and the metadata say so); an `sbyte` key is `N`. On an `[Encrypted]` property the `Format` is applied before encryption for those same types (a Put and an update encrypt the same text, except that for a `DateTime` with a declared `DateTimeKind` a Put converts to the declared kind first and an update formats the value as it is) and ignored for `string`, `Guid`, `bool` and `byte[]`; the reader parses the text of the `Format` exactly and falls back to the invariant text of earlier 1.2 builds (1.1.1 culture text is DataMigration group 1; see the encryption guide, "A `Format` on an Encrypted Property").

`DateTimeEnforcement` (`Lenient` default, `Declared`, `Strict`) is a named argument of `[DynamoDbAttribute]` (one property), `[Extracted]` (one key component), `[DynamoDbTable]` and `[DynamoDbEntity]` (the default of the entity or nested type; a nested type does not inherit its parent's). `Declared` warns about a `DateTime` with no `DateTimeKind` (DYNDB148). `Strict` makes that error DYNDB149, makes a `Format` that writes a false zone error DYNDB153, and when an entity writes a `DateTime` (scalar, `DateTime?`, `[Encrypted]`, list element, map value, `[TimeToLive]` as `Unspecified` only, typed bare-key parameter) requires `Kind` to equal the declared kind, else `DynamoDbMappingException` before any request (`DateTime.Now` fails for `Utc`: convert with `ToUniversalTime()`). The values of lambda conditions, filters, key conditions and updates are checked the same way (`ExpressionTranslationException` when `Where`, `WithFilter` or `Set` is called, before any request). A `DateTime` key component declares its kind on `[Extracted("Pk", 0, DateTimeKind = DateTimeKind.Utc)]` (an assertion, never a conversion; a missing declaration is DYNDB149 in `Strict`). A key text without a specifier ends in a literal `Z`, so a `Local` or `Unspecified` component without one is error DYNDB151 (warning DYNDB150 in `Declared`); `Keys.Pk/Sk`, the typed `Get`/`Delete`/`Update` and `Put` then require the declared `Kind` (`ArgumentException` with the parameter name, `DynamoDbMappingException` in `Put`), so the same moment can get another key text and old items are not found (re-key them). An update into a nested map and one element of a list in a condition are not checked.
```csharp
[DynamoDbTable("Orders", DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class StrictOrder
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("created_at", DateTimeKind = DateTimeKind.Utc)] public DateTime CreatedAt { get; set; }
}
```

A list property can be declared as `List<T>`, `IList<T>`, `ICollection<T>`, `IEnumerable<T>`, `IReadOnlyList<T>` or `IReadOnlyCollection<T>` (stored as `L`), a set property as `HashSet<T>`, `ISet<T>` or `IReadOnlySet<T>` (stored as `SS`, `NS` or `BS`). Reads create a `List<T>` or `HashSet<T>`. An empty (not null) dictionary or list is written as `M: {}` or `L: []` and read back empty, `null` and an empty set are not written. The update operations `Append`, `Prepend`, `SetAt`, `RemoveAt`, `Add` and `Delete` are written on `List<T>` and `HashSet<T>` properties; an interface-typed property is assigned as a whole value. A property without `[DynamoDbAttribute]` is not mapped and its type is not checked.

An entity accessor name (`[GenerateEntityProperty(Name = "...")]`, or the class name plus `s`) and an index property name must not be the name of a table member (`Options`, `Name`, `Query`, `Get`, ...) or of each other: DYNDB146.

```csharp
[DynamoDbTable("Races")]
public partial class Race
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string RaceId { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("start_offset")]
    public TimeSpan StartOffset { get; set; }   // N, sorts in time order
    [DynamoDbAttribute("category")]
    public char Category { get; set; }          // S, one character
}
```

Enums (also nullable, in `List<enum>`, `Dictionary<string, enum>` values, `[DynamoDbMap]` types, keys and `[Encrypted]`): stored as an `S` with the member name; an `[Encrypted]` enum is a `B` with the encrypted name. `Format = "D"` stores the number as text in an `S` (not an `N`), `G` and `F` store the name (`F`: flag names). Any other `Format` on an enum or nullable enum property that is not `[Encrypted]` is DYNDB138, `HashSet<enum>` is DYNDB106. `Format` is not applied to list elements or map values. An `[Encrypted]` enum with `Format = "D"`, `G` or `F` encrypts that text (`D`: the number), with another format or none the name. The reader takes name or number text for any `Format` (names are case-sensitive, an unknown name throws `DynamoDbMappingException`) and does not read an `N` attribute.
```csharp
public enum OrderStatus { Pending, Shipped, Delivered }
[DynamoDbTable("OrderStates")]
public partial class OrderState
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    [DynamoDbAttribute("status")]
    public OrderStatus Status { get; set; }                         // { "S": "Shipped" }
    [DynamoDbAttribute("status_code", Format = "D")]
    public OrderStatus StatusCode { get; set; }                     // { "S": "1" }
    [DynamoDbAttribute("previous_status")]
    public OrderStatus? PreviousStatus { get; set; }                // not written while null
    [DynamoDbAttribute("history")]
    public List<OrderStatus> History { get; set; } = new();         // L of S names
}
```
## Projection Definition

A projection is a read-only `partial class` with `[DynamoDbProjection(typeof(Source))]`. Each property has the C# name and type of a source property (nullability may differ). The generator adds `IProjectionModel<T>` and `IReadOnlyEntity`, the mapper and `ProjectedAttributeNames`. A query that returns a projection requests only those names, aliased, so reserved words work.

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey(Prefix = "CUSTOMER")] [DynamoDbAttribute("pk")] public string CustomerId { get; set; } = string.Empty;
    [SortKey(Prefix = "ORDER")] [DynamoDbAttribute("sk")] public string OrderId { get; set; } = string.Empty;
    [DynamoDbAttribute("status")] public string Status { get; set; } = string.Empty;
    [DynamoDbAttribute("totalAmount")] public decimal TotalAmount { get; set; }
}

// Attribute names and conversions come from the Order properties
[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public string OrderId { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
}
```

A projection property may be `[Encrypted]`, `[BlobStorage]` or `[JsonBlob]` on its source. The query terminals map it through `FromDynamoDbAsync` with the table's options (field encryptor, blob providers, JSON serializer), and the sync `FromDynamoDb` of such a projection throws `NotSupportedException`. For a context-bound encryptor, set `DynamoDbOperationContext.EncryptionContextId` before the query. Blob laziness follows the source property.

## Composite Entity Definition (Multi-Item Entities)

Composite entities span multiple DynamoDB items sharing the same partition key but different sort keys. Use `[RelatedEntity]` to define parent-child relationships. A composite read takes every attribute-mapped property (a `List<string>`, set, map or `[DynamoDbMap]` list included) from the primary item, as a single-item read does, and builds only the `[RelatedEntity]` properties from the other items.

```csharp
// Recommended: Bare [RelatedEntity] — pattern inferred from child entity's key structure
[DynamoDbTable("invoices", IsDefault = true)]
public partial class Invoice
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "INVOICE")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("invoiceNumber")]
    public string InvoiceNumber { get; set; } = string.Empty;

    // Bare form: child entity type inferred from List<T>, sort key pattern
    // inferred from InvoiceLine's DerivedDiscriminatorPattern at compile time
    [RelatedEntity]
    public List<InvoiceLine> Lines { get; set; } = new();
}

// Child entity with hierarchical sort key
[DynamoDbTable("invoices")]
public partial class InvoiceLine
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // Sort key extends parent: "INVOICE#INV-001#LINE#1"
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("INVOICE#{InvoiceId}#LINE#{LineNumber}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string InvoiceId { get; set; } = string.Empty;

    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
}
```

```csharp
// Fallback: Explicit pattern — use when the child entity's key structure
// doesn't produce a usable DerivedDiscriminatorPattern, or you need a
// custom pattern (e.g., named placeholders referencing parent properties)
[RelatedEntity("{InvoiceNumber}#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();
// Also supported: wildcard-only pattern "INVOICE#*#LINE#*"
```

### RelatedEntity Attribute

| Property | Description |
|----------|-------------|
| Pattern (positional) | *(Optional, default `null`)* Sort key pattern with `*` wildcards and optional `{PropertyName}` placeholders (e.g., `"{OrderId}#LINE#*"` or `"INVOICE#*#LINE#*"`). When omitted, the pattern is inferred from the child entity's `DerivedDiscriminatorPattern` at compile time. |
| `EntityType` | The type to map matching items to. When omitted on bare `[RelatedEntity]`, inferred from the property's generic type argument (e.g., `List<T>` → `T`). |

### Querying Composite Entities

```csharp
// Query with begins_with to fetch parent + all children in one call
var invoice = await table.Invoices.Query()
    .Where(x => x.Pk == pk && x.Sk.StartsWith("INVOICE#INV-001"))
    .ToCompositeEntityAsync<Invoice>();  // invoice.Lines auto-populated

// For multiple composite entities
var invoices = await table.Invoices.Query().Where(x => x.Pk == pk).ToCompositeEntityListAsync<Invoice>();
```

### Key Design Pattern

Hierarchical sort keys enable single-query retrieval. Query with `begins_with(sk, "INVOICE#INV-001")` returns all items, `ToCompositeEntityAsync` assembles them.

## Key Handling & Prefixes

### Understanding Key Prefixes

A `Prefix` is only valid on a `string` key. On `int`, `Guid`, `DateTime`, an enum, `char`, `TimeSpan` or any other non-string key property it is the build error DYNDB129 (the prefixed text cannot be read back). To prefix a typed value, use a `[Computed("CUSTOMER#{CustomerId}")]` string key with an `[Extracted]` component.

When you define a key with a prefix, the source generator creates the `Keys` helper methods, and `Get`, `Put`, `Update` and `Delete` add the prefix to a key value that lacks it (`KeyInputMode`, see "Get/Put/Update/Delete Apply the Prefix" below):

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey(Prefix = "ORDER")]  // Generates keys like "ORDER#12345"
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
}
```

### Generated Keys Class

The source generator creates a nested `Keys` class with builder methods:

```csharp
// Generated methods:
Order.Keys.Pk("12345")           // Returns "ORDER#12345"
Order.Keys.Sk("abc")             // Returns "META#abc" (if SK has prefix)

// Extraction helpers (for composite keys):
Order.Keys.ExtractPkComponents("ORDER#12345")  // Returns "12345"
```

### Get/Put/Update/Delete Apply the Prefix (`KeyInputMode`)

`KeyInputMode` (default `Auto`, set with `FluentDynamoDbOptions.UseKeyInputMode(...)`) decides what `Get`, `Put` (the key properties of the entity), `Update` and `Delete` do with a key value on a string key that has a `Prefix`. Guide: `docs/core-features/KeyInputMode.md`.

| Mode | `"12345"` is sent as | `"ORDER#12345"` is sent as |
|------|----------------------|----------------------------|
| `Auto` (default) | `ORDER#12345` | `ORDER#12345` (a value that already starts with prefix + separator is not prefixed twice) |
| `Raw` | `12345` | `ORDER#12345` |
| `Value` | `ORDER#12345` | `ORDER#ORDER#12345` |

A key without a `Prefix` is always sent as given. A sort key with a `Prefix` follows the same rule.

```csharp fixture=key-input-mode
// Default KeyInputMode.Auto: a raw value gets the prefix (Order: Pk prefix "ORDER", Sk prefix "LINE")
var order = await table.Orders.Get("12345", "abc").GetItemAsync();                 // pk = "ORDER#12345", sk = "LINE#abc"
// Idempotent in Auto and Raw: an already prefixed value is not prefixed again
var same = await table.Orders.Get(Order.Keys.Pk("12345"), Order.Keys.Sk("abc")).GetItemAsync();  // same key
var alsoSame = await table.Orders.Get("ORDER#12345", "LINE#abc").GetItemAsync();   // same key
// Opt out: Raw sends the value as given
var rawTable = new OrdersTable(client, "orders", new FluentDynamoDbOptions().UseKeyInputMode(KeyInputMode.Raw));
var notFound = await rawTable.Orders.Get("12345", "abc").GetItemAsync();           // pk = "12345", sk = "abc"
```

A value in a lambda, format string or manual condition (`Query`, `Where`, `WithFilter`, `Update(...).Where`) is never prefixed, in any mode. Build the key with `Keys.Pk()` / `Keys.Sk()`:

```csharp fixture=key-input-mode
var orders = await table.Orders.Query(x => x.Pk == Order.Keys.Pk("12345")).ToListAsync();   // pk = "ORDER#12345"
var none = await table.Orders.Query(x => x.Pk == "12345").ToListAsync();                    // pk = "12345", never prefixed
```

### When Reading Back: Full Prefixed Value

When you read an entity from DynamoDB, the key properties contain the FULL prefixed value:

```csharp
var order = await table.Orders.Get(Order.Keys.Pk("12345")).GetItemAsync();
Console.WriteLine(order.Pk);  // Prints "ORDER#12345", NOT "12345"

// To extract the raw value, manually strip the prefix:
var rawId = order.Pk.Replace("ORDER#", "");  // Returns "12345"

// Or use Split for more complex keys:
var parts = order.Pk.Split('#');  // ["ORDER", "12345"]
var rawId = parts[1];
```

### Computed/Concatenated Keys (Advanced)

For keys that combine multiple values into a single DynamoDB attribute, use `[Computed]` and `[Extracted]` attributes:

```csharp
[DynamoDbTable("Events")]
public partial class Event
{
    // Computed key: combines Year + Month + Day into single attribute
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("Year", "Month", "Day", Separator = "#")]
    public string Pk { get; set; } = string.Empty;
    
    // Source properties - values extracted from Pk when reading from DynamoDB
    [Extracted("Pk", 0)]
    public int Year { get; set; }
    
    [Extracted("Pk", 1)]
    public int Month { get; set; }
    
    [Extracted("Pk", 2)]
    public int Day { get; set; }
}

// Generated methods:
Event.Keys.Pk(2024, 12, 25)                   // Returns "2024#12#25"
Event.Keys.ExtractPkComponents("2024#12#25")  // Returns (Year: 2024, Month: 12, Day: 25)

// Typed async convenience methods (simplest approach):
var evt = await table.Events.GetAsync(2024, 12, 25, "sk");
await table.Events.DeleteAsync(2024, 12, 25, "sk");

// Typed builder overloads (when you need options like consistent read):
var evt2 = await table.Events.Get(2024, 12, 25, "sk").UsingConsistentRead().GetItemAsync();

// When reading, extracted properties are auto-populated:
var evt3 = await table.Events.GetAsync(2024, 12, 25, "sk");
Console.WriteLine(evt3.Year);   // 2024
Console.WriteLine(evt3.Month);  // 12
Console.WriteLine(evt3.Day);    // 25
```

#### Computed Keys with Format String

Use `Format` instead of `Separator` when your key needs fixed literal segments between values.

**Named placeholders (preferred)** — use `{PropertyName}` directly in the format string. Source properties are inferred automatically:

```csharp
[DynamoDbTable("invoices")]
public partial class InvoiceLine
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // Named placeholders: property names inline, source properties inferred
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("INVOICE#{InvoiceId}#LINE#{LineNumber}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string InvoiceId { get; set; } = string.Empty;

    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }
}

// Generated methods (identical output regardless of named vs positional syntax):
InvoiceLine.Keys.Sk("INV-001", 1)              // Returns "INVOICE#INV-001#LINE#1"
InvoiceLine.Keys.ExtractSkComponents("INVOICE#INV-001#LINE#1")  // Returns (InvoiceId: "INV-001", LineNumber: 1)
```

**Positional placeholders (also supported)** — list source properties explicitly with `{N}` indices:

```csharp
// Equivalent to the named syntax above — produces identical generated code
[Computed("InvoiceId", "LineNumber", Format = "INVOICE#{0}#LINE#{1}")]
public string Sk { get; set; } = string.Empty;
```

#### Separator vs Format

| Approach | Attribute | Output for `("A", "B")` | Use When |
|----------|-----------|--------------------------|----------|
| Separator | `[Computed("X", "Y", Separator = "#")]` | `A#B` | Simple concatenation, no literal prefixes |
| Named Format | `[Computed("PFX#{X}#SUF#{Y}")]` | `PFX#A#SUF#B` | Fixed literal segments (preferred) |
| Positional Format | `[Computed("X", "Y", Format = "PFX#{0}#SUF#{1}")]` | `PFX#A#SUF#B` | Fixed literal segments (also supported) |

#### Format Specifiers

Placeholders support .NET format specifiers for type-specific formatting. Named `{PropertyName:format}` and positional `{N:format}` syntax both work:

```csharp
[DynamoDbTable("TimeSeries")]
public partial class TimeEntry
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("ENTRY#{Date:yyyy-MM-dd}")]                  // Named (preferred)
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("Sequence", Format = "SEQ#{0:D4}")]          // Positional (also supported)
    public string Sk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public DateTime Date { get; set; }

    [Extracted("Sk", 0)]
    public int Sequence { get; set; }
}

// Generated methods:
TimeEntry.Keys.Pk(new DateTime(2024, 12, 25))  // Returns "ENTRY#2024-12-25"
TimeEntry.Keys.Sk(7)                            // Returns "SEQ#0007"
```

Common format specifiers:

| Type | Specifier | Input | Output |
|------|-----------|-------|--------|
| DateTime | `{Date:yyyy-MM-dd}` or `{0:yyyy-MM-dd}` | `2024-12-25` | `2024-12-25` |
| DateTime | `{Time:HH:mm:ss}` or `{0:HH:mm:ss}` | `14:30:00` | `14:30:00` |
| int | `{Seq:D4}` or `{0:D4}` | `7` | `0007` |
| int | `{Seq:D8}` or `{0:D8}` | `42` | `00000042` |
| decimal | `{Amount:F2}` or `{0:F2}` | `3.5` | `3.50` |

#### Key Text of a Computed Key Component

`Put` (mapper), `Keys.Pk/Sk` (and the typed `Get`/`Delete`/`Update`), `Keys.Extract*Components` and `[Extracted]` use one text per type in every culture, for `Separator`, `Format` and prefixed keys. Lookup finds what `Put` wrote and the read returns the written value.

| Type | Key text | Example |
|------|----------|---------|
| `string`, `bool`, `Guid`, enum, `char` | `ToString()`, the name for an enum | `True`, `Green` |
| `int`, `long`, `decimal`, `double`, `float` | `ToString(InvariantCulture)`, `.` decimal point, `-` minus, no group separator | `1234.5` |
| `TimeSpan` | tick count | `54001234567` |
| `DateTime` | `yyyy-MM-ddTHH:mm:ss.fffZ`, clock time as is, no UTC conversion | `2024-12-25T14:30:45.123Z` |
| `DateTimeOffset` | the UTC instant: `ToUniversalTime()` then `yyyy-MM-ddTHH:mm:ss.fffZ`. Read returns the same instant at offset `+00:00`, three fraction digits (sub-millisecond ticks are cut) | `2025-03-04T15:30:00.000Z` |
| `DateOnly` | `yyyy-MM-dd` | `2024-12-25` |
| `TimeOnly` | `HH:mm:ss.fffffff` | `14:30:45.1234567` |

Pass UTC values for key components: a `DateTime` key is its clock time with a literal `Z` and nothing is converted. `Kind` is not checked unless the component is `Strict` (see `DateTimeEnforcement`). Use `DateTime.UtcNow` or `ToUniversalTime()`. A placeholder with a specifier (`{Day:yyyy-MM-dd}`, `{Created:O}`) is written with the specifier and `InvariantCulture`, and a date or time component is read back with `ParseExact` of the same specifier (a day-first `{Day:dd.MM.yyyy}` reads back the same day). A number specifier that writes a group separator or culture symbols (`N`, `C`, `P`, `X`: `{Amount:N2}` writes `1,234.50`) cannot be read by `Extract*Components` or `[Extracted]` (`FormatException`); use `D`, `F` or a custom format for a component that is read back. A `TimeSpan` placeholder with a specifier is a build error (DYNDB130). A key text written by an older version in a culture form (`12/25/2024`, `1234,5`) is not read: `Extract*Components` throws `FormatException`, `Get` throws `DynamoDbMappingException`. Re-key such items (Put under the new text, Delete the old item).

### Key Handling Summary

| Operation | What You Pass | What's Stored in DynamoDB |
|-----------|---------------|---------------------------|
| `Get(value)`, `Update(value)`, `Delete(value)` | Raw value OR prefixed value | Prefixed value (`Auto`), the value as given (`Raw`) |
| `Put(entity)` | Entity with `Pk` set to a raw or a prefixed value | Prefixed value (`Auto`), `entity.Pk` as given (`Raw`) |
| `Query(x => x.Pk == value)` | Prefixed value (`Keys.Pk()`) | The value as given, in every mode |
| `entity.Pk` after read | N/A | Full prefixed value |
| `Keys.Pk(value)` | Raw value | Returns prefixed value |
| `Keys.ExtractPkComponents(pk)` | Full prefixed value | Returns raw value(s) |

### Best Practice: Use the Keys Class for Conditions

```csharp fixture=key-input-mode
var lineId = "abc";
var newOrderId = "67890";

// Building keys: use Keys.Pk() / Keys.Sk() wherever a value is sent as written (queries, filters, conditions)
var pk = Order.Keys.Pk(orderId);                    // "ORDER#12345"
var sk = Order.Keys.Sk(lineId);                     // "LINE#abc"

// CRUD operations: a raw or a prefixed value works in Auto mode, and Keys.Pk() also works in Raw mode
var order = await table.Orders.Get(Order.Keys.Pk(orderId), Order.Keys.Sk(lineId)).GetItemAsync();
await table.Orders.Delete(Order.Keys.Pk(orderId), Order.Keys.Sk(lineId)).DeleteAsync();

// Creating new entities - in Auto mode a raw or a prefixed value is stored with the prefix
var newOrder = new Order
{
    Pk = Order.Keys.Pk(newOrderId),  // "ORDER#67890"
    Sk = Order.Keys.Sk(lineId),      // "LINE#abc"
    Status = "open"
};
await table.Orders.Put(newOrder).PutAsync();

// Extracting raw values from prefixed keys (manual)
var rawOrderId = order!.Pk.Split('#')[1];  // "12345" from "ORDER#12345"
```

## Get Operations

```csharp
// Builder pattern
var user = await table.Get<User>().WithKey("pk", userId).GetItemAsync();
var user2 = await table.Get(userId).GetItemAsync();                   // Generated shortcut
var user3 = await table.Users.Get(userId).GetItemAsync();             // Entity accessor
// Convenience methods
var user4 = await table.GetAsync(userId);
var user5 = await table.Users.GetAsync(userId);
// Options
var user6 = await table.Users.Get(userId).UsingConsistentRead().WithProjection("#name, email").WithAttribute("#name", "name").GetItemAsync();  // alias reserved words (name, status, type...)
```
```csharp fixture=computed-keys
// Typed async convenience (computed key entities)
var evt = await table.Events.GetAsync(2024, 12, 25, "sk");           // Typed params, one-shot
var evt2 = await table.GetAsync(2024, 12, 25, "sk");                 // Table-level typed
```
## Put Operations

```csharp
// Builder pattern
await table.Put(user).PutAsync();
await table.Users.Put(user).PutAsync();
await table.Users.PutAsync(user);  // Convenience

// With condition - Lambda (Preferred)
await table.Users.Put(user).Where(x => x.UserId == null).PutAsync();

// With condition - Format String
await table.Users.Put(user).Where("attribute_not_exists(pk)").PutAsync();

// With condition - Manual
await table.Users.Put(user).Where("version = :v").WithValue(":v", expectedVersion).PutAsync();

// With key condition - create only (fail if exists)
await table.Users.Put(user).IfNotExists().PutAsync();
await table.Users.PutAsync(user, KeyCondition.MustNotExist);  // Convenience parameter

// With key condition - update only (fail if not exists)
await table.Users.Put(user).IfExists().PutAsync();
await table.Users.PutAsync(user, KeyCondition.MustExist);  // Convenience parameter
```

## Update Operations

```csharp
// Lambda (Preferred)
await table.Users.Update(userId)
    .Set(x => new UserUpdateModel { Name = "New", Age = x.Age + 1 })
    .UpdateAsync();

// Format String
await table.Users.Update(userId)
    .Set("SET #name = {0}, age = age + {1}", "New", 1)
    .WithAttribute("#name", "name")
    .UpdateAsync();

// Manual
await table.Users.Update(userId)
    .Set("SET #name = :name").WithAttribute("#name", "name").WithValue(":name", "New")
    .UpdateAsync();

// With condition
await table.Users.Update(userId)
    .Set(x => new UserUpdateModel { Status = "active" })
    .Where(x => x.Status == "pending")
    .UpdateAsync();

// With key condition - prevent upsert (fail if not exists)
await table.Users.Update(userId, KeyCondition.MustExist)
    .Set(x => new UserUpdateModel { Name = "New" })
    .UpdateAsync();

// With key condition - builder method
await table.Users.Update(userId)
    .IfExists()
    .Set(x => new UserUpdateModel { Name = "New" })
    .UpdateAsync();

// Conditional update - skip property with NoUpdate()
await table.Users.Update(userId)
    .Set(x => new UserUpdateModel 
    { 
        Name = shouldUpdate ? newName : x.Name.NoUpdate(),  // Skip if !shouldUpdate
        Status = "active"  // Always update
    })
    .UpdateAsync();

// Null assignment - sets DynamoDB NULL (not skip)
await table.Users.Update(userId)
    .Set(x => new UserUpdateModel { MiddleName = null })  // Sets attribute to NULL
    .UpdateAsync();
```

A failed condition of `UpdateAsync()`, `PutAsync()` or `DeleteAsync()` throws `DynamoDbMappingException` with the AWS `ConditionalCheckFailedException` as `InnerException` (`catch (DynamoDbMappingException ex) when (ex.InnerException is ConditionalCheckFailedException)`); `...AsyncResult` returns `OptimisticLockingError`. A design without the wrapper is tracked in #472.

### Null vs NoUpdate() vs Remove()

| Method | DynamoDB Result | Use Case |
|--------|-----------------|----------|
| `= null` | SET attr = NULL | Set attribute to DynamoDB NULL type |
| `.NoUpdate()` | No operation | Skip updating this property conditionally |
| `.Remove()` | REMOVE attr | Delete the attribute entirely |

```csharp
// null → SET NULL (attribute exists with NULL value)
.Set(x => new UserUpdateModel { OptionalField = null })

// NoUpdate() → Skip (attribute unchanged)
.Set(x => new UserUpdateModel { Field = condition ? value : x.Field.NoUpdate() })

// Remove() → REMOVE (attribute deleted)
.Set(x => new UserUpdateModel { TempData = x.TempData.Remove() })
```

### Counter Patterns

```csharp
// Atomic increment - ADD creates attribute if missing (initializes to 0)
await table.Users.Update(userId)
    .Set(x => new UserUpdateModel { Count = x.Count.Add(1) })
    .UpdateAsync();
// Generates: ADD #count :p0

// Arithmetic on existing value - fails if attribute doesn't exist
await table.Users.Update(userId)
    .Set(x => new UserUpdateModel { Count = x.Count + 1 })
    .UpdateAsync();
// Generates: SET #count = #count + :p0

// IfNotExists with arithmetic - initialize to non-zero default then increment
await table.Users.Update(userId)
    .Set(x => new UserUpdateModel { Count = x.Count.IfNotExists(100) + 1 })
    .UpdateAsync();
// Generates: SET #count = if_not_exists(#count, :p0) + :p1
// If Count doesn't exist: sets to 101 (100 + 1)
// If Count exists: increments existing value by 1
```

| Pattern | Use Case | Behavior if Missing |
|---------|----------|---------------------|
| `x.Count.Add(1)` | Simple counter | Creates with value 1 |
| `x.Count + 1` | Increment existing | Fails |
| `x.Count.IfNotExists(0) + 1` | Counter with explicit zero default | Creates with value 1 |
| `x.Count.IfNotExists(100) + 1` | Counter with non-zero default | Creates with value 101 |

## Delete Operations

```csharp
await table.Delete(userId).DeleteAsync();
await table.Users.Delete(userId).DeleteAsync();
await table.Users.DeleteAsync(userId);  // Convenience

// Typed async convenience (computed key entities)
await table.Events.DeleteAsync(2024, 12, 25, "sk");                              // Typed params, one-shot
await table.Events.DeleteAsync(2024, 12, 25, "sk", KeyCondition.MustExist);      // With key condition
await table.DeleteAsync(2024, 12, 25, "sk");                                      // Table-level typed

// With condition
await table.Users.Delete(userId).Where(x => x.Status == "inactive").DeleteAsync();

// With key condition - fail if not exists
await table.Users.Delete(userId).IfExists().DeleteAsync();
await table.Users.DeleteAsync(userId, KeyCondition.MustExist);  // Convenience parameter

// Composite key with key condition
await table.Orders.Delete(customerId, orderId).IfExists().DeleteAsync();
await table.Orders.DeleteAsync(customerId, orderId, KeyCondition.MustExist);
```

## Query Operations

```csharp
// Lambda (Preferred) - Query(keyCondition) is shorthand for Query().Where(keyCondition)
var orders = await table.Orders.Query(x => x.CustomerId == tenantId && x.OrderId.StartsWith("2024")).ToListAsync();

// Format String
var orders2 = await table.Orders.Query("pk = {0} AND begins_with(sk, {1})", tenantId, "2024").ToListAsync();

// With filter - Query(keyCondition, filterCondition)
var orders3 = await table.Orders.Query(x => x.CustomerId == tenantId, x => x.Status == "active").ToListAsync();

// Pagination
var query = table.Orders.Query(x => x.CustomerId == tenantId).Take(25);
var orders4 = await query.ToListAsync();
var hasMore = query.Response?.HasMorePages ?? false;
var nextPage = await table.Orders.Query(x => x.CustomerId == tenantId).StartAt(query.Response?.LastEvaluatedKey!).ToListAsync();

// Options: UsingConsistentRead(), UsingConsistentRead(false) (override options default), ScanIndexForward(false), WithProjection("#name, email") + WithAttribute("#name", "name")
```

## Scan Operations

> Requires `[Scannable]` attribute on entity.

```csharp
var logs = await table.Logs.Scan().ToListAsync();
var logs = await table.Logs.Scan().WithFilter(x => x.Level == "ERROR").Take(100).ToListAsync();
```

## Response Metadata & Pagination

```csharp
// Response properties: LastEvaluatedKey, HasMorePages, ScannedCount, ResultCount, ConsumedCapacity
var query = table.Users.Query(x => x.TenantId == tenantId).Take(25);
var users = await query.ToListAsync();
var token = query.Response?.GetEncodedPaginationToken() ?? string.Empty;

// Continue with token
var nextPage = await table.Users.Query(x => x.TenantId == tenantId).Paginate(new PaginationRequest(25, token)).ToListAsync();
```

## Index Operations (GSI/LSI)

```csharp
// Query GSI/LSI - Query<T>(keyCondition) is shorthand for Query<T>().Where(keyCondition)
var products = await table.Gsi1.Query<Product>(x => x.CategoryId == "electronics").ToListAsync();
var orders = await table.StatusIndex.Query<Order>(x => x.Status == "pending").ToListAsync();
var recentOrders = await table.Lsi1.Query<Order>(x => x.CustomerId == customerId && x.CreatedAt > DateTime.UtcNow.AddDays(-7)).ToListAsync();
```

## Automatic Index Projections

A typed index class never adds a projection of its own: the result type decides what is requested. `Query<TProjection>()` requests `TProjection.ProjectedAttributeNames`, aliased. `Query<TEntity>()` requests nothing and returns whole items. A manual `WithProjection(string)` is sent as written and wins. In a multi-entity table an index without `[UseProjection]` is a plain `DynamoDbIndex`: use `Query<T>()`.

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    // ProjectionType.All (default), single-entity table: Query() returns Order
    [GsiPartitionKey("status-index")] [DynamoDbAttribute("status")] public string Status { get; set; } = string.Empty;
    // [UseProjection]: Query() returns OrderSummary, in single and multi-entity tables
    [GsiPartitionKey("customer-index")] [UseProjection(typeof(OrderSummary))] [DynamoDbAttribute("customerId")] public string CustomerId { get; set; } = string.Empty;
    // KeysOnly: generated record OrdersTable.StateIndexKeysProjection, queried with Query<T>()
    [GsiPartitionKey("state-index", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)] [DynamoDbAttribute("state")] public string State { get; set; } = string.Empty;
    // Include: ProjectedProperties lists the non-key properties (nameof); CreateTableAsync sends their attribute names as NonKeyAttributes
    [GsiPartitionKey("kind-index", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.Include, ProjectedProperties = new[] { nameof(Total) })] [DynamoDbAttribute("kind")] public string Kind { get; set; } = string.Empty;
    [DynamoDbAttribute("total")] public decimal Total { get; set; }
}
[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary { public string Pk { get; set; } = string.Empty; public string CustomerId { get; set; } = string.Empty; }
var table = new OrdersTable(client, "orders");
List<Order> orders = await table.StatusIndex.Query(x => x.Status == "pending").ToListAsync();
List<OrderSummary> summaries = await table.CustomerIndex.Query(x => x.CustomerId == "c1").ToListAsync();
var keys = await table.StateIndex.Query<OrdersTable.StateIndexKeysProjection>(x => x.State == "open").ToListAsync();
```
`ProjectedProperties` (on `[GsiPartitionKey]`, `[GsiSortKey]` or `[LsiSortKey]`) is used only with `ProjectionType.Include`. The `[GsiPartitionKey]` list wins over a `[GsiSortKey]` list (DYNDB143 if they differ). An unknown name is DYNDB142, a list on a non-Include index is DYNDB144, and an Include index with no non-key property is FDDB070. Key properties and repeated names are dropped.

A keys-only record holds the keys of the index and the table with the type of each key property. Its instance `GetPartitionKey()` and `GetSortKey()` return the key text of the table keys (a `string` key as it is, another type as the invariant text that `Keys.Pk` builds); pass the typed property, such as `record.Day`, to a typed `Get`.

## Multi-Entity Index Consolidation

In multi-entity tables, indexes from all entities are consolidated onto the generated table class:

```csharp
// Multi-entity table with indexes on different entities
[DynamoDbTable("shared-table", IsDefault = true)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [GsiPartitionKey("status-index")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}

[DynamoDbTable("shared-table")]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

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
| Same index, same config | Single index property generated |
| Same index, different partition key | FDDB053 diagnostic error |
| Same index, different sort key | FDDB054 diagnostic error |
| Same index, different type (GSI vs LSI) | FDDB055 diagnostic error |
| Index on non-default entity | Index property generated normally |

## Compound Key Discrimination (Multi-Entity Tables)

When two entities on the same table have the same discriminator pattern on one key (e.g., both use `CAP#*` on SK), the source generator automatically promotes to compound discrimination using the other key's pattern.

```csharp
// Both entities share SK prefix "CAP" — generator auto-promotes to compound check
[DynamoDbTable("capabilities", IsDefault = true)]
public partial class PlatformCapability
{
    [PartitionKey(Prefix = "PLATFORM")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "CAP")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}

[DynamoDbTable("capabilities")]
public partial class TenantCapability
{
    [PartitionKey(Prefix = "TENANT")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "CAP")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}
// Generated MatchesEntity checks BOTH sk StartsWith("CAP#") AND pk StartsWith("PLATFORM#"/"TENANT#")
// No FDDB102/DISC004 warning — resolved automatically via FDDB104
```

### Compound Discrimination Behavior

| Scenario | Result |
|----------|--------|
| Both entities have different PK prefixes | Both get positive compound constraint (each checks its own PK pattern) |
| One entity has PK prefix, other has bare PK | Prefixed entity gets positive check, bare entity gets exclusion guard |
| Both entities have same/null PK patterns | Not resolvable — FDDB102/DISC004 emitted as before |
| Cross-key has Complex pattern (multi-wildcard) | Treated as null — cannot be used for compound promotion |

### Diagnostics

| Code | Severity | Meaning |
|------|----------|---------|
| FDDB104 | Info | Compound promotion resolved a same-score overlap |
| FDDB102 | Warning | Same-score overlap NOT resolved (patterns cannot disambiguate) |

## Projection Queries

A query returns a projection when the projection is its result type. The builder requests `ProjectedAttributeNames`, aliased, and maps each item through the projection's mapper. Lambda key conditions and filters work on a projection type as on its source entity. A projection is read with `Query`: `GetItemAsync()` and the write builders take entities.

```csharp fixture=projection-models
// Lambda (preferred): builder typed on the entity, the terminal names the projection
var summaries = await table.Transactions.Query(x => x.Id == transactionId).ToListAsync<Transaction, TransactionSummary>();
// Builder typed on the projection (index or table): lambda key condition and filter
var active = await table.StatusIndex.Query<TransactionSummary>(x => x.Status == "ACTIVE").WithFilter(x => x.Amount > 100m).ToListAsync();
// Format string: "status" is a reserved word, so alias it
var byFormat = await table.StatusIndex.Query<TransactionSummary>("#s = {0}", "ACTIVE").WithAttribute("#s", "status").ToListAsync();
// Manual
var manual = await table.Transactions.Query().Where("#id = :id").WithAttribute("#id", "id").WithValue(":id", transactionId).ToListAsync<Transaction, TransactionSummary>();
```

In a multi-entity table, `ToDiscriminatedListAsync<TEntity, TProjection>()` skips items of other entity types (exact-value discriminators only). `ToListAsync` throws `DynamoDbMappingException` on the first item of another type.

### Projection Interface Hierarchy

```
IEntityMetadataProvider
        │
        ▼
  IReadOnlyEntity ◄── Query builders accept this
     │         │
     ▼         ▼
IProjectionModel<T>   IDynamoDbEntity ◄── full entities, all write builders
```

- `IReadOnlyEntity`: `FromDynamoDb`, `FromDynamoDbAsync` (default calls `FromDynamoDb`), `GetPartitionKey`, `GetEntityMetadata`
- `IProjectionModel<T>`: adds `ProjectedAttributeNames`. Generated projections and KeysOnly records implement it. `IDiscriminatedProjection<T>` extends it with `DiscriminatorProperty` and `DiscriminatorValue`
- `IDynamoDbEntity`: adds `ToDynamoDb`, `MatchesEntity`, `RequiresWriteTransaction`
- Projections inherit metadata from the source entity (table name, keys)

## Batch Operations

```csharp
// Batch Get
var response = await DynamoDbBatch.Get.Add(table.Users.Get(userId1)).Add(table.Users.Get(userId2)).ExecuteAsync();
var (user, order) = await DynamoDbBatch.Get.Add(table.Users.Get(userId)).Add(table.Orders.Get(customerId, orderId)).ExecuteAndMapAsync<User, Order>();

// Batch Write
await DynamoDbBatch.Write.Add(table.Users.Put(user1)).Add(table.Users.Delete(userId2)).ExecuteAsync();

// Batch PartiQL
var partiQlBatch = await DynamoDbBatch.PartiQL.Add(table.ExecutePartiQL<User>("SELECT * FROM Users WHERE pk = {0}", userId)).ExecuteAsync();
```

A response read by index. An entity with `[Encrypted]` or `[BlobStorage]` properties is read with the async twins, which use the encryptor and blob provider of the table that each item was requested from. The sync `GetItem<T>()` names the twin in its exception. The analyzer `DYNDB147` (warning) reports such a sync call at build time and names the twin; it covers the sync accessors of the batch, transaction, PartiQL, compound and operation context readers, and not a call through a generic `T`.

```csharp
var batchResponse = await DynamoDbBatch.Get.Add(table.Users.Get(userId1)).Add(table.Users.Get(userId2)).ExecuteAsync();
var first = await batchResponse.GetItemAsync<User>(0);
var some = await batchResponse.GetItemsAsync<User>(new[] { 0, 1 });
var range = await batchResponse.GetItemsRangeAsync<User>(0, 1);
var partiQlResponse = await DynamoDbBatch.PartiQL.Add(table.ExecutePartiQL<User>("SELECT * FROM Users WHERE pk = {0}", userId)).ExecuteAsync();
var fromPartiQl = await partiQlResponse.GetItemAsync<User>(0);
```

## Transactions

```csharp
// Transaction Write
await DynamoDbTransactions.Write
    .Add(table.Users.Put(newUser))
    .Add(table.Accounts.Update(accountId).Set(x => new AccountUpdateModel { Balance = x.Balance - 100 }))
    .Add(table.Orders.Put(order).Where(x => x.OrderId.AttributeNotExists()))
    .ExecuteAsync();

// Transaction Get
var response = await DynamoDbTransactions.Get.Add(table.Users.Get(userId)).Add(table.Accounts.Get(accountId)).ExecuteAsync();

// Idempotency
await DynamoDbTransactions.Write.Add(table.Orders.Put(order)).WithClientRequestToken(token).ExecuteAsync();
```

A cancelled `DynamoDbTransactions.Write` throws `TransactionCanceledException` itself (no `DynamoDbMappingException`); `ExecuteAsyncResult()` returns `TransactionCancelledError` whose `CancellationReasons` is a list of text.

The transaction response has the same async twins: `GetItemAsync<T>(i)`, `GetItemsAsync<T>(indices)` and `GetItemsRangeAsync<T>(start, end)`.

```csharp
var transactionResponse = await DynamoDbTransactions.Get.Add(table.Users.Get(userId)).ExecuteAsync();
var decrypted = await transactionResponse.GetItemAsync<User>(0);
```

## PartiQL

```csharp
var users = await table.ExecutePartiQL<User>("SELECT * FROM Users WHERE pk = {0}", userId).ToListAsync();
await table.ExecutePartiQL("INSERT INTO Users VALUE {'pk': {0}, 'name': {1}}", userId, newName).ExecuteAsync();
await table.ExecutePartiQL("UPDATE Users SET name = {0} WHERE pk = {1}", newName, userId).ExecuteAsync();
await table.ExecutePartiQL("DELETE FROM Users WHERE pk = {0}", userId).ExecuteAsync();
```

`ToListAsync()` decrypts `[Encrypted]` properties and loads `[BlobStorage]` properties. A compound result and the operation context have async twins for the same entities; the sync `GetEntities<T>()` is for plain entities. The operation context twins take the options that carry the encryptor and blob provider: `DeserializeRawItemAsync`, `DeserializeRawItemsAsync`, `DeserializePreOperationValueAsync` and `DeserializePostOperationValueAsync`.

```csharp
var compound = await table.ExecutePartiQL<User>("SELECT * FROM Users WHERE pk = {0}", userId).ToCompoundEntityAsync();
var compoundUsers = await compound.GetEntitiesAsync<User>();
var firstUser = await compound.GetFirstEntityAsync<User>();
var raw = await DynamoDbOperationContext.Current!.DeserializeRawItemAsync<User>(table.GetOptions()!);
```

## Operation Context

A builder terminal or generated convenience method (`GetAsync`, `PutAsync`, `UpdateAsync`, `DeleteAsync` of a table or entity accessor, with their typed, constant-key, `KeyCondition` and `...AsyncResult` variants; `GetItemAsync`, `ToListAsync`, `ToCompositeEntity*Async`, `PutAsync`, `UpdateAsync`, `DeleteAsync`, the PartiQL and batch PartiQL terminals, the `ExecuteAsync()` of the batch get, batch write, transaction get and transaction write builders and the `ExecuteAndMapAsync()` of the batch get and transaction get builders, `DynamoDbBatch.WriteAsync/GetAsync(client, request)`, `DynamoDbTransactions.WriteAsync/GetAsync(client, request)` and the FluentResults `...AsyncResult()` terminals) installs a new `OperationContextData` in the calling flow and fills it when the call completes, so the method that awaits the terminal reads `DynamoDbOperationContext.Current` (`RawItem`, `RawItems`, `ConsumedCapacity`, `ItemCount`, `ScannedCount`, `LastEvaluatedKey`, `PreOperationValues`, `PostOperationValues`, `ResponseMetadata`) after the `await`. `Current` is the last completed operation; a call that is running or failed leaves it unchanged, and `EncryptionContextId` is kept. It is not set for the caller when an async method of your own sits between the caller and the terminal (a helper `async Task`), and after parallel calls started from one flow (`Task.WhenAll`) it points at the call that started last: do not rely on it there, read `builder.Response` or use `Task.Run` per call. The batch and transaction calls set `OperationType`, `EncryptionContextId`, the first `ConsumedCapacity` and `ResponseMetadata` only (no `RawItem`, `RawItems`, `ItemCount` or `TableName`: read the response). `ToDynamoDbResponseAsync()` does not set it.

```csharp
await table.Users.Put(user).ReturnAllOldValues().PutAsync();
var previous = DynamoDbOperationContext.Current?.PreOperationValues;
```

## Raw SDK Access

```csharp
var user = await table.Get<User>(new GetItemRequest { TableName = "Users", Key = ... }).GetItemAsync();
var orders = await table.Query<Order>(new QueryRequest { TableName = "Orders", KeyConditionExpression = "pk = :pk", ... }).ToListAsync();
await DynamoDbTransactions.WriteAsync(client, transactWriteRequest);
```

## Terminal Methods Reference

| Operation | Builder Terminal | Convenience |
|-----------|-----------------|-------------|
| Get | `.GetItemAsync()` | `GetAsync()` |
| Put | `.PutAsync()` | `PutAsync()` |
| Update | `.UpdateAsync()` | - |
| Delete | `.DeleteAsync()` | `DeleteAsync()` |
| Get (typed, computed key) | `.Get(typed...).GetItemAsync()` | `GetAsync(typed...)` |
| Delete (typed, computed key) | `.Delete(typed...).DeleteAsync()` | `DeleteAsync(typed..., keyCondition)` |
| Get (FluentResults) | `.GetItemAsyncResult()` | `GetAsyncResult()` |
| Delete (FluentResults) | `.DeleteAsyncResult()` | `DeleteAsyncResult()` |
| Query/Scan | `.ToListAsync()` | - |
| Batch/Transaction | `.ExecuteAsync()` | `.ExecuteAndMapAsync<T1,T2>()`, `response.GetItemAsync<T>(i)` |
| PartiQL | `.ToListAsync()`, `.ExecuteAsync()` | - |
| Composite Entity | `.ToCompositeEntityAsync()` | `.ToCompositeEntityListAsync()` |

## Expression Styles

1. **Lambda (Preferred)**: `.Where(x => x.Status == "active")` `.Set(x => new Model { Name = "value" })`
2. **Format String**: `.Where("status = {0}", "active")` `.Set("SET #name = {0}", "value")`
3. **Manual**: `.Where("status = :s").WithValue(":s", "active")`

## Lambda Expression Functions

| C# Method | DynamoDB Function | Example |
|-----------|------------------|---------|
| `StartsWith()` | `begins_with()` | `x => x.Name.StartsWith("John")` |
| `Contains()` | `contains()` | `x => x.Email.Contains("@example")` |
| `.Between(low, high)` | `BETWEEN` | `x => x.Age.Between(18, 65)`; also on `int?`, `decimal?`, `DateTime?` (bounds not nullable) |
| `.AttributeExists()` | `attribute_exists()` | `x => x.Field.AttributeExists()` |
| `.AttributeNotExists()` | `attribute_not_exists()` | `x => x.Id.AttributeNotExists()` |
| `.HasValue` of a nullable property | `attribute_exists()`, negated `attribute_not_exists()` | `x => x.Age.HasValue`, `x => !x.Age.HasValue`; `x.Age.Value > 5` is the property itself |
| `.Size()` | `size()` | `x => x.Items.Size() > 5` |
| `.CompareTo(value)` | `<`, `>`, `<=`, `>=` | `x => x.SortKey.CompareTo("2024-01-01") >= 0` |

`HasValue` (also `== true`, `== false`, `!=`, `!`, joined with `&&`, `||`) and `.Value` of a nullable property, also a nested map member, are translated in filters and in Put, Update, Delete and transaction conditions. `HasValue` means "the attribute exists": an attribute that holds an explicit DynamoDB `NULL` (`= null` in an update, or another writer) exists, while the mapper leaves a `null` property out of the item and `Remove()` deletes the attribute. `x.P == null` matches only an explicit `NULL`. `x.P.Value` is `x.P` with its `Format`, `DateTimeKind` and TTL conversion, and an `[Encrypted]` property is rejected. `GetValueOrDefault()`, `HasValue` compared with another property or condition, a member below `Value` (`x.At.Value.Year`), `Value` under a narrowing, checked or rounding cast (`(byte)x.Count.Value`), `HasValue` or `Value` of a list element and `x.Status.Value == Status.Shipped` of a nullable enum (use `x.Status == Status.Shipped`) throw `UnsupportedExpressionException` that names the property. `HasValue` in a key condition (also under `||`) throws `InvalidKeyExpressionException`: use it in the filter (`Query(keyCondition, x => x.P.HasValue)`).

### String Comparison Operators

C# doesn't support `<`, `>`, `<=`, `>=` operators on strings directly. Use `CompareTo()` for string range comparisons:

```csharp
// String greater than or equal
.Where(x => x.SortKey.CompareTo("2024-01-01") >= 0)   // sk >= "2024-01-01"

// String less than
.Where(x => x.SortKey.CompareTo("2024-12-31") < 0)    // sk < "2024-12-31"

// Range query on sort key
.Where(x => x.Pk == pk && x.Sk.CompareTo("2024-01-01") >= 0 && x.Sk.CompareTo("2024-12-31") <= 0)

// Alternative: Use Between for inclusive ranges
.Where(x => x.Pk == pk && x.Sk.Between("2024-01-01", "2024-12-31"))
```

| Pattern | DynamoDB | Notes |
|---------|----------|-------|
| `.CompareTo(val) > 0` | `attr > val` | Greater than |
| `.CompareTo(val) >= 0` | `attr >= val` | Greater than or equal |
| `.CompareTo(val) < 0` | `attr < val` | Less than |
| `.CompareTo(val) <= 0` | `attr <= val` | Less than or equal |
| `.CompareTo(val) == 0` | `attr = val` | Equal (prefer `==` directly) |
| `.CompareTo(val) != 0` | `attr <> val` | Not equal (prefer `!=` directly) |

## Values Compared With a Property

A lambda condition, filter or update value is written like a Put writes the property. A number, `DateTimeOffset`, `DateOnly` or `TimeOnly` property compared with a value of its type or a nullable value of it (`x.Count == nullableCount`) gets the `Format` of the property (`Format = "D5"`: `00007`). An enum with `Format = "D"` (`1`) is formatted when compared with an `enum?` value, and an `enum?` property also against an enum local or constant; an `enum` property compared with an enum local or constant is not. A `short`, `byte`, `sbyte` or `ushort` property with a `Format` is formatted in every shape, although C# promotes it to `int` in a comparison: the value is converted to the property type first (`T`, `T?`, an `int` constant or variable, a wider value), and a value that does not fit it (`x.Short == 70000`) throws `ExpressionTranslationException` when the condition is built. A narrowing cast on the property, `CompareTo` on it and `x.ShortN.GetValueOrDefault()` throw `UnsupportedExpressionException`. A value that C# widens another number property to (an `int` property compared with a `long`) is sent as the number. A `[TimeToLive]` `DateTime`, `DateTime?`, `DateTimeOffset` or `DateTimeOffset?` property is stored as Unix seconds in an `N`: a condition, filter or `Set`/`IfNotExists` value is converted to those seconds (UTC instant, whole seconds), and the `Format` and `DateTimeKind` of the property are ignored, as a Put ignores them. A condition and an update value are not range checked (a Put rejects a value before 1970, for `DateTime` and `DateTimeOffset`, and has no upper bound).

```csharp fixture=advanced-types
await table.Sessions.Query(x => x.SessionId == "sess-123").WithFilter(x => x.ExpiresAt < DateTime.UtcNow).ToListAsync();
await table.Sessions.Update("sess-123").Set(x => new SessionUpdateModel { ExpiresAt = DateTime.UtcNow.AddDays(7) }).UpdateAsync();
```

## Nested Map (Object) Expressions

Lambda expressions support nested property access for entities with `[DynamoDbMap]` attributes.

```csharp
// Entity with nested object
[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("city")] public string City { get; set; } = string.Empty;
}

[DynamoDbTable("Customers")]
public partial class Customer
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string CustomerId { get; set; } = string.Empty;
    [DynamoDbMap] [DynamoDbAttribute("address")] public Address ShippingAddress { get; set; } = new();
}

// Filter on nested property (works in .WithFilter() and .Where() on writes, NOT key conditions)
var customers = await table.Customers.Query(x => x.CustomerId == tenantId)
    .WithFilter(x => x.ShippingAddress.City == "Seattle").ToListAsync();
await table.Customers.Put(customer).Where(x => x.ShippingAddress.City == "Seattle").PutAsync();

// Update nested property - generates: SET #address.#city = :v0
await table.Customers.Update(customerId)
    .Set(x => new CustomerUpdateModel { ShippingAddress = new AddressUpdateModel { City = "Portland" } })
    .UpdateAsync();
```

## List Expressions

```csharp fixture=maps-lists
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Filter on list element by index (works in .WithFilter() and .Where(), NOT key conditions)
var items = await table.Items.Query(x => x.Category == "electronics")
    .WithFilter(x => x.Tags[0] == "featured").ToListAsync();
// Dynamic index: int idx = 0; .WithFilter(x => x.Tags[idx] == "featured")

// Append/Prepend - SET #tags = list_append(#tags, :v0) or list_append(:v0, #tags)
await table.Products.Update(productId).Set(x => x.Tags.Append("new-tag")).UpdateAsync();
await table.Products.Update(productId).Set(x => x.Tags.Prepend("priority")).UpdateAsync();
await table.Products.Update(productId).Set(x => x.Tags.AppendRange(new[] { "tag1", "tag2" })).UpdateAsync();
// SetAt/RemoveAt - SET #tags[0] = :v0 or REMOVE #tags[2]
await table.Products.Update(productId).Set(x => x.Tags.SetAt(0, "updated")).UpdateAsync();
await table.Products.Update(productId).Set(x => x.Tags.RemoveAt(2)).UpdateAsync();
// Object initializer form: same operations, and several properties in one call
await table.Products.Update(productId).Set(x => new ProductUpdateModel { Tags = x.Tags.Append("new-tag"), Name = "renamed" }).UpdateAsync();
// Dynamic index - variable, method call, or property (NOT entity parameter)
int index = 1;
await table.Products.Update(productId).Set(x => x.Tags.SetAt(index, "updated")).UpdateAsync();
// Chained SetAt - SET #tags[0] = :v0, #tags[1] = :v1
await table.Products.Update(productId).Set(x => x.Tags.SetAt(0, "a").SetAt(1, "b")).UpdateAsync();
```

| Method | DynamoDB | Notes |
|--------|----------|-------|
| `.Append(item)` | `list_append(#attr, :v)` | Add to end |
| `.Prepend(item)` | `list_append(:v, #attr)` | Add to beginning |
| `.SetAt(idx, val)` | `SET #attr[idx] = :v` | Update at index |
| `.RemoveAt(idx)` | `REMOVE #attr[idx]` | Remove at index |

A bare call (`Set(x => x.Tags.Append("a"))`) applies one operation to one property. Use the object initializer to update several properties in one call.

**DynamoDB Limitation:** Cannot chain SetAt with Append/Prepend/RemoveAt on same list (overlapping paths). Multiple SetAt with different indices is allowed.

**Members of a nested map can be read in update lambdas** (a `[DynamoDbMap]` property of a `[DynamoDbEntity]` class; `x.Meta` is the generated `MetaUpdateExpressions`). The single-operation form takes a list or set operation on a nested member (`Set(x => x.Meta.Keywords.Append("a"))`, `SetAt`, `RemoveAt`, set `Add` and `Delete`) and a numeric `Add` (`Set(x => x.Meta.Counter.Add(1))`). Arithmetic, `Remove` and `IfNotExists` + arithmetic go inside the nested update model and must read the member they assign. Arithmetic, `Add`, `Delete`, list operations and the assignment of a non-null value (`Meta = new MetaUpdateModel { SecretNote = "x" }`) on a nested member that is `[Encrypted]` throw `UnsupportedExpressionException` (a nested type with an `[Encrypted]` member is not supported by Put and reads either; `null`, `Remove()` and `NoUpdate()` work). A nested entity as a list element (`Lines = new List<Line> {...}`, `Append`, `Prepend`, `AppendRange`, `PrependRange`, `SetAt`) throws `UnsupportedExpressionException` in an update: write such items with `Put`. Nested paths use the `[DynamoDbAttribute]` name of the nested property, and an assigned `DateTime` gets its declared `DateTimeKind` and `Format`, as in a Put.
```csharp fixture=maps-lists
// SET #stats.#viewCount = #stats.#viewCount + :v0
await table.Products.Update(productId).Set(x => new ProductUpdateModel { Stats = new StatsUpdateModel { ViewCount = x.Stats.ViewCount + 1 } }).UpdateAsync();
// ADD #stats.#viewCount :v0
await table.Products.Update(productId).Set(x => new ProductUpdateModel { Stats = new StatsUpdateModel { ViewCount = x.Stats.ViewCount.Add(1) } }).UpdateAsync();
// SET #metadata.#keywords = list_append(#metadata.#keywords, :v0)
await table.Products.Update(productId).Set(x => x.Metadata.Keywords.Append("sale")).UpdateAsync();
// Assigning a literal still works: SET #stats.#viewCount = :v0
await table.Products.Update(productId).Set(x => new ProductUpdateModel { Stats = new StatsUpdateModel { ViewCount = 5 } }).UpdateAsync();
```
A nested update model must be built inline (`Stats = new StatsUpdateModel { ... }`). A generated `*UpdateModel` held in a variable, a field, a property or a method result (or a subclass of one) throws `UnsupportedExpressionException` from `Set()`; a captured `null` is still `SET attr = NULL`. To skip a nested map conditionally use the generated `x.Stats.NoUpdate()` as the other branch (the condition must not read `x`; an entity with its own `NoUpdate` property gets no such method).
```csharp fixture=maps-lists
var updateStats = true;
// updateStats = true: SET #stats.#viewCount = :v0. false: no write for stats
await table.Products.Update(productId).Set(x => new ProductUpdateModel { Stats = updateStats ? new StatsUpdateModel { ViewCount = 5 } : x.Stats.NoUpdate() }).UpdateAsync();
```
## Set Operations

```csharp fixture=maps-lists
// Add to set - generates: ADD #categories :v0
await table.Products.Update(productId).Set(x => x.Categories.Add("electronics")).UpdateAsync();
await table.Products.Update(productId).Set(x => x.Categories.Add("a", "b")).UpdateAsync();
// Delete from set - generates: DELETE #categories :v0
await table.Products.Update(productId).Set(x => x.Categories.Delete("clearance")).UpdateAsync();
// Object initializer form, with other properties
await table.Products.Update(productId).Set(x => new ProductUpdateModel { Categories = x.Categories.Add("sale"), Name = "renamed" }).UpdateAsync();
```

## Whole Dictionary Assignment
A whole `Dictionary<string, T>` assigned in an update is stored as a map (`M`) with the values converted as a Put converts them (a `DateTime` takes the declared kind and `Format`; an empty dictionary is `M: {}`, an empty list `L: []`, an empty set and `null` are `NULL`; an unsupported value type throws `UnsupportedExpressionException`). An expression tree cannot contain a dictionary initializer: build the dictionary first.
```csharp fixture=maps-lists
var specs = new Dictionary<string, string> { ["color"] = "red" };
await table.Products.Update(productId).Set(x => new ProductUpdateModel { Specs = specs }).UpdateAsync();
```

## Conditional Filter Patterns

Use `||` and `&&` operators with local boolean conditions to conditionally include or skip filter clauses at translation time.

| Pattern | Local Value | Behavior |
|---------|-------------|----------|
| `localCondition \|\| x.Prop == val` | `true` | Skip filter (return all) |
| `localCondition \|\| x.Prop == val` | `false` | Apply filter |
| `localCondition && x.Prop == val` | `true` | Apply filter |
| `localCondition && x.Prop == val` | `false` | Skip filter (return all) |

```csharp
// Optional filter based on parameter presence
var orders = await table.Orders.Query(x => x.CustomerId == customerId)
    .WithFilter(x => string.IsNullOrWhiteSpace(status) || x.Status == status).ToListAsync();

// Feature flag controlled filter
var items = await table.Items.Query(x => x.Key == key)
    .WithFilter(x => enableDateFilter && x.Date > minDate).ToListAsync();
```

**Rules:** Local condition must not reference entity parameter. OR between two entity conditions throws `UnsupportedExpressionException`.

**Empty Expression Handling:**
When all conditional clauses evaluate to skip (e.g., all local conditions are `true` in OR patterns), the filter is gracefully omitted and the operation executes without filtering. This eliminates the need to wrap `.WithFilter()` in conditional checks.

```csharp
// Safe to use even when all conditions might skip
var orders = await table.Orders.Query(x => x.CustomerId == customerId)
    .WithFilter(x => 
        (string.IsNullOrWhiteSpace(status) || x.Status == status) &&
        (string.IsNullOrWhiteSpace(category) || x.Category == category))
    .ToListAsync();
// If both status and category are null/empty, query executes without filter

// Complex nested OR patterns with mutually exclusive conditions
var items = await table.Items.Query(x => x.Key == key)
    .WithFilter(x => 
        skipAllFilters ||
        (hasValue && x.OptionalField.AttributeExists()) ||
        (!hasValue && x.OptionalField.AttributeNotExists()))
    .ToListAsync();
// When skipAllFilters is true, entire filter is skipped correctly
```

## Encrypted Properties in Expressions

A lambda that uses an `[Encrypted]` property for anything except `AttributeExists()`, `AttributeNotExists()` and `== null` / `!= null` on the property itself throws `UnsupportedExpressionException` when it is built (the one exception is `==` on the source of a `[BlindIndex]`, see "Blind Index" below), in key conditions, `WithFilter()` and `Where()` conditions, on entities, projections, KeysOnly records and nested map members. The attribute is ciphertext that differs on every write, so it never matches, and the value would be sent as plaintext. This covers `==`, `!=`, `<`, `>`, `Between`, `StartsWith`, `Contains`, `CompareTo`, `Size()` (also with a `null` argument), another property on the other side (`x.Ssn == x.Name`), a member or element of the property (also inside an existence check or a null comparison: `x.Ssn.Length.AttributeNotExists()`, `x.Tags[0] == null`), and a bare `bool`. In update expressions, a collection assigned to an `[Encrypted]` property (`Set()` of a list or set, `Add`, `Delete`, `ListAppend`, `ListPrepend`) and `Append`, `Prepend`, `AppendRange`, `PrependRange` and `SetAt` throw too: only a single value is encrypted. A `byte[]` assigned to an `[Encrypted]` `byte[]` is encrypted as its raw bytes and stored as `B`, like `Put`. A rejected lambda leaves nothing in the builder. Format-string and `WithValue()` expressions are not checked: they do not know their attribute. To find items by an encrypted value, compare after the read, or query a separate non-encrypted attribute such as an HMAC of the value. `table.Encrypt()` and `table.EncryptValue()` do not exist.

```csharp skip
.WithFilter(x => x.Ssn == ssn)              // ❌ throws: 'Ssn' is [Encrypted]
.WithFilter(x => x.Ssn.AttributeExists())   // ✅ sends no value
```

## Blind Index (`[BlindIndex]`: written on a put and an update, searched by equality)

`[BlindIndex(Source = nameof(Ssn))]` declares a string property as the blind index (a keyed hash, stored as lowercase hex) of an `[Encrypted]` string property of the same entity. The generator checks it (BIDX001 to BIDX012; BIDX012 warns for `Bits < 256`). For a valid declaration the generated mapper writes the index after the source is encrypted: `Put`, a put in a batch and a put in a transaction, with the hasher registered by `WithBlindIndex` and the ambient `DynamoDbOperationContext.EncryptionContextId`. No attribute is written for a `null` source or one that is empty after normalization. The property is never assigned by the caller and reads back `null`. `Update(...).Set(x => new M { Ssn = ... })` (also in a transaction) keeps it: a value sets the source and the index, `null` stores NULL in the source and removes only the index attribute, `Remove()` removes both, `NoUpdate()` touches neither, and a value that is empty after normalization removes the index attribute. `IfNotExists`, arithmetic and collection helpers on the source, an assignment of the index property, a dynamic field named like the index or the source attribute, and a `Where(lambda)` condition on a blind-indexed property throw `UnsupportedExpressionException`. A raw item, a prebuilt request, a manual `Set("SET ...")` expression and PartiQL do not maintain it. The algorithm is `BlindIndexAlgorithm` and the write path is described in `docs/reference/BlindIndexSpecification.md` ("Writing a blind index in .NET").

```csharp
[DynamoDbTable("Employees")]
public partial class Employee
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("ssn")] public string? Ssn { get; set; }
    // Source is required and [Encrypted]; KeyVersion 1, Normalization None and Bits 256 are the defaults
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [GsiPartitionKey("ssn-index")] [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
    // Rotation: a second index of the same source needs another KeyVersion (the same version is BIDX007)
    [BlindIndex(Source = nameof(Ssn), KeyVersion = 2, Provider = "local", Normalization = BlindIndexNormalization.DigitsOnly, Bits = 64)]
    [GsiPartitionKey("ssn-index-v2")] [DynamoDbAttribute("ssn_idx_v2")]
    public string? SsnIndexV2 { get; set; }
}
```

Search by equality with the source or the index property (the plain value on the right): `table.SsnIndex.Query<Employee>(x => x.Ssn == ssn)` (a key condition of the GSI), `Query(...).WithFilter(x => x.Ssn == ssn)` and `Scan().WithFilter(x => x.SsnIndex == ssn)`, then `ToListAsync()` of the entity. It hashes once per call with the ambient `EncryptionContextId` of that moment, sends one request, decrypts the items and drops each item whose decrypted source is not the value (the page can be shorter than DynamoDB's count; `LastEvaluatedKey` is DynamoDB's, no second request). With `Bits < 256` (build warning BIDX012) on a table that tenants share, scope the search to the tenant (a key condition, or a filter on a plain tenant attribute): the check compares values only, so an item of another tenant that collides makes a tenant-bound encryptor throw or is returned when its value is equal. A source with two bound indexes throws for `x.Ssn == v`: search by an index property. `!=`, ranges, `StartsWith`, `Contains`, `Between`, `Size()` and an equality under `||` or `!` throw `UnsupportedExpressionException`; a value that is empty after normalization throws `BlindIndexException`. A projection that lists the source property answers it too (`ToListAsync<TEntity, TResult>()`, `ToDiscriminatedListAsync<,>()`, `Query<Projection>(x => x.Ssn == v)`); `Count()`, a manual `WithProjection`, the composite terminals, the raw `ToDynamoDbResponseAsync()`, `ToQueryRequest()`, and a projection without the source throw `InvalidOperationException` for a search, before any request. See "Searching a blind index in .NET" in `docs/reference/BlindIndexSpecification.md`.
The index property must be a mapped `string`, cannot be `[Encrypted]`, the base table's `[PartitionKey]` or `[SortKey]`, `[Computed]`, `[Extracted]`, a blob, a map, a TTL field or a related entity, and is not part of a projection (BIDX011). It may be, and for a table-wide search normally is, a `[GsiPartitionKey]`; without that GSI a search is a scan with a filter. A GSI on it must project the source (`ProjectionType.All`, or `Include` with the source in `ProjectedProperties`; not `KeysOnly`: BIDX010). Use it on a `[DynamoDbTable]` entity only (BIDX008).
Hashers, tenant and rotation (guide: `docs/core-features/searchable-encryption.md`): `WithBlindIndex(hasher)` registers the default provider and `WithBlindIndex(name, hasher)` a named one that `[BlindIndex(Provider = name)]` selects; the two shipped hashers (`LocalBlindIndexHasher`, `KmsBlindIndexHasher`) are alternatives, one per index, and switching is a new index. Each hasher offers a set of key versions, and an index whose provider or key version is missing fails at its first write or search with `InvalidOperationException`. The tenant is the ambient `DynamoDbOperationContext.EncryptionContextId` read when the write or search runs. `KeyVersion` (default 1), `Provider`, `Normalization`, `Bits` and the attribute name are not stored in the item and never change in place. **Rotation** declares a second index on the same source with another `KeyVersion` and its own GSI (the same version is BIDX007): every write computes both hashes, a search names one index property (one hash, one request), and `x.Ssn == v` is ambiguous while two exist. The stored text is the lowercase hex of the (truncated) tag with no version prefix. A writer that does not use the mapper (`WithItem`, `WithRequest`, a manual `Set("SET ...")`, PartiQL, non-.NET) writes the index itself in the same request, with `BlindIndexAlgorithm.ComputeStoredValueAsync`. A backfill finds items with `attribute_type(#src, {0}) AND attribute_not_exists(#idx)` (`"B"`), one tenant at a time with the ambient tenant set per tenant, and puts them back or writes the index alone under the condition `#src = :src AND attribute_not_exists(#idx)`. Raw items for the conditioned write come from `ToDynamoDbResponseAsync()` of a query or scan without a search.
```csharp
using Amazon.KeyManagementService;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Encryption.Kms;
using Oproto.FluentDynamoDb.Providers.Encryption;
IFieldEncryptor fieldEncryptor = null!;
var ssnKeyArn = "arn:aws:kms:us-east-1:123456789012:key/1234abcd-12ab-34cd-56ef-1234567890ab";   // a key id or ARN of an HMAC_256 key, never an alias
var masterKeyV2 = new byte[32];
var options = new FluentDynamoDbOptions()
    .WithEncryption(fieldEncryptor)
    .WithBlindIndex(new KmsBlindIndexHasher(new AmazonKeyManagementServiceClient(),
        new KmsKeyPerVersionResolver(new Dictionary<int, string> { [1] = ssnKeyArn }), new[] { 1 }))          // default provider, key version 1
    .WithBlindIndex("local", new LocalBlindIndexHasher(new Dictionary<int, byte[]> { [2] = masterKeyV2 }));   // [BlindIndex(KeyVersion = 2, Provider = "local")]
DynamoDbOperationContext.EncryptionContextId = "tenant-a";   // the tenant of the hash
```

## Stream Conversion (Lambda DynamoDB Streams)

`[GenerateStreamConversion]` generates a mapper from the Lambda `DynamoDBEvent.AttributeValue` image of a stream record to the entity. It needs the `Amazon.Lambda.DynamoDBEvents` package (SEC002 otherwise). Scalars, nullable forms, enums, `List<T>`, `HashSet<T>` and `Dictionary<string, string>` are read with the same invariant text as the entity mapper. A nested `[DynamoDbMap]` entity, a list of nested entities, a `Dictionary<string, T>` of another `T`, a `[JsonBlob]`, a `GeoLocation` and the dynamic fields are read with the code of the entity mapper (the generated code converts those attributes to the SDK `AttributeValue`). A property the stream mapper cannot read gets the warning DYNDB131, a comment in the generated code, and keeps its default value. `[RelatedEntity]` properties are left out without a diagnostic (a stream record is one item). The key properties keep the stored text (`USER#123`), as after a `Get`.

```csharp
using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Streams.Extensions;

[DynamoDbTable("StreamOrders", DiscriminatorProperty = "entity_type", DiscriminatorValue = "ORDER")]
[GenerateStreamConversion]
public partial class StreamOrder
{
    [PartitionKey(Prefix = "ORDER")] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("tags")] public List<string> Tags { get; set; } = new();
}

[DynamoDbTable("StreamSecrets")]
[GenerateStreamConversion]
public partial class StreamSecret
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("secret")] public string Secret { get; set; } = string.Empty;
}

[DynamoDbEntity]
public partial class StreamAddress
{
    [DynamoDbAttribute("street")] public string Street { get; set; } = string.Empty;
}

[DynamoDbTable("StreamShops")]
[GenerateStreamConversion]
public partial class StreamShop
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [DynamoDbMap] [DynamoDbAttribute("address")] public StreamAddress Address { get; set; } = new();
    [DynamoDbAttribute("visits")] public Dictionary<string, int> Visits { get; set; } = new();
}

DynamoDBEvent.StreamRecord streamRecord = new();
IFieldEncryptor fieldEncryptor = null!;

// No [Encrypted] property: synchronous methods
StreamOrder? order = StreamOrder.FromStreamImage(streamRecord, useNewImage: true);       // NewImage, or OldImage with false
StreamOrder? fromImage = StreamOrder.FromDynamoDbStream(streamRecord.NewImage);          // null image returns null

// An [Encrypted] property: asynchronous methods (the counterpart of FromDynamoDbAsync), decrypt with IFieldEncryptor
StreamSecret? secret = await StreamSecret.FromStreamImageAsync(streamRecord, useNewImage: true, fieldEncryptor);
StreamSecret? secretFromImage = await StreamSecret.FromDynamoDbStreamAsync(streamRecord.NewImage, fieldEncryptor);
// StreamSecret.FromDynamoDbStream(...) and FromStreamImage(...) throw NotSupportedException; Process<T>() prefers the async methods

// The Process<T>() pipeline decrypts with WithFieldEncryptor (processor, DiscriminatorStreamProcessorBuilder or one For<T>() registration)
DynamoDBEvent.DynamodbStreamRecord dynamoRecord = new() { EventName = "INSERT", Dynamodb = streamRecord };
await dynamoRecord.Process<StreamSecret>().WithFieldEncryptor(fieldEncryptor).OnInsert((_, s) => Task.CompletedTask).ProcessAsync();

// A nested entity, a list of nested entities, a Dictionary<string, T>, a [JsonBlob] or a GeoLocation: a second form of each method takes the options of the table
FluentDynamoDbOptions options = new();
StreamShop? shop = StreamShop.FromStreamImage(streamRecord, useNewImage: true, options);
StreamShop? shopFromImage = StreamShop.FromDynamoDbStream(streamRecord.NewImage, options);
await dynamoRecord.Process<StreamShop>().WithOptions(options).OnInsert((_, s) => Task.CompletedTask).ProcessAsync();
```

- The async methods take `IFieldEncryptor? fieldEncryptor = null, CancellationToken cancellationToken = default`. An image that holds an encrypted attribute needs an encryptor (`InvalidOperationException` otherwise). The context id is the ambient `DynamoDbOperationContext.EncryptionContextId`.
- `Process<T>()`, `Process().WithDiscriminator(...).For<T>()` and `table.OnStream(record)` read an entity with `[Encrypted]` properties through the async methods when `WithFieldEncryptor(IFieldEncryptor)` is called on the processor, the builder (default for every `For<T>()`) or the `For<T>()` registration (wins over the builder). Without it, the first record fails with a `StreamDeserializationException` that says to call `WithFieldEncryptor`.
- A failed or cancelled decrypt, a text that does not parse and a property setter that throws give a `FormatException` or `OperationCanceledException` that names the property and the type only, with no inner exception and no `Data`; the same holds for a `[Sensitive]` property.
- An item whose discriminator does not match throws `DiscriminatorMismatchException`. The generated `table.OnStream(record).For<T>()` routes a record by the same patterns (`ORDER`, `ORDER#*`, `*#ORDER`, `*#ORDER#*`, `INVOICE#*#LINE#*`, the last as `DiscriminatorStrategy.Complex`). The entity's `MatchesEntity`, the stream mapper, the projection mapper and the router follow the same rules (`docs/reference/DiscriminatorPatternMatching.md`): the literal parts of an inner-wildcard pattern appear in order without overlap, a wildcard may match no text except next to a repeated part (`EMPLOYEE#*#` matches `EMPLOYEE#abc#`, not `EMPLOYEE##`), and a pattern that ends with a literal needs a key that ends with it.
- An entity with a nested entity, a list of nested entities, a `Dictionary<string, T>`, a `[JsonBlob]` or a `GeoLocation` has a second form of each mapper method that takes `FluentDynamoDbOptions` (`FromDynamoDbStream(image, options)`, `FromStreamImage(record, useNewImage, options)`, `FromDynamoDbStreamAsync(image, fieldEncryptor, options, ct)`, `FromStreamImageAsync(record, useNewImage, fieldEncryptor, options, ct)`). A `[JsonBlob]` needs the JSON serializer of the options: without options, an image that holds it throws `InvalidOperationException`. `WithOptions(FluentDynamoDbOptions)` on the processor, the builder (default for every `For<T>()`) or the `For<T>()` registration (wins over the builder) passes the options in the pipeline. A nested value that does not convert throws `DynamoDbMappingException`; a `[Sensitive]` value is not part of it.
- Not read, with DYNDB131: `[BlobStorage]`, a `GeoLocation` without the geospatial package, enum and nested-type lists, a `Format` on an enum, `bool` or `byte[]`, an `[Encrypted]` collection. See `docs/advanced-topics/StreamConversion.md`.

## Common Patterns

```csharp
// Optimistic locking
await table.Users.Update(userId).Set(x => new UserUpdateModel { Version = x.Version + 1 }).Where(x => x.Version == currentVersion).UpdateAsync();

// Conditional put (create only)
await table.Users.Put(user).Where(x => x.UserId.AttributeNotExists()).PutAsync();

// Increment counter
await table.Users.Update(userId).Set(x => new UserUpdateModel { Count = x.Count + 1 }).UpdateAsync();
```

## Key Condition Shortcuts

Simplify common conditional patterns with `KeyCondition` enum and builder methods:

| Method | Enum | Generated Condition |
|--------|------|---------------------|
| `.IfExists()` | `KeyCondition.MustExist` | `attribute_exists(pk) [AND attribute_exists(sk)]` |
| `.IfNotExists()` | `KeyCondition.MustNotExist` | `attribute_not_exists(pk) [AND attribute_not_exists(sk)]` |

```csharp
// Create only (fail if exists)
await table.Users.Put(user).IfNotExists().PutAsync();
await table.Users.PutAsync(user, KeyCondition.MustNotExist);

// Update existing only (prevent upsert)
await table.Users.Update(pk, sk, KeyCondition.MustExist).Set(...).UpdateAsync();
await table.Users.Update(pk, sk).IfExists().Set(...).UpdateAsync();

// Delete only if exists
await table.Users.Delete(pk).IfExists().DeleteAsync();
await table.Users.DeleteAsync(pk, KeyCondition.MustExist);

// Combine with additional conditions
await table.Users.Update(pk, sk)
    .IfExists()
    .Set(x => new UserUpdateModel { Status = "active" })
    .Where(x => x.Status == "pending")
    .UpdateAsync();
```

**KeyCondition Enum Values:**
- `KeyCondition.None` - No automatic condition (default)
- `KeyCondition.MustExist` - Item must exist (all key attributes must exist)
- `KeyCondition.MustNotExist` - Item must not exist (key attributes must not exist)

## Projection Error Handling

The generator checks each projection against its source entity at build time:

| Code | Severity | Cause |
|------|----------|-------|
| PROJ001 | Error | Property has no counterpart on the source (names are case-sensitive) |
| PROJ002 | Error | Type differs from the source property (nullability may differ) |
| PROJ004 | Error | Class is not `partial` |
| PROJ005 | Error | `[UseProjection(typeof(T))]` on an index key property where `T` is missing, is not a class, or is not a projection model (`[DynamoDbProjection]`, `[DynamoDbTable]`, `[DynamoDbEntity]` or `IReadOnlyEntity`) |
| PROJ007 | Error | Property cannot be mapped: record projection, `init` or get-only setter, a related-entity or non-stored (no `[DynamoDbAttribute]`) source property, or an `[Extracted]` property projected without its source key property (an `[Extracted]` property is valid when that key property is also projected) |
| PROJ008 | Warning | On a projection property, `[DynamoDbAttribute]` with another name, `[Encrypted]`, `[BlobStorage]`, `[JsonBlob]`, `[DynamoDbMap]`, `[Sensitive]`, `[Computed]` and `[Extracted]` are ignored: the source property decides |
| PROJ003, FDDB060, FDDB061 | Error | Source unreadable, not an entity of the project, or without table name or partition key |
| DYNDB160 | Error | The source entity has an error of its own and is not generated |
| DYNDB161 | Error | `[UseProjection]` of a projection that has an error: the index is generated with its default result type |

Passing a projection to `Put`, `Update` or `Delete` is a compiler error (CS1503 or CS0311).

```csharp skip
await table.Put(orderSummary).PutAsync();  // ❌ CS1503: cannot convert OrderSummary to Order
```

## FluentResults API (Result Pattern)

The `Oproto.FluentDynamoDb.FluentResults` package provides Result-returning alternatives to all async operations.

```csharp
using Oproto.FluentDynamoDb.FluentResults;
```

### Traditional vs Result Pattern

```csharp
// Traditional (throws exceptions)
var user = await table.Users.Get(userId).GetItemAsync();

// FluentResults (returns Result<T>)
var result = await table.Users.Get(userId).GetItemAsyncResult();
if (result.IsSuccess)
    var user = result.Value;
```

### Result-Returning Methods

| Traditional | FluentResults |
|-------------|---------------|
| `.GetItemAsync()` | `.GetItemAsyncResult()` |
| `.PutAsync()` | `.PutAsyncResult()` |
| `.UpdateAsync()` | `.UpdateAsyncResult()` |
| `.DeleteAsync()` | `.DeleteAsyncResult()` |
| `.ToListAsync()` | `.ToListAsyncResult()` |
| `.ExecuteAsync()` | `.ExecuteAsyncResult()` |
| `.ToCompositeEntityAsync()` | `.ToCompositeEntityAsyncResult()` |
| `.ExecuteAndMapAsync<T1,T2>()` | `.ExecuteAndMapAsyncResult<T1,T2>()` |

### Error Handling

```csharp
var result = await table.Users.Update(userId)
    .Set(x => new UserUpdateModel { Version = x.Version + 1 })
    .Where(x => x.Version == expectedVersion)
    .UpdateAsyncResult();

if (result.IsFailed)
{
    foreach (var error in result.Errors.OfType<DynamoDbError>())
    {
        switch (error)
        {
            case OptimisticLockingError:
                // Retry with fresh data
                break;
            case TransactionCancelledError tce:
                Console.WriteLine($"Cancelled: {string.Join(", ", tce.CancellationReasons)}");
                break;
            default:
                Console.WriteLine($"[{error.ErrorCode}]: {error.Message}");
                break;
        }
    }
}
```

### Common Error Types

| Error Type | ErrorCode | Description |
|------------|-----------|-------------|
| `OptimisticLockingError` | `OPTIMISTIC_LOCKING_FAILED` | Conditional check failed |
| `TransactionCancelledError` | `TRANSACTION_CANCELLED` | Transaction was cancelled |
| `TransactionConflictError` | `TRANSACTION_CONFLICT` | Concurrent transaction |
| `OperationLimitExceededError` | `OPERATION_LIMIT_EXCEEDED` | Too many operations |
| `MissingClientError` | `MISSING_CLIENT` | No DynamoDB client |
| `MappingError` | `MAPPING_ERROR` | Entity mapping failed |
| `EncryptionError` | `ENCRYPTION_FAILED` | Encryption failed |

### UseFluentResults Attribute

```csharp
[DynamoDbTable("Users")]
[UseFluentResults]  // Generates Result-returning convenience methods
public partial class User { ... }

// Generated: GetAsyncResult, PutAsyncResult, DeleteAsyncResult
```

## Table Creation (Integration Testing)

```csharp
using Oproto.FluentDynamoDb.Provisioning;

// Create table from entity metadata
var result = await UsersTable.CreateTableAsync(client, "test-users-table");
var result = await UsersTable.CreateTableAsync(client, "test-users-table", new TableCreationOptions { EnableTtl = true });
```

## Dynamic Fields

Capture and work with DynamoDB attributes not explicitly defined on your entity class. Enable with `[EnableDynamicFields]`.

```csharp
[DynamoDbTable("Nodes")]
[EnableDynamicFields]
public partial class Node
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("v")] public int Version { get; set; }
    // Dynamic fields captured automatically in DynamicFields property
}
```

### Basic Operations

```csharp
var node = await table.Nodes.Get(pk, sk).GetItemAsync();

// Read/write individual fields
var value = node.DynamicFields.GetString("customField");
node.DynamicFields.SetString("customField", "newValue");
node.DynamicFields.SetInt("counter", 42);
node.DynamicFields.Remove("obsoleteField");

// Change tracking for incremental updates
await table.Nodes.Update(pk, sk)
    .Set(x => new NodeUpdateModel { DynamicFields = node.DynamicFields.ChangesOnly() })
    .UpdateAsync();
```

### Prefix-Based Operations

For sparse attribute patterns using naming conventions (e.g., `c_{id}` for children, `t_{id}` for transactions):

```csharp
// Discover field names by prefix
var childFieldNames = node.DynamicFields.GetFieldNamesByPrefix("c_");  // ["c_ABC", "c_DEF", ...]

// Get all fields matching prefix as raw AttributeValues
var childFields = node.DynamicFields.GetByPrefix("c_");  // Keys: "c_ABC", "c_DEF"
var childFieldsStripped = node.DynamicFields.GetByPrefixWithStrippedKeys("c_");  // Keys: "ABC", "DEF"

// Remove all fields matching prefix
int removedCount = node.DynamicFields.RemoveByPrefix("c_");  // Returns count removed
```

### Typed Map Operations

Store and retrieve nested `[DynamoDbEntity]` types as Map attributes:

```csharp
// Define nested entity type
[DynamoDbEntity]
public partial class ChildRef
{
    [DynamoDbAttribute("amt")] public decimal Amount { get; set; }
    [DynamoDbAttribute("status")] public string Status { get; set; } = string.Empty;
}

// Get typed entity from Map field
var child = node.DynamicFields.GetMap<ChildRef>("c_ABC123");  // Returns null if missing
if (node.DynamicFields.TryGetMap<ChildRef>("c_ABC123", out var childRef))
    Console.WriteLine(childRef.Amount);

// Set typed entity as Map field
node.DynamicFields.SetMap("c_ABC123", new ChildRef { Amount = 100m, Status = "active" });
node.DynamicFields.SetMap<ChildRef>("c_ABC123", null);  // Removes field

// Get all Map fields matching prefix as typed entities
var children = node.DynamicFields.GetMapsByPrefix<ChildRef>("c_");  // Keys: "c_ABC", "c_DEF"
var childrenStripped = node.DynamicFields.GetMapsByPrefixWithStrippedKeys<ChildRef>("c_");  // Keys: "ABC", "DEF"
```

### Bulk Operations

Efficiently add/remove multiple fields:

```csharp
// Set multiple raw AttributeValues
node.DynamicFields.SetMany(new Dictionary<string, AttributeValue>
{
    ["field1"] = new AttributeValue { S = "value1" },
    ["field2"] = new AttributeValue { N = "42" }
});

// Set multiple fields with prefix prepended to keys
node.DynamicFields.SetManyWithPrefix("t_", new Dictionary<string, AttributeValue>
{
    ["TXN001"] = new AttributeValue { S = "pending" },  // Stored as "t_TXN001"
    ["TXN002"] = new AttributeValue { S = "complete" }  // Stored as "t_TXN002"
});

// Set multiple typed entities with prefix
node.DynamicFields.SetMapsWithPrefix("c_", new Dictionary<string, ChildRef>
{
    ["ABC"] = new ChildRef { Amount = 100m },  // Stored as "c_ABC"
    ["DEF"] = new ChildRef { Amount = 200m }   // Stored as "c_DEF"
});

// Remove multiple fields by name
int removed = node.DynamicFields.RemoveMany(new[] { "c_ABC", "c_DEF", "t_TXN001" });
```

### Sparse Attribute Pattern Example

Complete example for tree nodes with dynamic children:

```csharp
[DynamoDbTable("BalanceTree")]
[EnableDynamicFields]
public partial class TreeNode
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("v")] public int Version { get; set; }
}

[DynamoDbEntity]
public partial class ChildReference
{
    [DynamoDbAttribute("subtotal")] public decimal Subtotal { get; set; }
}

// Load and modify
var node = await table.TreeNodes.Get(pk, sk).GetItemAsync();

// Read all children
var children = node.DynamicFields.GetMapsByPrefixWithStrippedKeys<ChildReference>("c_");
foreach (var (childId, child) in children)
    Console.WriteLine($"Child {childId}: {child.Subtotal}");

// Add new children
node.DynamicFields.SetMapsWithPrefix("c_", new Dictionary<string, ChildReference>
{
    ["newChild1"] = new ChildReference { Subtotal = 500m },
    ["newChild2"] = new ChildReference { Subtotal = 300m }
});

// Remove old children
node.DynamicFields.RemoveByPrefix("old_");

// Save with optimistic locking
await table.TreeNodes.Update(pk, sk)
    .Set(x => new TreeNodeUpdateModel
    {
        Version = x.Version + 1,
        DynamicFields = node.DynamicFields.ChangesOnly()
    })
    .Where(x => x.Version == node.Version)
    .UpdateAsync();
```

### Method Reference

| Method | Returns | Description |
|--------|---------|-------------|
| `GetFieldNamesByPrefix(prefix)` | `IEnumerable<string>` | Field names matching prefix |
| `GetByPrefix(prefix)` | `Dictionary<string, AttributeValue>` | Fields with full keys |
| `GetByPrefixWithStrippedKeys(prefix)` | `Dictionary<string, AttributeValue>` | Fields with prefix stripped |
| `RemoveByPrefix(prefix)` | `int` | Remove all matching, return count |
| `GetMap<T>(fieldName)` | `T?` | Get Map as typed entity |
| `TryGetMap<T>(fieldName, out T?)` | `bool` | Try get Map as typed entity |
| `SetMap<T>(fieldName, entity)` | `void` | Set typed entity as Map |
| `GetMapsByPrefix<T>(prefix)` | `Dictionary<string, T>` | Get all Maps as typed entities |
| `GetMapsByPrefixWithStrippedKeys<T>(prefix)` | `Dictionary<string, T>` | Same with stripped keys |
| `SetMany(fields)` | `void` | Set multiple AttributeValues |
| `SetManyWithPrefix(prefix, fields)` | `void` | Set multiple with prefix |
| `SetMapsWithPrefix<T>(prefix, entities)` | `void` | Set multiple typed entities |
| `RemoveMany(fieldNames)` | `int` | Remove multiple, return count |
