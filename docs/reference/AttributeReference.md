---
title: "Attribute Reference"
category: "reference"
order: 1
keywords: ["attributes", "annotations", "DynamoDbTable", "PartitionKey", "SortKey", "Computed", "Extracted", "RelatedEntity"]
related: ["FormatSpecifiers.md", "Troubleshooting.md"]
---

[Documentation](../README.md) > [Reference](README.md) > Attribute Reference

# Attribute Reference

---

This reference guide documents all attributes used to define DynamoDB entities with source generation. Each attribute configures how the source generator creates mapping code, field constants, and key builders for your entities.

## Overview

Oproto.FluentDynamoDb uses attributes to define entity metadata at compile time. The source generator reads these attributes and generates:

- **Field constants**: Type-safe field name references
- **Key builders**: Methods to construct partition and sort keys
- **Mapper code**: Serialization and deserialization logic

## [DynamoDbTable]

Marks a class as a DynamoDB entity and specifies the table name.

### Purpose

This attribute is required on every entity class. It tells the source generator that this class represents a DynamoDB entity and specifies which table it maps to.

### Parameters

| Parameter | Type | Required | Description |
|-----------|------|----------|-------------|
| `tableName` | `string` | Yes | The DynamoDB table name |

### Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Namespace` | `string?` | `null` | Custom namespace for the generated table class. If null, uses the entity's namespace. |
| `EntityDiscriminator` | `string?` | `null` | **[Obsolete]** Legacy discriminator (use DiscriminatorProperty/Value instead) |
| `DiscriminatorProperty` | `string?` | `null` | DynamoDB attribute name containing the discriminator (e.g., "entity_type", "SK", "PK") |
| `DiscriminatorValue` | `string?` | `null` | Exact value to match for this entity type |
| `DiscriminatorPattern` | `string?` | `null` | Pattern to match with wildcard support (e.g., "USER#*") |
| `DateTimeEnforcement` | `DateTimeEnforcement` | `Lenient` | Default [`DateTimeEnforcement`](#datetimeenforcement) of the `DateTime` properties of the entity. A property overrides it. `Declared` reports build warnings; `Strict` also reports build errors and checks the `Kind` of the values at run time. |

### Discriminator Configuration

The discriminator system supports flexible entity type identification for single-table designs:

#### Attribute-Based Discriminator

Use a dedicated attribute to store entity type:

```csharp
[DynamoDbTable("entities",
    IsDefault = true,
    DiscriminatorProperty = "entity_type",
    DiscriminatorValue = "USER")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
}

[DynamoDbTable("entities",
    DiscriminatorProperty = "entity_type",
    DiscriminatorValue = "ORDER")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
}
```

**DynamoDB Item:**
```json
{
  "pk": "USER#123",
  "sk": "METADATA",
  "entity_type": "USER",
  "name": "John"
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
    public string SortKey { get; set; } = string.Empty;
}
```

**DynamoDB Item:**
```json
{
  "pk": "TENANT#abc",
  "sk": "USER#123",
  "name": "John"
}
```

#### Pattern Matching

Discriminator patterns support wildcard matching:

| Pattern | Strategy | Matches | Example |
|---------|----------|---------|---------|
| `USER#*` | StartsWith | Starts with "USER#" | `USER#123`, `USER#abc` |
| `*#USER` | EndsWith | Ends with "#USER" | `TENANT#abc#USER` |
| `*#USER#*` | Contains | Contains "#USER#" | `TENANT#abc#USER#123` |
| `USER` | ExactMatch | Exact match only | `USER` |

#### Partition Key Discriminator

Use partition key for entity type identification:

```csharp
[DynamoDbTable("entities",
    DiscriminatorProperty = "PK",
    DiscriminatorPattern = "USER#*")]
public partial class User 
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
}
```

### Example

```csharp
// Basic usage
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}
```

Custom namespace for the generated table class:

```csharp fixture=computed-key-overloads
// Custom namespace for generated table class
[DynamoDbTable("users", Namespace = "MyApp.Data.Tables")]
public partial class User
{
    // Entity stays in its declared namespace
    // Generated UsersTable class is in MyApp.Data.Tables namespace
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}
```

Attribute-based discriminator:

```csharp
// Attribute-based discriminator
[DynamoDbTable("entities",
    DiscriminatorProperty = "entity_type",
    DiscriminatorValue = "USER")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
}
```

Sort key pattern discriminator:

```csharp
// Sort key pattern discriminator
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
}
```

Legacy discriminator:

```csharp
// Legacy (deprecated but still supported)
[DynamoDbTable("entities", EntityDiscriminator = "USER")]
public partial class LegacyUser
{
    // Equivalent to:
    // DiscriminatorProperty = "entity_type"
    // DiscriminatorValue = "USER"
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
}
```

### Strict
`Strict` makes a property check its values. At build time DYNDB148 is the error [DYNDB149](../diagnostics/DYNDB/DYNDB149.md) and DYNDB152 is the error [DYNDB153](../diagnostics/DYNDB/DYNDB153.md); a `[DynamoDbMap]` property whose nested type has a weaker mode gets the warning [DYNDB158](../diagnostics/DYNDB/DYNDB158.md). At run time the `Kind` of the value must be the declared kind when an entity writes a scalar, a nullable, an `[Encrypted]` value, an element of a list, a value of a map, a `[TimeToLive]` value (`Unspecified` is rejected) or a typed bare-key parameter. The same exact match applies to the value of a lambda condition, filter, key condition or update (`ExpressionTranslationException` when `Where`, `WithFilter` or `Set` is called). A nested type uses its own setting. See the [DateTime Kind Guide](../core-features/datetime-kind-guide.md#strict) for the exceptions and for the paths that `Strict` does not check.
### Validation Rules

- `DiscriminatorValue` and `DiscriminatorPattern` are mutually exclusive
- If both are specified, `DiscriminatorValue` takes precedence and a warning is emitted
- `DiscriminatorValue` or `DiscriminatorPattern` require `DiscriminatorProperty` to be set
- If no discriminator is configured, no validation is performed

### Behavior

- Discriminator validation occurs during entity hydration from DynamoDB
- If validation fails, a `DiscriminatorMismatchException` is thrown with expected and actual values
- Discriminator properties are automatically included in projection expressions
- Pattern matching is optimized at compile-time for performance


## [DynamoDbAttribute]

Maps a property to a DynamoDB attribute with a specific name and optional formatting.

### Purpose

This attribute defines the mapping between a C# property and a DynamoDB attribute name. It's required for every property you want to persist in DynamoDB. Optionally, you can specify a format string to control how values are serialized when used in LINQ expressions.

### Parameters

| Parameter | Type | Required | Description |
|-----------|------|----------|-------------|
| `attributeName` | `string` | Yes | The DynamoDB attribute name |

### Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Format` | `string?` | `null` | Format string applied when property is used in LINQ expressions |
| `DateTimeKind` | `DateTimeKind` | `Unspecified` | The kind that a `DateTime` property is converted to when it is written and labelled with when it is read. See the [DateTime Kind Guide](../core-features/datetime-kind-guide.md). It has no effect on `DateTimeOffset`, `DateOnly` and `TimeOnly`. Since 1.2 it also applies to every element of a `List<DateTime>` and every value of a `Dictionary<string, DateTime>`. |
| `DateTimeEnforcement` | `DateTimeEnforcement` | `Lenient` | Per-property [`DateTimeEnforcement`](#datetimeenforcement). Valid on `DateTime`, `DateTime?`, a list of `DateTime` and `Dictionary<string, DateTime>`. `Declared` reports build warnings; `Strict` also reports build errors and checks the `Kind` of the values at run time. |

### Example

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    
    // Format applied in LINQ expressions
    [DynamoDbAttribute("created_at", Format = "o")]
    public DateTime CreatedAt { get; set; }
    
    // Property name matches attribute name
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}
```

### Format Property

The `Format` property specifies how values should be formatted when the property is used in LINQ expressions. This ensures consistent formatting across all queries without repeating format specifiers.

#### Supported Format Types

**DateTime Formats:**
```csharp
[DynamoDbAttribute("created_at", Format = "o")]  // ISO 8601 round-trip
public DateTime CreatedAt { get; set; }

[DynamoDbAttribute("date_key", Format = "yyyy-MM-dd")]  // Date only
public DateTime DateKey { get; set; }

[DynamoDbAttribute("month_key", Format = "yyyy-MM")]  // Year-month
public DateTime MonthKey { get; set; }
```

**Numeric Formats:**
```csharp
[DynamoDbAttribute("price", Format = "F2")]  // Two decimal places
public decimal Price { get; set; }

[DynamoDbAttribute("sequence", Format = "D10")]  // Zero-padded to 10 digits
public int Sequence { get; set; }

[DynamoDbAttribute("weight", Format = "F4")]  // Four decimal places
public double Weight { get; set; }
```

#### Usage in LINQ Expressions

When you use a property with a Format in a LINQ expression, the format is automatically applied:

```csharp fixture=attribute-reference
// Format "o" is automatically applied to CreatedAt
var users = await usersTable.Users
    .Query(x => x.UserId == userId, x => x.CreatedAt > DateTime.UtcNow.AddDays(-30))
    .ToListAsync();
// Generates: created_at > "2024-01-15T10:30:00.0000000Z"

// Format "F2" is automatically applied to Price
var products = await productsTable.Products
    .Query(x => x.ProductId == "prod456" && x.Category == "Electronics", x => x.Price > 99.99m)
    .ToListAsync();
// Generates: price > "99.99"
```

#### When Format is Applied

The Format property is applied:
- ✅ In LINQ expressions (`Where<T>()`, `WithFilter<T>()`)
- ✅ In condition expressions (`WithCondition<T>()`)
- ❌ NOT in string-based expressions (use format specifiers instead)
- ❌ NOT during serialization/deserialization (only in query expressions)

#### Format vs Format Specifiers

```csharp
// Using Format property (recommended for consistency)
[DynamoDbAttribute("created_at", Format = "o")]
public DateTime CreatedAt { get; set; }
```

```csharp fixture=attribute-reference
// LINQ expression - format applied automatically
var viaLambda = await usersTable.Users
    .Query(x => x.UserId == userId, x => x.CreatedAt > date)
    .ToListAsync();

// String expression - use format specifier
var viaFormatString = await usersTable.Users
    .Query(x => x.UserId == userId)
    .WithFilter($"{User.Fields.CreatedAt} > {{0:o}}", date)
    .ToListAsync();
```

### Best Practices

- Use consistent naming conventions (snake_case or camelCase)
- Keep attribute names short to reduce storage costs
- Use abbreviated names for frequently accessed attributes (e.g., "pk" for partition key)
- Use Format property for consistent formatting in LINQ expressions
- Use ISO 8601 formats (`"o"` or `"s"`) for sortable DateTime values
- Use fixed decimal places (`"F2"`) for monetary values
- Use zero-padding (`"D10"`) for sortable numeric keys


## DateTimeEnforcement
`DateTimeEnforcement` is a setting of `[DynamoDbAttribute]`, `[DynamoDbTable]`, `[DynamoDbEntity]` and `[Extracted]`. It is a named argument of type `Oproto.FluentDynamoDb.Attributes.DateTimeEnforcement`.
> **Status in this version.** The setting is validated ([DYNDB156](../diagnostics/DYNDB/DYNDB156.md), [DYNDB157](../diagnostics/DYNDB/DYNDB157.md)). `Declared` reports build warnings and nothing else: an entity that sets `Declared` generates the same code and stores the same text as one that sets `Lenient` or nothing, and `PropertyMetadata.DateTimeEnforcement` is `null` for every property. `Strict` sets `PropertyMetadata.DateTimeEnforcement` to `Strict` on the metadata of its `DateTime` properties (the expression translators read it), reports the errors [DYNDB149](../diagnostics/DYNDB/DYNDB149.md) and [DYNDB153](../diagnostics/DYNDB/DYNDB153.md), the warnings DYNDB154, DYNDB155 and [DYNDB158](../diagnostics/DYNDB/DYNDB158.md), and checks the `Kind` of the attribute values that the mapper writes and of the values of lambda conditions, filters, key conditions and updates. It also checks the `DateTime` components of a computed key (`Keys.Pk`, `Keys.Sk`, the key builders of an index, the typed `Get`, `Update` and `Delete` overloads, and the key that `Put` builds) and reports [DYNDB151](../diagnostics/DYNDB/DYNDB151.md). It does not check an update that assigns into a nested map.
### Values
| Value | Meaning |
|-------|---------|
| `Lenient` (0) | Today's behavior. The default. |
| `Declared` (1) | Reports at build time a `DateTime` that has no declared `DateTimeKind` and a `Format` or key specifier that writes a zone the value does not have or drops the zone of a `Local` value. No effect on the generated code or at run time. See [Declared](#declared). |
| `Strict` (2) | Also fails the build for the findings of `Declared` that it escalates (DYNDB149, DYNDB153) and checks the `Kind` of a `DateTime` when an entity writes it or when a lambda condition, filter or update uses it: a value with another kind throws before any request exists. See [Strict](#strict). |
### Where it is written and how it resolves
| Where | Meaning |
|-------|---------|
| `[DynamoDbAttribute(DateTimeEnforcement = ...)]` | The mode of that property |
| `[Extracted(DateTimeEnforcement = ...)]` | The mode of that key component |
| `[DynamoDbTable(DateTimeEnforcement = ...)]` | The default of the properties of the entity |
| `[DynamoDbEntity(DateTimeEnforcement = ...)]` | The default of the properties of a nested map type |
The mode of a property is the first match of: the argument on the property, the argument on its entity, then `Lenient`. The presence of the argument decides, so a property that writes `Lenient` overrides an entity that sets `Strict`. A nested `[DynamoDbEntity]` type uses its own setting: the setting of the entity that contains it does not reach into it.
```csharp
// Every DateTime of Order uses Declared, except the ones that write their own
[DynamoDbTable("Orders", DateTimeEnforcement = DateTimeEnforcement.Declared)]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    // Declared, from the entity
    [DynamoDbAttribute("created", DateTimeKind = DateTimeKind.Utc)]
    public DateTime CreatedAt { get; set; }
    // Strict, from the property
    [DynamoDbAttribute("shipped", DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.Strict)]
    public DateTime? ShippedAt { get; set; }
    // Lenient, from the property
    [DynamoDbAttribute("legacy", DateTimeEnforcement = DateTimeEnforcement.Lenient)]
    public DateTime LegacyAt { get; set; }
    [DynamoDbMap]
    [DynamoDbAttribute("window")]
    public DeliveryWindow Window { get; set; } = new();
}
// A nested type has its own default: Lenient here, although Order is Declared
[DynamoDbEntity]
public partial class DeliveryWindow
{
    [DynamoDbAttribute("from", DateTimeKind = DateTimeKind.Utc)]
    public DateTime From { get; set; }
}
```
A key component declares its kind on `[Extracted]`, because an `[Extracted]` property cannot also carry `[DynamoDbAttribute]`. The declared kind of a key component is an assertion and never converts the value:
```csharp
[DynamoDbTable("Slots")]
public partial class Slot
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("Day", "Marker", Separator = "#")]
    public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0, DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.Declared)]
    public DateTime Day { get; set; }
    [Extracted("Pk", 1)]
    public string Marker { get; set; } = string.Empty;
}
```
### Declared
`Declared` adds warnings and nothing else. Each is reported once, where the fix is written. DYNDB148, DYNDB150 and DYNDB152 are reported only where the mode is `Declared` (DYNDB148, DYNDB150 and DYNDB152 are the errors DYNDB149, DYNDB151 and DYNDB153 in `Strict`); DYNDB154 and DYNDB155 are reported where the mode is `Declared` or `Strict`. A property that writes `Lenient` is not reported, and an entity that leaves the default is not reported.
| Warning | Rule |
|---------|------|
| [DYNDB148](../diagnostics/DYNDB/DYNDB148.md) | A mapped `DateTime`, `DateTime?`, `[Encrypted]` `DateTime`, key, list or dictionary of `DateTime`, or an `[Extracted]` `DateTime` has no declared `DateTimeKind`. A `[TimeToLive]` property is not reported |
| [DYNDB150](../diagnostics/DYNDB/DYNDB150.md) | A key component declares `Local` or `Unspecified` and its placeholder has no format specifier, so the key text ends in a literal `Z` |
| [DYNDB152](../diagnostics/DYNDB/DYNDB152.md) | A `Format` or key specifier writes a zone that the declared kind does not have (`u`, `r`, `R`, a literal `Z`, `GMT` or `UTC` word on `Local` or `Unspecified`; `z`, `zz`, `zzz`, `U` on `Unspecified`) |
| [DYNDB154](../diagnostics/DYNDB/DYNDB154.md) | A `Local` property or key component has a pattern that writes no zone or converts to UTC. Also reported in `Strict` |
| [DYNDB155](../diagnostics/DYNDB/DYNDB155.md) | `DateTimeKind` is written on a property whose type is not a `DateTime` or a collection of `DateTime`. Also reported in `Strict` |
A nested `[DynamoDbEntity]` type is checked with its own setting. The rules and the adoption steps are in the [DateTime Kind Guide](../core-features/datetime-kind-guide.md#what-declared-reports).
### Validation Rules
| Rule | Diagnostic |
|------|-----------|
| The value is `Lenient`, `Declared` or `Strict` (a constant, a cast of a constant such as `(DateTimeEnforcement)2` is valid, `(DateTimeEnforcement)99` is not) | [DYNDB156](../diagnostics/DYNDB/DYNDB156.md) |
| On a property or a key component, the argument is valid on `DateTime`, `DateTime?`, a list of `DateTime` and `Dictionary<string, DateTime>` (a key component: a non-nullable `DateTime`). It is an error on any other type, with any value | [DYNDB157](../diagnostics/DYNDB/DYNDB157.md) |
| An argument that is not a constant | [DYNDB159](../diagnostics/DYNDB/DYNDB159.md) |
Both errors are reported in every mode, on the argument. The analysis continues as if the argument were not written, and the error fails the build.
### See Also
- [DateTime Kind Guide](../core-features/datetime-kind-guide.md)
- [Diagnostics Reference](../diagnostics/README.md)
---
## [PartitionKey]

Marks a property as the partition key for a DynamoDB table.

### Purpose

Identifies the property that serves as the partition key (also called hash key). Every DynamoDB table requires exactly one partition key. The source generator uses this to create key builder methods.

### Parameters

None (constructor has no parameters)

### Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Prefix` | `string?` | `null` | Optional prefix added to the partition key value |
| `Separator` | `string?` | `"#"` | Separator used when combining key components |

