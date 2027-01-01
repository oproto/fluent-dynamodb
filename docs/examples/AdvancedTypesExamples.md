# Advanced Types Examples

This document provides practical examples for using advanced types in Oproto.FluentDynamoDb.

## Table of Contents

- [Map Examples](#map-examples)
- [Set Examples](#set-examples)
- [List Examples](#list-examples)
- [TTL Examples](#ttl-examples)
- [JSON Blob Examples](#json-blob-examples)
- [Blob Reference Examples](#blob-reference-examples)
- [Combined Examples](#combined-examples)

## Map Examples

### Simple String Dictionary

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;

[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; }
    
    [DynamoDbAttribute("metadata")]
    public Dictionary<string, string> Metadata { get; set; }
}

// Create and save
var product = new Product
{
    ProductId = "prod-001",
    Metadata = new Dictionary<string, string>
    {
        ["color"] = "blue",
        ["size"] = "large",
        ["material"] = "cotton",
        ["origin"] = "USA"
    }
};

await table.Products.Put(product).PutAsync();

// Query and update
var loaded = await table.Products.Get("prod-001").GetItemAsync();

loaded.Metadata["color"] = "red";
loaded.Metadata["updated"] = DateTime.UtcNow.ToString("O");

await table.Products.Put(loaded).PutAsync();
```

### Nested Object Map

```csharp
// Define nested type - MUST have [DynamoDbEntity]
[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("street")]
    public string Street { get; set; }
    
    [DynamoDbAttribute("city")]
    public string City { get; set; }
    
    [DynamoDbAttribute("state")]
    public string State { get; set; }
    
    [DynamoDbAttribute("zip")]
    public string ZipCode { get; set; }
    
    [DynamoDbAttribute("coordinates")]
    public Dictionary<string, decimal> Coordinates { get; set; }
}

[DynamoDbTable("customers")]
public partial class Customer
{
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; }
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; }
    
    [DynamoDbAttribute("address")]
    [DynamoDbMap]
    public Address ShippingAddress { get; set; }
}

// Usage
var customer = new Customer
{
    CustomerId = "cust-001",
    Name = "John Doe",
    ShippingAddress = new Address
    {
        Street = "123 Main St",
        City = "Springfield",
        State = "IL",
        ZipCode = "62701",
        Coordinates = new Dictionary<string, decimal>
        {
            ["latitude"] = 39.7817m,
            ["longitude"] = -89.6501m
        }
    }
};

await customerTable.Put
    .WithItem(customer)
    .PutAsync();
```

### Complex Nested Maps

```csharp
[DynamoDbEntity]
public partial class ProductSpecifications
{
    [DynamoDbAttribute("dimensions")]
    public Dictionary<string, decimal> Dimensions { get; set; }
    
    [DynamoDbAttribute("features")]
    public HashSet<string> Features { get; set; }
    
    [DynamoDbAttribute("ratings")]
    public Dictionary<string, int> Ratings { get; set; }
}

[DynamoDbTable("products")]
public partial class Product
{
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; }
    
    [DynamoDbAttribute("specs")]
    [DynamoDbMap]
    public ProductSpecifications Specifications { get; set; }
}

// Usage
var product = new Product
{
    ProductId = "prod-001",
    Specifications = new ProductSpecifications
    {
        Dimensions = new Dictionary<string, decimal>
        {
            ["length"] = 10.5m,
            ["width"] = 8.0m,
            ["height"] = 3.2m,
            ["weight"] = 2.5m
        },
        Features = new HashSet<string>
        {
            "waterproof",
            "wireless",
            "rechargeable"
        },
        Ratings = new Dictionary<string, int>
        {
            ["quality"] = 5,
            ["value"] = 4,
            ["design"] = 5
        }
    }
};
```

## Set Examples

### String Set for Tags

```csharp
[DynamoDbTable("articles")]
[Scannable]
public partial class Article
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ArticleId { get; set; }
    
    [DynamoDbAttribute("title")]
    public string Title { get; set; }
    
    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags { get; set; }
    
    [DynamoDbAttribute("categories")]
    public HashSet<string> Categories { get; set; }
}

// Create with tags
var article = new Article
{
    ArticleId = "article-001",
    Title = "Getting Started with DynamoDB",
    Tags = new HashSet<string>
    {
        "dynamodb",
        "aws",
        "nosql",
        "tutorial"
    },
    Categories = new HashSet<string>
    {
        "databases",
        "cloud"
    }
};

await table.Articles.Put(article).PutAsync();

// Add tags using ADD operation
var newTags = new[] { "beginner", "guide" };
await table.Articles.Update("article-001")
    .Set(x => new ArticleUpdateModel { Tags = x.Tags.Add(newTags) })
    .UpdateAsync();

// Remove tags using DELETE operation
var removeTags = new[] { "tutorial" };
await table.Articles.Update("article-001")
    .Set(x => new ArticleUpdateModel { Tags = x.Tags.Delete(removeTags) })
    .UpdateAsync();

// Find articles with a specific tag (a Scan with a filter; Article is [Scannable])
await table.Articles.Scan()
    .WithFilter("contains(tags, {0})", "dynamodb")
    .ToListAsync();
```

### Number Set for IDs

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; }
    
    [DynamoDbAttribute("follower_ids")]
    public HashSet<int> FollowerIds { get; set; }
    
    [DynamoDbAttribute("favorite_product_ids")]
    public HashSet<int> FavoriteProductIds { get; set; }
}

// Usage
var user = new User
{
    UserId = "user-001",
    FollowerIds = new HashSet<int> { 101, 102, 103, 104 },
    FavoriteProductIds = new HashSet<int> { 501, 502, 503 }
};

// Add follower
await table.Users.Update("user-001")
    .Set(x => new UserUpdateModel { FollowerIds = x.FollowerIds.Add(105) })
    .UpdateAsync();

// Remove follower
await table.Users.Update("user-001")
    .Set(x => new UserUpdateModel { FollowerIds = x.FollowerIds.Delete(102) })
    .UpdateAsync();
```

### Binary Set for Checksums

```csharp
using System.Security.Cryptography;
using System.Text;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;

[DynamoDbTable("files")]
public partial class FileRecord
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string FileId { get; set; }
    
    [DynamoDbAttribute("checksums")]
    public HashSet<byte[]> Checksums { get; set; }
}

// Usage
var file = new FileRecord
{
    FileId = "file-001",
    Checksums = new HashSet<byte[]>
    {
        SHA256.HashData(Encoding.UTF8.GetBytes("content1")),
        SHA256.HashData(Encoding.UTF8.GetBytes("content2")),
        MD5.HashData(Encoding.UTF8.GetBytes("content1"))
    }
};

await table.FileRecords.Put(file).PutAsync();
```

## List Examples

### Ordered Item Lists

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; }
    
    [DynamoDbAttribute("item_ids")]
    public List<string> ItemIds { get; set; }
    
    [DynamoDbAttribute("quantities")]
    public List<int> Quantities { get; set; }
    
    [DynamoDbAttribute("prices")]
    public List<decimal> Prices { get; set; }
}

