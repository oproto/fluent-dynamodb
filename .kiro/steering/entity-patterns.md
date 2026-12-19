# Entity Definition Patterns

This steering file defines the correct patterns for defining DynamoDB entities in Oproto.FluentDynamoDb. Follow these patterns to ensure your entities work correctly with the source generator.

## Attribute Usage

### Table Entities: Use `[DynamoDbTable]` Only

For entities that represent items stored directly in a DynamoDB table, use only the `[DynamoDbTable]` attribute:

```csharp
// ✅ CORRECT: Table entity with [DynamoDbTable] only
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
    
    // ... other properties
}
```

```csharp
// ❌ INCORRECT: Do NOT combine [DynamoDbEntity] with [DynamoDbTable]
[DynamoDbEntity]  // ❌ Remove this
[DynamoDbTable("Orders")]
public partial class Order { }
```

### Nested Types: Use `[DynamoDbEntity]`

The `[DynamoDbEntity]` attribute is **only** for nested types used with `[DynamoDbMap]` that need AOT-compatible mapping:

```csharp
// ✅ CORRECT: Nested type with [DynamoDbEntity]
[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("street")]
    public string Street { get; set; } = string.Empty;
    
    [DynamoDbAttribute("city")]
    public string City { get; set; } = string.Empty;
}

// Used in a table entity:
[DynamoDbTable("Customers")]
public partial class Customer
{
    [DynamoDbMap]
    [DynamoDbAttribute("address")]
    public Address ShippingAddress { get; set; } = new();
}
```

## Interface Implementation

### Do NOT Manually Implement `IDynamoDbEntity`

The source generator automatically adds the `IDynamoDbEntity` interface to your entity's partial class. Never add it manually:

```csharp
// ✅ CORRECT: Let the source generator add the interface
[DynamoDbTable("Orders")]
public partial class Order
{
    // ... properties
}

// ❌ INCORRECT: Do NOT manually implement IDynamoDbEntity
[DynamoDbTable("Orders")]
public partial class Order : IDynamoDbEntity  // ❌ Remove this
{
    // ... properties
}
```

## Key Configuration

### Use Key Prefix Properties

Configure key prefixes using the `Prefix` property on `[PartitionKey]` and `[SortKey]` attributes:

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    // Generates keys like "ORDER#12345"
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // No prefix - uses raw value
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}

