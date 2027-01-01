---
title: "Entity Definition"
category: "core-features"
order: 1
keywords: ["entity", "attributes", "keys", "computed", "extracted", "GSI", "source generation"]
related: ["BasicOperations.md", "QueryingData.md", "../getting-started/FirstEntity.md", "../reference/AttributeReference.md"]
---

[Documentation](../README.md) > [Core Features](README.md) > Entity Definition

# Entity Definition

[Next: Basic Operations](BasicOperations.md)

---

This guide covers comprehensive entity definition patterns in Oproto.FluentDynamoDb, including advanced features like computed keys, extracted keys, and Global Secondary Indexes.

## Basic Entity Structure

Every DynamoDB entity requires:

1. **`[DynamoDbTable]` attribute** - Specifies the table name
2. **`partial` keyword** - Enables source generation
3. **At least one `[PartitionKey]`** - Defines the partition key
4. **`[DynamoDbAttribute]` on properties** - Maps properties to DynamoDB attributes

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
}
```

## Record Type Entities

A `record` (record class) is a valid entity under the same rules as a class: the generated mapper creates the entity with `new T()` and assigns each mapped property, so every mapped property has a `{ get; set; }` accessor, and the type has a constructor that takes no required arguments. See [Requirements for Entities](#requirements-for-entities).

### Basic Record Entity

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("products")]
public partial record Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}

// Usage
var product = new Product
{
    ProductId = "prod-123",
    Name = "Widget",
    Price = 29.99m
};

await table.Products.PutAsync(product);
```

### Record with Computed Keys

Records work with all key patterns including computed keys:

```csharp
[DynamoDbTable("transactions")]
public partial record Transaction
{
    public string TransactionId { get; set; } = string.Empty;
    public string AccountId { get; set; } = string.Empty;

    [PartitionKey]
    [Computed(nameof(AccountId), Format = "ACCOUNT#{0}")]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;

    [SortKey]
    [Computed(nameof(TransactionId), Format = "TXN#{0}")]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }

    [DynamoDbAttribute("timestamp")]
    public DateTimeOffset Timestamp { get; set; }
}
```

A record keeps its value equality and its `with` expression, because the entity is an ordinary record class.
### Requirements for Entities

A class or record that is marked `[DynamoDbTable]` or `[DynamoDbEntity]` is created and filled by the generated mapper. The generator checks these requirements when it builds the entity and reports an error that names the property or the type, instead of generating code that does not compile:

- Every mapped property, and every `[Extracted]` property, has a `{ get; set; }` accessor. `private set` and `protected set` are valid. An `init` accessor, a property without a setter and a `required` property are [DYNDB136](../diagnostics/DYNDB/DYNDB136.md). A `required` property with `{ get; set; }` is valid when the parameterless constructor has `[SetsRequiredMembers]`. A key with a constant value (`public string Sk => "PROFILE";`) is not assigned and is valid.
- The type has a constructor that can be called without arguments: the implicit one, one you declare, or one whose parameters are all optional. The type is a `class` or a `record` (not a `struct` or a `record struct`) and is not `abstract`. Otherwise the error is [DYNDB137](../diagnostics/DYNDB/DYNDB137.md).
- Declare the properties of a record in its body. A positional record (`record Event(string EventId)`) has a constructor with required parameters, and its attributes cannot be written with `[property: ...]` for the generator, so it is also DYNDB137.

```csharp
[DynamoDbTable("events")]
public partial record Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string EventId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("timestamp")]
    public DateTime Timestamp { get; set; }
}
```

## Attribute Mapping

### DynamoDbTable Attribute

Marks a class as a DynamoDB entity and specifies the table name:

```csharp
// Simple table name
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}
```

```csharp
// Legacy entity discriminator (deprecated - use new discriminator properties)
[DynamoDbTable("entities", EntityDiscriminator = "USER")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}
```

**Entity Discriminator Use Case:** When storing multiple entity types in a single table (single-table design), the discriminator helps identify the entity type.

### Flexible Discriminator Configuration

The library supports flexible discriminator strategies for single-table designs:

#### Attribute-Based Discriminator

Use a dedicated attribute to identify entity types:

```csharp
[DynamoDbTable("entities",
    DiscriminatorProperty = "entity_type",
    DiscriminatorValue = "USER",
    IsDefault = true)]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}

[DynamoDbTable("entities",
    DiscriminatorProperty = "entity_type",
    DiscriminatorValue = "ORDER")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
}
```

#### Sort Key Pattern Discriminator

Use sort key prefixes to identify entity types:

```csharp
[DynamoDbTable("entities",
    DiscriminatorProperty = "SK",
    DiscriminatorPattern = "USER#*")]
public partial class User 
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string TenantId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty; // e.g., "USER#user123"
}
```

#### Pattern Matching Syntax

Discriminator patterns support wildcard matching:

| Pattern | Matches | Example |
|---------|---------|---------|
| `USER#*` | Starts with "USER#" | `USER#123`, `USER#abc` |
| `*#USER` | Ends with "#USER" | `TENANT#abc#USER` |
| `*#USER#*` | Contains "#USER#" | `TENANT#abc#USER#123` |
| `USER` | Exact match | `USER` only |

Patterns with a wildcard between two literal parts (`INVOICE#*#LINE#*`) are matched by the rules of [Discriminator Pattern Matching](../reference/DiscriminatorPatternMatching.md).

#### GSI-Specific Discriminators

Different discriminators can be used for GSI queries:

```csharp
[DynamoDbTable("entities",
    DiscriminatorProperty = "SK",
    DiscriminatorPattern = "USER#*")]
public partial class User 
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string TenantId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;
    
    // GSI uses different discriminator pattern
    [GsiPartitionKey("StatusIndex",
        DiscriminatorProperty = "GSI1SK",
        DiscriminatorPattern = "USER#*")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    
    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("gsi1sk")]
    public string StatusSortKey { get; set; } = string.Empty;
}
```

**Backward Compatibility:** The legacy `EntityDiscriminator` property is still supported but deprecated. It's equivalent to setting `DiscriminatorProperty="entity_type"` and `DiscriminatorValue` to the discriminator value.

### DynamoDbAttribute Attribute

Maps C# properties to DynamoDB attribute names:

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    
    // Property name: Name
    // DynamoDB attribute name: product_name
    [DynamoDbAttribute("product_name")]
    public string Name { get; set; } = string.Empty;
    
    // Property name: Price
    // DynamoDB attribute name: price
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}
```

**Best Practice:** Use short, generic attribute names (like `pk`, `sk`) for single-table design, or descriptive names (like `userId`, `email`) for dedicated tables.
**`DateTime` properties:** `DateTimeKind` declares the kind that a `DateTime` is converted to and labelled with (see the [DateTime Kind Guide](datetime-kind-guide.md)). `DateTimeEnforcement` is accepted next to it on `[DynamoDbAttribute]`, and as a default on `[DynamoDbTable]` and `[DynamoDbEntity]`. The generator validates it, `Declared` reports build warnings for a `DateTime` without a declared kind and for a `Format` that writes a false zone, and `Strict` makes those errors and checks the `Kind` of the values that the entity writes, of the values of lambda conditions, filters and updates, and of the `DateTime` components of a computed key, see [DateTimeEnforcement](../reference/AttributeReference.md#datetimeenforcement).

### Enum Properties

An enum property needs only `[DynamoDbAttribute]`. By default it is stored as the name of the member in an `S` attribute. `Format` changes the text, and the same property types work as a nullable, in a list, as a map value, in a nested map, as a key and with `[Encrypted]`:

```csharp
public enum OrderStatus { Pending, Processing, Shipped, Delivered, Cancelled }

