# Advanced Types Migration Guide

This guide helps you migrate existing entities to use the advanced type system features in Oproto.FluentDynamoDb.

## Table of Contents

- [Prerequisites](#prerequisites)
- [Migration Strategies](#migration-strategies)
- [Step-by-Step Migration](#step-by-step-migration)
- [Handling Existing Data](#handling-existing-data)
- [Common Migration Scenarios](#common-migration-scenarios)
- [Rollback Strategies](#rollback-strategies)
- [Testing Your Migration](#testing-your-migration)

## Prerequisites

### Package Requirements

Before migrating, ensure you have the required packages:

```xml
<ItemGroup>
  <!-- Core library with advanced type support -->
  <PackageReference Include="Oproto.FluentDynamoDb" Version="0.3.0" />
  
  <!-- Attributes package (required for advanced types) -->
  <PackageReference Include="Oproto.FluentDynamoDb.Attributes" Version="0.3.0" />
  
  <!-- Optional: JSON serialization -->
  <PackageReference Include="Oproto.FluentDynamoDb.SystemTextJson" Version="0.3.0" />
  <!-- OR -->
  <PackageReference Include="Oproto.FluentDynamoDb.NewtonsoftJson" Version="0.3.0" />
  
  <!-- Optional: S3 blob storage -->
  <PackageReference Include="Oproto.FluentDynamoDb.BlobStorage.S3" Version="0.3.0" />
</ItemGroup>
```

### Understanding Backward Compatibility

Advanced types are **backward compatible** with existing data:
- New attributes are optional - existing items without them will load with null values
- Existing code continues to work unchanged
- You can migrate incrementally, one entity at a time

## Migration Strategies

### Strategy 1: Additive Migration (Recommended)

Add new advanced type properties without removing existing ones. This allows gradual migration with zero downtime.

**Pros:**
- Zero downtime
- Easy rollback
- Can test in production safely

**Cons:**
- Temporary data duplication
- Requires cleanup phase

### Strategy 2: In-Place Migration

Replace existing properties with advanced type equivalents. Requires data migration.

**Pros:**
- Clean final state
- No duplication

**Cons:**
- Requires careful planning
- May need downtime
- More complex rollback

### Strategy 3: Dual-Write Migration

Write to both old and new formats during transition period.

**Pros:**
- Safe migration
- Easy rollback

**Cons:**
- More complex code
- Higher write costs

## Step-by-Step Migration

### Phase 1: Add Advanced Type Properties

#### Example: Adding Tags as a Set

Before:

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; }
    
    // Old: Comma-separated string
    [DynamoDbAttribute("tags")]
    public string TagsString { get; set; }
}
```

After: add the new property and keep the old one temporarily:

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; }
    
    // Old: Keep for backward compatibility
    [DynamoDbAttribute("tags")]
    public string TagsString { get; set; }
    
    // New: Advanced type
    [DynamoDbAttribute("tags_set")]
    public HashSet<string> Tags { get; set; }
}
```

### Phase 2: Implement Dual-Write Logic

```csharp fixture=advanced-types-migration
public class ProductService
{
    private readonly ProductsTable _table;
    
    public ProductService(ProductsTable table)
    {
        _table = table;
    }
    
    public async Task SaveProductAsync(Product product)
    {
        // Write to both formats during migration
        if (product.Tags != null && product.Tags.Any())
        {
            // New format
            product.Tags = product.Tags;
            
            // Old format for backward compatibility
            product.TagsString = string.Join(",", product.Tags);
        }
        
        await _table.Products.PutAsync(product);
    }
    
    public async Task<Product?> GetProductAsync(string productId)
    {
        var product = await _table.Products.GetAsync(productId);
        
        if (product == null) return null;
        
        // Migrate on read if needed
        if (product.Tags == null && !string.IsNullOrEmpty(product.TagsString))
        {
            product.Tags = new HashSet<string>(
                product.TagsString.Split(',', StringSplitOptions.RemoveEmptyEntries));
        }
        
        return product;
    }
}
```

### Phase 3: Backfill Existing Data

```csharp fixture=advanced-types-migration
public class ProductMigrationService
{
    private readonly ProductsTable _table;
    
    public ProductMigrationService(ProductsTable table)
    {
        _table = table;
    }
    
    public async Task MigrateAllProductsAsync()
    {
        var hasMore = true;
        Dictionary<string, AttributeValue>? lastKey = null;
        int migratedCount = 0;
        
        while (hasMore)
        {
            var scan = _table.Products.Scan()
                .Take(100);
            
            if (lastKey != null)
            {
                scan = scan.StartAt(lastKey);
            }
            
            var products = await scan.ToListAsync();
            
            foreach (var product in products)
            {
                if (await MigrateProductAsync(product))
                {
                    migratedCount++;
                }
            }
            
            // Access pagination key via builder.Response
            lastKey = scan.Response?.LastEvaluatedKey;
            hasMore = lastKey != null && lastKey.Count > 0;
            
            Console.WriteLine($"Migrated {migratedCount} products...");
        }
        
        Console.WriteLine($"Migration complete. Total: {migratedCount} products");
    }
    
    private async Task<bool> MigrateProductAsync(Product product)
    {
        // Skip if already migrated
        if (product.Tags != null && product.Tags.Any())
        {
            return false;
        }
        
        // Skip if no data to migrate
        if (string.IsNullOrEmpty(product.TagsString))
        {
            return false;
        }
        
        // Migrate tags
        product.Tags = new HashSet<string>(
            product.TagsString.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Trim()));
        
        // Save migrated product
        await _table.Products.PutAsync(product);
        
        return true;
    }
}
```

### Phase 4: Update Application Code

Before, using the old string format:

```csharp fixture=advanced-types-migration
var products = await _table.Products.Query()
    .Where(x => x.ProductId == "PRODUCT")
    .ToListAsync();

foreach (var product in products)
{
    var tags = product.TagsString?.Split(',') ?? Array.Empty<string>();
    if (tags.Contains("sale"))
    {
        // Process sale items
    }
}
```

After, using the new set format:

```csharp fixture=advanced-types-migration
var products = await _table.Products.Query()
    .Where(x => x.ProductId == "PRODUCT")
    .ToListAsync();

foreach (var product in products)
{
    if (product.Tags?.Contains("sale") == true)
    {
        // Process sale items
    }
}

// Or use DynamoDB set operations with filter
var saleProducts = await _table.Products.Query()
    .Where(x => x.ProductId == "PRODUCT")
    .WithFilter(x => x.Tags.Contains("sale"))
    .ToListAsync();
```

### Phase 5: Remove Old Properties

After all data is migrated and application code updated:

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; }
    
    // Old property removed
    // [DynamoDbAttribute("tags")]
    // public string TagsString { get; set; }
    
    // Rename attribute to use original name
    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags { get; set; }
}
```

**Note**: If you want to reuse the original attribute name, you'll need to:
1. Remove the old attribute from all items
2. Update the entity definition
3. Redeploy

## Handling Existing Data

### Null Handling

Existing items without new attributes will load with null values:

```csharp fixture=advanced-types-migration
var product = await _table.Products.GetAsync("old-product");

// For old items, Tags will be null
if (product?.Tags == null)
{
    product!.Tags = new HashSet<string>();
}

// Or use null-coalescing
var tags = product?.Tags ?? new HashSet<string>();
```

### Default Values

Provide defaults for missing attributes:

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    
    private HashSet<string> _tags;
    
    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags
    {
        get => _tags ??= new HashSet<string>();
        set => _tags = value;
    }
}
```

### Conditional Updates

Only update if the new attribute doesn't exist:

```csharp fixture=advanced-types-migration
var newTags = new HashSet<string> { "sale" };

await _table.Products.Update(productId)
    .Set(x => new ProductUpdateModel { Tags = newTags })
    .Where(x => x.Tags.AttributeNotExists())
    .UpdateAsync();
```

## Common Migration Scenarios

### Scenario 1: String to Set Migration

```csharp
// Before: Comma-separated string
[DynamoDbAttribute("categories")]
public string Categories { get; set; }
```

After: a string set. As in Phase 1, the set is stored under a new attribute name while the old string stays readable (`CategoriesOld`), so the migration code can convert it:

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    
    // Old: Comma-separated string
    [DynamoDbAttribute("categories")]
    public string? CategoriesOld { get; set; }
    
    // New: String set
    [DynamoDbAttribute("categories_set")]
    public HashSet<string>? Categories { get; set; }
}

// Migration code
public static class CategoryMigration
{
    public static void MigrateCategories(Product product)
    {
        if (product.Categories == null && !string.IsNullOrEmpty(product.CategoriesOld))
        {
            product.Categories = new HashSet<string>(
                product.CategoriesOld.Split(',')
                    .Select(c => c.Trim())
                    .Where(c => !string.IsNullOrEmpty(c)));
        }
    }
}
```

### Scenario 2: JSON String to Map Migration

```csharp
// Before: JSON string
[DynamoDbAttribute("metadata")]
public string MetadataJson { get; set; }
```

After: a dictionary, stored under a new attribute name while the old JSON string stays readable (`MetadataJson`):

```csharp
using System.Text.Json;
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    
    // Old: JSON string
    [DynamoDbAttribute("metadata")]
    public string? MetadataJson { get; set; }
    
    // New: Dictionary
    [DynamoDbAttribute("metadata_map")]
    public Dictionary<string, string>? Metadata { get; set; }
}

// Migration code
public static class MetadataMigration
{
    public static void MigrateMetadata(Product product)
    {
        if (product.Metadata == null && !string.IsNullOrEmpty(product.MetadataJson))
        {
            product.Metadata = JsonSerializer.Deserialize<Dictionary<string, string>>(
                product.MetadataJson);
        }
    }
}
```

### Scenario 3: Adding TTL to Existing Table

```csharp
// Before: No expiration
[DynamoDbTable("sessions")]
public partial class Session
{
    [PartitionKey]
    [DynamoDbAttribute("session_id")]
    public string SessionId { get; set; } = string.Empty;
}
```

After: with TTL. The migration code scans the table, so the entity is marked `[Scannable]`:

```csharp
[DynamoDbTable("sessions")]
[Scannable]
public partial class Session
{
    [PartitionKey]
    [DynamoDbAttribute("session_id")]
    public string SessionId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("ttl")]
    [TimeToLive]
    public DateTime? ExpiresAt { get; set; }
}