// Create order
var order = new Order
{
    OrderId = "order-001",
    ItemIds = new List<string> { "item-1", "item-2", "item-3" },
    Quantities = new List<int> { 2, 1, 3 },
    Prices = new List<decimal> { 19.99m, 24.99m, 9.99m }
};

await table.Orders.Put(order).PutAsync();

// Calculate total
var loaded = await table.Orders.Get("order-001").GetItemAsync();

decimal total = 0;
for (int i = 0; i < loaded.ItemIds.Count; i++)
{
    total += loaded.Quantities[i] * loaded.Prices[i];
}
Console.WriteLine($"Order total: ${total}");
```

### Event History

```csharp
[DynamoDbEntity]
public partial class Event
{
    [DynamoDbAttribute("timestamp")]
    public DateTime Timestamp { get; set; }
    
    [DynamoDbAttribute("type")]
    public string Type { get; set; }
    
    [DynamoDbAttribute("description")]
    public string Description { get; set; }
}

[DynamoDbTable("workflows")]
public partial class Workflow
{
    [DynamoDbAttribute("pk")]
    public string WorkflowId { get; set; }
    
    [DynamoDbAttribute("events")]
    public List<Dictionary<string, AttributeValue>> Events { get; set; }
}

// Add events maintaining order
var workflow = new Workflow
{
    WorkflowId = "wf-001",
    Events = new List<Dictionary<string, AttributeValue>>
    {
        new Dictionary<string, AttributeValue>
        {
            ["timestamp"] = new AttributeValue { S = DateTime.UtcNow.ToString("O") },
            ["type"] = new AttributeValue { S = "started" },
            ["description"] = new AttributeValue { S = "Workflow initiated" }
        },
        new Dictionary<string, AttributeValue>
        {
            ["timestamp"] = new AttributeValue { S = DateTime.UtcNow.AddMinutes(5).ToString("O") },
            ["type"] = new AttributeValue { S = "processing" },
            ["description"] = new AttributeValue { S = "Processing step 1" }
        }
    }
};
```

## TTL Examples

### Session Management

```csharp
[DynamoDbTable("sessions")]
public partial class Session
{
    [PartitionKey]
    [DynamoDbAttribute("session_id")]
    public string SessionId { get; set; }
    
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; }
    
    [DynamoDbAttribute("data")]
    public Dictionary<string, string> Data { get; set; }
    
    [DynamoDbAttribute("ttl")]
    [TimeToLive]
    public DateTime? ExpiresAt { get; set; }
}

