# Projection Models - Code Examples

Worked examples for projection models in Oproto.FluentDynamoDb. The [Projection Models guide](../core-features/ProjectionModels.md) defines the rules. This page shows them in use: entities, projections and the queries that return them.

A projection is a read-only class that holds some attributes of one entity. A query that returns a projection requests exactly the attributes the projection reads, aliases their names, and maps each item through the projection's mapper.

## Table of Contents

- [Basic Projection Models](#basic-projection-models)
- [Encrypted, Blob and JSON Blob Properties](#encrypted-blob-and-json-blob-properties)
- [GSI Projections](#gsi-projections)
- [Manual Configuration](#manual-configuration)
- [Type Override Patterns](#type-override-patterns)
- [Discriminator Support](#discriminator-support)
- [Real-World Scenarios](#real-world-scenarios)

## Basic Projection Models

### Example 1: List View Over a Product Catalog

A product has many attributes. A list view needs four of them. The projection names those four, and the query requests only those.

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Full entity with all properties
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

    [DynamoDbAttribute("stock_quantity")]
    public int StockQuantity { get; set; }

    [GsiPartitionKey("CategoryIndex")]
    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;

    [DynamoDbAttribute("tags")]
    public List<string> Tags { get; set; } = new();

    [DynamoDbAttribute("specifications")]
    public Dictionary<string, string> Specifications { get; set; } = new();

    [DynamoDbAttribute("created_date")]
    public DateTime CreatedDate { get; set; }
}

// Projection model for list views: only the essential properties
[DynamoDbProjection(typeof(Product))]
public partial class ProductListItem
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int StockQuantity { get; set; }
}

// Lambda (preferred): the result type decides what is requested
var products = await table.CategoryIndex.Query<Product>(x => x.Category == "Electronics")
    .ToListAsync<Product, ProductListItem>();
// Requests id, name, price and stock_quantity. Every name is aliased, so "name" needs no handling.

// Format string
var sameProducts = await table.CategoryIndex.Query<Product>("category = {0}", "Electronics")
    .ToListAsync<Product, ProductListItem>();

// Manual: explicit names and values
var manualProducts = await table.CategoryIndex.Query<Product>()
    .Where("#c = :c")
    .WithAttribute("#c", "category")
    .WithValue(":c", "Electronics")
    .ToListAsync<Product, ProductListItem>();

// Paging: Take limits one page, Response holds the key of the next one
var query = table.CategoryIndex.Query<Product>(x => x.Category == "Electronics").Take(25);
var firstPage = await query.ToListAsync<Product, ProductListItem>();

if (query.Response?.HasMorePages == true)
{
    var nextPage = await table.CategoryIndex.Query<Product>(x => x.Category == "Electronics")
        .Take(25)
        .StartAt(query.Response.LastEvaluatedKey!)
        .ToListAsync<Product, ProductListItem>();
}
```

`CategoryIndex` is created with the default `ALL` projection, so every attribute that `ProductListItem` reads is in the index. An index that projects fewer attributes needs a projection class that reads only those (see [GSI Projection Enforcement](../core-features/ProjectionModels.md#gsi-projection-enforcement)).

### Example 2: Several Projection Levels of One Entity

One entity can have a projection for each screen:

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;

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

    [GsiPartitionKey("CategoryIndex")]
    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;

    [DynamoDbAttribute("tags")]
    public List<string> Tags { get; set; } = new();

    [DynamoDbAttribute("image_url")]
    public string ImageUrl { get; set; } = string.Empty;
}

// Minimal projection for quick lists
[DynamoDbProjection(typeof(Product))]
public partial class ProductMinimal
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

// Standard projection for cards
[DynamoDbProjection(typeof(Product))]
public partial class ProductCard
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string ImageUrl { get; set; } = string.Empty;
}

// Detailed projection for search results
[DynamoDbProjection(typeof(Product))]
public partial class ProductSearchResult
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public string Category { get; set; } = string.Empty;
    public List<string> Tags { get; set; } = new();
}

// Choose the projection that fits each screen
var quickList = await table.CategoryIndex.Query<Product>(x => x.Category == "Electronics")
    .ToListAsync<Product, ProductMinimal>();
// Requests id, name

var cardView = await table.CategoryIndex.Query<Product>(x => x.Category == "Electronics")
    .ToListAsync<Product, ProductCard>();
// Requests id, name, description, price, image_url

var searchResults = await table.CategoryIndex.Query<Product>(x => x.Category == "Electronics")
    .ToListAsync<Product, ProductSearchResult>();
// Requests id, name, description, price, category, tags
```

### Example 3: Nullable Properties and Items With Missing Attributes

A projection property that is a non-nullable value type (a number, a `DateTime`, a `bool`, an enum) requires its attribute. An item that lacks it fails the call. A nullable property takes `null` instead. This matters for data that was written before an attribute existed.

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests.Extensions;

[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("total_amount")]
    public decimal TotalAmount { get; set; }

    [DynamoDbAttribute("discount_amount")]
    public decimal? DiscountAmount { get; set; }

    [DynamoDbAttribute("order_date")]
    public DateTime OrderDate { get; set; }

    [DynamoDbAttribute("shipped_date")]
    public DateTime? ShippedDate { get; set; }

    [DynamoDbAttribute("tracking_number")]
    public string? TrackingNumber { get; set; }

    [DynamoDbAttribute("notes")]
    public List<string> Notes { get; set; } = new();
}

// Strict: the order must have a total and a date
[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public string Id { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public decimal? DiscountAmount { get; set; }   // Absent attribute: null
    public DateTime OrderDate { get; set; }
    public DateTime? ShippedDate { get; set; }     // Absent attribute: null
    public string? TrackingNumber { get; set; }    // Absent attribute: null
    public List<string> Notes { get; set; } = new(); // Absent attribute: stays empty
}

// Tolerant: the same attributes, nullable
[DynamoDbProjection(typeof(Order))]
public partial class OrderHistoryItem
{
    public string Id { get; set; } = string.Empty;
    public decimal? TotalAmount { get; set; }
    public DateTime? OrderDate { get; set; }
}

try
{
    var orders = await table.Orders.Query(x => x.Id == orderId)
        .ToListAsync<Order, OrderSummary>();
}
catch (DynamoDbMappingException ex)
{
    // An item without total_amount: "Required attribute 'total_amount' is missing from DynamoDB item.
    // Property 'TotalAmount' on type OrderSummary is not nullable and requires this attribute."
    Console.WriteLine(ex.Message);
}

// Items that lack the attributes map to null
var history = await table.Orders.Query(x => x.Id == orderId)
    .ToListAsync<Order, OrderHistoryItem>();
```

The entity reads the same item without an error and leaves `TotalAmount` at `0`. A projection fails instead, because a stored `0` and a missing attribute would otherwise look the same.

### Example 4: Custom Attribute Names and Reserved Words

A projection property takes its DynamoDB attribute name from the source property, so a projection needs no `[DynamoDbAttribute]`. The query builder aliases the requested names, so `status` and `type`, which are DynamoDB reserved words, work without handling:

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;

[DynamoDbTable("Transactions")]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("tx_amount")]
    public decimal Amount { get; set; }

    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("type")]
    public string Type { get; set; } = string.Empty;

    [DynamoDbAttribute("created_ts")]
    public DateTime CreatedDate { get; set; }
}

[DynamoDbProjection(typeof(Transaction))]
public partial class TransactionSummary
{
    public string Id { get; set; } = string.Empty;      // Maps to "pk"
    public decimal Amount { get; set; }                  // Maps to "tx_amount"
    public string Status { get; set; } = string.Empty;   // Maps to "status"
    public string Type { get; set; } = string.Empty;     // Maps to "type"
}

// The names the mapper reads: "pk", "tx_amount", "status", "type"
IReadOnlyList<string> names = TransactionSummary.ProjectedAttributeNames;

// The request holds ProjectionExpression "#proj0, #proj1, #proj2, #proj3"
// with #proj0 = pk, #proj1 = tx_amount, #proj2 = status, #proj3 = type
var active = await table.StatusIndex.Query<TransactionSummary>(x => x.Status == "ACTIVE")
    .ToListAsync();
```

### Example 5: DateTime Kind and Format

A projection reads a `DateTime` with the kind and the format of the source property:

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;

[DynamoDbTable("Appointments")]
public partial class Appointment
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("starts_at", DateTimeKind = DateTimeKind.Utc, Format = "o")]
    public DateTime StartsAt { get; set; }

    [DynamoDbAttribute("booked_on", Format = "yyyy-MM-dd")]
    public DateTime BookedOn { get; set; }

    [DynamoDbAttribute("note")]
    public string Note { get; set; } = string.Empty;
}

[DynamoDbProjection(typeof(Appointment))]
public partial class AppointmentTime
{
    public string Id { get; set; } = string.Empty;
    public DateTime StartsAt { get; set; }   // DateTimeKind.Utc, like the entity
    public DateTime BookedOn { get; set; }   // DateTimeKind.Unspecified, like the entity
}

var appointmentId = "a-100";

var times = await table.Appointments.Query(x => x.Id == appointmentId)
    .ToListAsync<Appointment, AppointmentTime>();

var appointment = (await table.Appointments.Query(x => x.Id == appointmentId).ToListAsync()).Single();
// times[0].StartsAt equals appointment.StartsAt, and so does times[0].BookedOn
```

On a machine whose time zone is not UTC, a `DateTime` with `DateTimeKind.Utc` and `Format = "o"` is read back shifted by the UTC offset, by the entity and by the projection alike ([#299](https://github.com/oproto/fluent-dynamodb/issues/299)).

## Encrypted, Blob and JSON Blob Properties

A projection reads encrypted, blob and JSON blob properties the way its source entity does. The settings stay on the source property, and the options of the table supply the encryptor, the blob provider and the JSON serializer. See [Encrypted, Blob and JSON Blob Properties](../core-features/ProjectionModels.md#encrypted-blob-and-json-blob-properties) for the rules and the failure modes.

### Example 6: Staff Directory and Profile

The directory lists names and departments. The profile adds a social security number (encrypted) and a resume (a blob that loads on demand). Two projections keep the directory free of decrypts and blob reads.

```csharp fixture=projection-models
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Requests.Extensions;

[DynamoDbTable("Staff")]
public partial class StaffMember
{
    [PartitionKey]
    [DynamoDbAttribute("tenant_id")]
    public string TenantId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("staff_id")]
    public string StaffId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("department")]
    public string Department { get; set; } = string.Empty;

    [Encrypted]
    [Sensitive]
    [DynamoDbAttribute("ssn")]
    public string? SocialSecurityNumber { get; set; }

    [BlobStorage(LazyLoad = true)]
    [DynamoDbAttribute("resume")]
    public BlobData<byte[]>? Resume { get; set; }
}

// Directory: no encrypted and no blob property
[DynamoDbProjection(typeof(StaffMember))]
public partial class StaffListItem
{
    public string TenantId { get; set; } = string.Empty;
    public string StaffId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
}

// Profile: the encrypted property and the blob
[DynamoDbProjection(typeof(StaffMember))]
public partial class StaffProfile
{
    public string TenantId { get; set; } = string.Empty;
    public string StaffId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? SocialSecurityNumber { get; set; }   // Decrypted by the mapper
    public BlobData<byte[]>? Resume { get; set; }       // Not loaded yet: the source property is lazy
}

var tenantId = "acme";
var staffId = "s2";

var options = new FluentDynamoDbOptions()
    .WithEncryption(fieldEncryptor)
    .WithBlobStorage(blobProvider);
var staff = new StaffTable(client, "Staff", options);

// Directory: the encryptor and the blob provider are never called
var directory = await staff.StaffMembers.Query(x => x.TenantId == tenantId)
    .ToListAsync<StaffMember, StaffListItem>();

// Profile: a context-bound encryptor needs the ambient context id, set before the query
DynamoDbOperationContext.EncryptionContextId = tenantId;

var profile = (await staff.StaffMembers.Query(x => x.TenantId == tenantId && x.StaffId == staffId)
    .ToListAsync<StaffMember, StaffProfile>()).Single();
// profile.SocialSecurityNumber is plaintext, profile.Resume.IsLoaded is false

await profile.Resume!.LoadAsync();
var resumeBytes = profile.Resume.Value;
```

The profile query makes one `DecryptAsync` call, for the field `SocialSecurityNumber`, and the blob provider is not called until `LoadAsync`. The directory query makes neither. Decrypts and blob loads run one after the other, per row and per field, so keep encrypted and blob properties out of projections that return many rows.

The entity query terminals keep the ambient context id for their decrypt in the same way, so one `DynamoDbOperationContext.EncryptionContextId` serves entity reads and projection reads.

### Example 7: A JSON Blob in a Projection

A `[JsonBlob]` property is serialized to a blob. The projection reads it back with the serializer of the table options:

```csharp fixture=projection-models
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.SystemTextJson;

public class ContractTerms
{
    public int DurationMonths { get; set; }
    public decimal MonthlyFee { get; set; }
    public List<string> Clauses { get; set; } = new();
}

[DynamoDbTable("Contracts")]
public partial class Contract
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("title")]
    public string Title { get; set; } = string.Empty;

    [DynamoDbAttribute("customer_id")]
    public string CustomerId { get; set; } = string.Empty;

    [BlobStorage]
    [JsonBlob]
    [DynamoDbAttribute("terms")]
    public BlobData<ContractTerms>? Terms { get; set; }
}