[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    // Default: the member name, { "S": "Shipped" }
    [DynamoDbAttribute("status")]
    public OrderStatus Status { get; set; }

    // Format = "D": the number as text, { "S": "2" }
    [DynamoDbAttribute("status_code", Format = "D")]
    public OrderStatus StatusCode { get; set; }

    // Nullable: null is not written, and a missing attribute reads as null
    [DynamoDbAttribute("previous_status")]
    public OrderStatus? PreviousStatus { get; set; }

    // A list of enums: a list (L) of names
    [DynamoDbAttribute("history")]
    public List<OrderStatus> History { get; set; } = new();

    // A map with enum values: a map (M) of names
    [DynamoDbAttribute("status_by_region")]
    public Dictionary<string, OrderStatus> StatusByRegion { get; set; } = new();
}
```

| Property type | Stored |
|---------------|--------|
| `OrderStatus` | `S`, the member name (`Shipped`). A value that has no member is stored as its number text (`77`). |
| `OrderStatus` with `Format` | `S`, the formatted text, see [Enum Format](#enum-format). The number of `Format = "D"` is text in an `S` attribute, not a number in an `N` attribute. |
| `OrderStatus?` | The same as above. `null` is not written. |
| `List<OrderStatus>` | `L` of `S` names. `Format` is not applied. |
| `Dictionary<string, OrderStatus>` | `M` of `S` names. `Format` is not applied. |
| `OrderStatus` in a `[DynamoDbMap]` type | The same as a property of the table entity. |
| `OrderStatus` with `[Encrypted]` | `B`, the ciphertext of the member name, or of the text of `Format = "D"`, `G` or `F`. See [Encrypted Enums](#encrypted-enums). |
| `OrderStatus` as a partition key, sort key or index key | `S`, the member name, or the formatted text with `Format`. See [Non-String Key Types](#non-string-key-types). |
| `HashSet<OrderStatus>` | Not supported: the build error [DYNDB106](../diagnostics/DYNDB/DYNDB106.md). Use a `List<OrderStatus>`. |

An update expression writes the same text as `Put`: `Set(x => new OrderUpdateModel { Status = OrderStatus.Delivered, StatusCode = OrderStatus.Delivered })` stores `status = "Delivered"` and `status_code = "3"`.

#### Enum Format

`Format` stores the enum as the formatted text and reads it back with `Enum.Parse`:

| Format | Stored text for `Status.Active` (value 2) | Read back |
|--------|--------------------------------------------|-----------|
| none or `G` | `Active` | the name |
| `D` | `2` | the number |
| `F` | `Active` (flag names for a `[Flags]` enum, such as `Read, Write`) | the name or the flag names |

```csharp
public enum Status { Pending = 1, Active = 2 }

[DynamoDbTable("accounts")]
public partial class Account
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;

    [DynamoDbAttribute("status", Format = "D")]
    public Status Status { get; set; }

    [DynamoDbAttribute("previous_status", Format = "D")]
    public Status? PreviousStatus { get; set; }
}
```

Any other format (`X`, `N`, `0000`) cannot be reversed, and a hexadecimal text that has only digits would read as a different value, so it is the build error [DYNDB138](../diagnostics/DYNDB/DYNDB138.md). `Format` on a `List<enum>` is not applied: the elements are stored as names.

A `[Flags]` enum is stored as the names that `ToString()` gives, for example `Read, Write`, and `Format = "F"` stores the same text. A flags value that has no name stores its number (`8`).

#### Reading Enum Attributes

- The reader accepts the name and the number text for every enum property, whatever its `Format`: `Enum.Parse` reads `Shipped` and `2`. A property whose `Format` you add or remove still reads the items written before the change, and new writes use the new text.
- A name is case-sensitive. A text that is not a member name (`shipped`, `Unknown`) throws a `DynamoDbMappingException` whose inner exception is an `ArgumentException`. An `[Encrypted]` enum reads the decrypted name with `Enum.TryParse` and throws a `DynamoDbMappingException` whose inner exception is a `FormatException` that does not quote the text (see [Encrypted Enums](#encrypted-enums)).
- A number text is read as that number even when no member has it: `99` reads as `(OrderStatus)99`.
- An attribute of type `N` is not read. It throws a `DynamoDbMappingException` whose inner exception is an `ArgumentNullException`, because the reader takes the text from the `S` member of the attribute. The AWS SDK for .NET object persistence model stores an enum as a number in an `N` attribute ([AWS Developer Blog](https://aws.amazon.com/blogs/developer/dynamodb-datamodel-enum-support/)), so attributes that it wrote need a one-time rewrite to `S` before an entity of this library reads them.
- A non-nullable enum property keeps its default value (`(OrderStatus)0`, which is a member only when one has the value 0) when the item has no such attribute. A nullable property is `null` when the attribute is missing or `NULL`.

#### Choosing the Stored Text

- **The name (default)** is readable in the console and in other tools, and survives adding and reordering members. Renaming or removing a member breaks reading the old items that hold it, because a name that is not a member throws.
- **`Format = "D"`** survives renaming a member. Renumbering a member, or changing the value of one, makes old items read as another member without an error, because every number reads.

#### Encrypted Enums

An `[Encrypted]` enum is encrypted as its member name and stored in a binary (`B`) attribute. A `Format` of `D`, `G` or `F` is applied before the value is encrypted, as on a property that is not encrypted (`Format = "D"` encrypts the number text `1`, `F` the flag names), and any other format is ignored and encrypts the name. The reader parses the name or the number text and has no other form. A `null` of a nullable enum is not written. A decrypted text that is not a member name (a renamed or removed member) throws a `DynamoDbMappingException` whose inner exception is a `FormatException` that names the property and the type but not the text. A lambda that compares an encrypted enum throws `UnsupportedExpressionException`, as for every encrypted property: see [Encrypted Properties in Expressions](encryption-guide.md#encrypted-properties-in-expressions).

```csharp
public enum Clearance { Public, Internal, Restricted }