// Migration: Add TTL to existing sessions
public class SessionMigration
{
    public async Task AddTtlToExistingSessions(SessionsTable table, TimeSpan sessionDuration)
    {
        var sessions = await table.Sessions.Scan().ToListAsync();
        
        foreach (var session in sessions)
        {
            if (session.ExpiresAt == null)
            {
                await table.Sessions.Update(session.SessionId)
                    .Set(x => new SessionUpdateModel { ExpiresAt = DateTime.UtcNow.Add(sessionDuration) })
                    .UpdateAsync();
            }
        }
    }
}

// Don't forget to enable TTL on the table
// aws dynamodb update-time-to-live \
//     --table-name sessions \
//     --time-to-live-specification "Enabled=true, AttributeName=ttl"
```

### Scenario 4: Moving Large Data to S3

```csharp
// Before: Large data in DynamoDB
[DynamoDbAttribute("content")]
public string Content { get; set; }
```

After: a reference to S3. `[BlobStorage]` with `BlobData<T>` replaces the removed `[BlobReference]` (see [Advanced Types](../advanced-topics/AdvancedTypes.md#external-blob-storage)). The old string stays readable (`ContentOld`) until it is moved:

```csharp
using System.Text;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Providers.BlobStorage;
using Oproto.FluentDynamoDb.Requests.Extensions;