[DynamoDbProjection(typeof(Contract))]
public partial class ContractView
{
    public string Id { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public BlobData<ContractTerms>? Terms { get; set; }
}

var contractId = "c-100";

var options = new FluentDynamoDbOptions()
    .WithBlobStorage(blobProvider)
    .WithSystemTextJson();
var contractsTable = new ContractsTable(client, "Contracts", options);

var contracts = await contractsTable.Contracts.Query(x => x.Id == contractId)
    .ToListAsync<Contract, ContractView>();

// The source property is not lazy, so the terms are loaded when the query returns
ContractTerms terms = contracts[0].Terms!.Value;
```

## GSI Projections

A `[UseProjection]` index returns its projection by default. The result type of a query decides what is requested, and an index never adds an attribute list of its own.

### Example 8: Indexes With Their Own Default Projection

Two indexes of one entity, each with the projection that its screen needs. The sort key of both indexes is the order date:

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;

[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [GsiPartitionKey("StatusIndex")]
    [UseProjection(typeof(OrderStatusView))]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [GsiPartitionKey("CustomerIndex")]
    [UseProjection(typeof(OrderCustomerView))]
    [DynamoDbAttribute("customer_id")]
    public string CustomerId { get; set; } = string.Empty;

    [GsiSortKey("StatusIndex")]
    [GsiSortKey("CustomerIndex")]
    [DynamoDbAttribute("order_date")]
    public DateTime OrderDate { get; set; }

    [DynamoDbAttribute("total_amount")]
    public decimal TotalAmount { get; set; }

    [DynamoDbAttribute("notes")]
    public List<string> Notes { get; set; } = new();
}

[DynamoDbProjection(typeof(Order))]
public partial class OrderStatusView
{
    public string Id { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime OrderDate { get; set; }
}

[DynamoDbProjection(typeof(Order))]
public partial class OrderCustomerView
{
    public string Id { get; set; } = string.Empty;
    public string CustomerId { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public DateTime OrderDate { get; set; }
}

// Each index returns its own projection
var pending = await table.StatusIndex.Query(x => x.Status == "PENDING").ToListAsync();
// List<OrderStatusView>: requests id, status, order_date

// A lambda on the sort key works on the projection type, too: the newest orders after a date
var since = new DateTime(2025, 1, 1);
var recent = await table.CustomerIndex.Query(x => x.CustomerId == customerId && x.OrderDate > since)
    .ScanIndexForward(false)
    .Take(20)
    .ToListAsync();
// List<OrderCustomerView>: requests id, customer_id, total_amount, order_date

// The entity type returns whole items and requests nothing
var whole = await table.CustomerIndex.Query<Order>(x => x.CustomerId == customerId).ToListAsync();
// List<Order>
```

### Example 9: Keys-Only Index

A keys-only index returns the key attributes only. `ProjectionType.KeysOnly` generates a record for it. A query on the record finds the keys, and `GetAsync` loads the items that matter:

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;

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