[DynamoDbTable("documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string DocumentId { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("clearance")]
    public Clearance Clearance { get; set; }

    [Encrypted]
    [DynamoDbAttribute("previous_clearance")]
    public Clearance? PreviousClearance { get; set; }
}
```

## Key Definitions

### Partition Key

Every entity must have exactly one partition key:

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}
```

**Generated Code:** A key without a prefix or a `[Computed]` format needs no key builder, so the generator emits no `Keys.Pk()` for this entity. Pass the value directly, for example `table.Users.GetAsync("user123")`.

### Sort Key

Add a sort key for composite primary keys:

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
}
```

**Generated Code:** A key without a prefix or a `[Computed]` format needs no key builder, so the generator emits no `Keys.Pk()` or `Keys.Sk()` for this entity. Pass the values directly, for example `table.Orders.GetAsync("customer123", "order456")`.

### Non-String Key Types

Partition keys and sort keys can use non-string .NET types such as enums, numeric types, `Guid`, `DateTime`, `DateOnly`, `TimeOnly`, `char`, and `TimeSpan`. The source generator automatically handles the correct DynamoDB serialization:

```csharp
[DynamoDbTable("sensors")]
public partial class SensorReading
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public int SensorId { get; set; }
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public DateTime Timestamp { get; set; }
}
```

The generated accessor methods use the native .NET type as the parameter and construct the correct `AttributeValue` internally:

```csharp
[DynamoDbTable("sensors")]
public partial class SensorReading
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public int SensorId { get; set; }

    [SortKey]
    [DynamoDbAttribute("sk")]
    public DateTime Timestamp { get; set; }
}

var dateTime = new DateTime(2024, 3, 15, 10, 30, 0, DateTimeKind.Utc);

// Generated: Get(int pK, DateTime sK) with correct DynamoDB AttributeValue construction
var reading = await table.SensorReadings.Get(42, dateTime).GetItemAsync();
await table.SensorReadings.Delete(42, dateTime).DeleteAsync();
```

**Supported non-string key types:**

| .NET Type | DynamoDB Type | Serialization |
|-----------|--------------|---------------|
| `int`, `long`, `double`, `decimal`, etc. | N (number) | `.ToString(CultureInfo.InvariantCulture)` |
| `Guid` | S (string) | `.ToString()` |
| `DateTime` | S (string) | `.ToString("O")` (ISO 8601) |
| `DateOnly` | S (string) | `.ToString("O", CultureInfo.InvariantCulture)` |
| `TimeOnly` | S (string) | `.ToString("O", CultureInfo.InvariantCulture)` |
| `char` | S (string) | The character, one UTF-16 code unit |
| `TimeSpan` | N (number) | `Ticks`, invariant decimal digits (see [`char` and `TimeSpan` Properties](#char-and-timespan-properties)) |
| Enum types | S (string) | `.ToString()` (name) or `.ToString("D")` (the number as text, still an `S` key) |
| `bool` | BOOL | Direct value |

A number property is stored in `N` with `.` as the decimal separator and no group separator, whatever the current culture of the machine, and it is read back with the invariant culture. A stored text such as `3,5` is rejected with a `FormatException` and is never read as 35. The text of a number inside a key string (a prefixed key or a computed key) is the same invariant text, see [Key Text of a Computed Key Component](#key-text-of-a-computed-key-component).

**Custom formats** via `[DynamoDbAttribute(Format = "...")]`:

```csharp
// Enum with numeric representation
[SortKey]
[DynamoDbAttribute("sk", Format = "D")]
public MyEnum Category { get; set; }

// DateTime with custom format
[SortKey]
[DynamoDbAttribute("sk", Format = "yyyy-MM-dd")]
public DateTime EventDate { get; set; }

// DateTime with UTC normalization
[SortKey]
[DynamoDbAttribute("sk", DateTimeKind = DateTimeKind.Utc)]
public DateTime CreatedAt { get; set; }
```

An enum key is an `S` attribute. With `Format = "D"` it holds the number as text, and `S` keys sort as text, so `10` sorts before `2`. The generated typed `Get`, `Update` and `Delete` overloads take the enum values (`table.Tickets.GetAsync(Priority.High, Severity.Low)` for a partition key of type `Priority` and a sort key of type `Severity`), and apply the `Format` of the key property. Read [Enum Properties](#enum-properties) for how an enum attribute is read.

**A key part cannot be null.** A partition or sort key of a nullable value type (`int?`, `Guid?`, `DateTime?` and the others above) is a build error, see [Nullable Parts of a Key](#nullable-parts-of-a-key).

> **Note:** A `Prefix` is only valid on a `string` key. A `Prefix` on a non-string key property (`int`, `Guid`, `DateTime`, an enum, `char`, `TimeSpan` and the others above) is a build error, see [DYNDB129](../diagnostics/DYNDB/DYNDB129.md). To put a prefix on a typed value, use a `[Computed]` string key with the prefix in the format (`[Computed("CUSTOMER#{CustomerId}")]`); a computed key takes `string` parameters in `.WithKey()` and the typed components in `Keys.Pk(...)`.

### Nullable Parts of a Key

A key is built from its parts, and an item cannot be addressed by a part that is missing. The generated `Keys` builders and the typed `Get`, `Update` and `Delete` overloads take every part as a parameter, so these shapes are a build error ([DYNDB132](../diagnostics/DYNDB/DYNDB132.md)) that names the property:

- a partition key or sort key of a nullable value type (`int?`, `long?`, `decimal?`, `bool?`, `Guid?`, `DateTime?`, `DateTimeOffset?`, `DateOnly?`, `TimeOnly?`, `char?`, `TimeSpan?`, an enum that can be null)
- a nullable value type component of a computed key, in a partition key, a sort key or an index key
- a `string?` component of a computed partition key or sort key

```csharp skip
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("CUSTOMER#{CustomerId}")]
    public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0)]
    public int? CustomerId { get; set; }   // DYNDB132: a key part cannot be null
}
```

Declare the part with the non-nullable type. When the item can have no value for the part, store a default value such as `0` or `Guid.Empty`, or leave the part out of the key:

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("CUSTOMER#{CustomerId}")]
    public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0)]
    public int CustomerId { get; set; }
}
```

These nullable forms compile and are not reported: a `string?` partition key or sort key (with or without a `Prefix`), a `string?` component of a computed index key (`[GsiPartitionKey]`, `[GsiSortKey]`, `[LsiSortKey]`), and a nullable value type as a bare index key. The `Keys` builders still throw `ArgumentNullException` for a `null` string part at run time. A nullable property that is not part of any key is not affected.

### `char` and `TimeSpan` Properties

`char`, `char?`, `TimeSpan` and `TimeSpan?` are supported property types, alone and as `List<char>` and `List<TimeSpan>`. The same forms apply to key properties, filters, conditions, updates and projections.

```csharp
[DynamoDbTable("races")]
public partial class Race
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string RaceId { get; set; } = string.Empty;

    // TimeSpan sort key: stored as a number, so items sort in time order
    [SortKey]
    [DynamoDbAttribute("start_offset")]
    public TimeSpan StartOffset { get; set; }

    [DynamoDbAttribute("category")]
    public char Category { get; set; }

    [DynamoDbAttribute("cutoff")]
    public TimeSpan? Cutoff { get; set; }

    [DynamoDbAttribute("flags")]
    public List<char> Flags { get; set; } = new();

    [DynamoDbAttribute("splits")]
    public List<TimeSpan> Splits { get; set; } = new();
}
```