// Create session that expires in 1 hour
var session = new Session
{
    SessionId = Guid.NewGuid().ToString(),
    UserId = "user-001",
    Data = new Dictionary<string, string>
    {
        ["ip"] = "192.168.1.1",
        ["user_agent"] = "Mozilla/5.0..."
    },
    ExpiresAt = DateTime.UtcNow.AddHours(1)
};

await table.Sessions.Put(session).PutAsync();

// Extend session
await table.Sessions.Update(session.SessionId)
    .Set(x => new SessionUpdateModel { ExpiresAt = DateTime.UtcNow.AddHours(2) })
    .UpdateAsync();
```

### Temporary Data Storage

```csharp
[DynamoDbTable("temp_data")]
public partial class TempData
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string DataId { get; set; }
    
    [DynamoDbAttribute("content")]
    public string Content { get; set; }
    
    [DynamoDbAttribute("ttl")]
    [TimeToLive]
    public DateTimeOffset? ExpiresAt { get; set; }
}

// Store data that expires in 24 hours
var tempData = new TempData
{
    DataId = "temp-001",
    Content = "Temporary content",
    ExpiresAt = DateTimeOffset.UtcNow.AddDays(1)
};

await table.Put(tempData).PutAsync();
```

### Cache with Expiration

```csharp
[DynamoDbTable("cache")]
public partial class CacheEntry
{
    [PartitionKey]
    [DynamoDbAttribute("cache_key")]
    public string CacheKey { get; set; }
    
    [DynamoDbAttribute("value")]
    [JsonBlob]
    public object Value { get; set; }
    
    [DynamoDbAttribute("ttl")]
    [TimeToLive]
    public DateTime? ExpiresAt { get; set; }
}

// Configure JSON serialization at runtime
var options = new FluentDynamoDbOptions()
    .WithSystemTextJson();

var cacheTable = new CacheTable(client, "cache", options);

// Cache with 5-minute expiration
var cacheEntry = new CacheEntry
{
    CacheKey = "user:001:profile",
    Value = new { Name = "John", Email = "john@example.com" },
    ExpiresAt = DateTime.UtcNow.AddMinutes(5)
};