    [DynamoDbAttribute("tracking_number")]
    public string TrackingNumber { get; set; } = string.Empty;
}

// "state" is a reserved word: the request aliases it
var keys = await table.StateIndex
    .Query<ShipmentsTable.StateIndexKeysProjection>(x => x.State == "shipped")
    .ToListAsync();
// Requests state and id, returns the record

foreach (var key in keys)
{
    var shipment = await table.Shipments.GetAsync(key.Id);
}
```

See [Keys-Only Records](../core-features/ProjectionModels.md#keys-only-records) for the key types and the key text of the table keys.

## Manual Configuration

### Example 10: Hand-Declared Index

An index that the entity does not declare can be added to a partial class of the generated table class. The entity has no key metadata for such an index, so the key condition is a format string. `DynamoDbIndex` returns the entity or projection you ask for. `DynamoDbIndex<TDefault>` also fixes the default result type of its non-generic `Query()` methods:

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Storage;

// Entity without a GSI declaration: the table has a global secondary index "CategoryIndex" on category
[DynamoDbTable("Products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }

    [DynamoDbAttribute("stock_quantity")]
    public int StockQuantity { get; set; }

    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;
}

[DynamoDbProjection(typeof(Product))]
public partial class ProductListItem
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public int StockQuantity { get; set; }
}

[DynamoDbProjection(typeof(Product))]
public partial class ProductMinimal
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

// Extend the generated table class with a partial class
public partial class ProductsTable
{
    // Result type chosen per query
    public DynamoDbIndex CategoryIndex => new DynamoDbIndex(this, "CategoryIndex");

    // ProductListItem is the default result type
    public DynamoDbIndex<ProductListItem> CategoryListIndex =>
        new DynamoDbIndex<ProductListItem>(this, "CategoryIndex");
}

// A manual projection is sent as written. "#n" is the alias of the reserved word "name"
var products = await table.CategoryIndex.Query<Product>("category = {0}", "Electronics")
    .WithProjection("id, #n, price, stock_quantity")
    .WithAttribute("#n", "name")
    .ToListAsync();
// List<Product> with id, name, price and stock_quantity set

// The default result type
var items = await table.CategoryListIndex.Query("category = {0}", "Electronics").ToListAsync();
// List<ProductListItem>: requests id, name, price, stock_quantity

// Another projection
var minimal = await table.CategoryListIndex.Query<ProductMinimal>("category = {0}", "Electronics").ToListAsync();
// List<ProductMinimal>: requests id, name

// The entity: nothing is requested, whole items come back
var full = await table.CategoryListIndex.Query<Product>("category = {0}", "Electronics").ToListAsync();
// List<Product>
```