[DynamoDbTable("documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string DocumentId { get; set; } = string.Empty;
    
    // Old: Large data in DynamoDB
    [DynamoDbAttribute("content")]
    public string? ContentOld { get; set; }
    
    // New: Reference to S3
    [BlobStorage]
    [DynamoDbAttribute("content_ref")]
    public BlobData<byte[]>? Content { get; set; }
}

// Migration code
public class DocumentMigration
{
    public async Task MigrateToS3(DocumentsTable table, Document document)
    {
        if (!string.IsNullOrEmpty(document.ContentOld))
        {
            // Convert string to bytes
            var bytes = Encoding.UTF8.GetBytes(document.ContentOld);
            document.Content = BlobData<byte[]>.Create(bytes);
            
            // Saving uploads the data to S3 through the configured blob provider
            await table.Documents.PutAsync(document);
            
            // Optionally remove old attribute
            await table.Documents.Update(document.DocumentId)
                .Set(x => new DocumentUpdateModel { ContentOld = x.ContentOld.Remove() })
                .UpdateAsync();
        }
    }
}
```

## Rollback Strategies

### Strategy 1: Keep Old Attributes

The safest approach - keep old attributes during migration:

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    
    // Keep both during migration period
    [DynamoDbAttribute("tags_old")]
    public string TagsString { get; set; }
    
    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags { get; set; }
}

// If rollback needed, just deploy old code version
// Old code will ignore the new 'tags' attribute
```

### Strategy 2: Feature Flags

Use feature flags to control migration:

```csharp fixture=advanced-types-migration
public interface IFeatureFlags
{
    bool IsEnabled(string feature);
}

public class ProductService
{
    private readonly ProductsTable _table;
    private readonly IFeatureFlags _featureFlags;
    
    public ProductService(ProductsTable table, IFeatureFlags featureFlags)
    {
        _table = table;
        _featureFlags = featureFlags;
    }
    
    public async Task<Product?> GetProductAsync(string id)
    {
        var product = await _table.Products.GetAsync(id);
        
        if (product == null) return null;
        
        if (_featureFlags.IsEnabled("UseAdvancedTypes"))
        {
            return product; // Use new Tags property
        }
        else
        {
            // Fallback to old format
            product.TagsString = string.Join(",", product.Tags ?? new HashSet<string>());
            return product;
        }
    }
}
```

### Strategy 3: Versioned Entities

Maintain multiple entity versions:

```csharp
public interface IProduct
{
    string ProductId { get; }
}

// V1 entity
[DynamoDbTable("products")]
public partial class ProductV1 : IProduct
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("tags")]
    public string TagsString { get; set; }
}

// V2 entity
[DynamoDbTable("products", IsDefault = true)]
public partial class ProductV2 : IProduct
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags { get; set; }
}

// Service layer handles version
public class ProductService
{
    private readonly ProductsTable _table;
    
    public ProductService(ProductsTable table)
    {
        _table = table;
    }
    
    public async Task<IProduct?> GetProductAsync(string id, int version = 2)
    {
        if (version == 1)
        {
            return await _table.ProductV1s.GetAsync(id);
        }
        else
        {
            return await _table.ProductV2s.GetAsync(id);
        }
    }
}
```

## Testing Your Migration

### Unit Tests

```csharp fixture=advanced-types-migration
using Xunit;

// Applies the Phase 3 migration to one product in memory
static void MigrateProduct(Product product)
{
    if (string.IsNullOrEmpty(product.TagsString))
    {
        return;
    }
    product.Tags = new HashSet<string>(
        product.TagsString.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim()));
}

[Fact]
public void Migration_ConvertsStringToSet_Correctly()
{
    // Arrange
    var product = new Product
    {
        ProductId = "test-1",
        TagsString = "tag1,tag2,tag3"
    };
    
    // Act
    MigrateProduct(product);
    
    // Assert
    Assert.Equal(3, product.Tags!.Count);
    Assert.Contains("tag1", product.Tags);
    Assert.Contains("tag2", product.Tags);
    Assert.Contains("tag3", product.Tags);
}

[Fact]
public void Migration_HandlesEmptyString_Correctly()
{
    // Arrange
    var product = new Product
    {
        ProductId = "test-1",
        TagsString = ""
    };
    
    // Act
    MigrateProduct(product);
    
    // Assert
    Assert.True(product.Tags is null or { Count: 0 });
}
```

### Integration Tests

```csharp fixture=advanced-types-migration
using Xunit;

// Applies the Phase 3 migration to one product in memory
static void MigrateProduct(Product product)
{
    if (string.IsNullOrEmpty(product.TagsString))
    {
        return;
    }
    product.Tags = new HashSet<string>(
        product.TagsString.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim()));
}

[Fact]
public async Task Migration_RoundTrip_PreservesData()
{
    // Arrange - Create old format item
    var oldProduct = new Product
    {
        ProductId = "test-1",
        TagsString = "tag1,tag2"
    };
    
    await _table.Products.PutAsync(oldProduct);
    
    // Act - Migrate
    var loaded = await _table.Products.GetAsync("test-1");
    
    MigrateProduct(loaded!);
    
    await _table.Products.PutAsync(loaded);
    
    // Assert - Verify new format
    var migrated = await _table.Products.GetAsync("test-1");
    
    Assert.Equal(2, migrated!.Tags!.Count);
    Assert.Contains("tag1", migrated.Tags);
}
```

### Load Testing

```csharp fixture=advanced-types-migration
public async Task LoadTestMigration()
{
    var stopwatch = System.Diagnostics.Stopwatch.StartNew();
    var tasks = new List<Task>();
    
    for (int i = 0; i < 1000; i++)
    {
        tasks.Add(MigrateProductAsync($"prod-{i}"));
    }
    
    await Task.WhenAll(tasks);
    
    stopwatch.Stop();
    Console.WriteLine($"Migrated 1000 products in {stopwatch.ElapsedMilliseconds}ms");
}

// Loads one product and runs the migration from Phase 3 on it
private async Task MigrateProductAsync(string productId)
{
    var product = await _table.Products.GetAsync(productId);
    
    if (product?.TagsString != null)
    {
        product.Tags = new HashSet<string>(product.TagsString.Split(','));
        await _table.Products.PutAsync(product);
    }
}
```

## Best Practices

1. **Test in Non-Production First**: Always test migration in dev/staging environments

2. **Monitor During Migration**: Watch CloudWatch metrics for errors and throttling

3. **Migrate in Batches**: Don't try to migrate all data at once
   ```csharp
   // Process in batches with delays
   const int totalBatches = 10;
   const int batchSize = 100;

   for (int batch = 0; batch < totalBatches; batch++)
   {
       await MigrateBatchAsync(batch, batchSize);
       await Task.Delay(TimeSpan.FromSeconds(1)); // Rate limiting
   }

   // Your migration logic for one batch
   Task MigrateBatchAsync(int batch, int size) => Task.CompletedTask;
   ```

4. **Keep Audit Trail**: Log all migrations
   ```csharp fixture=advanced-types-migration
   using Microsoft.Extensions.Logging;

   _logger.LogInformation(
       "Migrated product {ProductId} from {OldFormat} to {NewFormat}",
       product.ProductId,
       "string",
       "HashSet<string>");
   ```

5. **Plan for Rollback**: Always have a rollback plan before starting

6. **Communicate Changes**: Inform team members about migration timeline

## See Also

- [Advanced Types Guide](../advanced-topics/AdvancedTypes.md)
- [Advanced Types Examples](../examples/AdvancedTypesExamples.md)
- [Attribute Reference](./AttributeReference.md)