await cacheTable.Put(cacheEntry).PutAsync();
```

## JSON Blob Examples

### Complex Object Serialization

```csharp
// Install: dotnet add package Oproto.FluentDynamoDb.SystemTextJson
using System.Text.Json;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.SystemTextJson;

public class Address
{
    public string Street { get; set; }
    public string City { get; set; }
}

public class PaymentInfo
{
    public string Method { get; set; }
    public string Last4 { get; set; }
}

public class OrderDetails
{
    public string CustomerName { get; set; }
    public Address ShippingAddress { get; set; }
    public List<OrderItem> Items { get; set; }
    public PaymentInfo Payment { get; set; }
}

public class OrderItem
{
    public string ProductId { get; set; }
    public string Name { get; set; }
    public int Quantity { get; set; }
    public decimal Price { get; set; }
}

[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; }
    
    [DynamoDbAttribute("details")]
    [JsonBlob]
    public OrderDetails Details { get; set; }
}

// Configure JSON serialization at runtime
var options = new FluentDynamoDbOptions()
    .WithSystemTextJson();  // Uses default options

// Or with custom options
var customOptions = new FluentDynamoDbOptions()
    .WithSystemTextJson(new JsonSerializerOptions
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    });

var orderTable = new OrdersTable(client, "orders", options);

// Usage
var order = new Order
{
    OrderId = "order-001",
    Details = new OrderDetails
    {
        CustomerName = "John Doe",
        ShippingAddress = new Address
        {
            Street = "123 Main St",
            City = "Springfield"
        },
        Items = new List<OrderItem>
        {
            new OrderItem
            {
                ProductId = "prod-1",
                Name = "Widget",
                Quantity = 2,
                Price = 19.99m
            }
        },
        Payment = new PaymentInfo
        {
            Method = "credit_card",
            Last4 = "1234"
        }
    }
};

await orderTable.Orders.Put(order).PutAsync();
```

### Configuration Storage

```csharp
// Install: dotnet add package Oproto.FluentDynamoDb.NewtonsoftJson
using Newtonsoft.Json;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.NewtonsoftJson;
using Oproto.FluentDynamoDb.Requests.Extensions;

public class AppConfiguration
{
    public Dictionary<string, string> Settings { get; set; }
    public List<string> EnabledFeatures { get; set; }
    public Dictionary<string, int> Limits { get; set; }
}

[DynamoDbTable("configurations")]
public partial class Configuration
{
    [PartitionKey]
    [DynamoDbAttribute("config_id")]
    public string ConfigId { get; set; }
    
    [DynamoDbAttribute("version")]
    public int Version { get; set; }
    
    [DynamoDbAttribute("config")]
    [JsonBlob]
    public AppConfiguration Config { get; set; }
}

// Configure JSON serialization with Newtonsoft.Json
var options = new FluentDynamoDbOptions()
    .WithNewtonsoftJson();  // Uses default settings

// Or with custom settings
var customOptions = new FluentDynamoDbOptions()
    .WithNewtonsoftJson(new JsonSerializerSettings
    {
        NullValueHandling = NullValueHandling.Ignore,
        Formatting = Formatting.None
    });

var configTable = new ConfigurationsTable(client, "configurations", options);

// Store configuration
var config = new Configuration
{
    ConfigId = "app-config",
    Version = 1,
    Config = new AppConfiguration
    {
        Settings = new Dictionary<string, string>
        {
            ["api_url"] = "https://api.example.com",
            ["timeout"] = "30"
        },
        EnabledFeatures = new List<string>
        {
            "feature_a",
            "feature_b"
        },
        Limits = new Dictionary<string, int>
        {
            ["max_requests"] = 1000,
            ["max_size"] = 10485760
        }
    }
};