**Stored forms:**

| .NET Type | DynamoDB Type | Stored value | Read back with |
|-----------|--------------|--------------|----------------|
| `char`, `char?` | S (string) | One character, for example `"A"` | `char.Parse` |
| `TimeSpan`, `TimeSpan?` | N (number) | `TimeSpan.Ticks` in invariant decimal digits, for example `"36000000000"` for one hour | `TimeSpan.FromTicks` |
| `List<char>` | L of S | One one-character string per element | element rule above |
| `List<TimeSpan>` | L of N | One tick count per element | element rule above |

A `null` nullable value is not written, as for every other nullable property. A `HashSet<char>` or `HashSet<TimeSpan>` is not supported and reports [DYNDB106](../diagnostics/DYNDB/DYNDB106.md).

**Why a `TimeSpan` is a number of ticks.** DynamoDB compares numbers numerically, so a sort key query, `BETWEEN`, `<` and `>` on a `TimeSpan` follow time order for negative values, zero, one tick and multi-day values. A text form such as `"c"` does not: in string order `"10.00:00:00"` sorts before `"2.00:00:00"`, and `"-2.00:00:00"` sorts after `"-1.00:00:00"`. A tick count also holds every value exactly, from `TimeSpan.MinValue` to `TimeSpan.MaxValue`, and does not depend on the culture. The cost is that a stored value is not readable in the DynamoDB console: one hour shows as `36000000000`.

**A `TimeSpan` has no `Format`.** `[DynamoDbAttribute(Format = ...)]` on a `char` or `TimeSpan` property is a build error, see [DYNDB128](../diagnostics/DYNDB/DYNDB128.md). If you need a readable text form, store a `string` property and convert it in your own code.

**A `char` is one UTF-16 code unit.** A character outside the Basic Multilingual Plane, such as an emoji, is two `char` values and cannot be a `char` property. A stored string that is empty or longer than one character throws `DynamoDbMappingException` when the item is read. A lone surrogate (`'\uD800'`) cannot travel through a DynamoDB request, because the request body is UTF-8.

**Existing data.** Neither type could be used on an entity before, so no stored attribute needs a migration. A `TimeSpan` attribute that holds a string (for example text you wrote with the raw SDK) throws `DynamoDbMappingException` when it is read.

**Filters, conditions and key conditions.** The expression translators compare a `char` as a one-character string and a `TimeSpan` as its tick count:

```csharp
using System.Globalization;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;

// The Race entity from above, abridged
[DynamoDbTable("races")]
public partial class Race
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string RaceId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("start_offset")]
    public TimeSpan StartOffset { get; set; }

    [DynamoDbAttribute("category")]
    public char Category { get; set; }

    [DynamoDbAttribute("cutoff")]
    public TimeSpan? Cutoff { get; set; }
}

var raceId = "race-2024";
var cutoff = TimeSpan.FromMinutes(30);

// The table class is generated from [DynamoDbTable("races")]
var table = new RacesTable(client, "races");

// PREFERRED: Lambda expression
var races = await table.Races.Query(x => x.RaceId == raceId && x.StartOffset >= cutoff)
    .WithFilter(x => x.Category == 'A')
    .ToListAsync();

// ALTERNATIVE: Format string
var races2 = await table.Races.Query("pk = {0} AND start_offset >= {1}", raceId, cutoff)
    .WithFilter("category = {0}", 'A')
    .ToListAsync();

// EXPLICIT CONTROL: Manual
var races3 = await table.Races.Query()
    .Where("pk = :pk AND start_offset >= :offset")
    .WithValue(":pk", raceId)
    .WithValues(values => values[":offset"] = new AttributeValue { N = cutoff.Ticks.ToString(CultureInfo.InvariantCulture) })
    .WithFilter("category = :category")
    .WithValue(":category", "A")
    .ToListAsync();
```

`Between`, `<`, `>`, `<=`, `>=`, `!=` and `CompareTo` work on both types. On a `TimeSpan` they compare numbers. On a `char` they compare the one-character strings in ordinal order.

**Updates.** `char` and `TimeSpan` values assigned in `Set(...)` are written in the stored form:

```csharp
// The Race entity from above, abridged
[DynamoDbTable("races")]
public partial class Race
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string RaceId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("start_offset")]
    public TimeSpan StartOffset { get; set; }

    [DynamoDbAttribute("category")]
    public char Category { get; set; }

    [DynamoDbAttribute("cutoff")]
    public TimeSpan? Cutoff { get; set; }
}

var raceId = "race-2024";
var cutoff = TimeSpan.FromSeconds(30);
var table = new RacesTable(client, "races");

await table.Races.Update(raceId, TimeSpan.FromMinutes(30))
    .Set(x => new RaceUpdateModel
    {
        Category = 'B',
        Cutoff = cutoff   // SET #cutoff = :v with the tick count
    })
    .UpdateAsync();
```

#### Keys

- **A bare key property** of type `TimeSpan` (key type `N`) or `char` (key type `S`) works for the table and for index keys. The generated accessors take the native type: `table.Races.Get(raceId, TimeSpan.FromMinutes(30))`. A `TimeSpan` key sorts in time order.
- **A `Prefix` on a `char` or `TimeSpan` key property** is a build error, as on every non-string key, see [DYNDB129](../diagnostics/DYNDB/DYNDB129.md).
- **A computed key** (`[Computed]` with a separator or a format) can use `char` and `TimeSpan` components. The generated `Keys.Pk(...)`, `Keys.Sk(...)`, `Keys.Extract*Components(...)` and the entity mapper all use the same text: a `char` component is the character and a `TimeSpan` component is its tick count in invariant decimal digits.

```csharp
[DynamoDbTable("heats")]
public partial class Heat
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string HeatId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("LANE#{Lane}#T#{Offset}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public char Lane { get; set; }

    [Extracted("Sk", 1)]
    public TimeSpan Offset { get; set; }
}

var sk = Heat.Keys.Sk('B', TimeSpan.FromMinutes(90));          // "LANE#B#T#54000000000"
var (lane, offset) = Heat.Keys.ExtractSkComponents(sk);        // ('B', 01:30:00)
```

Limits of computed keys with these types:

- A key built from ticks is a string, so it sorts as text. `"9"` sorts after `"10"`, and negative values do not sort in time order. When the order matters, use a bare `TimeSpan` key property, which is stored as a number.
- A `char` component that equals the separator breaks the split of the key, as a string component that contains the separator does.
- A format specifier on a `TimeSpan` component (`{Offset:c}`) is a build error ([DYNDB130](../diagnostics/DYNDB/DYNDB130.md)), because `Keys.Extract*Components` reads ticks. Leave out the specifier.
- `char?` and `TimeSpan?` cannot be components of a computed key. A nullable component is a build error ([DYNDB132](../diagnostics/DYNDB/DYNDB132.md)), see [Nullable Parts of a Key](#nullable-parts-of-a-key).

### Key Prefixes

Add prefixes to partition and sort keys for better organization:

```csharp
[DynamoDbTable("entities")]
public partial class User
{
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    [SortKey(Prefix = "PROFILE")]
    [DynamoDbAttribute("sk")]
    public string ProfileType { get; set; } = "MAIN";
}
```

**Generated Code:**
```csharp skip
// Generated in User.g.cs (abridged)
public partial class User
{
    public static partial class Keys
    {
        public static string Pk(string userId)
        {
            return $"USER#{userId}";
        }

        public static string Sk(string profileType)
        {
            return $"PROFILE#{profileType}";
        }
    }
}
```

**Usage:**
```csharp
[DynamoDbTable("entities")]
public partial class User
{
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [SortKey(Prefix = "PROFILE")]
    [DynamoDbAttribute("sk")]
    public string ProfileType { get; set; } = "MAIN";
}

// User.Keys.Pk("user123") returns "USER#user123"
// User.Keys.Sk("MAIN") returns "PROFILE#MAIN"

var user = await table.Get<User>()
    .WithKey(User.Fields.UserId, User.Keys.Pk("user123"))
    .WithKey(User.Fields.ProfileType, User.Keys.Sk("MAIN"))
    .GetItemAsync();
```

A `Prefix` is only valid on a `string` key property. On any other type (`int`, `Guid`, `DateTime`, an enum, `bool` and so on) it is the build error [DYNDB129](../diagnostics/DYNDB/DYNDB129.md), because the prefixed string cannot be read back into the typed property. Use a `[Computed]` string key with the prefix in the format instead:

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("CUSTOMER#{CustomerId}")]
    public string Pk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public int CustomerId { get; set; }
}
```

### Custom Separators

Change the default separator from `#` to another character:

```csharp
[DynamoDbTable("entities")]
public partial class User
{
    [PartitionKey(Prefix = "USER", Separator = "|")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}

// Generated: User.Keys.Pk("user123") returns "USER|user123"
```

## Computed Keys with Format Strings

Use the `[Computed]` attribute to create keys from multiple properties or with custom formatting:

### Simple Computed Keys

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    // Source property
    public string ProductId { get; set; } = string.Empty;
    
    // Computed from ProductId with format string
    [PartitionKey]
    [Computed(nameof(ProductId), Format = "PRODUCT#{0}")]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
}
```

**Generated Code:**
```csharp skip
// Generated in Product.g.cs (abridged)
public partial class Product
{
    public static partial class Keys
    {
        public static string Pk(string productId)
        {
            return $"PRODUCT#{productId}";
        }
    }
}
```

### Multi-Property Computed Keys

Combine multiple properties into a single key:

```csharp
[DynamoDbTable("events")]
public partial class Event
{
    public string TenantId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    
    // Computed from TenantId and EventType
    [PartitionKey]
    [Computed(nameof(TenantId), nameof(EventType), Format = "TENANT#{0}#EVENT#{1}")]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
}
```

**Generated Code:**
```csharp skip
// Generated in Event.g.cs (abridged)
public partial class Event
{
    public static partial class Keys
    {
        public static string Pk(string tenantId, string eventType)
        {
            return $"TENANT#{tenantId}#EVENT#{eventType}";
        }
    }
}
```

**Usage:**
```csharp
[DynamoDbTable("events")]
public partial class Event
{
    public string TenantId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;

    [PartitionKey]
    [Computed(nameof(TenantId), nameof(EventType), Format = "TENANT#{0}#EVENT#{1}")]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
}

var loginEvent = await table.Get<Event>()
    .WithKey(Event.Fields.PartitionKey, Event.Keys.Pk("tenant123", "LOGIN"))
    .GetItemAsync();
```

### DateTime Format Strings

Use .NET format specifiers for DateTime properties:

```csharp
[DynamoDbTable("logs")]
public partial class LogEntry
{
    public DateTime Timestamp { get; set; }
    
    // Format as ISO 8601: 2024-03-15T10:30:00.000Z
    [PartitionKey]
    [Computed(nameof(Timestamp), Format = "LOG#{0:o}")]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
    