### Example 11: A Different Projection Level for Each Query

`WithProjection` sets the attributes of one query. The entity is the result type, and a property that was not requested keeps its initial value:

```csharp fixture=projection-models
// List view: id and status. The reserved word "status" is aliased with "#s"
var listItems = await table.StatusIndex.Query<Transaction>(x => x.Status == "ACTIVE")
    .WithProjection("id, #s")
    .WithAttribute("#s", "status")
    .Take(100)
    .ToListAsync();
// Amount is 0 on these items: it was not requested

// Standard view
var standardItems = await table.StatusIndex.Query<Transaction>(x => x.Status == "ACTIVE")
    .WithProjection("id, amount, #s, created_date")
    .WithAttribute("#s", "status")
    .Take(10)
    .ToListAsync();

// Full items: nothing is requested
var fullItems = await table.StatusIndex.Query<Transaction>(x => x.Status == "ACTIVE")
    .ToListAsync();
```

With a projection class as the result type, a manual projection must still include every attribute the class requires. A non-nullable value-type property whose attribute is missing fails the call.

## Type Override Patterns

### Example 12: Choosing the Result Type at Runtime

The same query can return the entity or a projection. Each terminal requests the attributes of its own result type:

```csharp fixture=projection-models
var includeDetails = false;

var query = productsTable.CategoryIndex.Query<Product>(x => x.Category == "Electronics");

IReadOnlyList<object> found;
if (includeDetails)
{
    found = await query.ToListAsync();                              // Product: all attributes
}
else
{
    found = await query.ToListAsync<Product, ProductListItem>();    // ProductListItem: four attributes
}
```