await configTable.Configurations.Put(config).PutAsync();
```

## Blob Reference Examples

These examples store large data in S3 and keep only a reference in DynamoDB, using `[BlobStorage]` with the `BlobData<T>` wrapper. The `[BlobReference]` attribute was removed; see [Migration from [BlobReference]](../advanced-topics/AdvancedTypes.md#migration-from-blobreference).

### File Storage with S3

```csharp
// Install: dotnet add package Oproto.FluentDynamoDb.BlobStorage.S3
using Amazon.S3;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.BlobStorage.S3;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Requests.Extensions;

[DynamoDbTable("documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("doc_id")]
    public string DocumentId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("title")]
    public string Title { get; set; } = string.Empty;
    
    [BlobStorage]
    [DynamoDbAttribute("content_ref")]
    public BlobData<byte[]> Content { get; set; } = default!;
    
    [DynamoDbAttribute("size")]
    public long Size { get; set; }
}

// Setup: the bucket and key prefix belong to the blob provider
var s3Client = new AmazonS3Client();
var blobProvider = new S3BlobProvider(s3Client, "my-documents", "docs");
var options = new FluentDynamoDbOptions()
    .WithBlobStorage(blobProvider);
var table = new DocumentsTable(client, "documents", options);

// Save document
var document = new Document
{
    DocumentId = "doc-001",
    Title = "Important Document",
    Content = BlobData<byte[]>.Create(File.ReadAllBytes("document.pdf")),
    Size = new FileInfo("document.pdf").Length
};

await table.Documents.Put(document).PutAsync();

// Load document - the eager-loaded content is available right away
var loaded = await table.Documents.Get("doc-001").GetItemAsync();
File.WriteAllBytes("downloaded.pdf", loaded.Content.Value);
```

### Image Storage

```csharp
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.BlobStorage;

[DynamoDbTable("images")]
public partial class Image
{
    [PartitionKey]
    [DynamoDbAttribute("image_id")]
    public string ImageId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    
    // Bucket "my-images" and key prefix "uploads" are set on the S3BlobProvider
    [BlobStorage]
    [DynamoDbAttribute("data_ref")]
    public BlobData<byte[]> Data { get; set; } = default!;
    
    [DynamoDbAttribute("metadata")]
    public Dictionary<string, string> Metadata { get; set; }
}

// Upload image
var image = new Image
{
    ImageId = Guid.NewGuid().ToString(),
    Name = "profile.jpg",
    Data = BlobData<byte[]>.Create(File.ReadAllBytes("profile.jpg")),
    Metadata = new Dictionary<string, string>
    {
        ["content_type"] = "image/jpeg",
        ["width"] = "800",
        ["height"] = "600"
    }
};
```

## Combined Examples

### Large JSON Object in S3

```csharp
using Amazon.S3;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.BlobStorage.S3;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.SystemTextJson;

public class ReportSection
{
    public string Heading { get; set; }
    public string Body { get; set; }
}

public class DetailedReport
{
    public string Title { get; set; }
    public DateTime GeneratedAt { get; set; }
    public List<ReportSection> Sections { get; set; }
    public Dictionary<string, object> Metadata { get; set; }
}

[DynamoDbTable("reports")]
public partial class Report
{
    [PartitionKey]
    [DynamoDbAttribute("report_id")]
    public string ReportId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    
    [DynamoDbAttribute("data_ref")]
    [BlobStorage]
    [JsonBlob]
    public BlobData<DetailedReport> Data { get; set; } = default!;
    
    [DynamoDbAttribute("ttl")]
    [TimeToLive]
    public DateTime? ExpiresAt { get; set; }
}

// Configure JSON serialization and blob storage
var s3Client = new AmazonS3Client();
var blobProvider = new S3BlobProvider(s3Client, "reports", "data");

var options = new FluentDynamoDbOptions()
    .WithSystemTextJson()
    .WithBlobStorage(blobProvider);

var reportTable = new ReportsTable(client, "reports", options);