### Example

```csharp
[DynamoDbTable("users")]
public partial class User
{
    // Simple partition key
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}
```

```csharp
// With prefix for key namespacing
[DynamoDbTable("entities")]
public partial class User
{
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    // Stored in DynamoDB as: "USER#user123"
}
```

```csharp
// Custom separator
[DynamoDbTable("entities")]
public partial class Product
{
    [PartitionKey(Prefix = "PRODUCT", Separator = "|")]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;

    // Stored in DynamoDB as: "PRODUCT|prod456"
}
```

### Generated Code

The source generator creates a key builder method in a `Keys` class nested in the entity. The abridged output below is not code you write:

```csharp skip
// Generated for the User class with [PartitionKey(Prefix = "USER")]
public partial class User
{
    public static partial class Keys
    {
        public static string Pk(string userId) => $"USER#{userId}";
    }
}
```

Using the generated builder (the entity declaration repeats the prefixed key from the example above so this block compiles on its own):

```csharp
[DynamoDbTable("entities")]
public partial class User
{
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}

var key = User.Keys.Pk("user123"); // Returns "USER#user123"
```


## [SortKey]

Marks a property as the sort key (range key) for a DynamoDB table.

### Purpose

Identifies the property that serves as the sort key. Sort keys are optional but enable range queries and allow multiple items with the same partition key. The source generator creates key builder methods for sort keys.

