<p align="center">
  <img src="docs/assets/FluentDynamoDBLogo.svg" alt="Oproto.FluentDynamoDb Logo" width="300">
</p>

# Oproto.FluentDynamoDb

[![Build](https://github.com/oproto/fluent-dynamodb/actions/workflows/build.yml/badge.svg)](https://github.com/oproto/fluent-dynamodb/actions/workflows/build.yml)
[![Tests](https://github.com/oproto/fluent-dynamodb/actions/workflows/test.yml/badge.svg)](https://github.com/oproto/fluent-dynamodb/actions/workflows/test.yml)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)
[![Sponsor](https://img.shields.io/badge/Sponsor-❤-ea4aaa)](https://github.com/sponsors/dguisinger)

[![NuGet](https://img.shields.io/nuget/v/Oproto.FluentDynamoDb.svg?label=FluentDynamoDb)](https://www.nuget.org/packages/Oproto.FluentDynamoDb/)
[![NuGet](https://img.shields.io/nuget/v/Oproto.FluentDynamoDb.Streams.svg?label=Streams)](https://www.nuget.org/packages/Oproto.FluentDynamoDb.Streams/)
[![NuGet](https://img.shields.io/nuget/v/Oproto.FluentDynamoDb.Geospatial.svg?label=Geospatial)](https://www.nuget.org/packages/Oproto.FluentDynamoDb.Geospatial/)
[![NuGet](https://img.shields.io/nuget/v/Oproto.FluentDynamoDb.FluentResults.svg?label=FluentResults)](https://www.nuget.org/packages/Oproto.FluentDynamoDb.FluentResults/)
[![NuGet](https://img.shields.io/nuget/v/Oproto.FluentDynamoDb.Encryption.Kms.svg?label=Encryption.Kms)](https://www.nuget.org/packages/Oproto.FluentDynamoDb.Encryption.Kms/)
[![NuGet](https://img.shields.io/nuget/v/Oproto.FluentDynamoDb.BlobStorage.S3.svg?label=BlobStorage.S3)](https://www.nuget.org/packages/Oproto.FluentDynamoDb.BlobStorage.S3/)
[![NuGet](https://img.shields.io/nuget/v/Oproto.FluentDynamoDb.Logging.Extensions.svg?label=Logging.Extensions)](https://www.nuget.org/packages/Oproto.FluentDynamoDb.Logging.Extensions/)
[![NuGet](https://img.shields.io/nuget/v/Oproto.FluentDynamoDb.SystemTextJson.svg?label=SystemTextJson)](https://www.nuget.org/packages/Oproto.FluentDynamoDb.SystemTextJson/)
[![NuGet](https://img.shields.io/nuget/v/Oproto.FluentDynamoDb.NewtonsoftJson.svg?label=NewtonsoftJson)](https://www.nuget.org/packages/Oproto.FluentDynamoDb.NewtonsoftJson/)

A modern, fluent-style API wrapper for Amazon DynamoDB that combines automatic code generation with type-safe operations. The packages target .NET 8 and .NET 10, and applications on .NET 8 or later use them. This library eliminates boilerplate through source generation while providing an intuitive, expression-based syntax for all DynamoDB operations. Whether you're building serverless applications, microservices, or enterprise systems, Oproto.FluentDynamoDb delivers a developer-friendly experience without sacrificing performance or flexibility.

The generated mappers use no reflection, and an AOT test application built on the library publishes as Native AOT and passes (the exceptions are listed under Key Features), which suits AWS Lambda functions. With built-in support for complex patterns like composite entities, transactions, and stream processing, you can focus on your business logic while the library handles the DynamoDB complexity.

Perfect for teams seeking to reduce development time and maintenance overhead, Oproto.FluentDynamoDb provides compile-time safety through source generation, runtime efficiency through optimized request building, and developer productivity through lambda expressions that eliminate manual parameter management.

## Feature Maturity (1.2.0)

FluentDynamoDB is a large library. Here's where each subsystem stands.

**Production-ready**
- Entity modeling and source generation: attributes on a `partial` class generate the mapper, key builders and update model at build time ([Entity Definition](docs/core-features/EntityDefinition.md))
- Single-table design: several entity types share one table, and the generator derives each type's discriminator from its key prefixes and computed key formats
- Composite entities: `[RelatedEntity]` collections load a parent item and its child items with one query ([Composite Entities](docs/advanced-topics/CompositeEntities.md))
- Lambda expressions: queries, filters, conditions and updates are written as C# lambdas ([LINQ Expressions](docs/core-features/LinqExpressions.md))
- Format string and manual expressions: the same operations written as DynamoDB expression text, with `{0}` placeholders or explicit names and values ([Expression Formatting](docs/core-features/ExpressionFormatting.md))
- Key prefixes: the `Prefix` of a key attribute is added to key values on Put, Get, Update and Delete (`KeyInputMode.Auto`, [Key Input Mode](docs/core-features/KeyInputMode.md))
- Computed keys: a key built from several properties gets typed `Get` and `Delete` overloads ([Computed Key Overloads](docs/core-features/ComputedKeyOverloads.md))
- Enum properties: an enum is stored as its member name, or as number text with `Format = "D"` ([Enum Properties](docs/core-features/EntityDefinition.md#enum-properties))
- Batch operations and transactions: several Get, Put, Update or Delete operations run in one request ([Batch Operations](docs/core-features/BatchOperations.md), [Transactions](docs/core-features/Transactions.md))
- Query and scan: pagination, projection expressions and consistent reads ([Querying Data](docs/core-features/QueryingData.md))
- Dynamic fields: `[EnableDynamicFields]` captures attributes that the entity does not declare, with typed map accessors and prefix-based operations ([Dynamic Fields](docs/core-features/DynamicFields.md))
- Secondary indexes: `[GsiPartitionKey]`, `[GsiSortKey]` and `[LsiSortKey]` declare GSIs and LSIs, and generated index classes query them with automatic index projections ([Global Secondary Indexes](docs/advanced-topics/GlobalSecondaryIndexes.md))
- Projection models: a `[DynamoDbProjection]` class reads only the attributes it lists, and decrypts or loads `[Encrypted]`, `[BlobStorage]` and `[JsonBlob]` source properties ([Projection Models](docs/core-features/ProjectionModels.md))
- Stream processing: handlers for the INSERT, UPDATE and DELETE records of a DynamoDB Stream in Lambda, and `[GenerateStreamConversion]` mappers from a stream image to an entity ([Stream Conversion](docs/advanced-topics/StreamConversion.md))
- Logging: `IDynamoDbLogger` with an adapter for Microsoft.Extensions.Logging ([Logging Configuration](docs/core-features/LoggingConfiguration.md))
- FluentResults: `Result<T>` return values as an alternative to exceptions ([FluentResults](docs/core-features/FluentResults.md))
- Conditional filters: a local `bool` in a `WithFilter` lambda includes or drops a clause when the lambda is translated ([LINQ Expressions](docs/core-features/LinqExpressions.md))
- Schema versioning: `[assembly: FluentDynamoDbSchemaVersion]` fixes the shape of the generated code to a declared version, independent of the package version ([Schema Versioning](docs/advanced-topics/SchemaVersioning.md))

**Stable, multi-tenant ready**
- Field encryption: `[Encrypted]` properties are encrypted with AWS KMS, and `[Encrypted(KeyAlias = "...")]` picks the key per property ([Field-Level Security](docs/advanced-topics/FieldLevelSecurity.md))
- Blob storage: `[BlobStorage]` properties are stored in S3, through the provider registered for the property by name ([Named Blob Providers](docs/core-features/NamedBlobProviders.md))

**Experimental / evolving**
- Geospatial indexing: location queries on GeoHash, S2 and H3 cells ([Geospatial](docs/advanced-topics/Geospatial.md))

**Added in 1.2.0**
- Blind index: `[BlindIndex]` finds an `[Encrypted]` `string` property by equality (`x.Ssn == value`), with local or AWS KMS hashing and key rotation. The generated mapper writes the index; raw items, prebuilt requests and PartiQL do not ([Searchable Encryption](docs/core-features/searchable-encryption.md))
- `DateTimeEnforcement`: an opt-in check of the `DateTimeKind` of a `DateTime` at build time and run time, with the modes `Lenient` (the default, no checks), `Declared` and `Strict` ([DateTime Kind Guide](docs/core-features/datetime-kind-guide.md))
- Named placeholders in `[Computed]` keys: a key is written as one format, such as `[Computed("INVOICE#{InvoiceId}#LINE#{LineNumber}")]` ([Attribute Reference](docs/reference/AttributeReference.md))
- Bare `[RelatedEntity]`: the child type and the sort key pattern come from the property type and the child entity's keys ([Composite Entities](docs/advanced-topics/CompositeEntities.md))
- Operation context: after the `await` of a terminal or convenience method, `DynamoDbOperationContext.Current` holds the data of that call ([Basic Operations](docs/core-features/BasicOperations.md))
- `UsingConsistentRead(false)`: turns off a consistent-read default for one Get, Query or Scan ([Configuration](docs/core-features/Configuration.md))
- `Between` on nullable properties: `x.SeenAt.Between(from, to)` works for `DateTime?`, `int?` and `decimal?` ([LINQ Expressions](docs/core-features/LinqExpressions.md))
- Async readers: `GetItemAsync<T>` and similar read entities with `[Encrypted]` or `[BlobStorage]` properties from batch, transaction and PartiQL results ([Batch Operations](docs/core-features/BatchOperations.md))
- `net10.0` builds: all nine packages target `net8.0` and `net10.0` ([Installation](docs/getting-started/Installation.md))

The limits of these features are listed under [Known limitations](CHANGELOG.md#known-limitations) in the release notes.

## Upgrading from 1.1.x

1.2.0 fixes places where the library wrote or read the wrong data, and it changes some stored data, key text and public API. Before you upgrade, read these parts of the [1.2.0 release notes](CHANGELOG.md#120---2026-12-19):

- [Security](CHANGELOG.md#security): in 1.1.1, `Update(...).Set(...)` stored an `[Encrypted]` number or `bool` as plain text. The upgrade does not repair items that were already updated.
- [Before you upgrade](CHANGELOG.md#before-you-upgrade): build errors, removed and changed API, stored data and run-time behavior, grouped by what breaks.
- [Data Migration](docs/reference/DataMigration.md): which stored data needs a one-time rewrite, how to detect it and how to migrate it.
- [Changelog 1.2 Detail](docs/reference/Changelog-1.2-Detail.md): the per-pull-request log that the release notes were written from.

Do not run 1.1.1 and 1.2.0 writers side by side on the same data for the families named in *Before you upgrade*: migrate first, then upgrade every writer.

## Quick Start

### Installation

```bash
dotnet add package Oproto.FluentDynamoDb
```

> **Note:** The source generator and attributes are bundled in the main package. No additional packages are required for basic usage.

The packages target `net8.0` and `net10.0`. To build this repository from source, install the .NET 10 SDK and the .NET 8 runtime (see [CONTRIBUTING.md](CONTRIBUTING.md)).

| Package | Adds |
|---------|------|
| `Oproto.FluentDynamoDb` | Fluent API, source generator and attributes |
| `Oproto.FluentDynamoDb.Streams` | DynamoDB Streams processing for Lambda |
| `Oproto.FluentDynamoDb.FluentResults` | `Result<T>` alternatives to exceptions |
| `Oproto.FluentDynamoDb.Geospatial` | Location-based queries (GeoHash, S2, H3) |
| `Oproto.FluentDynamoDb.Encryption.Kms` | AWS KMS field encryption and `KmsBlindIndexHasher` |
| `Oproto.FluentDynamoDb.BlobStorage.S3` | S3 blob storage provider |
| `Oproto.FluentDynamoDb.Logging.Extensions` | `Microsoft.Extensions.Logging` adapter |
| `Oproto.FluentDynamoDb.SystemTextJson` | AOT-compatible JSON serialization of complex objects |
| `Oproto.FluentDynamoDb.NewtonsoftJson` | Newtonsoft.Json serialization of complex objects (uses reflection, limited AOT support) |

### Define Your First Entity

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("username")]
    public string Username { get; set; } = string.Empty;
    
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "active";
    
    [DynamoDbAttribute("created")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
```

The source generator automatically creates:
- **Field constants** (`User.Fields.UserId`, `User.Fields.Username`, etc.)
- **Key builders** (`User.Keys.Pk(userId)` → `"USER#userId"`)
- **Mapper methods** for converting between your model and DynamoDB items
- **Update model class** (`UserUpdateModel`) for type-safe updates

`Keys` and `Fields` are nested classes of the entity. The update model and the table class (`UsersTable`) are generated in the same namespace.

### Basic Operations

```csharp fixture=readme-quick-start
using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Requests.Extensions;

var client = new AmazonDynamoDBClient();
var table = new UsersTable(client, "users");

// Create a user — key prefix is applied automatically
var user = new User 
{ 
    UserId = "user123",  // Stored as "USER#user123" in DynamoDB
    Username = "john_doe",
    Email = "john@example.com"
};
await table.Users.PutAsync(user);

// Create only (fail if exists)
await table.Users.Put(user).IfNotExists().PutAsync();

// Get a user — prefix auto-detected
var retrieved = await table.Users.GetAsync("user123");

// Get with projection. Write a DynamoDB reserved word such as "status" as an alias:
// .WithProjection("username, #status").WithAttribute("#status", "status")
var projected = await table.Users.Get("user123")
    .WithProjection("username, email")
    .GetItemAsync();

// Query with lambda expressions (preferred). A query condition is sent as written, so build the key with Keys.Pk()
var activeUsers = await table.Users.Query(x => x.UserId == User.Keys.Pk("user123"))
    .WithFilter(x => x.Status == "active")
    .ToListAsync();

// Update with type-safe lambda
await table.Users.Update("user123")
    .Set(x => new UserUpdateModel 
    { 
        Status = "inactive",
        Username = "john_updated"
    })
    .UpdateAsync();

// Conditional update
await table.Users.Update("user123")
    .IfExists()
    .Set(x => new UserUpdateModel { Status = "active" })
    .Where(x => x.Status == "pending")
    .UpdateAsync();

// Delete
await table.Users.DeleteAsync("user123");

// Delete only if exists
await table.Users.Delete("user123").IfExists().DeleteAsync();
```

**Next Steps:** See the [Getting Started Guide](docs/getting-started/QuickStart.md) for detailed setup instructions and more examples.

## Expression Styles

Oproto.FluentDynamoDb supports three expression styles. Lambda is preferred for type safety.

### Lambda Expressions (Preferred)

Type-safe with IntelliSense. Compile-time validation of property names.

```csharp
// Query
var orders = await table.Orders.Query(x => x.CustomerId == customerId && x.OrderId.StartsWith("2024"))
    .WithFilter(x => x.Status == "active")
    .ToListAsync();

// Update
await table.Orders.Update(customerId, orderId)
    .Set(x => new OrderUpdateModel { Status = "shipped", Version = x.Version + 1 })
    .Where(x => x.Status == "processing")
    .UpdateAsync();

// Nested map property access
var seattle = await table.Customers.Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.ShippingAddress.City == "Seattle")
    .ToListAsync();
```

### Format Strings (Concise Alternative)

Positional placeholders — values are auto-mapped to DynamoDB expression attribute values.

```csharp
var orders = await table.Orders.Query("pk = {0} AND begins_with(sk, {1})", customerId, "2024")
    .ToListAsync();
```

### Manual (Full Control)

For complex scenarios requiring explicit attribute name/value management.

```csharp
var orders = await table.Orders.Query()
    .Where("#pk = :pk AND begins_with(#sk, :prefix)")
    .WithAttribute("#pk", "pk")
    .WithAttribute("#sk", "sk")
    .WithValue(":pk", customerId)
    .WithValue(":prefix", "2024")
    .ToListAsync();
```

## Key Features

### 🔧 Source Generation for Zero Boilerplate
Field constants, key builders, update models and mappers are generated at build time, so the mapping code does not use reflection.
- **Native AOT:** `Oproto.FluentDynamoDb.AotTests` publishes as a Native AOT binary and passes. It is run by hand, no CI job runs it.
- **Known exceptions:** the helper behind `[BlobStorage]` properties uses reflection (build warnings IL2075, IL2091 and IL3050), `DynamoDbMappingException.ToString()` serializes details with reflection-based `System.Text.Json` (IL2026, IL3050), and `Oproto.FluentDynamoDb.NewtonsoftJson` uses reflection. A lambda update, `Set(x => new UserUpdateModel { ... })`, shows the trim warning IL2026 (`Expression.Bind`) at the call site and runs in the AOT test application.
- **Learn more:** [Entity Definition Guide](docs/core-features/EntityDefinition.md)

### 🔑 Automatic Key Prefix Handling
Put, Get, Update and Delete add the `Prefix` of a key attribute to a key value that does not have it, so you can pass `"12345"` instead of `Order.Keys.Pk("12345")`. This is `KeyInputMode.Auto`, the default: a value that already starts with the prefix and separator is sent as it is.
```csharp
// Just set the raw values — prefixes applied automatically on write
var newOrder = new Order { CustomerId = "12345", OrderId = "abc" };
await table.Orders.PutAsync(newOrder);  // Stored as "CUSTOMER#12345", "ORDER#abc"

// Auto-detect on read: both work
await table.Orders.GetAsync("12345", "abc");                    // Applies prefixes → "CUSTOMER#12345", "ORDER#abc"
await table.Orders.GetAsync("CUSTOMER#12345", "ORDER#abc");     // Detects prefixes, passes through
```
Query, filter and condition values are not prefixed in any mode: write `x.CustomerId == Order.Keys.Pk("12345")`. `UseKeyInputMode(KeyInputMode.Raw)` on `FluentDynamoDbOptions` turns the automatic prefix off for Put, Get, Update and Delete.
- **Learn more:** [Key Input Mode](docs/core-features/KeyInputMode.md)

### 🎯 Lambda Expression Support
Write type-safe queries, filters, updates, and conditions using C# lambda expressions with full IntelliSense support. Supports nested map access, list indexing, `Between`, `StartsWith`, `Contains`, `CompareTo`, `AttributeExists`, and more.
```csharp
var startDate = DateTime.UtcNow.AddDays(-30);
var endDate = DateTime.UtcNow;

await table.Orders.Query(x => x.CustomerId == customerId && x.OrderId.StartsWith("2024"))
    .WithFilter(x => x.CreatedAt.Between(startDate, endDate) && x.Category.Contains("books"))
    .ToListAsync();
```
- **Learn more:** [LINQ Expressions Guide](docs/core-features/LinqExpressions.md)

### 🔗 Composite Entities for Complex Data Models
Define multi-item entities and related data patterns with automatic population based on sort key patterns. Query once, get fully assembled parent + child entities.
```csharp
var invoice = await table.Invoices.Query(x => x.Pk == pk && x.Sk.StartsWith("INVOICE#INV-001"))
    .ToCompositeEntityAsync<Invoice>();  // invoice.Lines auto-populated
```
- **Learn more:** [Composite Entities Guide](docs/advanced-topics/CompositeEntities.md)

### 📐 Typed Computed Key Overloads
Entities with composite computed keys get typed CRUD method overloads — no manual key string construction.
```csharp
// Computed key: Year + Month + Day → "2024#12#25"
var evt = await table.Events.GetAsync(2024, 12, 25, "keynote");
await table.Events.DeleteAsync(2024, 12, 25, "keynote");
```

### ⚡ Batch Operations and Transactions
Efficient batch get/write operations and full transaction support with type-safe expression builders.
```csharp
await DynamoDbTransactions.Write
    .Add(table.Users.Put(newUser).IfNotExists())
    .Add(table.Orders.Update(customerId, orderId).Set(x => new OrderUpdateModel { Status = "confirmed" }))
    .ExecuteAsync();
```
- **Learn more:** [Batch Operations](docs/core-features/BatchOperations.md) | [Transactions](docs/core-features/Transactions.md)

### 🌊 Stream Processing
Fluent handlers for the records of a DynamoDB Stream in a Lambda function: INSERT, UPDATE, DELETE and TTL deletes. Generated mappers (`[GenerateStreamConversion]`) turn a stream image into an entity.
- **Learn more:** [Stream Conversion](docs/advanced-topics/StreamConversion.md) | [Streams package](Oproto.FluentDynamoDb.Streams/README.md)

### 🔒 Field-Level Security
Protect sensitive data with per-property encryption key routing via KMS. Mark fields with `[Sensitive]` to exclude from logs, or `[Encrypted(KeyAlias = "pii")]` for encryption at rest with property-level key separation.
```csharp
[Encrypted(KeyAlias = "pii")]
[DynamoDbAttribute("ssn")]
public string Ssn { get; set; } = string.Empty;

[Encrypted(KeyAlias = "financial")]
[DynamoDbAttribute("accountNumber")]
public string AccountNumber { get; set; } = string.Empty;
```
- **Learn more:** [Field-Level Security Guide](docs/advanced-topics/FieldLevelSecurity.md) | [Searchable Encryption](docs/core-features/searchable-encryption.md) (find an encrypted property by equality)

### 🔄 Dynamic Fields Support
Capture and work with DynamoDB attributes that aren't explicitly defined in your entity class. Typed map accessors, prefix-based operations, and change tracking for incremental updates.
```csharp
[DynamoDbTable("products")]
[EnableDynamicFields]
public partial class Product
{
    [PartitionKey(Prefix = "PRODUCT")] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [SortKey] [DynamoDbAttribute("sk")] public string Sk { get; set; } = string.Empty;
    [DynamoDbAttribute("name")] public string Name { get; set; } = string.Empty;
}
```
```csharp fixture=dynamic-fields
// Attributes that Product does not declare are captured in DynamicFields
var product = await table.Products.GetAsync(pk, sk);
var color = product!.DynamicFields.GetString("color");
product.DynamicFields.SetMap("c_child1", new ChildReference { Subtotal = 100m });

await table.Products.Update(pk, sk)
    .Set(x => new ProductUpdateModel { DynamicFields = product.DynamicFields.ChangesOnly() })
    .UpdateAsync();
```
- **Learn more:** [Dynamic Fields Guide](docs/core-features/DynamicFields.md)

### 📊 Logging and Diagnostics
Logging goes through the `IDynamoDbLogger` interface, with an adapter for Microsoft.Extensions.Logging. The default `NoOpLogger` discards every message. More than 100 diagnostic codes report configuration errors at build time.
- **Learn more:** [Logging Configuration](docs/core-features/LoggingConfiguration.md) | [Diagnostics](docs/diagnostics/README.md)

### 🎲 Automatic Discriminator Derivation
Multi-entity single-table designs work without manual discriminator configuration. The source generator derives patterns from key prefixes and computed field formats, with compile-time overlap detection.
```csharp
// Auto-derived: "ORDER#*" and "LINE#*" patterns — no extra config needed
[DynamoDbTable("orders", IsDefault = true)]
public partial class Order
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;
}

[DynamoDbTable("orders")]
public partial class OrderLine
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey(Prefix = "LINE")]
    [DynamoDbAttribute("sk")]
    public string LineId { get; set; } = string.Empty;
}
```

### 📈 FluentResults Integration
Optional Result pattern alternative to exceptions for all operations via the `Oproto.FluentDynamoDb.FluentResults` package.
```csharp
var result = await table.Users.Get(userId).GetItemAsyncResult();
if (result.IsFailed) { /* handle error types */ }
```

## Convenience Methods vs Builder API

### Convenience Methods (Simple Operations)

```csharp
var user = await table.Users.GetAsync("user123");
await table.Users.PutAsync(user);
await table.Users.PutAsync(user, KeyCondition.MustNotExist);
await table.Users.DeleteAsync("user123");
await table.Users.DeleteAsync("user123", KeyCondition.MustExist);
```

### Builder API (Complex Operations)

```csharp
await table.Users.Put(user)
    .IfNotExists()
    .PutAsync();

var projected = await table.Users.Get("user123")
    .WithProjection("username, email")
    .UsingConsistentRead()
    .GetItemAsync();

await table.Users.Update("user123")
    .IfExists()
    .Set(x => new UserUpdateModel { Status = "active", Version = x.Version + 1 })
    .Where(x => x.Version == currentVersion)
    .UpdateAsync();
```

## Documentation Guide

### 📖 [Getting Started](docs/getting-started/README.md)
New to Oproto.FluentDynamoDb? Start here to learn the basics.
- [Quick Start](docs/getting-started/QuickStart.md) - Get up and running in 5 minutes
- [Installation](docs/getting-started/Installation.md) - Detailed setup instructions
- [First Entity](docs/getting-started/FirstEntity.md) - Deep dive into entity definition

### 🎯 [Core Features](docs/core-features/README.md)
Master the essential operations and patterns.
- [Configuration](docs/core-features/Configuration.md) - FluentDynamoDbOptions and service configuration
- [Entity Definition](docs/core-features/EntityDefinition.md) - Attributes, keys, and indexes
- [Basic Operations](docs/core-features/BasicOperations.md) - CRUD operations
- [Querying Data](docs/core-features/QueryingData.md) - Query and scan operations
- [Expression Formatting](docs/core-features/ExpressionFormatting.md) - Format string syntax
- [LINQ Expressions](docs/core-features/LinqExpressions.md) - Type-safe lambda expressions
- [Projection Models](docs/core-features/ProjectionModels.md) - Query only the attributes you need
- [Batch Operations](docs/core-features/BatchOperations.md) - Batch get and write
- [Transactions](docs/core-features/Transactions.md) - Multi-item transactions
- [Dynamic Fields](docs/core-features/DynamicFields.md) - Schema-flexible attributes
- [Searchable Encryption](docs/core-features/searchable-encryption.md) - Search an encrypted property by equality with a blind index
- [DateTime Kind Guide](docs/core-features/datetime-kind-guide.md) - `DateTimeKind` and `DateTimeEnforcement`
- [Logging Configuration](docs/core-features/LoggingConfiguration.md) - Logging and diagnostics

### 🚀 [Advanced Topics](docs/advanced-topics/README.md)
Explore advanced patterns and optimizations.
- [Composite Entities](docs/advanced-topics/CompositeEntities.md) - Multi-item and related entities
- [Global Secondary Indexes](docs/advanced-topics/GlobalSecondaryIndexes.md) - GSI patterns
- [Field-Level Security](docs/advanced-topics/FieldLevelSecurity.md) - Encryption and sensitivity
- [Stream Conversion](docs/advanced-topics/StreamConversion.md) - Generated mappers for DynamoDB Stream images
- [Client Configuration](docs/advanced-topics/ClientConfiguration.md) - Custom client configurations
- [Scoped Security](docs/advanced-topics/ScopedSecurity.md) - Per-request clients and STS-scoped credentials
- [Performance Optimization](docs/advanced-topics/PerformanceOptimization.md) - Tuning tips

### 📚 [Reference](docs/reference/README.md)
Detailed API and troubleshooting information.
- [Attribute Reference](docs/reference/AttributeReference.md) - Complete attribute documentation
- [Format Specifiers](docs/reference/FormatSpecifiers.md) - Format string reference
- [Stored Formats](docs/reference/StoredFormats.md) - The text and type stored for date and time values
- [Data Migration](docs/reference/DataMigration.md) - What to detect and rewrite when upgrading from 1.1.1
- [Changelog 1.2 Detail](docs/reference/Changelog-1.2-Detail.md) - Per-pull-request log of the 1.2 work
- [Error Handling](docs/reference/ErrorHandling.md) - Exception patterns
- [Diagnostics](docs/diagnostics/) - All 100+ compile-time diagnostic codes
- [Troubleshooting](docs/reference/Troubleshooting.md) - Common issues and solutions

### 📄 Additional Resources
- [Developer Guide](docs/DeveloperGuide.md) - Comprehensive usage guide
- [Code Examples](docs/CodeExamples.md) - Real-world examples
- [Source Generator Guide](docs/SourceGeneratorGuide.md) - Generator details

## About

**Oproto.FluentDynamoDb** is developed and maintained by [Oproto Inc](https://oproto.com), 
a company building modern SaaS solutions for small business finance and accounting.

### Related Projects

- [LambdaOpenApi](https://lambdaopenapi.dev)
- [LambdaGraphQL](https://lambdagraphql.dev)

### Links
- 🏢 **Company**: [oproto.com](https://oproto.com)
- 👨‍💻 **Developer Portal**: [oproto.io](https://oproto.io)
- 📚 **Documentation**: [fluentdynamodb.dev](https://fluentdynamodb.dev)

### Maintainer
- **Dan Guisinger** - [danguisinger.com](https://danguisinger.com)

## ❤️ Support the Project

Oproto maintains this library as part of a broader open-source ecosystem for building high-quality AWS-native .NET applications. If FluentDynamoDB saves you time or helps your team ship features faster, please consider supporting ongoing development.

**👉 [GitHub Sponsors](https://github.com/sponsors/dguisinger)** — Recurring support for long-term development.

**👉 [Buy Me a Coffee](https://buymeacoffee.com/danguisinger)** — A simple, one-time "thanks."

## Community & Support

- **Issues:** [GitHub Issues](https://github.com/oproto/fluent-dynamodb/issues)
- **Discussions:** [GitHub Discussions](https://github.com/oproto/fluent-dynamodb/discussions)
- **License:** [MIT License](LICENSE)

## Contributing

Contributions are welcome! Please see our [contributing guidelines](CONTRIBUTING.md) for more information.

## License

This project is licensed under the MIT License - see the [LICENSE](LICENSE) file for details.

---

**Built with ❤️ for the .NET and AWS communities**