### Example 13: Conditional Manual Projection

Add attributes to one query when the caller needs them:

```csharp fixture=projection-models
var status = "ACTIVE";
var includeMetadata = true;

var query = table.StatusIndex.Query<Transaction>(x => x.Status == status);

if (includeMetadata)
{
    // Only these attributes come back; "#s" is the alias of "status"
    query = query.WithProjection("id, amount, #s, created_date, metadata")
        .WithAttribute("#s", "status");
}

var transactions = await query.ToListAsync();
// Without the manual projection the items carry every attribute
```

## Discriminator Support

A table that holds several entity types separates them with a discriminator. A projection of an entity with an exact-value discriminator requests the discriminator attribute as well, and `ToDiscriminatedListAsync` keeps the items of its own entity type. See [Discriminator Support](../core-features/ProjectionModels.md#discriminator-support) for the rules.

### Example 14: Orders and Invoices in One Partition

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;

public partial class BillingTable;

[DynamoDbTable(typeof(BillingTable), IsDefault = true, DiscriminatorProperty = "type", DiscriminatorValue = "ORDER")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("type")]
    public string Kind { get; set; } = "ORDER";

    [DynamoDbAttribute("total_amount")]
    public decimal TotalAmount { get; set; }

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("items")]
    public List<string> Items { get; set; } = new();
}