### Parameters

None (constructor has no parameters)

### Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Prefix` | `string?` | `null` | Optional prefix added to the sort key value |
| `Separator` | `string?` | `"#"` | Separator used when combining key components |

### Example

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    // Simple sort key
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;
}

// With prefix for composite entities
[DynamoDbTable("entities")]
public partial class OrderItem
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    
    [SortKey(Prefix = "ITEM")]
    [DynamoDbAttribute("sk")]
    public string ItemId { get; set; } = string.Empty;
    
    // Stored as: pk="ORDER#order123", sk="ITEM#item456"
}

// Timestamp-based sort key
[DynamoDbTable("events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    [SortKey(Prefix = "EVENT")]
    [DynamoDbAttribute("sk")]
    public string Timestamp { get; set; } = string.Empty;
}
```

### Generated Code

```csharp skip
// Generated for the OrderItem class (abridged, nested in the entity)
public partial class OrderItem
{
    public static partial class Keys
    {
        public static string Pk(string orderId) => $"ORDER#{orderId}";
        public static string Sk(string itemId) => $"ITEM#{itemId}";
    }
}
```

Using the generated builders (the entity declaration repeats the prefixed keys from the example above so this block compiles on its own):

```csharp
[DynamoDbTable("entities")]
public partial class OrderItem
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey(Prefix = "ITEM")]
    [DynamoDbAttribute("sk")]
    public string ItemId { get; set; } = string.Empty;
}

var partitionKey = OrderItem.Keys.Pk("order123"); // Returns "ORDER#order123"
var sortKey = OrderItem.Keys.Sk("item456");       // Returns "ITEM#item456"
```


## [GsiPartitionKey]

Marks a property as the partition key for a Global Secondary Index (GSI).

### Purpose

Defines properties that serve as the partition key for Global Secondary Indexes, enabling alternative query patterns. The key role is encoded directly in the attribute name, eliminating the need for boolean flags. The source generator creates GSI-specific field constants and key builders.

### Parameters

| Parameter | Type | Required | Description |
|-----------|------|----------|-------------|
| `indexName` | `string` | Yes | The name of the Global Secondary Index |

### Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Name` | `string?` | `null` | Custom C# property name for the generated index accessor |
| `ProjectionType` | `ProjectionType` | `All` | DynamoDB projection type for the index |
| `ProjectedProperties` | `string[]?` | `null` | C# names of the non-key properties that an `Include` index projects (use `nameof`). Takes precedence over the same setting on `[GsiSortKey]`. See [Include Projections](../advanced-topics/GlobalSecondaryIndexes.md#include-projections) |
| `DiscriminatorProperty` | `string?` | `null` | GSI-specific discriminator property (overrides table-level discriminator) |
| `DiscriminatorValue` | `string?` | `null` | GSI-specific discriminator exact value |
| `DiscriminatorPattern` | `string?` | `null` | GSI-specific discriminator pattern with wildcard support |

### Example

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Username { get; set; } = string.Empty;

    // GSI for querying by email
    [GsiPartitionKey("email-index")]
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;

    // GSI for querying by status and created date
    [GsiPartitionKey("status-index")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [GsiSortKey("status-index")]
    [DynamoDbAttribute("created_at")]
    public DateTime CreatedAt { get; set; }
}
```

A GSI partition key built from several source properties:

```csharp
// Composite GSI key with format
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;

    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;

    [DynamoDbAttribute("subcategory")]
    public string Subcategory { get; set; } = string.Empty;

    // Composite GSI key: "Electronics#Laptops"
    [GsiPartitionKey("category-index")]
    [Computed(nameof(Category), nameof(Subcategory))]
    [DynamoDbAttribute("category_sk")]
    public string CategoryKey { get; set; } = string.Empty;
}
```

A GSI with its own discriminator:

```csharp
// GSI-specific discriminator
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

### Generated Code