// Create report that expires in 30 days
var report = new Report
{
    ReportId = "report-001",
    Name = "Monthly Sales Report",
    Data = BlobData<DetailedReport>.Create(new DetailedReport
    {
        Title = "Sales Report - January 2024",
        GeneratedAt = DateTime.UtcNow,
        Sections = new List<ReportSection>
        {
            new ReportSection { Heading = "Summary", Body = "Sales grew 12% over December" }
        },
        Metadata = new Dictionary<string, object>
        {
            ["total_sales"] = 125000.50m,
            ["transaction_count"] = 1543
        }
    }),
    ExpiresAt = DateTime.UtcNow.AddDays(30)
};

await reportTable.Reports.Put(report).PutAsync();

// The library will:
// 1. Serialize Data to JSON using configured serializer
// 2. Store JSON in S3 via blob provider
// 3. Store S3 reference in DynamoDB
// 4. Set TTL for automatic cleanup
```

### E-commerce Product with All Features

```csharp
using Amazon.S3;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.BlobStorage.S3;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.SystemTextJson;

public class Review
{
    public int Rating { get; set; }
    public string Comment { get; set; }
}

[DynamoDbEntity]
public partial class ProductDetails
{
    [DynamoDbAttribute("description")]
    public string Description { get; set; }
    
    [DynamoDbAttribute("specifications")]
    public Dictionary<string, string> Specifications { get; set; }
}

[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; }
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; }
    
    // Set for tags
    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags { get; set; }
    
    // Map for metadata
    [DynamoDbAttribute("metadata")]
    public Dictionary<string, string> Metadata { get; set; }
    
    // List for related products
    [DynamoDbAttribute("related_ids")]
    public List<string> RelatedProductIds { get; set; }
    
    // Nested map
    [DynamoDbAttribute("details")]
    [DynamoDbMap]
    public ProductDetails Details { get; set; }
    
    // JSON blob for complex data
    [DynamoDbAttribute("reviews")]
    [JsonBlob]
    public List<Review> Reviews { get; set; }
    
    // Blob reference for images
    [DynamoDbAttribute("image_ref")]
    [BlobStorage]
    public BlobData<byte[]> MainImage { get; set; } = default!;
    
    // TTL for temporary products
    [DynamoDbAttribute("ttl")]
    [TimeToLive]
    public DateTime? ExpiresAt { get; set; }
}

// Configure all providers
var s3Client = new AmazonS3Client();
var blobProvider = new S3BlobProvider(s3Client, "product-images", "uploads");

var options = new FluentDynamoDbOptions()
    .WithSystemTextJson()  // For [JsonBlob] properties
    .WithBlobStorage(blobProvider);  // For [BlobStorage] properties

var productTable = new ProductsTable(client, "products", options);

// Complete example
var product = new Product
{
    ProductId = "prod-001",
    Name = "Premium Widget",
    Tags = new HashSet<string> { "electronics", "featured", "sale" },
    Metadata = new Dictionary<string, string>
    {
        ["color"] = "blue",
        ["size"] = "large"
    },
    RelatedProductIds = new List<string> { "prod-002", "prod-003" },
    Details = new ProductDetails
    {
        Description = "High-quality widget",
        Specifications = new Dictionary<string, string>
        {
            ["weight"] = "2.5 lbs",
            ["dimensions"] = "10x8x3 inches"
        }
    },
    Reviews = new List<Review>
    {
        new Review { Rating = 5, Comment = "Excellent!" },
        new Review { Rating = 4, Comment = "Good value" }
    },
    MainImage = BlobData<byte[]>.Create(File.ReadAllBytes("product-image.jpg")),
    ExpiresAt = DateTime.UtcNow.AddDays(90) // Temporary listing
};

await productTable.Products.Put(product).PutAsync();
```

## See Also

- [Advanced Types Guide](../advanced-topics/AdvancedTypes.md)
- [Entity Definition](../core-features/EntityDefinition.md)
- [Expression Formatting](../core-features/ExpressionFormatting.md)