[DynamoDbTable("Orders")]
public partial class OrderLine
{
    // Same prefix as Order - shares partition key space
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // Generates keys like "LINE#abc123"
    [SortKey(Prefix = "LINE")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}
```

### Key Attribute Properties

| Property | Default | Description |
|----------|---------|-------------|
| `Prefix` | `null` | Optional prefix prepended to key values (e.g., `"ORDER"`, `"USER"`) |
| `Separator` | `"#"` | Separator between prefix and value (e.g., `"#"`, `"_"`, `":"`) |

**Examples:**
```csharp
// Generates: "ORDER#12345"
[PartitionKey(Prefix = "ORDER")]

// Generates: "USER_12345"
[PartitionKey(Prefix = "USER", Separator = "_")]

// Generates: "12345" (no prefix)
[PartitionKey]
```

### Do NOT Write Manual Key Methods

The source generator creates a `Keys` class with `Pk()` and `Sk()` methods. Do not write manual `CreatePk()` or `CreateSk()` methods:

```csharp
// ✅ CORRECT: Use source-generated Keys class
var lineId = "abc123";
var pk = Order.Keys.Pk(orderId);      // Returns "ORDER#12345"
var sk = OrderLine.Keys.Sk(lineId);   // Returns "LINE#abc123"
```

```csharp skip
// ❌ INCORRECT: Do NOT write manual key methods
public partial class Order
{
    // ❌ Remove these - use Order.Keys.Pk() instead
    public static string CreatePk(string orderId) => $"ORDER#{orderId}";
    public static string CreateSk() => MetaSk;
}
```

### Computed Key Construction

For keys built from multiple source properties using `[Computed]`, the generated `Keys` class provides `Pk(...)` and `Sk(...)` methods with typed parameters matching the source properties:

```csharp
[DynamoDbTable("Events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("Year", "Month", "Day", Separator = "#")]
    public string Pk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public int Year { get; set; }
    [Extracted("Pk", 1)]
    public int Month { get; set; }
    [Extracted("Pk", 2)]
    public int Day { get; set; }
}

// ✅ CORRECT: Use Pk() with typed component parameters
var pk = Event.Keys.Pk(2024, 12, 25);   // Returns "2024#12#25"

// For computed sort keys:
var sk = InvoiceLine.Keys.Sk("INV-001", 1);  // Returns "INVOICE#INV-001#LINE#1"
```

**Key rules for computed keys:**
- `Pk()` and `Sk()` accept multiple typed parameters matching the source properties
- Parameter names match source property names in camelCase
- Parameter types match source property types
- Bare keys (no prefix, no `[Computed]`) produce no `Pk()` or `Sk()` method
- A `DateTime` component declares its kind on `[Extracted]`, because an `[Extracted]` property cannot also carry `[DynamoDbAttribute]`: `[Extracted("Pk", 0, DateTimeKind = DateTimeKind.Utc)]`. The declared kind is an assertion and never converts the value. Under `DateTimeEnforcement.Strict` the declaration is required (DYNDB149), a `Local` or `Unspecified` component whose placeholder has no format specifier is DYNDB151, and `Keys.Pk()`/`Keys.Sk()` and `Put` throw for a value of another `Kind`

```csharp
// ❌ INCORRECT: BuildPk/BuildSk methods do not exist
var pk = Event.Keys.BuildPk(2024, 12, 25);   // ❌ Removed — use Pk() instead

// ❌ INCORRECT: Key() composite method does not exist
var (pk, sk) = Entity.Keys.Key(pk, sk);       // ❌ Removed — use Pk() and Sk() separately
```

### Constant Values for Documentation

You MAY keep constant values for documentation purposes, but use the generated `Keys` class for actual key construction:

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    // ✅ OK: Constant for documentation
    public const string MetaSk = "META";
    
    // ... properties
}

// Usage: Use the constant directly for fixed values
var order = new Order { Sk = Order.MetaSk };
```

## GSI and LSI Index Attributes

Use `[GsiPartitionKey]`, `[GsiSortKey]`, and `[LsiSortKey]` to declare Global Secondary Indexes and Local Secondary Indexes. The key role (partition key vs sort key) and index type (GSI vs LSI) are encoded in the attribute name.

### GSI with Partition Key Only

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // GSI partition key — index name is the required positional parameter
    [GsiPartitionKey("status-index")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}
```

### GSI with Partition Key and Sort Key

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [GsiPartitionKey("status-date-index")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [GsiSortKey("status-date-index")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
}
```

### LSI Sort Key

LSIs share the base table's partition key. Only the sort key needs to be declared:

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [LsiSortKey("lsi-created")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; }
}
```

### Optional Properties

All three attributes support optional `Name`, `ProjectionType` and `ProjectedProperties` properties:

```csharp
// Custom generated property name for the index accessor
[GsiPartitionKey("status-index", Name = "StatusIndex")]
[DynamoDbAttribute("status")]
public string Status { get; set; } = string.Empty;

// Keys-only projection — auto-generates a projection record
[GsiPartitionKey("gsi1", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
[DynamoDbAttribute("gsi1pk")]
public string Gsi1Pk { get; set; } = string.Empty;

// Include projection — ProjectedProperties lists the non-key properties (C# names, use nameof).
// CreateTableAsync sends their attribute names as the NonKeyAttributes of the index.
[GsiPartitionKey("total-index", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.Include,
    ProjectedProperties = new[] { nameof(Total) })]
[DynamoDbAttribute("totalPk")]
public string TotalPk { get; set; } = string.Empty;

[DynamoDbAttribute("total")]
public decimal Total { get; set; }
```

`[GsiPartitionKey]` also supports discriminator properties for multi-entity tables:

```csharp
[GsiPartitionKey("gsi1", DiscriminatorProperty = "entityType", DiscriminatorValue = "ORDER")]
[DynamoDbAttribute("gsi1pk")]
public string Gsi1Pk { get; set; } = string.Empty;
```

### Multi-Index Properties

A single property can participate in multiple indexes using `AllowMultiple = true` (enabled by default):

```csharp
// Property is PK for gsi1 and SK for gsi2
[GsiPartitionKey("gsi1")]
[GsiSortKey("gsi2")]
[DynamoDbAttribute("status")]
public string Status { get; set; } = string.Empty;

// Property is SK for both a GSI and an LSI
[GsiSortKey("gsi1")]
[LsiSortKey("lsi1")]
[DynamoDbAttribute("createdAt")]
public DateTime CreatedAt { get; set; }
```

### Precedence Rules

When both `[GsiPartitionKey]` and `[GsiSortKey]` specify `Name`, `ProjectionType` or `ProjectedProperties` for the same index, the `[GsiPartitionKey]` values take precedence. `[GsiSortKey]` values are used only as fallbacks. If the two `ProjectedProperties` lists name different properties, the generator reports warning DYNDB143 and uses the `[GsiPartitionKey]` list.

`ProjectedProperties` is used only with `ProjectionType.Include`. A name that is not a stored property of the entity is error DYNDB142, and a list on an index that is not `Include` is warning DYNDB144.

### Index Attribute Reference

| Attribute | Key Role | Index Type | Required Parameter | Optional Properties |
|-----------|----------|------------|-------------------|---------------------|
| `[GsiPartitionKey]` | Partition key | GSI | `indexName` | `Name`, `ProjectionType`, `ProjectedProperties`, `DiscriminatorProperty`, `DiscriminatorValue`, `DiscriminatorPattern` |
| `[GsiSortKey]` | Sort key | GSI | `indexName` | `Name`, `ProjectionType`, `ProjectedProperties` |
| `[LsiSortKey]` | Sort key | LSI | `indexName` | `Name`, `ProjectionType`, `ProjectedProperties` |

## Quick Reference

| Pattern | Correct | Incorrect |
|---------|---------|-----------|
| Table entity attribute | `[DynamoDbTable("Name")]` | `[DynamoDbEntity]` + `[DynamoDbTable]` |
| Nested type attribute | `[DynamoDbEntity]` | `[DynamoDbTable]` on nested types |
| Interface | Let source generator add it | `: IDynamoDbEntity` manually |
| Key construction (prefix) | `Entity.Keys.Pk(value)` | `Entity.CreatePk(value)` |
| Key construction (computed) | `Entity.Keys.Pk(a, b, c)` | `Entity.Keys.BuildPk(a, b, c)` |
| Construct PK and SK separately | `Entity.Keys.Pk(...)` + `Entity.Keys.Sk(...)` | `Entity.Keys.Key(pk, sk)` |
| Key prefix | `[PartitionKey(Prefix = "X")]` | Manual string interpolation |
| GSI partition key | `[GsiPartitionKey("index-name")]` | `[GlobalSecondaryIndex("name", IsPartitionKey = true)]` |
| GSI sort key | `[GsiSortKey("index-name")]` | `[GlobalSecondaryIndex("name", IsSortKey = true)]` |
| LSI sort key | `[LsiSortKey("index-name")]` | `[LocalSecondaryIndex("name")]` |

## Common Mistakes to Avoid

1. **Combining attributes**: Never use both `[DynamoDbEntity]` and `[DynamoDbTable]` on the same class
2. **Manual interface**: Never add `: IDynamoDbEntity` to your class declaration
3. **Manual key methods**: Never write `CreatePk()` or `CreateSk()` methods - use the generated `Keys` class
4. **Missing partial**: Always declare entity classes as `partial` to allow source generation
5. **Old index attributes**: Do not use `[GlobalSecondaryIndex]` or `[LocalSecondaryIndex]` — these have been removed. Use `[GsiPartitionKey]`, `[GsiSortKey]`, and `[LsiSortKey]` instead
6. **Using BuildPk/BuildSk**: These methods have been removed. Use `Entity.Keys.Pk(...)` and `Entity.Keys.Sk(...)` for all key construction including computed keys
7. **Using Keys.Key()**: The composite `Key()` method has been removed. Use `Pk()` and `Sk()` separately
