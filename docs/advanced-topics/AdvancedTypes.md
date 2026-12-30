# Advanced Type System

## Overview

The Oproto.FluentDynamoDb advanced type system extends the source generator to support DynamoDB's native collection types (Maps, Sets, Lists), time-to-live (TTL) fields, JSON blob serialization, and external blob storage. All features maintain AOT compatibility and the library's zero-reflection design philosophy.

## Table of Contents

- [Native Collection Types](#native-collection-types)
  - [Maps](#maps)
  - [Sets](#sets)
  - [Lists](#lists)
- [Binary Data (byte[])](#binary-data-byte)
- [DateTime and DateTimeOffset Support](#datetime-and-datetimeoffset-support)
- [Time-To-Live (TTL) Fields](#time-to-live-ttl-fields)
- [JSON Blob Serialization](#json-blob-serialization)
- [External Blob Storage](#external-blob-storage)
- [Empty Collection Handling](#empty-collection-handling)
- [Format String Support](#format-string-support)
- [AOT Compatibility](#aot-compatibility)
- [Migration Guide](#migration-guide)

## Native Collection Types

### Maps

DynamoDB Maps (M) allow you to store nested key-value structures. The library supports these map properties: `Dictionary<string, string>`, `Dictionary<string, object>`, `Dictionary<string, T>` of a scalar `T`, `Dictionary<string, AttributeValue>` and a custom object marked `[DynamoDbMap]`.

#### Dictionary<string, string>

Store simple string-to-string mappings:

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
    
    [DynamoDbAttribute("metadata")]
    public Dictionary<string, string> Metadata { get; set; }
}

// Usage
var product = new Product
{
    Id = "prod-123",
    Metadata = new Dictionary<string, string>
    {
        ["color"] = "blue",
        ["size"] = "large",
        ["material"] = "cotton"
    }
};

await table.Products.PutAsync(product);
```

#### Dictionary<string, T> of a Scalar

A dictionary whose key is a `string` and whose value is a number, `bool`, `Guid`, date or time type, enum or `byte[]` is a map. Each value is converted like a property of the same type: numbers in `N` (invariant culture), `bool` in `BOOL`, `Guid`, dates, times and enums in `S`, `TimeSpan` in `N` as its ticks, and `byte[]` in `B`. An empty dictionary is not written.

```csharp
[DynamoDbTable("catalog")]
public partial class CatalogEntry
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Sku { get; set; } = string.Empty;

    [DynamoDbAttribute("prices")]
    public Dictionary<string, decimal> PricesByCurrency { get; set; } = new();

    [DynamoDbAttribute("stock")]
    public Dictionary<string, int> StockByWarehouse { get; set; } = new();

    [DynamoDbAttribute("flags")]
    public Dictionary<string, bool> Flags { get; set; } = new();
}
```

| Map key | Map value | Reported |
|---------|-----------|----------|
| `string` | `string`, `object`, `AttributeValue`, number, `bool`, `char`, `Guid`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, enum, `byte[]` | supported |
| another type, such as `int` | any | [DYNDB134](../diagnostics/DYNDB/DYNDB134.md) |
| `string` | a nested entity, a list, a dictionary, a nullable value (`int?`) | [DYNDB134](../diagnostics/DYNDB/DYNDB134.md) |

Use a nested type marked `[DynamoDbMap]` (see below) for a structured value, or `[JsonBlob]` to store any shape as JSON.

#### Dictionary<string, AttributeValue>

For more complex mappings with mixed types:

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [DynamoDbAttribute("attributes")]
    public Dictionary<string, AttributeValue> Attributes { get; set; }
}

// Usage
var product = new Product
{
    Id = "prod-123",
    Attributes = new Dictionary<string, AttributeValue>
    {
        ["price"] = new AttributeValue { N = "29.99" },
        ["inStock"] = new AttributeValue { BOOL = true },
        ["tags"] = new AttributeValue { SS = new List<string> { "new", "sale" } }
    }
};
```

#### Custom Objects with [DynamoDbMap]

Store complex nested objects as maps:

```csharp
// Define the nested type - MUST be marked with [DynamoDbEntity]
[DynamoDbEntity]
public partial class ProductAttributes
{
    [DynamoDbAttribute("color")]
    public string Color { get; set; }
    
    [DynamoDbAttribute("size")]
    public int? Size { get; set; }
    
    [DynamoDbAttribute("dimensions")]
    public Dictionary<string, decimal> Dimensions { get; set; }
}

// Use in parent entity
[DynamoDbTable("products")]
public partial class Product
{
    [DynamoDbAttribute("pk")]
    public string Id { get; set; }
    
    [DynamoDbAttribute("attributes")]
    [DynamoDbMap]
    public ProductAttributes Attributes { get; set; }
}

// Usage
var product = new Product
{
    Id = "prod-123",
    Attributes = new ProductAttributes
    {
        Color = "blue",
        Size = 42,
        Dimensions = new Dictionary<string, decimal>
        {
            ["length"] = 10.5m,
            ["width"] = 8.0m,
            ["height"] = 3.2m
        }
    }
};
```

**Important**: When using `[DynamoDbMap]` on a custom type:
- The nested type MUST be marked with `[DynamoDbEntity]` to generate mapping code
- This ensures AOT compatibility by using compile-time generated methods instead of reflection
- Nested types can themselves contain maps, creating deep hierarchies

### Sets

DynamoDB Sets ensure uniqueness and support efficient set operations. The library supports three set types:

#### String Sets (SS)

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
    
    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags { get; set; }
}

// Usage
var product = new Product
{
    Id = "prod-123",
    Tags = new HashSet<string> { "electronics", "sale", "featured" }
};

// Query with set operations
var saleProducts = await table.Products.Query(x => x.Id == "prod-123")
    .WithFilter(x => x.Tags.Contains("sale"))
    .ToListAsync();
```

#### Number Sets (NS)

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
    
    [DynamoDbAttribute("category_ids")]
    public HashSet<int> CategoryIds { get; set; }
    
    [DynamoDbAttribute("prices")]
    public HashSet<decimal> Prices { get; set; }
}

// Usage
var product = new Product
{
    Id = "prod-123",
    CategoryIds = new HashSet<int> { 1, 5, 12 },
    Prices = new HashSet<decimal> { 19.99m, 24.99m, 29.99m }
};
```

#### Binary Sets (BS)

```csharp
using System.Security.Cryptography;
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("files")]
public partial class FileMetadata
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
    
    [DynamoDbAttribute("checksums")]
    public HashSet<byte[]> Checksums { get; set; }
}

// Usage
byte[] data1 = { 1, 2, 3 };
byte[] data2 = { 4, 5, 6 };

var file = new FileMetadata
{
    Id = "file-123",
    Checksums = new HashSet<byte[]>
    {
        SHA256.HashData(data1),
        SHA256.HashData(data2)
    }
};
```

### Lists

DynamoDB Lists (L) maintain element order and support heterogeneous types:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
    
    [DynamoDbAttribute("item_ids")]
    public List<string> ItemIds { get; set; }
    
    [DynamoDbAttribute("prices")]
    public List<decimal> Prices { get; set; }
    
    [DynamoDbAttribute("quantities")]
    public List<int> Quantities { get; set; }
}

// Usage
var order = new Order
{
    Id = "order-123",
    ItemIds = new List<string> { "item-1", "item-2", "item-3" },
    Prices = new List<decimal> { 19.99m, 24.99m, 9.99m },
    Quantities = new List<int> { 2, 1, 3 }
};

// Lists maintain order
var loaded = await table.Orders.Get("order-123").GetItemAsync();
    
// ItemIds[0] is guaranteed to be "item-1"
```

A `List<T>` element is a `string`, a number, `bool`, `char`, `Guid`, a date or time type, an enum (stored as its name), a `byte[]` or `object`. A nullable element (`List<int?>`), a nested list or dictionary, or an element of any other type is [DYNDB134](../diagnostics/DYNDB/DYNDB134.md). For a list of nested entities, mark the property `[DynamoDbMap]` (without it the error is [DYNDB135](../diagnostics/DYNDB/DYNDB135.md)).

## Binary Data (byte[])

A `byte[]` property is one DynamoDB Binary (B) attribute. It is not a list: every byte value round-trips, and a `null` array is not written. An empty array is stored as an empty Binary value and reads back empty. `[Encrypted]` works on a `byte[]` too, see [Encrypted `byte[]`](../core-features/encryption-guide.md#encrypted-byte).

```csharp
[DynamoDbTable("documents")]
public partial class StoredDocument
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;

    [DynamoDbAttribute("payload")]
    public byte[] Payload { get; set; } = Array.Empty<byte>();

    [DynamoDbAttribute("thumbnail")]
    public byte[]? Thumbnail { get; set; }
}
```

An update expression and a condition expression use the same Binary value:

```csharp skip
var replacement = new byte[] { 0xFF, 0x00, 0x7F };
await table.StoredDocuments.Update("doc-1")
    .Set(x => new StoredDocumentUpdateModel { Payload = replacement })
    .UpdateAsync();
```

A `byte[]` cannot be a partition key or sort key (DYNDB013). DynamoDB items are limited to 400 KB, so store large content with [External Blob Storage](#external-blob-storage).

## DateTime and DateTimeOffset Support

The library supports both `DateTime` and `DateTimeOffset` types for timestamp properties.

### DateTime Properties

Standard DateTime properties are serialized to ISO 8601 format:

```csharp
[DynamoDbTable("events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string EventId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("created_at")]
    public DateTime CreatedAt { get; set; }
    
    [DynamoDbAttribute("scheduled_at")]
    public DateTime? ScheduledAt { get; set; }
}

// Usage
var evt = new Event
{
    EventId = "evt-123",
    CreatedAt = DateTime.UtcNow,
    ScheduledAt = DateTime.UtcNow.AddDays(7)
};

await table.Events.PutAsync(evt);
// CreatedAt stored as: "2024-03-15T10:30:00.0000000Z"
```

### DateTimeOffset Properties

DateTimeOffset preserves timezone offset information:

```csharp
[DynamoDbTable("appointments")]
public partial class Appointment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AppointmentId { get; set; } = string.Empty;
    
    // DateTimeOffset preserves timezone offset
    [DynamoDbAttribute("scheduled_time")]
    public DateTimeOffset ScheduledTime { get; set; }
    
    [DynamoDbAttribute("reminder_time")]
    public DateTimeOffset? ReminderTime { get; set; }
}

// Usage
var appointment = new Appointment
{
    AppointmentId = "apt-123",
    ScheduledTime = new DateTimeOffset(2024, 3, 15, 14, 30, 0, TimeSpan.FromHours(-5)),
    ReminderTime = DateTimeOffset.Now.AddHours(-1)
};

await table.Appointments.PutAsync(appointment);
// ScheduledTime stored as: "2024-03-15T14:30:00.0000000-05:00"
```

**When to Use DateTimeOffset:**
- When timezone information must be preserved
- For user-facing times that should display in the original timezone
- When working with events across multiple timezones
- For audit trails where the original timezone context matters

**DateTimeOffset Round-Trip:**
```csharp fixture=advanced-types
var appointment = new Appointment { AppointmentId = "apt-123" };

// Original value with specific offset
var original = new DateTimeOffset(2024, 3, 15, 14, 30, 0, TimeSpan.FromHours(-5));
appointment.ScheduledTime = original;

await table.Appointments.PutAsync(appointment);
var loaded = await table.Appointments.GetAsync("apt-123");

// Round-trip preserves the value (within millisecond precision)
var preserved = loaded.ScheduledTime == original;
```

## Time-To-Live (TTL) Fields

TTL fields enable automatic item expiration in DynamoDB. Mark a DateTime or DateTimeOffset property with `[TimeToLive]`:

### DateTime TTL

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

// Usage - Set expiration 7 days from now
var session = new Session
{
    SessionId = "sess-123",
    ExpiresAt = DateTime.UtcNow.AddDays(7)
};

await table.Sessions.PutAsync(session);
```

### DateTimeOffset TTL

DateTimeOffset is also supported for TTL fields:

```csharp
[DynamoDbTable("tokens")]
public partial class AuthToken
{
    [PartitionKey]
    [DynamoDbAttribute("token_id")]
    public string TokenId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("issued_at")]
    public DateTimeOffset IssuedAt { get; set; }
    
    // DateTimeOffset TTL - converted to Unix epoch seconds
    [DynamoDbAttribute("ttl")]
    [TimeToLive]
    public DateTimeOffset? ExpiresAt { get; set; }
}

// Usage
var token = new AuthToken
{
    TokenId = "tok-123",
    IssuedAt = DateTimeOffset.UtcNow,
    ExpiresAt = DateTimeOffset.UtcNow.AddHours(24)
};

await table.AuthTokens.PutAsync(token);
// ExpiresAt stored as Unix epoch seconds: 1710590400
```

**TTL Conversion:**
- DateTimeOffset values are converted to Unix epoch seconds using `ToUnixTimeSeconds()`
- When reading, the value is reconstructed using `DateTimeOffset.FromUnixTimeSeconds()`
- Precision is limited to seconds (milliseconds are truncated)

**Important Notes**:
- Only ONE TTL field is allowed per entity
- TTL values are stored as Unix epoch seconds (number of seconds since January 1, 1970 UTC)
- DynamoDB typically deletes expired items within 48 hours
- You must enable TTL on the table in AWS Console or via API
- Use UTC times to avoid timezone issues
- `DateTime` and `DateTimeOffset` TTL values must be after the Unix epoch (1970-01-01), and there is no upper limit beyond the range of the type: a date after 2038-01-19 is written like any other, as DynamoDB accepts any Unix seconds `Number`. A `DateTime` is truncated to whole seconds like a `DateTimeOffset`, so `DateTime.MaxValue` is stored as `253402300799`

### Conditions and Updates on a TTL Property
A lambda condition, filter or update value on the `[TimeToLive]` property is written like a Put writes it: a `DateTime`, `DateTime?`, `DateTimeOffset` or `DateTimeOffset?` value is converted to Unix epoch seconds (the UTC instant, truncated to whole seconds) and sent as an `N` attribute. A `DateTime` of kind `Local` or `Unspecified` is converted with `ToUniversalTime()`. A `Format` or `DateTimeKind` that the property also declares is ignored, as it is on a Put. The conversion has no range check: a Put rejects a value before 1970 (a `DateTime` and a `DateTimeOffset` alike), a condition and an update value do not.

```csharp fixture=advanced-types
// A filter on the expiration: the value is compared as Unix seconds
var expired = await table.Sessions.Query(x => x.SessionId == "sess-123")
    .WithFilter(x => x.ExpiresAt < DateTime.UtcNow)
    .ToListAsync();

// Extend the expiration of one item: the attribute stays a number that the TTL sweeper reads
await table.Sessions.Update("sess-123")
    .Set(x => new SessionUpdateModel { ExpiresAt = DateTime.UtcNow.AddDays(7) })
    .UpdateAsync();
```

An item that an earlier version updated this way holds the ISO text in an `S` attribute, which DynamoDB ignores for expiration. [Data Migration](../reference/DataMigration.md#7-a-timetolive-attribute-that-an-update-wrote-as-text) shows how to find and repair such items.

### Configuring TTL on Your Table

```bash
# AWS CLI
aws dynamodb update-time-to-live \
    --table-name sessions \
    --time-to-live-specification "Enabled=true, AttributeName=ttl"
```

## JSON Blob Serialization

Store complex objects as JSON strings in DynamoDB attributes using `[JsonBlob]`. JSON serialization is configured at runtime via `FluentDynamoDbOptions`, giving you full control over serialization settings.

### Configuration

JSON serialization requires installing a serializer package and configuring it via `FluentDynamoDbOptions`:

```csharp fixture=advanced-types
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.SystemTextJson; // or NewtonsoftJson

// Configure options with your preferred JSON serializer
var options = new FluentDynamoDbOptions()
    .WithSystemTextJson();  // or .WithNewtonsoftJson()

// Create your table with the configured options
var table = new DocumentsTable(dynamoDbClient, "documents", options);
```

### System.Text.Json (Recommended for AOT)

```csharp fixture=advanced-types
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.SystemTextJson;

// 1. Install package
// dotnet add package Oproto.FluentDynamoDb.SystemTextJson

// 2. Define entity with [JsonBlob] property
[DynamoDbTable("documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("doc_id")]
    public string DocumentId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = "DOC";
    
    [DynamoDbAttribute("content")]
    [JsonBlob]
    public DocumentContent Content { get; set; } = new();
}

public class DocumentContent
{
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public Dictionary<string, string> Metadata { get; set; } = new();
    public List<string> Tags { get; set; } = new();
}

// 3. Configure FluentDynamoDbOptions with System.Text.Json
var options = new FluentDynamoDbOptions()
    .WithSystemTextJson();

var table = new DocumentsTable(dynamoDbClient, "documents", options);

// 4. Use the entity
var document = new Document
{
    DocumentId = "doc-123",
    Content = new DocumentContent
    {
        Title = "My Document",
        Body = "Document content here...",
        Metadata = new Dictionary<string, string>
        {
            ["author"] = "John Doe",
            ["version"] = "1.0"
        },
        Tags = new List<string> { "important", "draft" }
    }
};

await table.Documents.Put(document).PutAsync();
```

#### Custom JsonSerializerOptions

Customize serialization behavior by passing `JsonSerializerOptions`:

```csharp
using System.Text.Json;
using System.Text.Json.Serialization;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.SystemTextJson;

var jsonOptions = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false
};

var options = new FluentDynamoDbOptions()
    .WithSystemTextJson(jsonOptions);
```

#### AOT-Compatible with JsonSerializerContext

For Native AOT and trimmed applications, use a source-generated `JsonSerializerContext`:

```csharp
using System.Text.Json.Serialization;

// 1. Define a JsonSerializerContext for your types
[JsonSerializable(typeof(DocumentContent))]
internal partial class DocumentJsonContext : JsonSerializerContext { }

// 2. Configure FluentDynamoDbOptions with the context
var options = new FluentDynamoDbOptions()
    .WithSystemTextJson(DocumentJsonContext.Default);

var table = new DocumentTable(dynamoDbClient, "documents", options);
```

### Newtonsoft.Json (Limited AOT Support)

```csharp fixture=advanced-types
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.NewtonsoftJson;

// 1. Install package
// dotnet add package Oproto.FluentDynamoDb.NewtonsoftJson

// 2. Configure FluentDynamoDbOptions with Newtonsoft.Json
var options = new FluentDynamoDbOptions()
    .WithNewtonsoftJson();

var table = new DocumentsTable(dynamoDbClient, "documents", options);

// 3. Use same entity definition as above
```

#### Custom JsonSerializerSettings

Customize serialization behavior by passing `JsonSerializerSettings`:

```csharp
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.NewtonsoftJson;

var settings = new JsonSerializerSettings
{
    ContractResolver = new CamelCasePropertyNamesContractResolver(),
    NullValueHandling = NullValueHandling.Include,
    Formatting = Formatting.None
};

var options = new FluentDynamoDbOptions()
    .WithNewtonsoftJson(settings);
```

The default Newtonsoft.Json settings include:
- `TypeNameHandling.None` - No type metadata (security best practice)
- `NullValueHandling.Ignore` - Omit null values to reduce storage
- `DateFormatHandling.IsoDateFormat` - ISO 8601 dates for consistency
- `ReferenceLoopHandling.Ignore` - Handle circular references gracefully

**Note**: Newtonsoft.Json uses runtime reflection and has limited AOT support. Use System.Text.Json for full AOT compatibility.

### Error Handling

If you use `[JsonBlob]` properties without configuring a JSON serializer, you'll get a clear runtime exception:

```
InvalidOperationException: Property 'Content' has [JsonBlob] attribute but no JSON serializer is configured. 
Call .WithSystemTextJson() or .WithNewtonsoftJson() on FluentDynamoDbOptions.
```

## External Blob Storage

Store large data externally (e.g., S3) with only a reference in DynamoDB using `[BlobStorage]` and `BlobData<T>`:

> **Note**: The `[BlobReference]` attribute was removed. Use `[BlobStorage]` with the `BlobData<T>` wrapper type instead; see [Migration from [BlobReference]](#migration-from-blobreference).

### BlobData<T> Wrapper Type

The `BlobData<T>` wrapper encapsulates blob storage behavior:

| Property/Method | Description |
|-----------------|-------------|
| `Value` | Gets the loaded data. Throws `InvalidOperationException` if not loaded. |
| `ReferenceKey` | Gets the storage key, or null if not yet stored. |
| `IsLoaded` | Returns true when data has been loaded from storage. |
| `HasPendingData` | Returns true when instance has new data to be stored. |
| `Create(T value)` | Static factory to create instance with data to be stored. |
| `LoadAsync()` | Loads data from storage. Idempotent - returns immediately if already loaded. |

### S3 Blob Storage

```csharp fixture=advanced-types
using Amazon.S3;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.BlobStorage.S3;
using Oproto.FluentDynamoDb.Providers.BlobStorage;

// 1. Install package
// dotnet add package Oproto.FluentDynamoDb.BlobStorage.S3

// 2. Define entity with [BlobStorage] and BlobData<T>

[DynamoDbTable("files")]
public partial class FileMetadata
{
    [PartitionKey]
    [DynamoDbAttribute("file_id")]
    public string FileId { get; set; } = string.Empty;
    
    // Eager loading (default) - data loaded during deserialization
    [BlobStorage]
    [DynamoDbAttribute("data")]
    public BlobData<byte[]> Data { get; set; } = default!;
    
    // Lazy loading - data loaded only when LoadAsync() is called
    [BlobStorage(LazyLoad = true)]
    [DynamoDbAttribute("thumbnail")]
    public BlobData<byte[]>? Thumbnail { get; set; }
}

// 3. Configure blob storage with strategy
var s3Client = new AmazonS3Client();
var blobProvider = new S3BlobProvider(s3Client, "my-files-bucket", "uploads");

// Default configuration uses BestEffortCleanupStrategy
var options = new FluentDynamoDbOptions()
    .WithBlobStorage(blobProvider);

var table = new FilesTable(dynamoDbClient, "files", options);

// 4. Save entity with blob using BlobData<T>.Create()
byte[] thumbnailBytes = { 1, 2, 3 };

var file = new FileMetadata
{
    FileId = "file-123",
    Data = BlobData<byte[]>.Create(File.ReadAllBytes("large-file.pdf")),
    Thumbnail = BlobData<byte[]>.Create(thumbnailBytes)
};

await table.FileMetadatas.PutAsync(file);

// 5. Load entity - eager loaded data is already available
var loaded = await table.FileMetadatas.GetAsync("file-123");
var data = loaded.Data.Value;  // Already loaded (eager)

// For lazy loaded properties, call LoadAsync() first
if (loaded.Thumbnail != null && !loaded.Thumbnail.IsLoaded)
{
    await loaded.Thumbnail.LoadAsync();
    var thumbnail = loaded.Thumbnail.Value;
}
```

### Blob Storage Strategies

Configure how failures between blob storage and DynamoDB operations are handled:

#### BestEffortCleanupStrategy (Default)

Attempts to clean up orphaned blobs when DynamoDB operations fail:

```csharp fixture=advanced-types
var options = new FluentDynamoDbOptions()
    .WithBlobStorage(blobProvider);  // Uses BestEffortCleanupStrategy by default

// Or explicitly:
var explicitOptions = new FluentDynamoDbOptions()
    .WithBlobStorage(blobProvider)
    .WithBlobStorageStrategy(new BestEffortCleanupStrategy(blobProvider, logger));
```

Behavior:
- Uploads blobs to S3 **before** DynamoDB write
- If DynamoDB write fails, attempts to delete uploaded blobs (best effort)
- Cleanup failures are logged but don't throw exceptions
- On successful DynamoDB delete, deletes associated blobs from S3

#### NoCleanupStrategy

Simple strategy for non-critical data where orphaned blobs are acceptable:

```csharp fixture=advanced-types
var options = new FluentDynamoDbOptions()
    .WithBlobStorage(blobProvider)
    .WithBlobStorageStrategy(new NoCleanupStrategy(blobProvider));
```

Behavior:
- Uploads blobs to S3 **before** DynamoDB write
- No cleanup on DynamoDB write failure (orphaned blobs may remain)
- No blob deletion on DynamoDB delete

### Attribute Combinations

#### [BlobStorage] + [JsonBlob]

Serialize complex objects to JSON before uploading to S3:

```csharp fixture=advanced-types
[DynamoDbTable("documents")]
public partial class LargeDocument
{
    [PartitionKey]
    [DynamoDbAttribute("doc_id")]
    public string DocumentId { get; set; } = string.Empty;
    
    // JSON serialize, then upload to S3
    [BlobStorage]
    [JsonBlob]
    [DynamoDbAttribute("content")]
    public BlobData<ComplexContent> Content { get; set; } = default!;
}

// Processing order:
// Save: Object → JSON serialize → Upload to S3 → Store reference in DynamoDB
// Load: Read reference from DynamoDB → Download from S3 → JSON deserialize → Object
```

#### [BlobStorage] + [Encrypted]

`[BlobStorage]` and `[Encrypted]` on the same property are the error [DYNDB140](../diagnostics/DYNDB/DYNDB140.md). `[Encrypted]` encrypts the value in the DynamoDB item and does not encrypt the blob content. To protect the content, let the blob provider encrypt it (for example S3 server-side encryption) and mark the property `[Sensitive]`, or use `[Encrypted]` on an inline property such as a `byte[]`.

#### [BlobStorage] + [Sensitive]

Redact blob reference keys and values in logs. A failed load, upload, cleanup or delete of the blob does not write the reference key (the stored value of the property) or the message of the provider or serializer exception to a log or an exception: the log calls show `[redacted]` and the type name of the cause, and `BlobStorageException.ReferenceKey` is `null`. The same holds for a blob whose partition key or sort key is `[Sensitive]`, because the suggested key is built from them:

```csharp
[BlobStorage]
[Sensitive]
[DynamoDbAttribute("pii")]
public BlobData<byte[]> PersonalData { get; set; } = default!;
```

### Error Handling

| Scenario | Exception |
|----------|-----------|
| Access `Value` before `LoadAsync()` | `InvalidOperationException` |
| `LoadAsync()` without provider configured | `InvalidOperationException` |
| S3 upload/download failure | `BlobStorageException` |
| `[Encrypted]` without encryptor | `EncryptionRequiredException` |
| `[BlobStorage]` without provider | `InvalidOperationException` |

### Migration from [BlobReference]

The `[BlobReference]` attribute and the `BlobProvider` enum were removed. The source generator never processed `[BlobReference]`: a property that carried it was stored inline as a plain attribute, with no S3 upload. A project that still uses it fails to compile with CS0246 (type not found). Replace it with `[BlobStorage]` and `BlobData<T>`. Items written by such a property hold the value inline, not an S3 reference. [Scenario 4: Moving Large Data to S3](../reference/AdvancedTypesMigration.md#scenario-4-moving-large-data-to-s3) shows how to move inline data into blob storage.

```csharp skip
// Before (removed):
[BlobReference(BlobProvider.S3)]
[DynamoDbAttribute("data")]
public byte[] Data { get; set; }
```

```csharp
// After:
[BlobStorage]
[DynamoDbAttribute("data")]
public BlobData<byte[]> Data { get; set; } = default!;

// Creating data:
// Before: entity.Data = bytes;
// After:  entity.Data = BlobData<byte[]>.Create(bytes);

// Accessing data:
// Before: var bytes = entity.Data;
// After:  var bytes = entity.Data.Value;
```

## Empty Collection Handling

An empty `Dictionary<string, T>` or list (not `null`) is stored as an empty map (`M: {}`) or an empty list (`L: []`). `null` means "do not write the attribute". DynamoDB rejects an empty string, number or binary set, so an empty set is not written.
| Property value | `Put` | Update that assigns the whole value |
|----------------|-------|-------------------------------------|
| Empty `Dictionary<string, T>` | `M: {}` | `SET attr = :v` with `M: {}` |
| Empty list (`List<T>`, `IReadOnlyList<T>`, `IEnumerable<T>`, an array ...) | `L: []` | `SET attr = :v` with `L: []` |
| Empty set (`HashSet<T>`) | attribute omitted | `NULL` |
| `null` | attribute omitted | `NULL` |
Reading `M: {}` or `L: []` gives an empty dictionary or list, not `null`. An absent attribute reads as before: `null`, or the value of the property initializer. An item that was written with an empty collection by an earlier release has no attribute, and keeps having none until it is written again.
### Writing an Empty Map
A counter in a map (`ADD #usage.#type :n`) needs the map to exist. Write the empty map first:
```csharp fixture=advanced-types
var product = new Product
{
    Id = "prod-123",
    Metadata = new Dictionary<string, string>(), // Empty dictionary: stored as M {}
    Tags = new HashSet<string>()                 // Empty set: the attribute is omitted
};
await table.Products.Put(product).IfNotExists().PutAsync();
// The map exists, so an entry can be set with a nested path
await table.Products.Update("prod-123")
    .Set("SET #metadata.#color = :color")
    .WithAttribute("#metadata", "metadata")
    .WithAttribute("#color", "color")
    .WithValue(":color", "blue")
    .Where("attribute_exists(#metadata)")
    .UpdateAsync();
```
An update does the same: `Set(x => new ProductUpdateModel { Metadata = new Dictionary<string, string>() })` stores `M: {}`, also for a dictionary or list of a nested `[DynamoDbMap]` type (`SET #address.#attr = :v`).
Because the attribute now exists, `attribute_not_exists(#metadata)` is false for an item that was written with an empty dictionary. A filter or condition that used `attribute_not_exists` on such an attribute to mean "empty" needs `attribute_not_exists(#metadata) OR #metadata = :empty` for items written from now on, with `:empty` an empty map.
### Format String Validation

```csharp
var emptyTags = new HashSet<string>();

// This will throw ArgumentException with clear message
await table.Query<Product>()
    .Where("tags = {0}", emptyTags)
    .ToListAsync();

// Error: "Cannot use empty collection in format string. 
//         DynamoDB does not support empty Maps, Sets, or Lists."
```

### Best Practices

```csharp fixture=advanced-types
HashSet<string>? tags = product.Tags;

// Check before using in expressions
if (tags != null && tags.Count > 0)
{
    await table.Products.Update(productId)
        .Set("SET tags = {0}", tags)
        .UpdateAsync();
}
else
{
    // Use REMOVE to delete the attribute
    await table.Products.Update(productId)
        .Set("REMOVE tags")
        .UpdateAsync();
}
```

## Format String Support

Advanced types work seamlessly with the library's format string system:

### Collections in Expressions

```csharp
var metadata = new Dictionary<string, string>
{
    ["color"] = "blue",
    ["size"] = "large"
};

var tags = new HashSet<string> { "sale", "featured" };

// Use directly in format strings
await table.Update<Product>()
    .WithKey("pk", "prod-123")
    .Set("SET metadata = {0}, tags = {1}", metadata, tags)
    .UpdateAsync();

// Query with collections
await table.Query<Product>()
    .Where("tags = {0}", tags)
    .ToListAsync();
```

### TTL in Expressions

```csharp fixture=advanced-types
var expiresAt = DateTime.UtcNow.AddDays(30);

await table.Sessions.Update("sess-123")
    .Set("SET expires_at = {0}", expiresAt)
    .UpdateAsync();
```

### Update Operations

```csharp
// ADD elements to a set
var newTags = new HashSet<string> { "clearance" };
await table.Update<Product>()
    .WithKey("pk", "prod-123")
    .Set("ADD tags {0}", newTags)
    .UpdateAsync();

// DELETE elements from a set
var removeTags = new HashSet<string> { "old-tag" };
await table.Update<Product>()
    .WithKey("pk", "prod-123")
    .Set("DELETE tags {0}", removeTags)
    .UpdateAsync();
```

## AOT Compatibility

### Compatibility Matrix

| Feature | System.Text.Json | Newtonsoft.Json | Notes |
|---------|------------------|-----------------|-------|
| Maps | ✅ Full AOT | ✅ Full AOT | No serialization needed |
| Sets | ✅ Full AOT | ✅ Full AOT | No serialization needed |
| Lists | ✅ Full AOT | ✅ Full AOT | No serialization needed |
| TTL | ✅ Full AOT | ✅ Full AOT | Simple numeric conversion |
| JSON Blobs | ✅ Full AOT | ⚠️ Limited | STJ uses source generation |
| Blob Storage | ✅ Full AOT | ✅ Full AOT | No serialization needed |

### System.Text.Json AOT Support

For full AOT compatibility, create a `JsonSerializerContext` and pass it to `WithSystemTextJson()`:

```csharp
using System.Text.Json.Serialization;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.SystemTextJson;

// 1. Define your entity
[DynamoDbTable("documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("doc_id")]
    public string DocumentId { get; set; } = string.Empty;
    
    [JsonBlob]
    [DynamoDbAttribute("content")]
    public DocumentContent Content { get; set; } = new();
}

// 2. Create a JsonSerializerContext for your types
[JsonSerializable(typeof(DocumentContent))]
internal partial class DocumentJsonContext : JsonSerializerContext { }

// 3. Configure FluentDynamoDbOptions with the context
var options = new FluentDynamoDbOptions()
    .WithSystemTextJson(DocumentJsonContext.Default);

var table = new DocumentTable(dynamoDbClient, "documents", options);
```

This approach:
- Uses compile-time source generation for serialization
- Produces no trim warnings
- Has zero runtime reflection overhead

### Newtonsoft.Json Limitations

Newtonsoft.Json uses runtime reflection which has limited AOT support:

```csharp
// Uses runtime reflection - may cause trim warnings
var options = new FluentDynamoDbOptions()
    .WithNewtonsoftJson();
```

**Recommendation**: Use System.Text.Json with a `JsonSerializerContext` for projects targeting Native AOT.

## Migration Guide

### Adding Advanced Types to Existing Entities

#### Step 1: Add Attributes Package Reference

```xml
<ItemGroup>
  <PackageReference Include="Oproto.FluentDynamoDb.Attributes" Version="0.3.0" />
</ItemGroup>
```

#### Step 2: Update Entity Definition

Before:

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; }
}
```

After, with advanced types added:

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; }
    
    // Add collections
    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags { get; set; }
    
    [DynamoDbAttribute("metadata")]
    public Dictionary<string, string> Metadata { get; set; }
    
    // Add TTL
    [DynamoDbAttribute("ttl")]
    [TimeToLive]
    public DateTime? ExpiresAt { get; set; }
}
```

#### Step 3: Handle Existing Data

Existing items without the new attributes will load with null values:

```csharp fixture=advanced-types
var product = await table.Products.Get("old-product").GetItemAsync();

// product.Tags will be null for old items
// Initialize if needed
product.Tags ??= new HashSet<string>();
product.Tags.Add("migrated");

await table.Products.PutAsync(product);
```

### Migrating from Manual Attribute Handling

```csharp fixture=advanced-types
// Before - Manual AttributeValue creation
var item = new Dictionary<string, AttributeValue>
{
    ["pk"] = new AttributeValue { S = "prod-123" },
    ["tags"] = new AttributeValue { SS = new List<string> { "tag1", "tag2" } },
    ["metadata"] = new AttributeValue 
    { 
        M = new Dictionary<string, AttributeValue>
        {
            ["color"] = new AttributeValue { S = "blue" }
        }
    }
};

await dynamoDbClient.PutItemAsync(new PutItemRequest
{
    TableName = "products",
    Item = item
});

// After - Use entity with source generator
var product = new Product
{
    Id = "prod-123",
    Tags = new HashSet<string> { "tag1", "tag2" },
    Metadata = new Dictionary<string, string> { ["color"] = "blue" }
};

await table.Products.PutAsync(product);
```

## Error Handling

### Compilation Errors

The source generator validates advanced type usage at compile-time:

```csharp skip
// DYNDB101: Invalid TTL type
[TimeToLive]
public string ExpiresAt { get; set; } // Error: Must be DateTime or DateTimeOffset

// DYNDB102: Missing JSON serializer package
[JsonBlob]
public ComplexObject Data { get; set; } // Error: Add SystemTextJson or NewtonsoftJson package

// DYNDB105: Multiple TTL fields
[TimeToLive]
public DateTime? ExpiresAt { get; set; }
[TimeToLive]
public DateTime? DeletedAt { get; set; } // Error: Only one TTL field allowed
```

### Runtime Errors

#### Missing JSON Serializer Configuration

If you use `[JsonBlob]` properties without configuring a JSON serializer via `FluentDynamoDbOptions`, you'll get a clear runtime exception:

```csharp fixture=advanced-types
// This will throw InvalidOperationException
var options = new FluentDynamoDbOptions(); // No JSON serializer configured!
var table = new DocumentsTable(dynamoDbClient, "documents", options);

await table.Documents.Put(document).PutAsync();
// InvalidOperationException: Property 'Content' has [JsonBlob] attribute but no JSON serializer is configured. 
// Call .WithSystemTextJson() or .WithNewtonsoftJson() on FluentDynamoDbOptions.
```

**Solution**: Configure a JSON serializer:

```csharp
var options = new FluentDynamoDbOptions()
    .WithSystemTextJson();  // or .WithNewtonsoftJson()
```

#### Mapping Errors

```csharp
try
{
    await table.Products.PutAsync(product);
}
catch (DynamoDbMappingException ex)
{
    // Detailed error with property name and context
    Console.WriteLine($"Failed to map property: {ex.PropertyName}");
    Console.WriteLine($"Entity type: {ex.EntityType}");
    Console.WriteLine($"Error: {ex.Message}");
}
```

## See Also

- [Entity Definition](../core-features/EntityDefinition.md)
- [Expression Formatting](../core-features/ExpressionFormatting.md)
- [Source Generator Guide](../SourceGeneratorGuide.md)
- [Attribute Reference](../reference/AttributeReference.md)