    // Format as date only: 2024-03-15
    [SortKey]
    [Computed(nameof(Timestamp), Format = "{0:yyyy-MM-dd}")]
    [DynamoDbAttribute("sk")]
    public string DateKey { get; set; } = string.Empty;
}
```

**Common DateTime Formats:**
- `:o` - ISO 8601 (2024-03-15T10:30:00.000Z)
- `:yyyy-MM-dd` - Date only (2024-03-15)
- `:yyyy-MM` - Year-month (2024-03)
- `:yyyyMMddHHmmss` - Compact timestamp (20240315103000)

### Numeric Format Strings

Format numbers with padding or precision:

```csharp
[DynamoDbTable("versions")]
public partial class Version
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string DocumentId { get; set; } = string.Empty;

    public int VersionNumber { get; set; }

    // Format with zero-padding: v001, v002, v010, v100
    [SortKey]
    [Computed(nameof(VersionNumber), Format = "v{0:D3}")]
    [DynamoDbAttribute("sk")]
    public string VersionKey { get; set; } = string.Empty;
}
```

**Common Numeric Formats:**
- `:D3` - Zero-padded integer (001, 010, 100)
- `:F2` - Fixed-point with 2 decimals (10.50)
- `:N0` - Number with thousands separator (1,000). This specifier is write-only: `Keys.Extract*Components` and `[Extracted]` cannot read a group separator (see "Format specifiers" below)

### Key Text of a Computed Key Component

A component of a computed key (`Separator` or `Format`, with or without a prefix) is written as text. The text is the same in every culture of the machine, and the same code writes it in the mapper (`Put`) and in the generated `Keys` class (`Keys.Pk`, `Keys.Sk`, the typed `Get`, `Delete` and `Update` overloads). `Keys.Extract*Components` and the `[Extracted]` properties read exactly this text back. A lookup finds the item `Put` wrote, and the value read back is the value written (a specifier that writes a group separator or a currency symbol is the exception, see "Format specifiers").

| Component type | Text in a key | Example | Read back |
|----------------|---------------|---------|-----------|
| `string` | the string | `abc` | the string |
| `int`, `long`, `short`, `ushort`, `uint`, `ulong`, `byte`, `sbyte` | `ToString(CultureInfo.InvariantCulture)` | `1234567`, `-12` | the same value. A negative number uses `-` (U+002D) in every culture, `sv-SE` included |
| `decimal`, `double`, `float` | `ToString(CultureInfo.InvariantCulture)`, no group separator | `1234.5` | the same value. `1234,5` is rejected with a `FormatException` and is never read as 12345 |
| `bool` | `True` or `False` | `True` | the same value |
| `Guid` | `ToString()` (`D` form) | `0f8fad5b-d9cb-469f-a165-70867728950e` | the same value |
| enum | the member name | `Green` | the same value |
| `char` | the character | `x` | the same value |
| `TimeSpan` | the tick count | `54001234567` | the same value. Sorts as text inside a key string, use a bare `TimeSpan` key when order matters |
| `DateTime` | `yyyy-MM-ddTHH:mm:ss.fffZ`, the clock time of the value without a conversion to UTC, the `Z` is a literal | `2024-12-25T14:30:45.123Z` | the same clock time, `Kind` `Utc`, to the millisecond |
| `DateTimeOffset` | the UTC instant, `value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture)` | `2025-03-04T15:30:00.000Z` for `09:30:00-06:00` | the same instant with offset `+00:00`, to the millisecond |
| `DateOnly` | `yyyy-MM-dd` | `2024-12-25` | the same value |
| `TimeOnly` | `HH:mm:ss.fffffff` | `14:30:45.1234567` | the same value, to the tick |

**Pass UTC values for key components.** A `DateTime` key component is written as its clock time followed by a literal `Z`. The library does not convert it and does not look at its `Kind`, so `DateTime.Now` in a key means "local clock time labeled UTC". Pass `DateTime.UtcNow` or a value you have converted with `ToUniversalTime()`. A key that must hold a moment is best a `DateTimeOffset`. [Stored Formats](../reference/StoredFormats.md#date-and-time-in-a-key) lists the key text with the effect of a specifier and the rules for a client that is not .NET.

**A `DateTimeOffset` key is an instant.** The key text is the UTC time, so one instant has exactly one key whatever its offset (`09:30:00-06:00` and `15:30:00+00:00` give `2025-03-04T15:30:00.000Z`), and keys sort by instant. The offset is not stored: `Keys.Extract*Components` and `[Extracted]` return the same instant with offset `+00:00`, which compares equal (`==`) to the original value. The text has three fraction digits, so a value with ticks below one millisecond is cut to the millisecond (`...0.1234567` is stored as `...0.123`). For a value at offset `0` the text is the same as before.

**Format specifiers.** A placeholder with a specifier (`{Amount:F2}`, `{Day:yyyy-MM-dd}`, `{Created:O}`) is written with the specifier and `InvariantCulture`. This text did not change. A `DateTime`, `DateTimeOffset`, `DateOnly` or `TimeOnly` component is read back with the same specifier and `InvariantCulture` (`ParseExact`), so `{Day:dd.MM.yyyy}` and `{Day:yyyyMMdd}` read back the day that was written and a day-first specifier is never read month first. A specifier that drops part of the value (`{Day:yyyy-MM}` has no day) reads back what the text holds, and a text that does not match the specifier fails with a `FormatException`. A number specifier that writes a group separator or other culture symbols (`N`, `C`, `P` and `X` on a `decimal`, `double`, `float` or an integer) writes text that `Keys.Extract*Components` and `[Extracted]` cannot read: `{Amount:N2}` writes `1,234.50`, and the read throws a `FormatException` because the number reader accepts a sign, digits and a decimal point only. Such a specifier is fine for a key you only write and look up with `Keys.*`, but do not combine it with an `[Extracted]` property. Use `D`, `F` or a custom format without a group separator (`{Amount:F2}`, `{Seq:D4}`) for a component that is read back. A `DateTimeOffset` with a specifier keeps its own offset (`{Created:O}` writes `2025-03-04T09:30:00.0000000-06:00`), without the UTC conversion that the unspecified form applies. A `DateTimeOffset` specifier without an offset (`{Created:yyyy-MM-dd HH:mm}`) cannot be read back to the same instant: the read assumes the offset of the machine.

**A `TimeSpan` placeholder cannot have a specifier.** `{Duration:c}`, `{Duration:g}` and `{Duration:G}` write text that `Keys.Extract*Components` and `[Extracted]` cannot read, so the generator reports [DYNDB130](../diagnostics/DYNDB/DYNDB130.md). Leave out the specifier to store the tick count.

**A key written by an older version.** The text of a `DateTime` under `th-TH`, `ar-SA`, `fa-IR` and `fi-FI`, of a `DateTimeOffset`, `DateOnly`, `TimeOnly`, and of a `decimal`, `double` or `float` under a culture with a decimal comma, was written in the culture of the process and has changed. The reader does not accept the old text and never reads it as another value: `Keys.Extract*Components` throws a `FormatException`, and a `Get` or `Query` that maps the item throws a `DynamoDbMappingException` with the `FormatException` inside. See the **BREAKING** entry in `CHANGELOG.md` for which keys changed and how to re-key them.

A `Prefix` on a typed key (`[PartitionKey(Prefix = "P")]` on a `DateOnly`, a number or another non-string type) is a build error ([DYNDB129](../diagnostics/DYNDB/DYNDB129.md)). To get a prefixed text such as `P#2024-12-25`, use a `[Computed]` key with the prefix in the format (`[Computed("P#{Day}")]`): the component is written as the canonical text above.

### Default Separator (No Format)

If you don't specify a format, properties are joined with the separator:

```csharp
[DynamoDbTable("composite")]
public partial class CompositeEntity
{
    public string TenantId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    
    // Uses default separator "#"
    [PartitionKey]
    [Computed(nameof(TenantId), nameof(UserId))]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
}

// Generated: CompositeEntity.Keys.Pk("tenant1", "user1") returns "tenant1#user1"
```

**Custom Separator:**
```csharp
[DynamoDbTable("composite")]
public partial class CompositeEntity
{
    public string TenantId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;

    [PartitionKey]
    [Computed(nameof(TenantId), nameof(UserId), Separator = "|")]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
}

// Generated: CompositeEntity.Keys.Pk("tenant1", "user1") returns "tenant1|user1"
var pk = CompositeEntity.Keys.Pk("tenant1", "user1");
```

### Named Property Placeholders

Instead of using positional `{0}`, `{1}` indices and listing source property names separately, you can reference properties by name directly in the format string using `{PropertyName}` syntax. This makes format strings self-documenting and eliminates the need to correlate indices with property names.

#### Basic Named Placeholder Syntax

```csharp
[DynamoDbTable("invoices")]
public partial class InvoiceLine
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // Named placeholders — property names embedded directly in the format string
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("INVOICE#{InvoiceNumber}#LINE#{LineNumber}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string InvoiceNumber { get; set; } = string.Empty;

    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }
}
```

The source generator resolves `{InvoiceNumber}` and `{LineNumber}` against the entity's declared properties at compile time and rewrites them to positional `{N}` form internally. All downstream code generation produces identical output.

#### Named vs Positional — Side-by-Side Comparison

The following two declarations produce exactly the same generated code and key output:

```csharp
// Named placeholders (recommended) — self-documenting, no index bookkeeping
[DynamoDbTable("invoices")]
public partial class InvoiceLine
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("INVOICE#{InvoiceNumber}#LINE#{LineNumber}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string InvoiceNumber { get; set; } = string.Empty;

    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }
}

// Positional placeholders (also supported) — equivalent behavior
[DynamoDbTable("positional-invoices")]
public partial class PositionalInvoiceLine
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("InvoiceNumber", "LineNumber", Format = "INVOICE#{0}#LINE#{1}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public string InvoiceNumber { get; set; } = string.Empty;

    [Extracted("Sk", 1)]
    public int LineNumber { get; set; }
}
```