```csharp skip
// Generated GSI field constants (abridged, nested in the entity)
public partial class User
{
    public static partial class Fields
    {
        public static partial class EmailIndex
        {
            public const string PartitionKey = "email";
        }

        public static partial class StatusIndex
        {
            public const string PartitionKey = "status";
            public const string SortKey = "created_at";
        }
    }
}

// Generated index properties (abridged, on the generated UsersTable)
public EmailIndexIndex EmailIndex { get; }    // DynamoDbIndex subclass, Query() returns User
public StatusIndexIndex StatusIndex { get; }  // DynamoDbIndex subclass, Query() returns User
```
The nested class is named `{PropertyName}Index`, where `{PropertyName}` is the name of the index property: the `Name` of the index attribute, or the index name in PascalCase (`status-index` gives `StatusIndex`, `gsi1` gives `Gsi1`). A property whose name already ends in `Index` therefore has a class with a doubled suffix: the property `StatusIndex` is a `StatusIndexIndex`, and `Name = "OwnerIndex"` gives `OwnerIndexIndex`. The property keeps its name, so `table.StatusIndex.Query(...)` is not affected. The naming rule is the one of 1.1.1, where an index with `[UseProjection]` already generated `StatusIndexIndex`; what changed in 1.2 is that a plain index of a single-entity table also gets a typed class. It is tracked in [#432](https://github.com/oproto/fluent-dynamodb/issues/432).

### See Also

- [Global Secondary Indexes Guide](../advanced-topics/GlobalSecondaryIndexes.md)
- [Querying Data](../core-features/QueryingData.md)


## [GsiSortKey]

Marks a property as the sort key for a Global Secondary Index (GSI).

### Purpose

Defines properties that serve as the sort key for Global Secondary Indexes. The key role is encoded directly in the attribute name. When both `[GsiPartitionKey]` and `[GsiSortKey]` specify `Name`, `ProjectionType` or `ProjectedProperties` for the same index, the `[GsiPartitionKey]` values take precedence.

### Parameters

| Parameter | Type | Required | Description |
|-----------|------|----------|-------------|
| `indexName` | `string` | Yes | The name of the Global Secondary Index |

### Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Name` | `string?` | `null` | Custom C# property name for the generated index accessor (fallback if `[GsiPartitionKey]` doesn't specify) |
| `ProjectionType` | `ProjectionType` | `All` | DynamoDB projection type (fallback if `[GsiPartitionKey]` doesn't specify) |
| `ProjectedProperties` | `string[]?` | `null` | Projected non-key properties of an `Include` index (fallback if `[GsiPartitionKey]` doesn't specify). A different list than the `[GsiPartitionKey]` one is [DYNDB143](../diagnostics/DYNDB/DYNDB143.md) |

### Example

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    
    [GsiPartitionKey("status-index")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    
    [GsiSortKey("status-index")]
    [DynamoDbAttribute("created_at")]
    public DateTime CreatedAt { get; set; }
}
```

### See Also

- [Global Secondary Indexes Guide](../advanced-topics/GlobalSecondaryIndexes.md)
- [Querying Data](../core-features/QueryingData.md)


## [LsiSortKey]

Marks a property as the sort key for a Local Secondary Index (LSI).

### Purpose

Identifies the property that serves as the sort key for a Local Secondary Index. LSIs share the same partition key as the base table but have a different sort key, enabling alternative query patterns without the cost of a GSI. The index type and key role are both immediately clear from the attribute name.

### Key Differences from GSI

| Feature | Local Secondary Index | Global Secondary Index |
|---------|----------------------|------------------------|
| Partition Key | Same as base table | Can be different |
| Sort Key | Different from base table | Can be different |
| Created | At table creation only | Anytime |
| Consistency | Strong or eventual | Eventual only |
| Throughput | Shares with base table | Independent |

### Parameters

| Parameter | Type | Required | Description |
|-----------|------|----------|-------------|
| `indexName` | `string` | Yes | The name of the Local Secondary Index |

### Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Name` | `string?` | `null` | Custom C# property name for the generated index accessor |
| `ProjectionType` | `ProjectionType` | `All` | DynamoDB projection type for the index |
| `ProjectedProperties` | `string[]?` | `null` | C# names of the non-key properties that an `Include` index projects (use `nameof`) |

### Example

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
    
    // LSI for querying orders by date within a customer
    [LsiSortKey("orders-by-date")]
    [DynamoDbAttribute("order_date")]
    public string OrderDate { get; set; } = string.Empty;
    
    // Another LSI for querying by status
    [LsiSortKey("orders-by-status")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    
    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}
```

### Generated Metadata

The source generator creates `IndexMetadata` with `IndexType = LocalSecondaryIndex`:

```csharp
// Generated index metadata
new IndexMetadata
{
    IndexName = "orders-by-date",
    IndexType = IndexType.LocalSecondaryIndex,
    PartitionKeyAttributeName = "pk",  // Same as base table
    SortKeyAttributeName = "order_date",
    SortKeyAttributeType = "S"
}
```

### Schema Validation

LSIs are validated during schema validation:

```csharp fixture=attribute-reference
var result = await OrdersTable.ValidateSchemaAsync(client);

// Validation checks:
// - LSI exists on the table
// - Sort key attribute name matches
// - Sort key attribute type matches
```

### Important Notes

- LSIs can only be created when the table is created (cannot be added later)
- LSIs share read/write capacity with the base table
- Maximum of 5 LSIs per table
- LSIs support both strong and eventual consistency
- The partition key is always the same as the base table (not specified in the attribute)

### See Also

- [Schema Validation Guide](../advanced-topics/SchemaValidation.md)
- [Global Secondary Indexes](../advanced-topics/GlobalSecondaryIndexes.md)
- [Querying Data](../core-features/QueryingData.md)


## [Computed]

Specifies that a property value should be computed from other properties before mapping to DynamoDB.

### Purpose

Creates composite keys or derived values by combining multiple source properties. This is essential for single-table design patterns where you need to construct keys from multiple entity attributes.

### Parameters

| Parameter | Type | Required | Description |
|-----------|------|----------|-------------|
| `sourceProperties` | `params string[]` | Yes | Names of source properties to combine |

### Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Format` | `string?` | `null` | Format string for combining values (e.g., `"{0}#{1}"`) |
| `Separator` | `string` | `"#"` | Separator when no format is specified |

### Example

```csharp
[DynamoDbTable("entities")]
public partial class Order
{
    [DynamoDbAttribute("customer_id")]
    public string CustomerId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("order_id")]
    public string OrderId { get; set; } = string.Empty;
    
    // Computed partition key: "CUSTOMER#cust123"
    [PartitionKey]
    [Computed(nameof(CustomerId), Format = "CUSTOMER#{0}")]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
    
    // Computed sort key: "ORDER#order456"
    [SortKey]
    [Computed(nameof(OrderId), Format = "ORDER#{0}")]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;
}

// Multiple source properties with custom format
[DynamoDbTable("products")]
public partial class Product
{
    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;
    
    [DynamoDbAttribute("brand")]
    public string Brand { get; set; } = string.Empty;
    
    [DynamoDbAttribute("sku")]
    public string Sku { get; set; } = string.Empty;
    
    // Computed key: "Electronics#Sony#SKU12345"
    [PartitionKey]
    [Computed(nameof(Category), nameof(Brand), nameof(Sku), Format = "{0}#{1}#{2}")]
    [DynamoDbAttribute("pk")]
    public string CompositeKey { get; set; } = string.Empty;
}

// Using default separator
[DynamoDbTable("users")]
public partial class User
{
    [DynamoDbAttribute("first_name")]
    public string FirstName { get; set; } = string.Empty;
    
    [DynamoDbAttribute("last_name")]
    public string LastName { get; set; } = string.Empty;
    
    // Computed: "John#Doe" (using default # separator)
    [PartitionKey]
    [Computed(nameof(FirstName), nameof(LastName))]
    [DynamoDbAttribute("full_name_key")]
    public string FullNameKey { get; set; } = string.Empty;
}
```

### Named Property Placeholders

Instead of listing source property names separately and referencing them by positional index (`{0}`, `{1}`), you can embed `{PropertyName}` tokens directly in the format string. The source generator resolves each token against the entity's declared properties at compile time and rewrites them to positional form before code generation.

#### Named Placeholder Syntax

Provide a single format string argument containing `{PropertyName}` tokens:

```csharp
// Named placeholders (recommended) — self-documenting, no index bookkeeping
[Computed("INVOICE#{InvoiceNumber}#LINE#{LineNumber}")]
[DynamoDbAttribute("sk")]
public string Sk { get; set; } = string.Empty;
```

```csharp
// Equivalent positional syntax — same generated output
[Computed("InvoiceNumber", "LineNumber", Format = "INVOICE#{0}#LINE#{1}")]
[DynamoDbAttribute("sk")]
public string Sk { get; set; } = string.Empty;
```

Both declarations produce identical generated code. The named syntax is syntactic sugar — the source generator normalizes it to positional form before the downstream pipeline runs.

#### Detection Rule

The source generator treats a single `params` argument containing `{` as a named-placeholder format string rather than a property name. This is unambiguous because valid C# property names cannot contain brace characters.

| Constructor Arguments | Behavior |
|-----------------------|----------|
| Single argument with `{` | Named-placeholder format string |
| Multiple arguments, none with `{` | Existing positional property name list |
| Multiple arguments, any with `{` | Error — FDDB091 emitted |

Named placeholders can also be used in the `Format` named parameter when no positional arguments are provided:

```csharp
// Named placeholders in Format parameter
[Computed(Format = "PREFIX#{Category}#SUFFIX#{Brand}")]
[DynamoDbAttribute("pk")]
public string Pk { get; set; } = string.Empty;
```

#### Format Specifiers with Named Placeholders

Named placeholders support .NET format specifiers using `{PropertyName:format}` syntax:

```csharp
// Named with format specifier
[Computed("ENTRY#{Date:yyyy-MM-dd}")]
[DynamoDbAttribute("pk")]
public string Pk { get; set; } = string.Empty;
```

```csharp
// Equivalent positional form
[Computed("Date", Format = "ENTRY#{0:yyyy-MM-dd}")]
[DynamoDbAttribute("pk")]
public string Pk { get; set; } = string.Empty;
```

```csharp
// Multiple placeholders with mixed specifiers
[Computed("SEQ#{Sequence:D4}#DATE#{Date:yyyy-MM-dd}")]
[DynamoDbAttribute("sk")]
public string Sk { get; set; } = string.Empty;
```

Format specifiers are preserved character-for-character, including those containing embedded colons (e.g., `{StartTime:HH:mm:ss}`).

#### Duplicate Property References

When the same property name appears multiple times, it receives the same positional index and is included only once in the inferred source properties:

```csharp
// InvoiceNumber appears twice — same index assigned both times
[Computed("INVOICE#{InvoiceNumber}#LINE#{LineNumber}#REF#{InvoiceNumber}")]
[DynamoDbAttribute("sk")]
public string Sk { get; set; } = string.Empty;
// Normalizes to: Format = "INVOICE#{0}#LINE#{1}#REF#{0}"
// SourceProperties = ["InvoiceNumber", "LineNumber"]
```

#### Diagnostics

| Code | Severity | Condition |
|------|----------|-----------|
| FDDB091 | Error | Multiple positional arguments containing `{`, or named-placeholder `Format` combined with explicit source properties |
| FDDB092 | Error | `{Name}` where `Name` does not match any declared property on the entity |
| FDDB093 | Error | Both `{Name}` and `{N}` tokens in the same format string |
| FDDB094 | Error | Unclosed brace `{Name` without `}` |
| FDDB095 | Error | Empty placeholder `{}` |
| FDDB096 | Warning | `{0}` matches both a property name and a positional index — resolved as property name |

### Behavior

- Computed properties are calculated **before** saving to DynamoDB
- The source generator creates code to automatically populate computed properties
- Format strings use standard .NET string formatting (`{0}`, `{1}`, etc.) or named property placeholders (`{PropertyName}`)
- If no format is specified, properties are joined with the separator
- Existing positional `{N}` syntax continues to work without changes — named placeholders are an alternative, not a replacement

### See Also

- [Extracted Attribute](#extracted)
- [Format Specifiers Guide](../core-features/ComputedFieldFormatSpecifiers.md)
- [Entity Definition Guide](../core-features/EntityDefinition.md)


## [Extracted]

Specifies that a property value should be extracted from a composite key property after mapping from DynamoDB.

### Purpose

Extracts individual components from composite keys when reading from DynamoDB. This is the inverse of `[Computed]` - while `[Computed]` combines values before saving, `[Extracted]` splits values after loading.

### Parameters

| Parameter | Type | Required | Description |
|-----------|------|----------|-------------|
| `sourceProperty` | `string` | Yes | Name of the property containing the composite key |
| `index` | `int` | Yes | Zero-based index of the component to extract |

### Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Separator` | `string` | `"#"` | Separator used to split the composite key |
| `DateTimeKind` | `DateTimeKind` | `Unspecified` | The kind that a `DateTime` key component holds. An assertion about the value, never a conversion: the key text is built from the value as it is. Writing the argument declares the kind (also `Unspecified`). `Declared` and `Strict` check it against the key text ([DYNDB150](../diagnostics/DYNDB/DYNDB150.md), [DYNDB151](../diagnostics/DYNDB/DYNDB151.md)), and `Strict` checks the `Kind` of every value that goes into the key text. |
| `DateTimeEnforcement` | `DateTimeEnforcement` | `Lenient` | Per-component [`DateTimeEnforcement`](#datetimeenforcement). Valid on a non-nullable `DateTime`. `Declared` reports build warnings (a component without a declared kind is [DYNDB148](../diagnostics/DYNDB/DYNDB148.md)); `Strict` reports the errors ([DYNDB149](../diagnostics/DYNDB/DYNDB149.md), [DYNDB151](../diagnostics/DYNDB/DYNDB151.md)) and checks the `Kind` of the value. |

### Example

```csharp
[DynamoDbTable("entities")]
public partial class Order
{
    // Composite partition key stored as "CUSTOMER#cust123"
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
    
    // Extract customer ID from partition key
    [Extracted(nameof(PartitionKey), 1)]
    public string CustomerId { get; set; } = string.Empty;
    
    // Composite sort key stored as "ORDER#order456#2024-01-15"
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;
    
    // Extract order ID (index 1)
    [Extracted(nameof(SortKey), 1)]
    public string OrderId { get; set; } = string.Empty;
    
    // Extract date (index 2)
    [Extracted(nameof(SortKey), 2)]
    public string OrderDate { get; set; } = string.Empty;
}

// Custom separator
[DynamoDbTable("products")]
public partial class Product
{
    // Stored as "Electronics|Laptops|Dell"
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CompositeKey { get; set; } = string.Empty;
    
    [Extracted(nameof(CompositeKey), 0, Separator = "|")]
    public string Category { get; set; } = string.Empty;
    
    [Extracted(nameof(CompositeKey), 1, Separator = "|")]
    public string Subcategory { get; set; } = string.Empty;
    
    [Extracted(nameof(CompositeKey), 2, Separator = "|")]
    public string Brand { get; set; } = string.Empty;
}
```

### Behavior

- Extracted properties are populated **after** loading from DynamoDB
- The source generator creates code to automatically split and extract values
- Index is zero-based (0 = first component, 1 = second, etc.)
- If the source property doesn't contain enough components, the extracted property will be empty

### Common Pattern: Round-Trip Computed and Extracted

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    // Source properties
    [DynamoDbAttribute("customer_id")]
    public string CustomerId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("order_id")]
    public string OrderId { get; set; } = string.Empty;
    
    // Computed when saving: "CUSTOMER#cust123"
    [PartitionKey]
    [Computed(nameof(CustomerId), Format = "CUSTOMER#{0}")]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
    
    // Alternative: Extract when loading (if you don't store customer_id separately)
    // [Extracted(nameof(PartitionKey), 1)]
    // public string CustomerId { get; set; } = string.Empty;
}
```

### See Also

- [Computed Attribute](#computed)
- [Entity Definition Guide](../core-features/EntityDefinition.md)


## [RelatedEntity]

Marks a property as a related entity that should be automatically populated based on sort key patterns when querying.

### Purpose

Enables automatic population of related entities in composite entity patterns. When you query for a parent entity, related entities matching the sort key pattern are automatically loaded into the specified property. Every other attribute-mapped property of the parent, a list, set or map included, is read from the parent item as a read of that item alone reads it; a collection property is never spread over the related items.

### Constructors

| Constructor | Description |
|-------------|-------------|
| `RelatedEntityAttribute()` | **Bare form (recommended).** Pattern is inferred from the child entity's `DerivedDiscriminatorPattern` at compile time. |
| `RelatedEntityAttribute(string sortKeyPattern)` | **Explicit form.** Uses the provided sort key pattern. Throws `ArgumentNullException` if `sortKeyPattern` is `null`. |

### Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `SortKeyPattern` | `string?` | `null` | Sort key pattern to match related entities. When `null` (bare constructor), the pattern is inferred from the child entity's key metadata. When set (explicit constructor), used as-is. |
| `EntityType` | `Type?` | `null` | Type of the related entity. When omitted on the bare form, inferred from the property's generic type argument (e.g., `List<T>` → `T`). |

### Bare RelatedEntity (Recommended)

The bare form eliminates manual pattern strings by inferring the sort key matching pattern from the child entity's key definition. The child entity's `DerivedDiscriminatorPattern` — computed from its `[SortKey]` prefix or `[Computed]` format — becomes the single source of truth.

```csharp
// Parent entity — bare [RelatedEntity] infers pattern from child entity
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

    // Bare form — pattern inferred from InvoiceLine's DerivedDiscriminatorPattern
    [RelatedEntity]
    public List<InvoiceLine> Lines { get; set; } = new();
}

// Child entity — its sort key structure drives the inferred pattern
[DynamoDbTable("invoices")]
public partial class InvoiceLine
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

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

// The source generator infers SortKeyPattern = "INVOICE#*#LINE#*" from InvoiceLine's
// DerivedDiscriminatorPattern, producing identical generated code to:
// [RelatedEntity("INVOICE#*#LINE#*")]
```

#### Inference Behavior

When the bare `[RelatedEntity]` constructor is used:

1. **Child entity type** is inferred from the property's declared type:
   - `List<T>`, `IList<T>`, `ICollection<T>`, `IEnumerable<T>` → extracts `T`
   - `T?` (nullable) → unwraps to `T`
   - `T` (non-collection, non-nullable) → uses `T` directly
   - If `EntityType` is explicitly provided, it takes precedence over property type inference

2. **Sort key pattern** is resolved in a deferred Pattern Resolution Pass after all entities are analyzed:
   - The source generator looks up the child entity in the same table group
   - Reads the child entity's sort key `DerivedDiscriminatorPattern` (e.g., `INVOICE#*#LINE#*`)
   - Assigns it as the relationship's `SortKeyPattern`

3. **Code generation** is identical — a resolved bare pattern produces character-for-character the same generated code as an equivalent explicit pattern

### Fallback: Explicit Pattern

The explicit constructor remains fully supported for cases where inference isn't possible or you want precise control:

```csharp
// Explicit pattern — use when child entity can't be inferred
[RelatedEntity("ITEM#*")]
public List<OrderItem> Items { get; set; } = new();

// Explicit pattern with EntityType override
[RelatedEntity("ITEM#*", EntityType = typeof(OrderItem))]
public List<OrderItem> Items { get; set; } = new();

// Single related entity with exact match
[RelatedEntity("SUMMARY")]
public OrderSummary? Summary { get; set; }
```

### Example

```csharp
// Parent entity
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;
    
    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
    
    // Bare form — pattern inferred from OrderItem's sort key structure
    [RelatedEntity]
    public List<OrderItem> Items { get; set; } = new();
    
    // Single related entity with exact match (explicit pattern required)
    [RelatedEntity("SUMMARY")]
    public OrderSummary? Summary { get; set; }
    
    // Explicit pattern — still fully supported
    [RelatedEntity("AUDIT#*")]
    public List<AuditRecord> AuditRecords { get; set; } = new();
}

// Related entity — sort key prefix provides the pattern for bare inference
[DynamoDbTable("orders")]
public partial class OrderItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
    
    [SortKey(Prefix = "ITEM")]
    [DynamoDbAttribute("sk")]
    public string ItemId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("product_name")]
    public string ProductName { get; set; } = string.Empty;
    
    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
}

// Usage
var order = await table.Query
    .WithKey(OrderFields.OrderId, OrderKeys.Pk("order123"))
    .ToCompositeEntityAsync();
// order.Items is automatically populated with all items matching "ITEM#*"
// order.Summary is populated if an item with sk="SUMMARY" exists
```

### Pattern Tiers Comparison

| Tier | Syntax | Description | When to Use |
|------|--------|-------------|-------------|
| Bare (recommended) | `[RelatedEntity]` | Pattern inferred from child entity's key structure | Default choice — child entity has a prefixed or computed sort key on the same table |
| Explicit pattern | `[RelatedEntity("ITEM#*")]` | Manual wildcard or exact pattern | Child entity has a trivial sort key, or you need a specific sub-pattern (e.g., exact match `"SUMMARY"`) |
| Named placeholder | `[RelatedEntity("{InvoiceId}#LINE#*")]` | Pattern with property references | Pattern needs to reference parent entity properties for scoped matching |

### Named Placeholders in Sort Key Patterns

Sort key patterns support `{PropertyName}` tokens to reference entity properties by name. When named placeholders are used, the source generator resolves each token against the entity's declared properties at compile time and infers the source properties from the pattern — no separate `SourceProperties` parameter is needed.

```csharp fixture=composite-entities
// Named placeholder in sort key pattern
[RelatedEntity("{OrderId}#LINE#*")]
public List<OrderLine> Lines { get; set; } = new();
```

```csharp fixture=composite-entities
// Equivalent wildcard-only pattern (existing syntax)
[RelatedEntity("*#LINE#*")]
public List<OrderLine> Lines { get; set; } = new();
```

Named placeholders coexist with `*` wildcards. The source generator resolves `{PropertyName}` tokens to property references while preserving `*` wildcards at their original positions:

```csharp
// Mix of named placeholder and wildcard
[RelatedEntity("{InvoiceId}#LINE#*", EntityType = typeof(InvoiceLine))]
public List<InvoiceLine> Lines { get; set; } = new();
// {InvoiceId} is resolved to the InvoiceId property
// * remains as a wildcard match-any segment
```

Named placeholders in `[RelatedEntity]` patterns follow the same resolution rules as `[Computed]` format strings:
- Property names are resolved using ordinal case-sensitive matching against declared properties with `[DynamoDbAttribute]`
- Unresolved property names emit diagnostic error FDDB092
- Mixing named (`{Name}`) and positional (`{N}`) placeholders in the same pattern emits diagnostic error FDDB093
- Format specifiers are supported (e.g., `{Sequence:D4}`)

### Sort Key Patterns

| Pattern | Description | Example Matches |
|---------|-------------|-----------------|
| `"ITEM#*"` | Wildcard match | `ITEM#1`, `ITEM#2`, `ITEM#abc` |
| `"SUMMARY"` | Exact match | `SUMMARY` only |
| `"AUDIT#*"` | Prefix match | `AUDIT#2024-01-15`, `AUDIT#log1` |
| `"*"` | Match all | Any sort key value |
| `"{OrderId}#LINE#*"` | Named placeholder with wildcard | Resolves `OrderId` property, matches any line |

### Compile-Time Diagnostics

The source generator emits the following diagnostics when bare `[RelatedEntity]` inference encounters issues:

| Code | Severity | Trigger Condition |
|------|----------|-------------------|
| FDDB130 | Error | The property's element type (e.g., `T` in `List<T>`) is not a known `[DynamoDbTable]` entity in any table group. Fix: specify `EntityType` explicitly or provide an explicit pattern string. |
| FDDB131 | Error | The resolved child entity has a bare sort key with no distinguishing structure (`NormalizedKeyFormat` is `"{0}"` — no prefix or computed format). The generator cannot derive a meaningful pattern. Fix: provide an explicit pattern string. |
| FDDB132 | Error | The resolved child entity is declared on a different DynamoDB table than the parent entity. Related entities must share the same table. Fix: ensure both entities use the same `[DynamoDbTable]` table name. |
| FDDB133 | Error | The property uses a non-generic collection type (e.g., `ArrayList`, raw `IEnumerable`) from which the element type cannot be inferred. Fix: use a generic collection type such as `List<T>` or specify `EntityType` explicitly. |

When any of these diagnostics is emitted, the affected relationship is excluded from all subsequent code generation — no sort key matching, composite assembly, or `FromDynamoDb` population code is emitted for that relationship.

### Behavior

- Related entities are populated when using `ToCompositeEntityAsync<T>()`
- Wildcard patterns (`*`) match multiple items and populate collections
- Exact patterns match single items and populate single properties
- If no matching items are found, collections are empty and single properties are null
- The source generator creates AOT-safe mapping logic automatically using `string.Split` + segment comparison (no regex)
- The delimiter is inferred from the character before the first `*` in the pattern (defaults to `#`)
- Custom delimiters (`_`, `:`, `|`) are supported and auto-detected

### See Also

- [Composite Entities Guide](../advanced-topics/CompositeEntities.md)
- [Entity Definition](../core-features/EntityDefinition.md)


## [Sensitive]

Marks a property as containing sensitive data that should be redacted from logs.

### Purpose

Indicates that a property contains sensitive information (PII, credentials, etc.) that should not appear in log output. When logging is enabled, values of sensitive properties are replaced with `[REDACTED]` in all log messages.

### Parameters

None (constructor has no parameters)

### Example

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    
    // Redacted from logs
    [DynamoDbAttribute("email")]
    [Sensitive]
    public string Email { get; set; } = string.Empty;
    
    // Redacted from logs
    [DynamoDbAttribute("ssn")]
    [Sensitive]
    public string SocialSecurityNumber { get; set; } = string.Empty;
    
    // Redacted from logs
    [DynamoDbAttribute("phone")]
    [Sensitive]
    public string PhoneNumber { get; set; } = string.Empty;
}
```

### Behavior

When logging is enabled, sensitive property values are redacted:

```csharp
// Log output:
// Query: pk = :p0 AND email = [REDACTED]
// Parameters: { :p0 = "USER#123" }
// Note: email value is redacted, but parameter name is preserved
```

### What Gets Redacted

The `[Sensitive]` attribute affects:
- LINQ expression logging (query and filter expressions)
- String-based expression logging
- Query parameter logging
- Put/Update operation logging
- Error messages containing entity data
- All diagnostic output from `IDynamoDbLogger`

### Important Notes

- Property names are preserved in logs for debugging
- Only values are redacted
- Redaction applies to all log levels when logging is enabled
- No performance impact when logging is disabled
- Commonly combined with `[Encrypted]` for maximum protection

### See Also

- [Field-Level Security Guide](../advanced-topics/FieldLevelSecurity.md)
- [Logging Configuration](../core-features/LoggingConfiguration.md)
- [LINQ Expressions](../core-features/LinqExpressions.md)

---

## [BlindIndex]
Declares a string property as a blind index of an `[Encrypted]` string property of the same entity.
> **Status in this version: writing (put and update) and the search by equality are implemented.** The source generator reads `[BlindIndex]`, checks the declaration (diagnostics [BIDX001](../diagnostics/BIDX/BIDX001.md) to [BIDX012](../diagnostics/BIDX/BIDX012.md)) and, for a valid declaration, makes the generated mapper write the index: `Put`, a put in a transaction and a put in a batch store the hash of the source in the index attribute, and an `Update(...).Set(x => new EmployeeUpdateModel { Ssn = ... })` of the source writes or removes the index attribute in the same request. The index property reads back `null`. `x.Ssn == value` and `x.SsnIndex == value` in a key condition of the GSI, a query filter or a scan filter search the index, and `ToListAsync()` of an entity returns only the items whose decrypted source equals the value. A projection that lists the source property answers the same search (`ToListAsync<TEntity, TResult>()`, `ToDiscriminatedListAsync()`, a builder typed on the projection); a projection without it, `Count()`, a manual `WithProjection`, the raw `ToDynamoDbResponseAsync()` and the composite terminals throw `InvalidOperationException` before any request, and the table of terminals in the specification lists each. [Writing a blind index in .NET](BlindIndexSpecification.md#writing-a-blind-index-in-net) and [Searching a blind index in .NET](BlindIndexSpecification.md#searching-a-blind-index-in-net) list what is written, what is searched, what is rejected and how failures are handled.
### Purpose
A blind index is a keyed hash (HMAC-SHA-256) of the normalized value of an encrypted property, stored as lowercase hex text in its own attribute. DynamoDB cannot compare the encrypted value, but it can compare the hash, so an item can be found by equality without decrypting every item. The attribute declares the index, the mapper and the update expressions keep it, and a search by equality uses it. The algorithm and the stored text are specified in the [Blind Index Specification](BlindIndexSpecification.md).
### Parameters
None. The index is configured with named properties.
### Properties
| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `Source` | `string?` | `null` | Name of the `[Encrypted]` `string` property of the same entity that the index is derived from. Use `nameof`. Required in this version: a `[BlindIndex]` without it is error [BIDX006](../diagnostics/BIDX/BIDX006.md). It is optional in the attribute so that a later release can add an index without a source without a breaking change. |
| `KeyVersion` | `int` | `1` | Version of the key that the index uses, 1 to 2147483647. It selects the key and is not stored in the item. A second index of the same source needs a different `KeyVersion` (key rotation). |
| `Provider` | `string?` | `null` | Name of the hasher registered in the options with `WithBlindIndex(name, hasher)`. `null` is the default hasher. A name has 1 to 64 characters. |
| `Normalization` | `BlindIndexNormalization` | `None` | The rule applied before the value is hashed: `None`, `Trim`, `AsciiLowercase`, `Email` or `DigitsOnly`. The rules are defined by code point in the [specification](BlindIndexSpecification.md). |
| `Bits` | `int` | `256` | Truncation length in bits, 8 to 256. 256 is no truncation. A value below 256 is warning [BIDX012](../diagnostics/BIDX/BIDX012.md): the search check does not know the tenant, so a truncated index can reach the items of another tenant on a table that tenants share. |
`KeyVersion`, `Provider`, `Normalization`, `Bits` and the attribute name of the index property are not stored in the item. They are part of the declaration of the index, and none of them can change in place once items exist.
### Example
```csharp
[DynamoDbTable("Employees")]
public partial class Employee
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }
    // The index of Ssn: its own attribute, and the key of a GSI
    [BlindIndex(Source = nameof(Ssn), Normalization = BlindIndexNormalization.DigitsOnly)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}
