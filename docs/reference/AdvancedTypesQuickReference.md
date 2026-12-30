# Advanced Types Quick Reference

Quick reference for using advanced types in Oproto.FluentDynamoDb.

## Package Requirements

```xml
<!-- Core (required - includes source generator and attributes) -->
<PackageReference Include="Oproto.FluentDynamoDb" Version="0.8.0" />

<!-- JSON Serialization (choose one) -->
<PackageReference Include="Oproto.FluentDynamoDb.SystemTextJson" Version="0.8.0" />
<!-- OR -->
<PackageReference Include="Oproto.FluentDynamoDb.NewtonsoftJson" Version="0.8.0" />

<!-- Blob Storage (optional) -->
<PackageReference Include="Oproto.FluentDynamoDb.BlobStorage.S3" Version="0.8.0" />
```

## Maps

### Dictionary<string, string>
```csharp
[DynamoDbAttribute("metadata")]
public Dictionary<string, string> Metadata { get; set; }
```

### Dictionary<string, AttributeValue>
```csharp
[DynamoDbAttribute("attributes")]
public Dictionary<string, AttributeValue> Attributes { get; set; }
```

### Custom Object (Nested Map)
```csharp
// Nested type MUST have [DynamoDbEntity]
[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("street")]
    public string Street { get; set; } = string.Empty;
}

[DynamoDbTable("customers")]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [DynamoDbAttribute("address")]
    [DynamoDbMap]
    public Address ShippingAddress { get; set; } = new();
}
```

## Sets

### String Set
```csharp
[DynamoDbAttribute("tags")]
public HashSet<string> Tags { get; set; }
```

### Number Set
```csharp
[DynamoDbAttribute("category_ids")]
public HashSet<int> CategoryIds { get; set; }

[DynamoDbAttribute("prices")]
public HashSet<decimal> Prices { get; set; }
```

### Binary Set
```csharp
[DynamoDbAttribute("checksums")]
public HashSet<byte[]> Checksums { get; set; }
```

## Lists

```csharp
[DynamoDbAttribute("item_ids")]
public List<string> ItemIds { get; set; }

[DynamoDbAttribute("quantities")]
public List<int> Quantities { get; set; }

[DynamoDbAttribute("prices")]
public List<decimal> Prices { get; set; }
```

## Time-To-Live (TTL)

```csharp
[DynamoDbAttribute("ttl")]
[TimeToLive]
public DateTime? ExpiresAt { get; set; }
```

OR

```csharp
[DynamoDbAttribute("ttl")]
[TimeToLive]
public DateTimeOffset? ExpiresAt { get; set; }
```

**Important**: 
- Only ONE TTL field per entity
- Enable TTL on table: `aws dynamodb update-time-to-live --table-name TABLE --time-to-live-specification "Enabled=true, AttributeName=ttl"`

## JSON Blobs

JSON serialization is configured at runtime via `FluentDynamoDbOptions`.

### Entity Definition
```csharp fixture=advanced-types
[DynamoDbTable("documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("doc_id")]
    public string DocumentId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("content")]
    [JsonBlob]
    public ComplexContent Content { get; set; } = new();
}
```

### System.Text.Json (Recommended for AOT)
```csharp
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.SystemTextJson;

// Default options
var options = new FluentDynamoDbOptions()
    .WithSystemTextJson();

// Custom options
var options = new FluentDynamoDbOptions()
    .WithSystemTextJson(new JsonSerializerOptions 
    { 
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase 
    });

// AOT-compatible with JsonSerializerContext
[JsonSerializable(typeof(ComplexObject))]
internal partial class MyJsonContext : JsonSerializerContext { }

var options = new FluentDynamoDbOptions()
    .WithSystemTextJson(MyJsonContext.Default);

var table = new DocumentTable(dynamoDbClient, "documents", options);
```

### Newtonsoft.Json
```csharp fixture=advanced-types
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.NewtonsoftJson;

// Default settings
var options = new FluentDynamoDbOptions()
    .WithNewtonsoftJson();

var table = new DocumentsTable(dynamoDbClient, "documents", options);
```

Custom settings:

```csharp fixture=advanced-types
using Newtonsoft.Json;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.NewtonsoftJson;

var options = new FluentDynamoDbOptions()
    .WithNewtonsoftJson(new JsonSerializerSettings 
    { 
        NullValueHandling = NullValueHandling.Include 
    });

var table = new DocumentsTable(dynamoDbClient, "documents", options);
```

**Note**: If no JSON serializer is configured, a clear runtime exception is thrown explaining the requirement.

## Blob Storage (S3)