[DynamoDbTable(typeof(BillingTable), DiscriminatorProperty = "type", DiscriminatorValue = "INVOICE")]
public partial class Invoice
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("type")]
    public string Kind { get; set; } = "INVOICE";

    [DynamoDbAttribute("total_amount")]
    public decimal TotalAmount { get; set; }

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("due_date")]
    public DateTime DueDate { get; set; }
}

[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public string Pk { get; set; } = string.Empty;
    public string Sk { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public string Status { get; set; } = string.Empty;
}

[DynamoDbProjection(typeof(Invoice))]
public partial class InvoiceSummary
{
    public string Pk { get; set; } = string.Empty;
    public string Sk { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public DateTime DueDate { get; set; }
}

// OrderSummary.ProjectedAttributeNames:   "pk", "sk", "total_amount", "status", "type"
// InvoiceSummary.ProjectedAttributeNames: "pk", "sk", "total_amount", "due_date", "type"

// One partition holds both entity types: each terminal maps and keeps only its own
var orders = await table.Orders.Query(x => x.Pk == customerId)
    .ToDiscriminatedListAsync<Order, OrderSummary>();

var invoices = await table.Invoices.Query(x => x.Pk == customerId)
    .ToDiscriminatedListAsync<Invoice, InvoiceSummary>();
```

`ToListAsync<Order, OrderSummary>()` is strict. It fails with a `DynamoDbMappingException` at the first item that is not an order, here an invoice. Use `ToDiscriminatedListAsync` when a partition mixes entity types.

### Example 15: A Shared GSI Across Entity Types

Two entities of one table share the index `CategoryIndex`. A query on the index returns items of both. The discriminated terminal keeps the items of one type:

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;

public partial class CatalogTable;

[DynamoDbTable(typeof(CatalogTable), IsDefault = true, DiscriminatorProperty = "type", DiscriminatorValue = "PRODUCT")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("type")]
    public string Kind { get; set; } = "PRODUCT";

    [GsiPartitionKey("category-index", Name = "CategoryIndex")]
    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }

    [DynamoDbAttribute("stock_quantity")]
    public int StockQuantity { get; set; }
}

[DynamoDbTable(typeof(CatalogTable), DiscriminatorProperty = "type", DiscriminatorValue = "SERVICE")]
public partial class Service
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("type")]
    public string Kind { get; set; } = "SERVICE";

    [GsiPartitionKey("category-index")]
    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("hourly_rate")]
    public decimal HourlyRate { get; set; }

    [DynamoDbAttribute("available_hours")]
    public int AvailableHours { get; set; }
}

[DynamoDbProjection(typeof(Product))]
public partial class ProductSummary
{
    public string Id { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
}

[DynamoDbProjection(typeof(Service))]
public partial class ServiceSummary
{
    public string Id { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal HourlyRate { get; set; }
}

// The index of a multi-entity table is on the generated table class
var products = await table.CategoryIndex.Query<Product>(x => x.Category == "Consulting")
    .ToDiscriminatedListAsync<Product, ProductSummary>();
// Requests id, category, name, price and the discriminator "type". Returns the products only.

var services = await table.CategoryIndex.Query<Service>(x => x.Category == "Consulting")
    .ToDiscriminatedListAsync<Service, ServiceSummary>();
// Returns the services only
```

## Real-World Scenarios

### Example 16: E-Commerce Product Catalog

One product entity, three projections: grid, card and search result. The detail page loads the whole entity.

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Full product entity
[DynamoDbTable("Products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [GsiPartitionKey("CategoryIndex")]
    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;

    [GsiPartitionKey("BrandIndex")]
    [DynamoDbAttribute("brand")]
    public string Brand { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("description")]
    public string Description { get; set; } = string.Empty;

    [DynamoDbAttribute("long_description")]
    public string LongDescription { get; set; } = string.Empty;

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }

    [DynamoDbAttribute("sale_price")]
    public decimal? SalePrice { get; set; }

    [DynamoDbAttribute("stock_quantity")]
    public int StockQuantity { get; set; }

    [DynamoDbAttribute("images")]
    public List<string> Images { get; set; } = new();

    [DynamoDbAttribute("tags")]
    public List<string> Tags { get; set; } = new();

    [DynamoDbAttribute("specifications")]
    public Dictionary<string, string> Specifications { get; set; } = new();

    [DynamoDbAttribute("updated_date")]
    public DateTime UpdatedDate { get; set; }
}

// Projection for the product grid
[DynamoDbProjection(typeof(Product))]
public partial class ProductGridItem
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public decimal? SalePrice { get; set; }
    public List<string> Images { get; set; } = new();
}

// Projection for product cards
[DynamoDbProjection(typeof(Product))]
public partial class ProductCard
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public decimal? SalePrice { get; set; }
    public int StockQuantity { get; set; }
    public string Brand { get; set; } = string.Empty;
    public List<string> Images { get; set; } = new();
}

