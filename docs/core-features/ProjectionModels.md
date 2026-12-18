# Projection Models

## Overview

A projection model is a small class that holds some of the attributes of one entity. The source generator writes its mapper and the list of attributes it reads. A query that returns a projection asks DynamoDB for exactly those attributes, so the response carries less data.

**What you get:**
- **Smaller responses**: only the attributes the projection reads are returned. DynamoDB bills reads by the size of the items it reads, so a projection does not lower read capacity ([AWS documentation](https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/Expressions.ProjectionExpressions.html)).
- **Compile-time checks**: the generator reports a projection property that has no counterpart on the source entity, has another type, or cannot be assigned.
- **The entity's mapping**: a projection reads every property the way its source property is configured. That includes `DateTime`, enums, collections, maps, `[Encrypted]`, `[BlobStorage]` and `[JsonBlob]` properties.
- **Reserved words work**: the attribute names a projection requests are aliased by the query builder.
- **Lambda conditions**: key conditions and filters written as lambda expressions work on a projection type.

## Table of Contents

- [Quick Start](#quick-start)
- [Defining Projection Models](#defining-projection-models)
- [Querying Projections](#querying-projections)
- [Encrypted, Blob and JSON Blob Properties](#encrypted-blob-and-json-blob-properties)
- [GSI Projection Enforcement](#gsi-projection-enforcement)
- [Manual Configuration](#manual-configuration)
- [Type Override Patterns](#type-override-patterns)
- [Discriminator Support](#discriminator-support)
- [Projection Application Rules](#projection-application-rules)
- [Best Practices](#best-practices)
- [Examples](#examples)

## Quick Start

### 1. Define a Projection Model

```csharp
using Oproto.FluentDynamoDb.Attributes;

// Full entity
[DynamoDbTable("Transactions")]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("created_date")]
    public DateTime CreatedDate { get; set; }

    [DynamoDbAttribute("description")]
    public string Description { get; set; } = string.Empty;

    [DynamoDbAttribute("metadata")]
    public Dictionary<string, string> Metadata { get; set; } = new();
}

// Projection model: the properties you need, named like the entity's properties
[DynamoDbProjection(typeof(Transaction))]
public partial class TransactionSummary
{
    public string Id { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Status { get; set; } = string.Empty;
}
```

### 2. Query with the Projection as the Result Type

```csharp fixture=projection-models
// The result type decides what is requested
var summaries = await table.Transactions.Query(x => x.Id == transactionId)
    .ToListAsync<Transaction, TransactionSummary>();

// The request asks only for id, amount and status. Description and metadata are not returned.
// "status" is a DynamoDB reserved word: the query builder aliases every requested name, so it works.
```

## Defining Projection Models

### Basic Projection Model

Use the `[DynamoDbProjection]` attribute to define a projection model:

```csharp
[DynamoDbTable("Products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}

// Name the source entity in typeof(...)
[DynamoDbProjection(typeof(Product))]
public partial class ProductSummary
{
    // Include only the properties you need
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}
```

### Mapping Rules

The generator checks each projection against its source entity. A violation is a compile error unless the table says otherwise.

| Rule | Requirement | Diagnostic |
|------|-------------|------------|
| Declaration | A `partial class` with `[DynamoDbProjection(typeof(Source))]`. A `record` is not accepted. | [PROJ004](../diagnostics/PROJ/PROJ004.md) (not partial), [PROJ007](../diagnostics/PROJ/PROJ007.md) (record) |
| Source | `Source` is an entity of the same project, with a table name and a partition key. | [PROJ003](../diagnostics/PROJ/PROJ003.md), [FDDB060](../diagnostics/FDDB/FDDB060.md), [DYNDB160](../diagnostics/DYNDB/DYNDB160.md), [FDDB061](../diagnostics/FDDB/FDDB061.md) |
| Name | Each property has the same C# name as a source property (case-sensitive). | [PROJ001](../diagnostics/PROJ/PROJ001.md) |
| Type | The type equals the source type. Nullability may differ: a projection property may be nullable where the source is not, and the other way round. | [PROJ002](../diagnostics/PROJ/PROJ002.md) |
| Stored | The source property has a `[DynamoDbAttribute]` and is not a `[RelatedEntity]`. An `[Extracted]` source property has no attribute of its own and is covered by the Extracted rule. | [PROJ007](../diagnostics/PROJ/PROJ007.md) |
| Setter | The property has a `set` accessor that the generated code can call. `private set` is enough. `init` and get-only are rejected. A constant-key source property (`public string Sk => "PROFILE";`) may be get-only. | [PROJ007](../diagnostics/PROJ/PROJ007.md) |
| Extracted | An `[Extracted]` source property is valid in a projection only when the property it is extracted from is projected too. It is then filled from that key value. | [PROJ007](../diagnostics/PROJ/PROJ007.md) |
| Attributes | `[DynamoDbAttribute]` with another name, `[Encrypted]`, `[BlobStorage]`, `[JsonBlob]`, `[DynamoDbMap]`, `[Sensitive]`, `[Computed]` and `[Extracted]` on a projection property are ignored. The source property is authoritative. | [PROJ008](../diagnostics/PROJ/PROJ008.md) (warning) |
| Size | A projection with every source property, or with more than 20 properties, offers little benefit. | [PROJ101](../diagnostics/PROJ/PROJ101.md), [PROJ102](../diagnostics/PROJ/PROJ102.md) (warnings) |

```csharp skip
[DynamoDbProjection(typeof(Transaction))]
public partial class InvalidProjection
{
    public string Id { get; set; } = string.Empty;
    public string NonExistentProperty { get; set; } = string.Empty;  // ❌ PROJ001 error
}

// Error: Property 'NonExistentProperty' on projection 'InvalidProjection'
// does not exist on source entity 'Transaction'
```

### Property Mapping

A projection property takes the attribute name, the format and every other storage setting from its source property, so it needs no `[DynamoDbAttribute]`:

```csharp
[DynamoDbTable("Products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("product_name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}

[DynamoDbProjection(typeof(Product))]
public partial class ProductSummary
{
    public string Id { get; set; } = string.Empty;    // Maps to "pk"
    public string Name { get; set; } = string.Empty;  // Maps to "product_name"
    public decimal Price { get; set; }                // Maps to "price"
}

// ProductSummary.ProjectedAttributeNames: "pk", "product_name", "price"
```

### Generated Members

The generator completes the partial class. It implements `IProjectionModel<T>` and `IReadOnlyEntity`, not `IDynamoDbEntity`, so a projection can be queried and mapped but never written.

| Member | Meaning |
|--------|---------|
| `ProjectedAttributeNames` | The stored attribute names the mapper reads, in declaration order, without duplicates. Computed-key components (`[Extracted]`) contribute nothing, and a discriminated projection adds the discriminator attribute. These are DynamoDB names, never C# names. |
| `FromDynamoDb(item, options)` | Maps one item. A projection with an encrypted or blob property throws `NotSupportedException` here and maps through `FromDynamoDbAsync`. |
| `FromDynamoDbAsync(item, options, cancellationToken)` | Maps one item with the table's field encryptor, blob providers and JSON serializer. Only projections with encrypted or blob properties declare it. Every other projection uses the default of `IReadOnlyEntity`, which calls `FromDynamoDb`. |
| `GetPartitionKey(item)` | Delegates to the source entity. |
| `GetEntityMetadata()` | The source entity's table, keys and indexes, plus the projected properties with their operations and formats. Lambda expressions use it. |

```csharp fixture=projection-models
IReadOnlyList<string> names = TransactionSummary.ProjectedAttributeNames;
// "id", "amount", "status"
```

### Property Types

Whatever the entity maps, a projection maps the same way, because it runs the entity's property mapper. That covers `DateTime` (with its `DateTimeKind` and `Format`), `DateTimeOffset`, `DateOnly`, `TimeOnly`, `Guid`, enums, `char`, `TimeSpan`, `List<T>`, `HashSet<T>`, dictionaries, nested `[DynamoDbMap]` types (the whole map attribute is requested) and `[Extracted]` key components.

```csharp
public enum Priority { Low, High }

[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("city")]
    public string City { get; set; } = string.Empty;

    [DynamoDbAttribute("zip")]
    public string Zip { get; set; } = string.Empty;
}

[DynamoDbTable("Visits")]
public partial class Visit
{
    [PartitionKey(Prefix = "SITE")]
    [DynamoDbAttribute("pk")]
    public string SiteId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("DAY#{Day:yyyy-MM-dd}#SEQ#{Seq}")]
    public string Sk { get; set; } = string.Empty;

    [Extracted("Sk", 0)]
    public DateTime Day { get; set; }

    [Extracted("Sk", 1)]
    public int Seq { get; set; }

    [DynamoDbAttribute("duration")]
    public TimeSpan Duration { get; set; }

    [DynamoDbAttribute("grade")]
    public char Grade { get; set; }

    [DynamoDbAttribute("priority")]
    public Priority Priority { get; set; }

    [DynamoDbMap]
    [DynamoDbAttribute("address")]
    public Address Address { get; set; } = new();

    [DynamoDbAttribute("note")]
    public string Note { get; set; } = string.Empty;
}

[DynamoDbProjection(typeof(Visit))]
public partial class VisitView
{
    public string SiteId { get; set; } = string.Empty;
    public string Sk { get; set; } = string.Empty;
    public DateTime Day { get; set; }      // Filled from Sk after the read, never requested
    public int Seq { get; set; }           // Filled from Sk after the read, never requested
    public TimeSpan Duration { get; set; }
    public char Grade { get; set; }
    public Priority Priority { get; set; }
    public Address Address { get; set; } = new();
}

// VisitView.ProjectedAttributeNames: "pk", "sk", "duration", "grade", "priority", "address"
```

### Nullable Properties and Required Attributes

Nullable properties are supported. The nullability of the projection property decides what happens when the item lacks the attribute:

- A **non-nullable value-type scalar or enum** throws `DynamoDbMappingException` (reported as a missing required attribute). Without the guard a missing attribute would be indistinguishable from a stored `0`, `false` or `default(DateTime)`. This covers `bool`, the integer and floating-point types, `decimal`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, `Guid`, `char`, `Ulid` and enums.
- **Everything else** keeps its initial value, as it does on an entity: strings, collections, maps, blobs and every nullable property.

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }

    [DynamoDbAttribute("discount_amount")]
    public decimal? DiscountAmount { get; set; }

    [DynamoDbAttribute("shipped_date")]
    public DateTime? ShippedDate { get; set; }

    [DynamoDbAttribute("notes")]
    public List<string> Notes { get; set; } = new();
}

[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public string Id { get; set; } = string.Empty;
    public int Quantity { get; set; }               // Absent attribute: DynamoDbMappingException
    public decimal? DiscountAmount { get; set; }    // Absent attribute: null
    public DateTime? ShippedDate { get; set; }      // Absent attribute: null
    public List<string> Notes { get; set; } = new(); // Absent attribute: stays empty
}
```

The guard also fires when a manual `.WithProjection(...)` leaves out the attribute of a non-nullable value-type scalar or enum property (see [Manual Configuration](#manual-configuration)).

### Read-Only

A projection holds part of an item, so writing it back would overwrite the full item with a partial one. Use the source entity for `Put`, `Update` and `Delete`. A projection passed to `Put` does not compile.

## Querying Projections

A query returns a projection when the projection is its result type. The builder then requests the projection's attribute names, aliases them and maps each item through the projection's mapper. Three terminals do this:

| Terminal | Use when |
|----------|----------|
| `ToListAsync<TEntity, TProjection>()` | The builder is typed on the entity (`table.Transactions.Query(...)`) and you choose the projection at the call. |
| `ToListAsync()` | The builder is typed on the projection (`table.StatusIndex.Query<TransactionSummary>(...)`). |
| `ToDiscriminatedListAsync<TEntity, TProjection>()` | The table holds several entity types (see [Discriminator Support](#discriminator-support)). |

The expression styles follow the rest of the library, lambda first:

```csharp fixture=projection-models
// Lambda (preferred)
var summaries = await table.Transactions.Query(x => x.Id == transactionId)
    .ToListAsync<Transaction, TransactionSummary>();

// Format string
var summariesByFormat = await table.Transactions.Query("id = {0}", transactionId)
    .ToListAsync<Transaction, TransactionSummary>();

// Manual: explicit names and values
var summariesManual = await table.Transactions.Query()
    .Where("#id = :id")
    .WithAttribute("#id", "id")
    .WithValue(":id", transactionId)
    .ToListAsync<Transaction, TransactionSummary>();
```

Items are mapped one after the other, in response order. One failing item fails the whole call with a `DynamoDbMappingException` and there is no partial list.

### Lambda Conditions on Projection Types

Lambda key conditions and filters work on a projection type exactly as they do on its source entity. The projection takes the key, supported-operation, format and security metadata of the source entity for the properties it maps. A key condition on a table key or an index key that the projection maps is validated as it is for the entity, and the request holds the same expression, names and values.

```csharp fixture=projection-models
// Lambda key condition and filter on the projection type
var large = await table.StatusIndex.Query<TransactionSummary>(x => x.Status == "ACTIVE")
    .WithFilter(x => x.Amount > 100m)
    .ToListAsync();

// Format string: "status" is a reserved word, so alias it
var active = await table.StatusIndex.Query<TransactionSummary>("#s = {0}", "ACTIVE")
    .WithAttribute("#s", "status")
    .ToListAsync();
```

- A property that has no stored attribute, such as an `[Extracted]` key component, throws `UnmappedPropertyException` in a lambda, as on the entity. A non-key property in a key condition throws `InvalidKeyExpressionException`.
- The partition and sort key flags are the table's. A projection that maps `Id` supports `x.Id == value` on a base-table query. A projection that leaves the table keys out can still use lambda filters, and its key condition is written as a string.
- Build prefixed key values with the source entity's `Keys` class (the projection gets none of its own), because the translator does not add key prefixes to lambda operands, for entities and for projections:

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}

[DynamoDbProjection(typeof(Order))]
public partial class OrderTotal
{
    public string CustomerId { get; set; } = string.Empty;
    public string OrderId { get; set; } = string.Empty;
    public decimal Total { get; set; }
}

var totals = await table.Orders.Query(x => x.CustomerId == Order.Keys.Pk(customerId))
    .ToListAsync<Order, OrderTotal>();
```

A lambda that uses an `[Encrypted]` property for anything except `AttributeExists()`, `AttributeNotExists()` or a comparison with `null` on the property itself (not on a member of it, such as `x.Ssn.Length.AttributeNotExists()`) throws `UnsupportedExpressionException`, on a projection as on an entity, because the projection takes the flag of its source property. See [Encrypted Properties in Expressions](encryption-guide.md#encrypted-properties-in-expressions).

## Encrypted, Blob and JSON Blob Properties

A projection can include properties that the source entity encrypts or stores as blobs. The settings stay on the source property. The projection repeats nothing, and an attribute written on the projection property is ignored ([PROJ008](../diagnostics/PROJ/PROJ008.md)).

```csharp
[DynamoDbTable("Employees")]
public partial class Employee
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [Encrypted]
    [Sensitive]
    [DynamoDbAttribute("ssn")]
    public string? SocialSecurityNumber { get; set; }

    [BlobStorage(LazyLoad = true)]
    [DynamoDbAttribute("resume")]
    public BlobData<byte[]>? Resume { get; set; }
}

[DynamoDbProjection(typeof(Employee))]
public partial class EmployeeProfile
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? SocialSecurityNumber { get; set; }   // Decrypted by the mapper
    public BlobData<byte[]>? Resume { get; set; }       // Lazy, because the source property is lazy
}
```

The encryptor, the blob providers and the JSON serializer come from the options of the table. Query through the typed terminals, which call the async mapper:

```csharp fixture=projection-models
var options = new FluentDynamoDbOptions()
    .WithEncryption(fieldEncryptor)
    .WithBlobStorage(blobProvider);
var employees = new EmployeesTable(client, "Employees", options);

// Context-bound encryption keys: set the ambient id before the query
DynamoDbOperationContext.EncryptionContextId = "tenant-1";

var profiles = await employees.Employees.Query(x => x.Id == employeeId)
    .ToListAsync<Employee, EmployeeProfile>();

// The lazy blob loads on demand
await profiles[0].Resume!.LoadAsync();
```

**Behavior:**
- **Decrypt**: `IFieldEncryptor.DecryptAsync` receives the source property name as the field name. `EntityId` is not set on read, so a projection that omits the partition key still decrypts.
- **Context id**: the encryption context id is the ambient `DynamoDbOperationContext.EncryptionContextId` that is set when the query runs. A context-bound encryptor (for example KMS) fails to decrypt without it.
- **No encryptor or blob provider**: an `[Encrypted]` property without a field encryptor, and a `[BlobStorage]` property without a blob provider, fail the query with a `DynamoDbMappingException` whose inner `InvalidOperationException` names the missing piece. The property is never left `null` silently.
- **`[Encrypted]` together with `[BlobStorage]` on one property**: is the error [DYNDB140](../diagnostics/DYNDB/DYNDB140.md) on the source entity, so no code is generated for the entity or for its projections. Use one of the two attributes per property.
- **No JSON serializer**: an eager `[JsonBlob]` property fails the query with a `DynamoDbMappingException`, whose inner exception is a `BlobStorageException` that wraps an `InvalidOperationException` naming `WithSystemTextJson()` and `WithNewtonsoftJson()`. A lazy `[JsonBlob]` property does not fail the query. The `InvalidOperationException` is thrown by `LoadAsync()`, unwrapped.
- **Blobs**: loading follows the source property. It is eager unless the source has `[BlobStorage(LazyLoad = true)]`. A `[BlobStorage(Provider = "name")]` property uses the named provider. A `[JsonBlob]` property needs `WithSystemTextJson()` or `WithNewtonsoftJson()`.
- **Sync mapper**: `FromDynamoDb` of such a projection throws `NotSupportedException`. Map through `FromDynamoDbAsync` or a query terminal.
- **Mixed projections** map asynchronously as a whole. A projection without encrypted or blob properties never touches the encryptor or the provider.
- **Cost**: decrypts and blob loads run one after the other, per row and per field. A list of 1,000 rows with 3 encrypted fields makes 3,000 `DecryptAsync` calls. For list views, leave the encrypted and blob properties out of the projection, or mark the blobs `LazyLoad = true` on the source.

See [Encryption Guide](encryption-guide.md) and [Named Blob Providers](NamedBlobProviders.md) for the setup of the encryptor and the providers.

## GSI Projection Enforcement

### Defining a GSI with a Default Projection

Use `[UseProjection]` on the partition key of a GSI to make a projection the default result type of the index:

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;

    [GsiPartitionKey("StatusIndex")]
    [UseProjection(typeof(OrderSummary))]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}

[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public string CustomerId { get; set; } = string.Empty;
    public string OrderId { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
}

// The [UseProjection] type is the default result type: the request names pk, sk and status only
var summaries = await table.StatusIndex.Query(x => x.Status == "open").ToListAsync();
// Returns List<OrderSummary>

// The entity type returns whole items
var orders = await table.StatusIndex.Query<Order>(x => x.Status == "open").ToListAsync();
// Returns List<Order>
```

### Auto-Generated Index Properties

The source generator creates a typed index property on the table class. Its non-generic `Query()` methods use the projection as the result type:

```csharp skip
// Generated code (abridged)
public partial class OrdersTable
{
    public StatusIndexIndex StatusIndex => new StatusIndexIndex(this);

    public partial class StatusIndexIndex : DynamoDbIndex
    {
        // Generic queries: any entity or projection type
        public new QueryRequestBuilder<T> Query<T>(Expression<Func<T, bool>> keyCondition) where T : class, IReadOnlyEntity;

        // Non-generic queries: the [UseProjection] type
        public QueryRequestBuilder<OrderSummary> Query(Expression<Func<OrderSummary, bool>> keyCondition);
    }
}
```

The nested class is named `{PropertyName}Index`, where `{PropertyName}` is the name of the index property: the `Name` of the index attribute, or the index name in PascalCase (`status-index` gives `StatusIndex`, `gsi1` gives `Gsi1`). A property whose name already ends in `Index` therefore has a class with a doubled suffix: the property `StatusIndex` is a `StatusIndexIndex`, and `Name = "OwnerIndex"` gives `OwnerIndexIndex`. The property keeps its name, so `table.StatusIndex.Query(...)` is not affected. The naming rule is the one of 1.1.1, where an index with `[UseProjection]` already generated `StatusIndexIndex`; what changed in 1.2 is that a plain index of a single-entity table also gets a typed class. It is tracked in [#432](https://github.com/oproto/fluent-dynamodb/issues/432).

### Which Attributes Are Requested

The result type decides what is requested. The index adds no attribute list of its own:

| Query | Attributes requested |
|-------|----------------------|
| `Index.Query<TProjection>()`, or `Query()` of a `[UseProjection]` index | `TProjection.ProjectedAttributeNames`, aliased |
| `Index.Query<TEntity>()` | None: whatever the index returns, mapped as `TEntity` |
| `Index.Query()` of a single-entity index without `[UseProjection]` | None: it returns the entity |
| Keys-only record (below) | The record's key attributes, aliased |

This holds for single-entity and multi-entity tables alike.

A query on a GSI can only request attributes that the index projects ([Query API reference](https://docs.aws.amazon.com/amazondynamodb/latest/APIReference/API_Query.html)). DynamoDB rejects a request for any other attribute, and the terminal reports it as a `DynamoDbMappingException` with the `AmazonDynamoDBException` inside. A projection class used with a keys-only or include index must read only the projected attributes. The entity type requests nothing and returns what the index holds.

### Keys-Only Records

`ProjectionType = ProjectionType.KeysOnly` on a GSI key generates a read-only record with the key attributes of the index and the table. It is queried like any projection type, and lambda conditions work on it:

```csharp
[DynamoDbTable("Shipments")]
public partial class Shipment
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [GsiPartitionKey("StateIndex", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
    [DynamoDbAttribute("state")]
    public string State { get; set; } = string.Empty;

    [DynamoDbAttribute("carrier")]
    public string Carrier { get; set; } = string.Empty;
}

var table = new ShipmentsTable(client, "Shipments");
var keys = await table.StateIndex
    .Query<ShipmentsTable.StateIndexKeysProjection>(x => x.State == "shipped")
    .ToListAsync();
// Requests state and id, returns the record
```

A key of the index can have any type that an entity property can have (`Guid`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, `char`, an enum, `Ulid`, every number type, and their nullable forms). The record reads it from the attribute value the way the entity does, so the property holds the value that was written, in every culture. A `Format` on the key property is applied on read too: the record parses the stored text with that format in the invariant culture (`DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly` and the number types), and a type without a format parse ignores `Format`, as on write.

The table keys can have any type as well. The record has them as properties of the type of the entity property, and its `GetPartitionKey()` and `GetSortKey()` return the key text of the value: the text as it is for a `string` key, and for every other type the invariant text that `Keys.Pk` builds for a component of that type (`ToString(InvariantCulture)` for numbers, `yyyy-MM-dd` for `DateOnly`, `HH:mm:ss.fffffff` for `TimeOnly`, `yyyy-MM-ddTHH:mm:ss.fffZ` for `DateTime` (the clock time as it is) and for `DateTimeOffset` (the UTC instant), the tick count for `TimeSpan`, the name for an enum). The text does not depend on the current culture. The static `GetPartitionKey(item)` reads the stored attribute with the same form as the entity and returns the same text. The generated `Get` of a table with a typed key takes the typed value, so pass the property of the record to it, and pass `GetPartitionKey()` or `GetSortKey()` where the key is a `string`:
```csharp
[DynamoDbTable("Readings")]
public partial class Reading
{
    [PartitionKey]
    [DynamoDbAttribute("sensor")]
    public Guid SensorId { get; set; }
    [SortKey]
    [DynamoDbAttribute("day")]
    public DateOnly Day { get; set; }
    [GsiPartitionKey("StatusIndex", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}
var table = new ReadingsTable(client, "Readings");
var open = await table.StatusIndex
    .Query<ReadingsTable.StatusIndexKeysProjection>(x => x.Status == "open")
    .ToListAsync();
var first = open[0];
string sensorText = first.GetPartitionKey();  // "0f8fad5b-d9cb-469f-a165-70867728950e"
string? dayText = first.GetSortKey();         // "2024-12-25"
var reading = await table.Readings.Get(first.SensorId, first.Day).GetItemAsync();
```
See [Global Secondary Indexes](../advanced-topics/GlobalSecondaryIndexes.md) for index projection types.

## Manual Configuration

### The Projection of One Query

`WithProjection` sets the projection of a single query. The string is sent as written and never rewritten, and it wins over the attributes a projection result type would request. Use `WithAttribute` for reserved words such as `status`:

```csharp fixture=projection-models
// "#s" is the alias of the reserved word "status"
var transactions = await table.StatusIndex.Query<Transaction>(x => x.Status == "ACTIVE")
    .WithProjection("id, amount, #s, created_date")
    .WithAttribute("#s", "status")
    .Take(100)
    .ToListAsync();
// Fetches only: id, amount, status, created_date
```

With a projection result type, the manual projection must still include the attributes that the type needs. A non-nullable value-type scalar or enum property whose attribute is missing throws `DynamoDbMappingException`; strings, collections and nullable properties keep their initial value ([Nullable Properties and Required Attributes](#nullable-properties-and-required-attributes)).

### Declaring an Index by Hand

An index that no entity declares can be added to a partial class of the generated table class. `DynamoDbIndex` returns the entity or projection you ask for. `DynamoDbIndex<TDefault>` also fixes a default result type for its non-generic `Query()` methods:

A lambda key condition needs an index that the entity declares with `[GsiPartitionKey]`. The entity of this example declares none, so a key condition on a hand-declared index is a format string (`status` is a reserved word, so it gets an alias). A lambda key condition on an index that the entity does not declare throws `InvalidKeyExpressionException`.

```csharp
// Entity without a GSI declaration: the indexes below are declared by hand
[DynamoDbTable("Transactions")]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("created_date")]
    public DateTime CreatedDate { get; set; }
}

[DynamoDbProjection(typeof(Transaction))]
public partial class TransactionSummary
{
    public string Id { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Status { get; set; } = string.Empty;
}

// Extend the generated table class with a partial class
public partial class TransactionsTable
{
    // Result type chosen per query
    public DynamoDbIndex StatusIndex => new DynamoDbIndex(this, "StatusIndex");

    // TransactionSummary is the default result type
    public DynamoDbIndex<TransactionSummary> SummaryIndex =>
        new DynamoDbIndex<TransactionSummary>(this, "StatusIndex");
}

// Usage
var summaries = await table.SummaryIndex.Query("#s = {0}", "ACTIVE")
    .WithAttribute("#s", "status")
    .ToListAsync();
// Returns List<TransactionSummary>

var transactions = await table.StatusIndex.Query<Transaction>("#s = {0}", "ACTIVE")
    .WithAttribute("#s", "status")
    .ToListAsync();
// Returns List<Transaction>
```

### Writing a Projection by Hand

A class can implement `IProjectionModel<T>` itself, for a source that has no generated entity. It supplies the attribute names, the mapper, the partition key reader and the metadata. `Properties` in the metadata may stay empty, unless you use lambda expressions on the type: a property that is not listed there throws `UnmappedPropertyException`.

```csharp
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Metadata;

public class TransactionStub : IProjectionModel<TransactionStub>
{
    public string Id { get; set; } = string.Empty;
    public decimal Amount { get; set; }

    // The stored attribute names: aliased by the query builder
    public static IReadOnlyList<string> ProjectedAttributeNames { get; } = new[] { "id", "amount" };

    public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item, FluentDynamoDbOptions? options = null)
        where TSelf : IReadOnlyEntity
    {
        var stub = new TransactionStub
        {
            Id = item["id"].S,
            Amount = decimal.Parse(item["amount"].N),
        };
        return (TSelf)(object)stub;
    }

    public static string GetPartitionKey(Dictionary<string, AttributeValue> item) => item["id"].S;

    public static EntityMetadata GetEntityMetadata() => new()
    {
        TableName = "Transactions",
        PartitionKeyAttributeName = "id",
        PartitionKeyAttributeType = "S",
        Properties = Array.Empty<PropertyMetadata>(),
        Indexes = Array.Empty<IndexMetadata>(),
        Relationships = Array.Empty<RelationshipMetadata>(),
    };
}
```

A hand-written type that needs encryption or blobs overrides `FromDynamoDbAsync`.

## Type Override Patterns

### Override Default Projection Type

Generic indexes support type overrides in queries:

```csharp
// Entity without a GSI declaration: the index below is declared by hand
[DynamoDbTable("Transactions")]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("created_date")]
    public DateTime CreatedDate { get; set; }
}

[DynamoDbProjection(typeof(Transaction))]
public partial class TransactionSummary
{
    public string Id { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Status { get; set; } = string.Empty;
}

[DynamoDbProjection(typeof(Transaction))]
public partial class MinimalTransaction
{
    public string Id { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
}

// Extend the generated table class with a partial class
public partial class TransactionsTable
{
    // Index configured with default type
    public DynamoDbIndex<TransactionSummary> StatusIndex =>
        new DynamoDbIndex<TransactionSummary>(this, "StatusIndex");
}

// Query with default type
var summaries = await table.StatusIndex.Query("#s = {0}", "ACTIVE")
    .WithAttribute("#s", "status")
    .ToListAsync();
// Returns List<TransactionSummary>

// Override to use different projection
var minimal = await table.StatusIndex.Query<MinimalTransaction>("#s = {0}", "ACTIVE")
    .WithAttribute("#s", "status")
    .ToListAsync();
// Returns List<MinimalTransaction>

// Override to use full entity (no projection)
var full = await table.StatusIndex.Query<Transaction>("#s = {0}", "ACTIVE")
    .WithAttribute("#s", "status")
    .ToListAsync();
// Returns List<Transaction>
```

### ToListAsync Type Override

You can also choose the result type with `ToListAsync<TEntity, TProjection>()`:

```csharp fixture=projection-models
// Query the entity builder and map the result to a projection model
var summaries = await table.StatusIndex.Query<Transaction>(x => x.Status == "ACTIVE")
    .ToListAsync<Transaction, TransactionSummary>();

// Override to different projection
var minimal = await table.StatusIndex.Query<Transaction>(x => x.Status == "ACTIVE")
    .ToListAsync<Transaction, MinimalTransaction>();

// Override to full entity
var full = await table.StatusIndex.Query<Transaction>(x => x.Status == "ACTIVE")
    .ToListAsync();
```

### Conditional Type Selection

Select projection type at runtime based on conditions:

```csharp fixture=projection-models
public async Task<IReadOnlyList<object>> QueryTransactions(
    string status,
    bool includeDetails)
{
    var query = table.StatusIndex.Query<Transaction>(x => x.Status == status);

    if (includeDetails)
    {
        return await query.ToListAsync();
    }
    else
    {
        return await query.ToListAsync<Transaction, TransactionSummary>();
    }
}
```

A builder can serve one terminal after another: each terminal requests the attributes of its own result type.

## Discriminator Support

### Multi-Entity Tables

A projection of an entity that is discriminated by an exact value works in multi-entity tables:

```csharp
public partial class LedgerTable;

[DynamoDbTable(typeof(LedgerTable), IsDefault = true, DiscriminatorProperty = "type", DiscriminatorValue = "ORDER")]
public partial class LedgerOrder
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("type")]
    public string Kind { get; set; } = "ORDER";

    [DynamoDbAttribute("status")]
    public string? Status { get; set; }
}

[DynamoDbTable(typeof(LedgerTable), DiscriminatorProperty = "type", DiscriminatorValue = "CUSTOMER")]
public partial class LedgerCustomer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("type")]
    public string Kind { get; set; } = "CUSTOMER";

    [DynamoDbAttribute("email")]
    public string? Email { get; set; }
}

[DynamoDbProjection(typeof(LedgerOrder))]
public partial class LedgerOrderView
{
    public string Pk { get; set; } = string.Empty;
    public string Sk { get; set; } = string.Empty;
    public string? Status { get; set; }
}

// Items of other entity types in the partition are skipped
var orders = await table.LedgerOrders.Query(x => x.Pk == customerId)
    .ToDiscriminatedListAsync<LedgerOrder, LedgerOrderView>();
```

### Automatic Discriminator Inclusion

The discriminator attribute is added to the requested names, whether or not the projection declares a property for it:

```csharp
// LedgerOrderView.ProjectedAttributeNames: "pk", "sk", "status", "type"
//                                                              ^^^^^^
//                                                              Discriminator included
```

### Discriminator-Based Filtering

A partition can hold items of several entity types. `ToDiscriminatedListAsync` skips the items whose discriminator attribute is missing or differs from the projection's value and maps the rest. `ToListAsync` is strict: the first item that does not match fails the call with a `DynamoDbMappingException` (the innermost exception is a `DiscriminatorMismatchException`).

Only exact-value discriminators (`DiscriminatorValue`) filter. For a pattern discriminator (`DiscriminatorPattern`), `DiscriminatorValue` of the projection is `null`, `ToDiscriminatedListAsync` skips nothing, and the mapper throws on the first item that does not match the pattern. Restrict such a query with a key condition or a filter instead.

## Projection Application Rules

### Precedence Order

Projections follow a clear precedence order (highest to lowest):

1. **Manual `.WithProjection()` call**, or the projection of a raw SDK request: sent verbatim, never aliased
2. **Generated projection**: the attribute names of the result type, aliased (`#proj0`, `#proj1`, ...) when the request is built
3. **No projection**: all attributes are fetched (default DynamoDB behavior)

An index never adds a projection of its own.

### Rule 1: Manual Projection Has Highest Precedence

```csharp fixture=projection-models
// The manual projection is sent as written, "#s" is the alias of the reserved word "status"
var summaries = await table.Transactions.Query(x => x.Id == transactionId)
    .WithProjection("id, amount, #s")
    .WithAttribute("#s", "status")
    .ToListAsync<Transaction, TransactionSummary>();
// Fetches only: id, amount, status
```

### Rule 2: Generated Projection Based on Type

```csharp fixture=projection-models
// The result type is a projection: its attribute names are requested
var summaries = await table.StatusIndex.Query<Transaction>(x => x.Status == "ACTIVE")
    .ToListAsync<Transaction, TransactionSummary>();
// Request: ProjectionExpression "#proj0, #proj1, #proj2" for id, amount and status
```

The builder adds the `#projN` names to `ExpressionAttributeNames` when it builds the request, and only if no manual projection was set. A name with a hyphen, a dot or a reserved word needs no handling by you.

### Rule 3: No Projection (Default)

```csharp fixture=projection-models
// The result type is the entity: nothing is requested, whole items come back
var transactions = await table.StatusIndex.Query<Transaction>(x => x.Status == "ACTIVE")
    .ToListAsync();
// Fetches: All fields
```

### Reserved Words in Manual Strings

The words DynamoDB reserves (`status`, `name`, `size`, `type` and many more) are rejected in an expression string. The names that the library requests for a projection are aliased for you. In every string you write yourself, in `WithProjection` as well as in `Where` and `WithFilter`, write an alias and add it with `WithAttribute`.

## Best Practices

### 1. Use Projection Models for List Views

Fetch minimal data for list views to keep responses small:

```csharp
[DynamoDbTable("Transactions")]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("created_date")]
    public DateTime CreatedDate { get; set; }
}

[DynamoDbProjection(typeof(Transaction))]
public partial class TransactionListItem
{
    public string Id { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime CreatedDate { get; set; }
}

// List view query
var listItems = await table.StatusIndex.Query<Transaction>(x => x.Status == "ACTIVE")
    .ToListAsync<Transaction, TransactionListItem>();
```

### 2. Use Full Entities for Detail Views

Fetch complete data when displaying details:

```csharp fixture=projection-models
// Detail view query
var transaction = await table.Transactions.GetAsync(transactionId);
```

### 3. Define Multiple Projection Levels

Create different projections for different use cases:

```csharp
[DynamoDbTable("Products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("description")]
    public string Description { get; set; } = string.Empty;

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }

    [DynamoDbAttribute("image_url")]
    public string ImageUrl { get; set; } = string.Empty;
}

// Minimal for lists
[DynamoDbProjection(typeof(Product))]
public partial class ProductListItem
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
}

// Standard for cards
[DynamoDbProjection(typeof(Product))]
public partial class ProductCard
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string ImageUrl { get; set; } = string.Empty;
}

// Full entity for details
// (use Product directly)
```

### 4. Use `[UseProjection]` for the Default of an Index

Declare the default projection type of an index with `[UseProjection(typeof(TransactionSummary))]` on the index key property (see [GSI Projection Enforcement](#gsi-projection-enforcement)). Queries with that result type request the projection's attributes.

### 5. Keep Encrypted and Blob Properties Out of List Views

Decrypts and blob loads cost one call per row and field. A list view that does not show a social security number or a document does not need them in its projection. See [Encrypted, Blob and JSON Blob Properties](#encrypted-blob-and-json-blob-properties).

### 6. Document Projection Decisions

Make it clear why certain fields are included or excluded:

```csharp
[DynamoDbTable("Transactions")]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("description")]
    public string Description { get; set; } = string.Empty;

    [DynamoDbAttribute("metadata")]
    public Dictionary<string, string> Metadata { get; set; } = new();
}

/// <summary>
/// Minimal projection for transaction list views.
/// Excludes description and metadata to reduce data transfer.
/// </summary>
[DynamoDbProjection(typeof(Transaction))]
public partial class TransactionSummary
{
    public string Id { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Status { get; set; } = string.Empty;
}
```

## Examples

### Example 1: Basic Projection Model

```csharp
// Define the source entity
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("total_amount")]
    public decimal TotalAmount { get; set; }

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}

// Define projection
[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public string Id { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public string Status { get; set; } = string.Empty;
}

// Query with projection
var summaries = await table.Orders.Query(x => x.Id == orderId)
    .ToListAsync<Order, OrderSummary>();
```

### Example 2: GSI with a Default Projection

```csharp
// Define the entity with a GSI whose default result type is a projection
[DynamoDbTable("Transactions")]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [GsiPartitionKey("StatusIndex")]
    [UseProjection(typeof(TransactionSummary))]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
}

[DynamoDbProjection(typeof(Transaction))]
public partial class TransactionSummary
{
    public string Id { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public decimal Amount { get; set; }
}

// Query the GSI: the projection is the default result type
var summaries = await table.StatusIndex.Query(x => x.Status == "ACTIVE")
    .ToListAsync();
```

### Example 3: Manual Configuration

```csharp
// Entity without a GSI declaration: the index below is declared by hand
[DynamoDbTable("Transactions")]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("created_date")]
    public DateTime CreatedDate { get; set; }
}

[DynamoDbProjection(typeof(Transaction))]
public partial class TransactionSummary
{
    public string Id { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Status { get; set; } = string.Empty;
}

// Extend the generated table class with a partial class
// Configure index manually
public partial class TransactionsTable
{
    public DynamoDbIndex<TransactionSummary> StatusIndex =>
        new DynamoDbIndex<TransactionSummary>(this, "StatusIndex");
}

// Query with default type
var summaries = await table.StatusIndex.Query("#s = {0}", "ACTIVE")
    .WithAttribute("#s", "status")
    .ToListAsync();
```

### Example 4: Type Override

```csharp fixture=projection-models
// Override projection type at query time
var minimal = await table.StatusIndex.Query<Transaction>(x => x.Status == "ACTIVE")
    .ToListAsync<Transaction, MinimalTransaction>();

var full = await table.StatusIndex.Query<Transaction>(x => x.Status == "ACTIVE")
    .ToListAsync();
```

### Example 5: Multi-Entity with Discriminators

```csharp skip
// Define projections for each entity type
[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary { /* ... */ }

[DynamoDbProjection(typeof(Invoice))]
public partial class InvoiceSummary { /* ... */ }

// Query a partition that holds both: each terminal maps and keeps only its own entity type
var orders = await table.Orders.Query(x => x.Pk == customerId)
    .ToDiscriminatedListAsync<Order, OrderSummary>();
var invoices = await table.Invoices.Query(x => x.Pk == customerId)
    .ToDiscriminatedListAsync<Invoice, InvoiceSummary>();
```

For worked, end-to-end scenarios (catalogs, order management, dashboards), see [Projection Models Examples](../examples/ProjectionModelsExamples.md).

## See Also

- [Projection Models Examples](../examples/ProjectionModelsExamples.md)
- [Global Secondary Indexes](../advanced-topics/GlobalSecondaryIndexes.md)
- [Discriminators](../advanced-topics/Discriminators.md)
- [Encryption Guide](encryption-guide.md)
- [Named Blob Providers](NamedBlobProviders.md)
- [Source Generator Guide](../SourceGeneratorGuide.md)
- Diagnostics: [PROJ001](../diagnostics/PROJ/PROJ001.md), [PROJ002](../diagnostics/PROJ/PROJ002.md), [PROJ007](../diagnostics/PROJ/PROJ007.md), [PROJ008](../diagnostics/PROJ/PROJ008.md)