Both generate:
```csharp
// InvoiceLine.Keys.Sk("INV-001", 1) returns "INVOICE#INV-001#LINE#1"
public static string Sk(string invoiceNumber, int lineNumber)
{
    return $"INVOICE#{invoiceNumber}#LINE#{lineNumber}";
}
```

#### Named Placeholders with the Format Parameter

You can also use named placeholders in the `Format` named parameter:

```csharp
[Computed(Format = "ENTRY#{Date:yyyy-MM-dd}")]
public string Pk { get; set; } = string.Empty;
```

This is equivalent to:

```csharp
[Computed("Date", Format = "ENTRY#{0:yyyy-MM-dd}")]
public string Pk { get; set; } = string.Empty;
```

Format specifiers work the same way as with positional placeholders — everything after the colon is preserved as the .NET format specifier.

#### Named Placeholder with Multiple Properties and Format Specifiers

```csharp
[DynamoDbTable("timeseries")]
public partial class TimeEntry
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("ENTRY#{Date:yyyy-MM-dd}")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("SEQ#{Sequence:D4}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public DateTime Date { get; set; }

    [Extracted("Sk", 0)]
    public int Sequence { get; set; }
}

// Generated key methods:
var pk = TimeEntry.Keys.Pk(new DateTime(2024, 12, 25));  // Returns "ENTRY#2024-12-25"
var sk = TimeEntry.Keys.Sk(7);                            // Returns "SEQ#0007"
```

Generated key methods:

> **Backward Compatibility:** Existing positional `{0}`, `{1}` syntax in `[Computed]` format strings continues to work without changes. Named placeholders are an alternative syntax — positional placeholders are not deprecated.

## Extracted Keys

Use the `[Extracted]` attribute to extract components from composite keys:

### Basic Extraction

```csharp
[DynamoDbTable("events")]
public partial class Event
{
    // Composite partition key: "TENANT#tenant123"
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
    
    // Extract tenant ID from partition key (index 1 after splitting by #)
    [Extracted(nameof(PartitionKey), 1, Separator = "#")]
    public string TenantId { get; set; } = string.Empty;
}
```

**How It Works:**
1. `PartitionKey` value: `"TENANT#tenant123"`
2. Split by separator `#`: `["TENANT", "tenant123"]`
3. Extract index `1`: `"tenant123"`
4. Assign to `TenantId`

A `DateTime` component can declare its kind on `[Extracted]`, because an `[Extracted]` property cannot also carry `[DynamoDbAttribute]`: `[Extracted("Pk", 0, DateTimeKind = DateTimeKind.Utc)]`. The declared kind of a key component is an assertion about the value and never converts it; `Declared` checks it against the key text ([DYNDB150](../diagnostics/DYNDB/DYNDB150.md)), and `Strict` makes that an error ([DYNDB151](../diagnostics/DYNDB/DYNDB151.md)) and checks the `Kind` of every value that goes into the key text, in `Keys.Pk`, `Keys.Sk`, the typed `Get`, `Update` and `Delete` overloads and `Put` (see [Strict for key components](datetime-kind-guide.md#strict-for-key-components): the same moment can have another key text under `Strict`). `[Extracted]` also accepts `DateTimeEnforcement` (see [DateTimeEnforcement](../reference/AttributeReference.md#datetimeenforcement)).
### Multiple Extractions

Extract multiple components from the same key:

```csharp
[DynamoDbTable("hierarchical")]
public partial class HierarchicalEntity
{
    // Composite key: "ORG#org1#DEPT#dept2#USER#user3"
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
    
    // Extract organization (index 1)
    [Extracted(nameof(PartitionKey), 1, Separator = "#")]
    public string OrganizationId { get; set; } = string.Empty;
    
    // Extract department (index 3)
    [Extracted(nameof(PartitionKey), 3, Separator = "#")]
    public string DepartmentId { get; set; } = string.Empty;
    
    // Extract user (index 5)
    [Extracted(nameof(PartitionKey), 5, Separator = "#")]
    public string UserId { get; set; } = string.Empty;
}
```

### Extraction from Sort Keys

Extract from sort keys as well:

```csharp
[DynamoDbTable("timeseries")]
public partial class TimeSeriesData
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string SensorId { get; set; } = string.Empty;
    
    // Sort key: "2024-03-15#10:30:00"
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string TimestampKey { get; set; } = string.Empty;
    
    // Extract date (index 0)
    [Extracted(nameof(TimestampKey), 0, Separator = "#")]
    public string Date { get; set; } = string.Empty;
    
    // Extract time (index 1)
    [Extracted(nameof(TimestampKey), 1, Separator = "#")]
    public string Time { get; set; } = string.Empty;
}
```

**Use Case:** Query by date range while maintaining time precision in the sort key.

## Global Secondary Indexes

Define Global Secondary Indexes (GSIs) using the `[GsiPartitionKey]` and `[GsiSortKey]` attributes:

### Simple GSI

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    // GSI partition key
    [GsiPartitionKey("EmailIndex")]
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
}
```

**Generated Code:**
```csharp skip
// Generated on UsersTable (abridged): one DynamoDbIndex property per index
public DynamoDbIndex EmailIndex { get; }

// Generated in User.g.cs (abridged): field name constants
public partial class User
{
    public static partial class Fields
    {
        public const string Email = "email";
    }
}
```

**Usage:**
```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [GsiPartitionKey("EmailIndex")]
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
}

// Query by email using GSI
var users = await table.EmailIndex
    .Query<User>(x => x.Email == "john@example.com")
    .ToListAsync();

// Format string
var sameUsers = await table.EmailIndex
    .Query<User>($"{User.Fields.Email} = {{0}}", "john@example.com")
    .ToListAsync();
```

### GSI with Sort Key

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
```

**Usage:**
```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
}

// Query orders by status, sorted by creation date
var orders = await table.StatusIndex
    .Query<Order>(x => x.Status == "pending")
    .ToListAsync();

// Format string
var sameOrders = await table.StatusIndex
    .Query<Order>($"{Order.Fields.Status} = {{0}}", "pending")
    .ToListAsync();
```

### Multiple GSIs