Large data is stored in S3 with `[BlobStorage]` and the `BlobData<T>` wrapper; DynamoDB keeps only the reference. The `[BlobReference]` attribute was removed; see [Migration from [BlobReference]](../advanced-topics/AdvancedTypes.md#migration-from-blobreference).

```csharp
using Amazon.S3;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.BlobStorage.S3;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Requests.Extensions;

[DynamoDbTable("attachments")]
public partial class Attachment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AttachmentId { get; set; } = string.Empty;

    [BlobStorage]
    [DynamoDbAttribute("data_ref")]
    public BlobData<byte[]> Data { get; set; } = default!;
}

// Setup: the bucket and key prefix belong to the blob provider
var s3Client = new AmazonS3Client();
var blobProvider = new S3BlobProvider(s3Client, "my-bucket", "uploads");
var options = new FluentDynamoDbOptions()
    .WithBlobStorage(blobProvider);
var table = new AttachmentsTable(client, "attachments", options);

// Save
var attachment = new Attachment
{
    AttachmentId = "att-001",
    Data = BlobData<byte[]>.Create(File.ReadAllBytes("report.pdf"))
};
await table.Attachments.Put(attachment).PutAsync();

// Load
var loaded = await table.Attachments.Get("att-001").GetItemAsync();
var bytes = loaded.Data.Value;
```

## Combined JSON + Blob

```csharp fixture=advanced-types
[DynamoDbAttribute("content_ref")]
[BlobStorage]
[JsonBlob]
public BlobData<ComplexContent> Content { get; set; } = default!;
```

## Format String Support

```csharp fixture=advanced-types
// Collections in expressions
var metadata = new Dictionary<string, string> { ["key"] = "value" };
var tags = new HashSet<string> { "tag1", "tag2" };

await table.Products.Update(productId)
    .Set("SET metadata = {0}, tags = {1}", metadata, tags)
    .UpdateAsync();

// TTL in expressions
await table.Products.Update(productId)
    .Set("SET expires_at = {0}", DateTime.UtcNow.AddDays(7))
    .UpdateAsync();

// Set operations
await table.Products.Update(productId)
    .Set("ADD tags {0}", new HashSet<string> { "new-tag" })
    .UpdateAsync();
```

## Empty Collection Handling

```csharp fixture=advanced-types
// An empty dictionary or list is stored as an empty map or list, an empty set is omitted, null is omitted
var newProduct = new Product
{
    Metadata = new Dictionary<string, string>(), // Empty - stored as M {}
    Tags = new HashSet<string>()                 // Empty set - omitted
};

// Format strings validate empty collections
var emptyTags = new HashSet<string>();

await table.Products.Query().Where("tags = {0}", emptyTags).ToListAsync();

// Best practice: Check before using
var tags = newProduct.Tags;

if (tags != null && tags.Count > 0)
{
    await table.Products.Update(productId)
        .Set("SET tags = {0}", tags)
        .UpdateAsync();
}
else
{
    // Remove attribute if empty
    await table.Products.Update(productId)
        .Set("REMOVE tags")
        .UpdateAsync();
}
```

## Compilation Errors

| Error | Description | Solution |
|-------|-------------|----------|
| DYNDB101 | Invalid TTL type | Use DateTime or DateTimeOffset |
| DYNDB102 | Missing JSON serializer package | Add SystemTextJson or NewtonsoftJson package and configure via `FluentDynamoDbOptions` |
| DYNDB103 | Missing blob provider | Add BlobStorage.S3 package |
| DYNDB104 | Incompatible attributes | Don't combine TTL with JsonBlob/BlobStorage |
| DYNDB105 | Multiple TTL fields | Only one TTL field per entity |
| DYNDB106 | Unsupported collection | Use Dictionary, HashSet, or List |
| DYNDB107 | Missing [DynamoDbEntity] | Nested map types need [DynamoDbEntity] |

**Runtime Error**: If `[JsonBlob]` is used without configuring a JSON serializer via `FluentDynamoDbOptions`, an `InvalidOperationException` is thrown with a clear message explaining the requirement.

## AOT Compatibility

| Feature | System.Text.Json | Newtonsoft.Json |
|---------|------------------|-----------------|
| Maps | ✅ Full AOT | ✅ Full AOT |
| Sets | ✅ Full AOT | ✅ Full AOT |
| Lists | ✅ Full AOT | ✅ Full AOT |
| TTL | ✅ Full AOT | ✅ Full AOT |
| JSON Blobs | ✅ Full AOT | ⚠️ Limited |
| Blob Storage | ✅ Full AOT | ✅ Full AOT |

**Recommendation**: Use System.Text.Json for Native AOT projects.

## Common Patterns

### Session with TTL
```csharp
[DynamoDbTable("sessions")]
public partial class Session
{
    [PartitionKey]
    [DynamoDbAttribute("session_id")]
    public string SessionId { get; set; }
    
    [DynamoDbAttribute("data")]
    public Dictionary<string, string> Data { get; set; }
    
    [DynamoDbAttribute("ttl")]
    [TimeToLive]
    public DateTime? ExpiresAt { get; set; }
}

var session = new Session
{
    SessionId = Guid.NewGuid().ToString(),
    Data = new Dictionary<string, string> { ["user_id"] = "123" },
    ExpiresAt = DateTime.UtcNow.AddHours(1)
};
```

### Product with Tags and Metadata
```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; }
    
    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags { get; set; }
    
    [DynamoDbAttribute("metadata")]
    public Dictionary<string, string> Metadata { get; set; }
}

var product = new Product
{
    ProductId = "prod-001",
    Tags = new HashSet<string> { "electronics", "sale" },
    Metadata = new Dictionary<string, string>
    {
        ["color"] = "blue",
        ["size"] = "large"
    }
};
```

### Document with Large Content
```csharp fixture=advanced-types
using Amazon.S3;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.BlobStorage.S3;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.SystemTextJson;

[DynamoDbTable("documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("doc_id")]
    public string DocumentId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("content_ref")]
    [BlobStorage]
    [JsonBlob]
    public BlobData<ComplexContent> Content { get; set; } = default!;
    
    [DynamoDbAttribute("ttl")]
    [TimeToLive]
    public DateTime? ExpiresAt { get; set; }
}

// Configure the JSON serializer for [JsonBlob] properties and the blob provider for [BlobStorage] properties
var blobProvider = new S3BlobProvider(new AmazonS3Client(), "docs", "content");
var options = new FluentDynamoDbOptions()
    .WithSystemTextJson()
    .WithBlobStorage(blobProvider);

var table = new DocumentsTable(dynamoDbClient, "documents", options);
```

## See Also

- [Advanced Types Guide](../advanced-topics/AdvancedTypes.md) - Complete documentation
- [Advanced Types Examples](../examples/AdvancedTypesExamples.md) - Practical examples
- [Migration Guide](./AdvancedTypesMigration.md) - Migrate existing entities