```
### Validation Rules
| Rule | Diagnostic |
|------|-----------|
| The index property is a `string` or `string?` with `[DynamoDbAttribute]` | [BIDX001](../diagnostics/BIDX/BIDX001.md) |
| `Source` names a mapped `string` property of the same entity | [BIDX002](../diagnostics/BIDX/BIDX002.md) |
| The source is `[Encrypted]` | [BIDX003](../diagnostics/BIDX/BIDX003.md) |
| No `[Encrypted]`, `[PartitionKey]`, `[SortKey]`, `[Computed]`, `[Extracted]`, `[BlobStorage]`, `[JsonBlob]`, `[DynamoDbMap]`, `[TimeToLive]`, spatial or `[RelatedEntity]` on the index property, and the property is not its own `Source` | [BIDX004](../diagnostics/BIDX/BIDX004.md) |
| `Bits` 8 to 256, `KeyVersion` 1 to 2147483647, `Provider` 1 to 64 characters when set, `Normalization` a defined member, all constants | [BIDX005](../diagnostics/BIDX/BIDX005.md) |
| `Source` is set and a constant | [BIDX006](../diagnostics/BIDX/BIDX006.md) (reserved for the later form without a source) |
| One index per source and `KeyVersion`, and one attribute name per index | [BIDX007](../diagnostics/BIDX/BIDX007.md) |
| Used on a `[DynamoDbTable]` entity only | [BIDX008](../diagnostics/BIDX/BIDX008.md) |
| The index property is the key of a GSI | [BIDX009](../diagnostics/BIDX/BIDX009.md) (information) |
| The index that has the property as its key projects the source | [BIDX010](../diagnostics/BIDX/BIDX010.md) |
| A projection does not contain the index property | [BIDX011](../diagnostics/BIDX/BIDX011.md) |
| `Bits` below 256 (truncated) | [BIDX012](../diagnostics/BIDX/BIDX012.md) (warning) |
### Behavior
- The attribute is `AllowMultiple = false`. A source can still have several indexes, one property each with a different `KeyVersion`.
- A GSI on the index property is declared with the existing `[GsiPartitionKey]`. Its key attribute type is `S` like any string key.
- An error of the declaration does not stop the generation of the entity, so that the diagnostic is the only error that is reported. A declaration with an error is not written: its property is mapped like any other string property.
- The generated update model has no member for the index property, and the metadata marks it sensitive.
### See Also
- [Searchable Encryption](../core-features/searchable-encryption.md): the guide
- [Blind Index Specification](BlindIndexSpecification.md)
- [Diagnostics Reference](../diagnostics/README.md)
- [Encryption Guide](../core-features/encryption-guide.md)
---
## [RequireWriteTransaction]

Marks an entity class as requiring write operations within a transaction.

### Purpose

Enforces transactional consistency for entities where atomic operations are required. When applied, Put, Update, Delete, and BatchWrite operations throw `InvalidOperationException` unless performed within a TransactWrite operation.

This is useful for:
- Financial transactions requiring atomic updates
- Inventory management with consistency requirements
- Multi-entity operations that must succeed or fail together
- Audit-critical data that requires transactional guarantees

### Parameters

None (marker attribute)

### Example

```csharp
[DynamoDbTable("FinancialTransactions")]
[RequireWriteTransaction]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string TransactionId { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
}
```

Writes outside a transaction are rejected, writes inside a transaction are allowed:

```csharp fixture=attribute-reference
// ❌ This throws InvalidOperationException:
await table.Transactions.Put(transaction).PutAsync();
// Error: "Entity 'Transaction' is marked with [RequireWriteTransaction] and cannot be 
// modified outside of a transaction. Use DynamoDbTransactions.Write() to perform this operation."