// Projection for search results
[DynamoDbProjection(typeof(Product))]
public partial class ProductSearchResult
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public decimal? SalePrice { get; set; }
    public string Category { get; set; } = string.Empty;
    public string Brand { get; set; } = string.Empty;
    public List<string> Tags { get; set; } = new();
}

var category = "Audio";
var brand = "Acme";
var searchTerm = "phone";
var productId = "p-100";

// Category page: the product grid
var grid = await table.CategoryIndex.Query<Product>(x => x.Category == category)
    .ToListAsync<Product, ProductGridItem>();

// Brand page: product cards
var cards = await table.BrandIndex.Query<Product>(x => x.Brand == brand)
    .ToListAsync<Product, ProductCard>();

// Search within a category: a filter on the entity, the projection as the result
var results = await table.CategoryIndex.Query<Product>(x => x.Category == category)
    .WithFilter(x => x.Name.Contains(searchTerm))
    .ToListAsync<Product, ProductSearchResult>();

// Detail page: the whole entity
var details = await table.Products.GetAsync(productId);
```

### Example 17: Order Management

Customers see their order history, the warehouse sees the orders that wait to be packed, and a shipped order is updated through the entity. A projection can include a nested map, here the shipping address.

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;

[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("street")]
    public string Street { get; set; } = string.Empty;

    [DynamoDbAttribute("city")]
    public string City { get; set; } = string.Empty;

    [DynamoDbAttribute("postal_code")]
    public string PostalCode { get; set; } = string.Empty;
}

[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [GsiPartitionKey("CustomerIndex")]
    [UseProjection(typeof(OrderCustomerView))]
    [DynamoDbAttribute("customer_id")]
    public string CustomerId { get; set; } = string.Empty;

    [GsiPartitionKey("StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [GsiSortKey("CustomerIndex")]
    [GsiSortKey("StatusIndex")]
    [DynamoDbAttribute("order_date")]
    public DateTime OrderDate { get; set; }

    [DynamoDbAttribute("total_amount")]
    public decimal TotalAmount { get; set; }

    [DynamoDbAttribute("shipped_date")]
    public DateTime? ShippedDate { get; set; }

    [DynamoDbAttribute("tracking_number")]
    public string? TrackingNumber { get; set; }

    [DynamoDbMap]
    [DynamoDbAttribute("shipping_address")]
    public Address ShippingAddress { get; set; } = new();

    [DynamoDbAttribute("notes")]
    public List<string> Notes { get; set; } = new();
}

// Customer order history
[DynamoDbProjection(typeof(Order))]
public partial class OrderCustomerView
{
    public string Id { get; set; } = string.Empty;
    public string CustomerId { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public decimal TotalAmount { get; set; }
    public DateTime OrderDate { get; set; }
    public DateTime? ShippedDate { get; set; }
}

// Warehouse view of the orders by status
[DynamoDbProjection(typeof(Order))]
public partial class OrderStatusView
{
    public string Id { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime OrderDate { get; set; }
    public Address ShippingAddress { get; set; } = new();   // The whole map is requested
}

var trackingNumber = "TRK-100";

// The last three orders of a customer: CustomerIndex returns OrderCustomerView by default
var history = await table.CustomerIndex.Query(x => x.CustomerId == customerId)
    .ScanIndexForward(false)
    .Take(3)
    .ToListAsync();

// Orders to pack: StatusIndex has no default projection, so the result type is chosen here
var toPack = await table.StatusIndex.Query<OrderStatusView>(x => x.Status == "PAID")
    .ToListAsync();

// Order details: the whole entity
var details = await table.Orders.GetAsync(orderId);

// Projections are read-only: a change goes through the entity
await table.Orders.Update(orderId)
    .Set(x => new OrderUpdateModel { Status = "SHIPPED", ShippedDate = DateTime.UtcNow, TrackingNumber = trackingNumber })
    .Where(x => x.Status == "PAID")
    .UpdateAsync();
```