Define multiple GSIs on the same entity:

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    
    // GSI 1: Query by category
    [GsiPartitionKey("CategoryIndex")]
    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;
    
    // GSI 2: Query by vendor
    [GsiPartitionKey("VendorIndex")]
    [DynamoDbAttribute("vendorId")]
    public string VendorId { get; set; } = string.Empty;
    
    // GSI 2 sort key
    [GsiSortKey("VendorIndex")]
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}
```

**Generated Code:**
```csharp skip
// Generated on ProductsTable (abridged): one DynamoDbIndex property per index
public DynamoDbIndex CategoryIndex { get; }
public DynamoDbIndex VendorIndex { get; }
```

### GSI with Computed Keys

Combine GSIs with computed keys for advanced patterns:

```csharp
[DynamoDbTable("transactions")]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string TransactionId { get; set; } = string.Empty;
    
    public string TenantId { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    
    // GSI partition key: "TENANT#tenant123#STATUS#pending"
    [GsiPartitionKey("TenantStatusIndex")]
    [Computed(nameof(TenantId), nameof(Status), Format = "TENANT#{0}#STATUS#{1}")]
    [DynamoDbAttribute("gsi1pk")]
    public string TenantStatusKey { get; set; } = string.Empty;
    
    // GSI sort key
    [GsiSortKey("TenantStatusIndex")]
    [DynamoDbAttribute("gsi1sk")]
    public DateTime CreatedAt { get; set; }
}
```

**Use Case:** Query all pending transactions for a tenant, sorted by creation date.

## Query Capabilities

The `[Queryable]` attribute has been removed. The operations an attribute supports in a key condition come from its key role:

| Attribute | Supported key condition operations |
|-----------|------------------------------------|
| `[PartitionKey]` | `Equals` |
| `[SortKey]` | `Equals`, `BeginsWith`, `Between`, `GreaterThan`, `LessThan` |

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

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}

// Partition key equality plus a sort key begins_with
var products = await table.Products
    .Query(x => x.ProductId == "product-1" && x.Category.StartsWith("electronics"))
    .ToListAsync();

// Non-key attributes are filtered after the key condition
var affordable = await table.Products
    .Query(x => x.ProductId == "product-1")
    .WithFilter(x => x.Price < 50m)
    .ToListAsync();
```

The `DynamoDbOperation` enum (`Equals`, `BeginsWith`, `Between`, `GreaterThan`, `LessThan`, `Contains`, `In`) is still used in the generated property metadata.

## Best Practices

### 1. Use Computed Keys for Consistency

```csharp
// ✅ Good - consistent key format enforced by source generator
[DynamoDbTable("users")]
public partial class User
{
    public string UserId { get; set; } = string.Empty;

    [PartitionKey]
    [Computed(nameof(UserId), Format = "USER#{0}")]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
}

// ❌ Avoid - manual key construction prone to errors
[DynamoDbTable("legacy-users")]
public partial class LegacyUser
{
    public string UserId { get; set; } = string.Empty;

    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
}

// Manual construction elsewhere:
var legacyUser = new LegacyUser { UserId = "user123" };
legacyUser.PartitionKey = $"USER#{legacyUser.UserId}";  // Easy to make mistakes
```

### 2. Extract Components for Querying

```csharp
// ✅ Good - can query by TenantId without parsing
[PartitionKey]
[DynamoDbAttribute("pk")]
public string PartitionKey { get; set; } = string.Empty;

[Extracted(nameof(PartitionKey), 1, Separator = "#")]
public string TenantId { get; set; } = string.Empty;

// Query: WHERE TenantId = 'tenant123'
```

### 3. Use GSIs for Alternative Access Patterns

```csharp
// ✅ Good - supports multiple query patterns
[PartitionKey]
[DynamoDbAttribute("pk")]
public string OrderId { get; set; } = string.Empty;

// Access pattern 1: Query by customer
[GsiPartitionKey("CustomerIndex")]
[DynamoDbAttribute("customerId")]
public string CustomerId { get; set; } = string.Empty;

// Access pattern 2: Query by status
[GsiPartitionKey("StatusIndex")]
[DynamoDbAttribute("status")]
public string Status { get; set; } = string.Empty;
```

### 4. Use DateTime Format Strings for Sortable Keys

```csharp
// ✅ Good - sortable timestamp format
[DynamoDbTable("audit-events")]
public partial class AuditEvent
{
    public DateTime Timestamp { get; set; }

    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;

    [SortKey]
    [Computed(nameof(Timestamp), Format = "{0:yyyy-MM-ddTHH:mm:ss.fffZ}")]
    [DynamoDbAttribute("sk")]
    public string TimestampKey { get; set; } = string.Empty;
}

// ❌ Avoid - not sortable
[DynamoDbTable("legacy-audit-events")]
public partial class LegacyAuditEvent
{
    public DateTime Timestamp { get; set; }

    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;

    [SortKey]
    [Computed(nameof(Timestamp), Format = "{0:MM/dd/yyyy}")]
    [DynamoDbAttribute("sk")]
    public string TimestampKey { get; set; } = string.Empty;
}
```

### 5. Keep Key Formats Simple

```csharp
// ✅ Good - simple, readable format
[DynamoDbTable("users")]
public partial class User
{
    public string UserId { get; set; } = string.Empty;

    [PartitionKey]
    [Computed(nameof(UserId), Format = "USER#{0}")]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
}

// ❌ Avoid - overly complex format
[DynamoDbTable("tenant-users")]
public partial class TenantUser
{
    public string UserId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;

    [PartitionKey]
    [Computed(nameof(UserId), nameof(TenantId), nameof(Region),
              Format = "TENANT#{1}#REGION#{2}#USER#{0}#ACTIVE")]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
}
```

## Complete Example

Here's a comprehensive entity using all features:

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("orders", EntityDiscriminator = "ORDER")]
public partial class Order
{
    // Source properties
    public string CustomerId { get; set; } = string.Empty;
    public string Status { get; set; } = "pending";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
    
    // Computed partition key: "ORDER#order123"
    [PartitionKey]
    [Computed("ORDER#{OrderId}")]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
    
    // Constant sort key: "METADATA"
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; } = "METADATA";
    
    // Extract OrderId from the computed partition key (index 0 = first placeholder)
    [Extracted(nameof(PartitionKey), 0)]
    public string OrderId { get; set; } = string.Empty;
    
    // GSI 1: Query by customer
    [GsiPartitionKey("CustomerIndex")]
    [Computed(nameof(CustomerId), Format = "CUSTOMER#{0}")]
    [DynamoDbAttribute("gsi1pk")]
    public string CustomerKey { get; set; } = string.Empty;
    
    [GsiSortKey("CustomerIndex")]
    [DynamoDbAttribute("gsi1sk")]
    public DateTime CustomerIndexSortKey { get; set; }
    
    // GSI 2: Query by status
    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string StatusKey { get; set; } = string.Empty;
    
    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("createdAt")]
    public DateTime StatusIndexSortKey { get; set; }
    
    // Regular attributes
    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
    
    [DynamoDbMap]
    [DynamoDbAttribute("items")]
    public List<OrderItem> Items { get; set; } = new();
}

[DynamoDbEntity]
public partial class OrderItem
{
    [DynamoDbAttribute("productId")]
    public string ProductId { get; set; } = string.Empty;

    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}
```

## Next Steps

- **[Basic Operations](BasicOperations.md)** - CRUD operations with entities
- **[Querying Data](QueryingData.md)** - Query and scan operations
- **[Global Secondary Indexes](../advanced-topics/GlobalSecondaryIndexes.md)** - Advanced GSI patterns
- **[Attribute Reference](../reference/AttributeReference.md)** - Complete attribute documentation

---

[Previous: Core Features](README.md) | [Next: Basic Operations](BasicOperations.md)

**See Also:**
- [First Entity Guide](../getting-started/FirstEntity.md)
- [Expression Formatting](ExpressionFormatting.md)
- [Composite Entities](../advanced-topics/CompositeEntities.md)
- [Troubleshooting](../reference/Troubleshooting.md)