// ❌ This also throws:
await table.Transactions.Update(accountId, transactionId)
    .Set(x => new TransactionUpdateModel { Amount = 100m })
    .UpdateAsync();

// ❌ BatchWrite throws:
await DynamoDbBatch.Write
    .Add(table.Transactions.Put(transaction))
    .ExecuteAsync();

// ✅ TransactWrite is allowed:
await DynamoDbTransactions.Write
    .Add(table.Transactions.Put(transaction))
    .ExecuteAsync();

// ✅ Multiple operations in a transaction:
await DynamoDbTransactions.Write
    .Add(table.Transactions.Put(debitTransaction))
    .Add(table.Transactions.Put(creditTransaction))
    .Add(table.Accounts.Update(accountId, "BALANCE")
        .Set(x => new AccountUpdateModel { Balance = newBalance }))
    .ExecuteAsync();
```

### Behavior

- Validation occurs at execution time (`PutAsync()`, `UpdateAsync()`, `DeleteAsync()`, `ExecuteAsync()`)
- The `RequiresWriteTransaction` property is generated on the entity class
- `EntityMetadata.RequiresWriteTransaction` is set for tooling support
- No runtime reflection - uses static interface members for AOT compatibility

### Affected Operations

| Operation | Behavior |
|-----------|----------|
| `Put().PutAsync()` | Throws `InvalidOperationException` |
| `Update().UpdateAsync()` | Throws `InvalidOperationException` |
| `Delete().DeleteAsync()` | Throws `InvalidOperationException` |
| `BatchWrite().ExecuteAsync()` | Throws `InvalidOperationException` |
| `TransactWrite().ExecuteAsync()` | ✅ Allowed |

### See Also

- [Transactions Guide](../core-features/Transactions.md)
- [Batch Operations](../core-features/BatchOperations.md)

---

## [Queryable] ⚠️ DEPRECATED

> **⚠️ Deprecation Notice (v0.9.0):** The `[Queryable]` attribute is deprecated. Query capabilities are now automatically derived from `[PartitionKey]` and `[SortKey]` attributes. This attribute will be removed in v1.0.
>
> **Migration:** Remove `[Queryable]` attributes from your entities. The source generator automatically determines supported operations:
> - **Partition Key**: Supports `Equals` operation
> - **Sort Key**: Supports `Equals`, `BeginsWith`, `Between`, `GreaterThan`, `LessThan` operations
>
> Using this attribute will emit compiler warning `DYNDB103`.

Marks a property as queryable and specifies the supported operations and indexes.

### Purpose

Provides metadata about which DynamoDB operations are supported for a property and which indexes it's available in. This attribute is primarily used for future LINQ expression support and documentation purposes.

### Parameters

None (constructor has no parameters)

### Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `SupportedOperations` | `DynamoDbOperation[]` | `[]` | Array of supported DynamoDB operations |
| `AvailableInIndexes` | `string[]?` | `null` | Indexes where this property is available for querying |

### Supported Operations

The `DynamoDbOperation` enum defines these operations:

| Operation | Description | DynamoDB Operator |
|-----------|-------------|-------------------|
| `Equals` | Equality comparison | `=` |
| `BeginsWith` | String prefix match | `begins_with()` |
| `Between` | Range comparison | `BETWEEN` |
| `GreaterThan` | Greater than | `>` |
| `LessThan` | Less than | `<` |
| `Contains` | Set/string contains | `contains()` |
| `In` | Multiple value match | `IN` |

### Example

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Queryable(SupportedOperations = new[] { DynamoDbOperation.Equals })]
    public string UserId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Queryable(SupportedOperations = new[] { 
        DynamoDbOperation.Equals,
        DynamoDbOperation.BeginsWith,
        DynamoDbOperation.Between
    })]
    public string Username { get; set; } = string.Empty;
    
    [GsiPartitionKey("email-index")]
    [DynamoDbAttribute("email")]
    [Queryable(
        SupportedOperations = new[] { DynamoDbOperation.Equals },
        AvailableInIndexes = new[] { "email-index" }
    )]
    public string Email { get; set; } = string.Empty;
    
    [GsiPartitionKey("status-index")]
    [DynamoDbAttribute("status")]
    [Queryable(
        SupportedOperations = new[] { DynamoDbOperation.Equals, DynamoDbOperation.In },
        AvailableInIndexes = new[] { "status-index" }
    )]
    public string Status { get; set; } = string.Empty;
    
    [DynamoDbAttribute("tags")]
    [Queryable(SupportedOperations = new[] { DynamoDbOperation.Contains })]
    public List<string> Tags { get; set; } = new();
}
```