### Example 18: Analytics Dashboard

An aggregation reads a few attributes of many items. The entity attributes `date`, `type` and `status` are DynamoDB reserved words, and none needs handling. The index partition key is the day, so a date range is one query per day.

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;

[DynamoDbTable("Transactions")]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("id")]
    public string Id { get; set; } = string.Empty;

    [GsiPartitionKey("DateIndex")]
    [DynamoDbAttribute("date")]
    public string Date { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }

    [DynamoDbAttribute("type")]
    public string Type { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;

    [DynamoDbAttribute("description")]
    public string Description { get; set; } = string.Empty;

    [DynamoDbAttribute("metadata")]
    public Dictionary<string, string> Metadata { get; set; } = new();
}

// Minimal projection for aggregation
[DynamoDbProjection(typeof(Transaction))]
public partial class TransactionAnalytics
{
    public string Id { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
}

var startDate = new DateTime(2025, 3, 1);
var endDate = new DateTime(2025, 3, 31);

var totalRevenue = 0m;
var revenueByCategory = new Dictionary<string, decimal>();

for (var day = startDate; day <= endDate; day = day.AddDays(1))
{
    var dayKey = day.ToString("yyyy-MM-dd");
    var transactions = await table.DateIndex.Query<Transaction>(x => x.Date == dayKey)
        .ToListAsync<Transaction, TransactionAnalytics>();
    // Each request names id, amount, type and category

    var sales = transactions.Where(t => t.Type == "SALE").ToList();
    totalRevenue += sales.Sum(t => t.Amount);

    foreach (var group in sales.GroupBy(t => t.Category))
    {
        revenueByCategory[group.Key] = revenueByCategory.GetValueOrDefault(group.Key) + group.Sum(t => t.Amount);
    }
}
```

## See Also

- [Projection Models Guide](../core-features/ProjectionModels.md)
- [Global Secondary Indexes](../advanced-topics/GlobalSecondaryIndexes.md)
- [Discriminators](../advanced-topics/Discriminators.md)
- [Encryption Guide](../core-features/encryption-guide.md)
- [Named Blob Providers](../core-features/NamedBlobProviders.md)