### Current Usage

This attribute is currently informational and used for:

- **Documentation**: Clearly indicates which operations are valid for each property
- **Future LINQ Support**: Metadata for potential LINQ-to-DynamoDB query translation
- **Code Generation**: May be used by future source generator enhancements

### Best Practices

- Document the intended query patterns for your entities
- Specify operations that make sense for the property type
- List all indexes where the property can be queried
- Use this to communicate query capabilities to other developers

### See Also

- [Querying Data](../core-features/QueryingData.md)
- [Global Secondary Indexes](../advanced-topics/GlobalSecondaryIndexes.md)

---

## [TimeToLive]

Marks a property as a Time-To-Live (TTL) field for automatic item expiration.

### Purpose

Enables DynamoDB's TTL feature, which automatically deletes items after a specified time. The property value is stored as Unix epoch seconds (number of seconds since January 1, 1970 UTC).

### Parameters

None

### Supported Types

- `DateTime` or `DateTime?`
- `DateTimeOffset` or `DateTimeOffset?`

Both types are written alike: a value before 1970-01-01 is rejected (`DynamoDbMappingException`, caused by an `ArgumentOutOfRangeException`), and there is no upper limit beyond the range of the type. A date after 2038-01-19 is written as an ordinary Unix seconds number.

### Example

```csharp
[DynamoDbTable("sessions")]
public partial class Session
{
    [PartitionKey]
    [DynamoDbAttribute("session_id")]
    public string SessionId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("ttl")]
    [TimeToLive]
    public DateTime? ExpiresAt { get; set; }
}

// Usage
var session = new Session
{
    SessionId = "sess-123",
    ExpiresAt = DateTime.UtcNow.AddHours(1) // Expires in 1 hour
};
```

### Important Notes

- Only ONE TTL field is allowed per entity (DYNDB105 error if violated)
- Must enable TTL on the table: `aws dynamodb update-time-to-live --table-name TABLE --time-to-live-specification "Enabled=true, AttributeName=ttl"`
- DynamoDB typically deletes expired items within 48 hours
- Use UTC times to avoid timezone issues
- Cannot be combined with `[JsonBlob]` or `[BlobStorage]` (DYNDB104 error)

### See Also

- [Advanced Types Guide](../advanced-topics/AdvancedTypes.md#time-to-live-ttl-fields)
- [Advanced Types Examples](../examples/AdvancedTypesExamples.md#ttl-examples)

---

## [DynamoDbMap]

Marks a property for explicit conversion to a DynamoDB Map (M) type.

### Purpose

Converts custom objects to nested DynamoDB Map structures. The nested type must be marked with `[DynamoDbEntity]` to generate required mapping code, ensuring AOT compatibility without reflection.

### Parameters

None

### Example

```csharp
// Nested type MUST have [DynamoDbEntity]
[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("street")]
    public string Street { get; set; }
    
    [DynamoDbAttribute("city")]
    public string City { get; set; }
}

[DynamoDbTable("customers")]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("address")]
    [DynamoDbMap]
    public Address ShippingAddress { get; set; }
}
```

### Important Notes

- Nested type MUST be marked with `[DynamoDbEntity]` (DYNDB107 error if missing)
- Uses compile-time generated methods instead of reflection for AOT compatibility
- Nested types can themselves contain maps, creating deep hierarchies
- A `Dictionary<string, T>` of a string, `object`, `AttributeValue` or a scalar (number, `bool`, `Guid`, date or time, enum, `byte[]`) does not need this attribute; a nested entity type or a `List<T>` of nested entities does, and without it the generator reports [DYNDB135](../diagnostics/DYNDB/DYNDB135.md)

### See Also

- [Advanced Types Guide](../advanced-topics/AdvancedTypes.md#maps)
- [Advanced Types Examples](../examples/AdvancedTypesExamples.md#map-examples)

---

## [JsonBlob]

Marks a property for JSON serialization before storing in DynamoDB.

### Purpose

Serializes complex objects to JSON strings for storage in DynamoDB string attributes. Supports both System.Text.Json (AOT-compatible) and Newtonsoft.Json via runtime configuration.

### Parameters

None

### Configuration

JSON serialization is configured at runtime via `FluentDynamoDbOptions`:

```csharp
using System.Text.Json;
using System.Text.Json.Serialization;
using Newtonsoft.Json;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.NewtonsoftJson;
using Oproto.FluentDynamoDb.SystemTextJson;

// Using System.Text.Json (recommended for AOT)
var options = new FluentDynamoDbOptions()
    .WithSystemTextJson();

// With custom options
var customOptions = new FluentDynamoDbOptions()
    .WithSystemTextJson(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    });

// For AOT scenarios with JsonSerializerContext
// (context is your source-generated context, for example MyJsonContext.Default)
JsonSerializerContext context = null!;
var aotOptions = new FluentDynamoDbOptions()
    .WithSystemTextJson(context);

// Using Newtonsoft.Json
var newtonsoftOptions = new FluentDynamoDbOptions()
    .WithNewtonsoftJson();

// With custom settings
var newtonsoftCustomOptions = new FluentDynamoDbOptions()
    .WithNewtonsoftJson(new JsonSerializerSettings
    {
        NullValueHandling = NullValueHandling.Ignore
    });
```

### Example

```csharp
public class DocumentContent
{
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public Dictionary<string, string> Metadata { get; set; } = new();
}

[DynamoDbTable("documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("doc_id")]
    public string DocumentId { get; set; } = string.Empty;

    [DynamoDbAttribute("content")]
    [JsonBlob]
    public DocumentContent Content { get; set; } = new();
}

// Usage with configured options
var options = new FluentDynamoDbOptions()
    .WithSystemTextJson();

var table = new DocumentsTable(client, "documents", options);

var document = new Document
{
    DocumentId = "doc-1",
    Content = new DocumentContent { Title = "Quarterly report", Body = "..." }
};
var documentId = document.DocumentId;

// Save document - JSON serialization happens automatically
await table.Documents.Put(document).PutAsync();

// Load document - JSON deserialization happens automatically
var loaded = await table.Documents.Get(documentId).GetItemAsync();
```

### Package Requirements

Must reference one of:
- `Oproto.FluentDynamoDb.SystemTextJson` (recommended for AOT)
- `Oproto.FluentDynamoDb.NewtonsoftJson`

### Important Notes

- Requires JSON serializer package reference (DYNDB102 warning if missing)
- Must configure serializer via `FluentDynamoDbOptions` at runtime
- If no serializer is configured, a clear runtime exception is thrown
- System.Text.Json supports AOT via `JsonSerializerContext`
- Can be combined with `[BlobStorage]` for large objects
- Cannot be combined with `[TimeToLive]` (DYNDB104 error)

### See Also

- [Advanced Types Guide](../advanced-topics/AdvancedTypes.md#json-blob-serialization)
- [Advanced Types Examples](../examples/AdvancedTypesExamples.md#json-blob-examples)

---

## [FluentDynamoDbSchemaVersion]

Declares the schema version of generated code that the assembly targets.

### Purpose

This assembly-level attribute tells the source generator which code shape to emit. Schema versions are independent of NuGet package versions — multiple package versions may support the same schema version. Consumers bump their declared schema version only when they are ready to adopt new generated code shapes.

When absent, the generator defaults to schema version 1.0 and emits a `FDDB110` warning. When present with an unsupported version, the generator halts code generation and emits an error diagnostic with guidance.

### Target

`Assembly`

### AllowMultiple

`false`

### Parameters

| Parameter | Type | Required | Description |
|-----------|------|----------|-------------|
| `major` | `int` | Yes | Major schema version (must be >= 1). Breaking changes to generated code increment this. |
| `minor` | `int` | Yes | Minor schema version (must be >= 0). Additive, non-breaking changes increment this. |

### Example

```csharp
// In a file like AssemblyInfo.cs or any .cs file in your project:
using Oproto.FluentDynamoDb.Attributes;

[assembly: FluentDynamoDbSchemaVersion(1, 0)]
```

### Behavior

- The source generator reads this attribute once per compilation as an early gate before entity processing
- If the declared version is below the minimum supported version, FDDB111 error is emitted and generation halts
- If the declared version is above the current generator version, FDDB112 error is emitted and generation halts
- If the declared version is older but still supported, FDDB113 info is emitted and generation proceeds with the appropriate code shape
- If the attribute is missing, the generator defaults to version 1.0 and emits FDDB110 warning

### Related Diagnostics

| Code | Severity | Description |
|------|----------|-------------|
| FDDB110 | Warning | Missing schema version attribute — defaulting to 1.0 |
| FDDB111 | Error | Declared version below minimum supported |
| FDDB112 | Error | Declared version above current (unrecognized) |
| FDDB113 | Info | Older-but-supported version — upgrade available |
| FDDB114 | Error | Major version less than 1 |
| FDDB115 | Error | Minor version less than 0 |
| FDDB116 | Error | Multiple attributes detected |

### See Also

- [Schema Versioning Guide](../advanced-topics/SchemaVersioning.md)
- [Diagnostics Reference](../diagnostics/README.md)

---

## Summary

These attributes work together to define your DynamoDB entity schema:

### Core Attributes
1. **[DynamoDbTable]**: Required on every entity class (supports custom `Namespace` for generated table class)
2. **[DynamoDbAttribute]**: Required on every persisted property
3. **[PartitionKey]** and **[SortKey]**: Define table keys
4. **[GsiPartitionKey]** and **[GsiSortKey]**: Enable alternative query patterns with GSIs
5. **[LsiSortKey]**: Enable alternative query patterns with LSIs (same partition key)

### Composite Key Attributes
5. **[Computed]** and **[Extracted]**: Handle composite keys
6. **[RelatedEntity]**: Enable composite entity patterns (supports bare inference or explicit patterns)

### Advanced Type Attributes
7. **[TimeToLive]**: Automatic item expiration
8. **[DynamoDbMap]**: Nested object mapping
9. **[JsonBlob]**: JSON serialization (configured via `FluentDynamoDbOptions`)
10. **[BlobStorage]**: External blob storage with `BlobData<T>` (see the [Advanced Types Guide](../advanced-topics/AdvancedTypes.md#external-blob-storage))

### Behavior Attributes
11. **[Sensitive]**: Mark properties for log redaction
12. **[RequireWriteTransaction]**: Enforce transactional writes for entity types
13. **[BlindIndex]**: Declare a blind index of an `[Encrypted]` property (the mapper writes it on a put, an update of the source keeps it, and `x.Ssn == value` searches it)

### Metadata Attributes
14. **[Queryable]**: Document query capabilities ⚠️ *Deprecated in v0.9.0 - query capabilities now derived from key attributes*

### Assembly-Level Attributes
15. **[FluentDynamoDbSchemaVersion]**: Declares the target schema version for generated code

The source generator reads these attributes at compile time and generates type-safe code for working with DynamoDB.


## See Also

- [Entity Definition](../core-features/EntityDefinition.md) - See attributes used in context
- [First Entity Guide](../getting-started/FirstEntity.md) - Step-by-step entity creation
- [Global Secondary Indexes](../advanced-topics/GlobalSecondaryIndexes.md) - GSI attribute usage
- [Schema Validation](../advanced-topics/SchemaValidation.md) - Validate table schema at startup
- [Composite Entities](../advanced-topics/CompositeEntities.md) - RelatedEntity attribute usage
- [Troubleshooting](Troubleshooting.md) - Common attribute-related issues
