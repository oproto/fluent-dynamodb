---
title: "Manual Patterns"
category: "advanced-topics"
order: 5
keywords: ["manual", "lower-level", "WithValue", "WithAttribute", "DynamicTable", "dynamic"]
related: ["../core-features/BasicOperations.md", "../core-features/QueryingData.md", "../core-features/ExpressionFormatting.md"]
---

[Documentation](../README.md) > [Advanced Topics](README.md) > Manual Patterns

# Manual Patterns

[Previous: Performance Optimization](PerformanceOptimization.md)

---

This guide covers lower-level manual patterns for scenarios where lambda expressions or format strings may not be suitable. 

> **API Style Priority**: For most use cases, use **lambda expressions (preferred)** or **format strings (alternative)**. Manual patterns are the third option, appropriate only for specific scenarios like dynamic queries or legacy code migration.

## Introduction

### When to Use Manual Patterns

Manual patterns may be appropriate for:

- **Dynamic table names** - Table names determined at runtime
- **Dynamic schema** - Properties not known at compile time
- **Legacy code migration** - Gradual adoption of source generation
- **Complex dynamic queries** - Queries built from user input
- **Prototyping** - Quick experimentation without entity definitions

### Recommended Approach Reminder

For production code, **lambda expressions are preferred**, with **format strings as an alternative**. Manual patterns are the third option for specific scenarios.

```csharp
// ✅ PREFERRED: Lambda expressions - type-safe with IntelliSense
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}

var table = new UsersTable(client, "users");

var users = await table.Users
    .Query(x => x.UserId == User.Keys.Pk("user123"))
    .ToListAsync();

// ✅ ALTERNATIVE: Format strings - concise with placeholders
var usersByFormat = await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .ToListAsync();

// ⚠️ EXPLICIT CONTROL: Manual patterns - for specific scenarios (this guide)
var usersByManual = await table.Users.Query()
    .Where("#pk = :pk")
    .WithAttribute("#pk", "pk")
    .WithValue(":pk", User.Keys.Pk("user123"))
    .ToListAsync();
```

**Benefits of Lambda Expressions (Preferred):**
- Compile-time type checking
- IntelliSense support
- Refactoring safety
- Automatic parameter generation

**Benefits of Format Strings (Alternative):**
- Concise syntax
- Automatic parameter generation
- Supports all DynamoDB features

**When Manual Patterns Are Appropriate:**
- Dynamic table names
- Dynamic schema
- Legacy code migration
- Complex dynamic queries

See [Basic Operations](../core-features/BasicOperations.md) and [Querying Data](../core-features/QueryingData.md) for the preferred approaches.


## Manual Table Pattern

Use `DynamicTable` without source generation for dynamic scenarios. It replaces the removed `DynamoDbTableBase` for tables that have no entity class: items are `DynamicEntity` objects whose `DynamicFields` hold the raw `AttributeValue` map. See [DynamicTable](DynamicTable.md) for the full API.

### Basic Manual Table Usage

```csharp
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Storage;

var client = new AmazonDynamoDBClient();
var table = new DynamicTable(client, "users");

// Manual item construction
var item = new Dictionary<string, AttributeValue>
{
    ["pk"] = new AttributeValue { S = "USER#user123" },
    ["email"] = new AttributeValue { S = "john@example.com" },
    ["name"] = new AttributeValue { S = "John Doe" },
    ["age"] = new AttributeValue { N = "30" },
    ["isActive"] = new AttributeValue { BOOL = true }
};

// Put item
await table.PutAsync(new DynamicEntity { DynamicFields = new DynamicFieldCollection(item) });

// Get item (the partition key attribute is named "pk" unless you pass DynamicTableKeyOptions)
var response = await table.GetAsync(new AttributeValue { S = "USER#user123" });

// Manual deserialization
if (response != null)
{
    var userId = response.DynamicFields.GetRaw("pk")!.S;
    var email = response.DynamicFields.GetRaw("email")!.S;
    var name = response.DynamicFields.GetRaw("name")!.S;
    var age = int.Parse(response.DynamicFields.GetRaw("age")!.N);
    var isActive = response.DynamicFields.GetRaw("isActive")!.BOOL;

    Console.WriteLine($"User: {name}, Email: {email}, Age: {age}");
}
```

### Dynamic Table Names

```csharp
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Storage;

public class MultiTenantService
{
    private readonly IAmazonDynamoDB _client;

    public MultiTenantService(IAmazonDynamoDB client)
    {
        _client = client;
    }

    public async Task<DynamicEntity?> GetUserAsync(
        string tenantId,
        string userId)
    {
        // Table name determined at runtime
        var tableName = $"tenant-{tenantId}-users";
        var table = new DynamicTable(_client, tableName);

        return await table.GetAsync(new AttributeValue { S = $"USER#{userId}" });
    }
}
```

### Manual Field Name Tracking

```csharp
// Define field names as constants
public static class UserFields
{
    public const string PartitionKey = "pk";
    public const string Email = "email";
    public const string Name = "name";
    public const string Age = "age";
    public const string Status = "status";
    public const string CreatedAt = "createdAt";
}

// Use constants for consistency
var item = new Dictionary<string, AttributeValue>
{
    [UserFields.PartitionKey] = new AttributeValue { S = "USER#user123" },
    [UserFields.Email] = new AttributeValue { S = "john@example.com" },
    [UserFields.Name] = new AttributeValue { S = "John Doe" }
};
```

### Manual Model Conversion

```csharp
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Storage;

public class User
{
    public string UserId { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Age { get; set; }
    public bool IsActive { get; set; }
}

public static class UserMapper
{
    public static Dictionary<string, AttributeValue> ToAttributeMap(User user)
    {
        return new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = $"USER#{user.UserId}" },
            ["email"] = new AttributeValue { S = user.Email },
            ["name"] = new AttributeValue { S = user.Name },
            ["age"] = new AttributeValue { N = user.Age.ToString() },
            ["isActive"] = new AttributeValue { BOOL = user.IsActive }
        };
    }

    public static User FromAttributeMap(Dictionary<string, AttributeValue> item)
    {
        return new User
        {
            UserId = item["pk"].S.Replace("USER#", ""),
            Email = item["email"].S,
            Name = item["name"].S,
            Age = int.Parse(item["age"].N),
            IsActive = item["isActive"].BOOL ?? false
        };
    }
}

// Usage
var table = new DynamicTable(client, "users");

var user = new User
{
    UserId = "user123",
    Email = "john@example.com",
    Name = "John Doe",
    Age = 30,
    IsActive = true
};

await table.PutAsync(new DynamicEntity
{
    DynamicFields = new DynamicFieldCollection(UserMapper.ToAttributeMap(user))
});

var response = await table.GetAsync(new AttributeValue { S = "USER#user123" });

var retrievedUser = UserMapper.FromAttributeMap(
    response!.DynamicFields.ToDictionary(field => field.Key, field => field.Value));
```


## Manual Scan Implementation

For tables without source generation, `DynamicTable` provides `Scan()`, and you can also build a `ScanRequestBuilder<DynamicEntity>` yourself:

### When to Use Manual Scan Implementation

Manual scan implementation is appropriate when:

- **No source generation** - Working without the source generator
- **Dynamic table scenarios** - Table names determined at runtime
- **Custom table classes** - Wrapping `DynamicTable` with custom logic
- **Legacy code** - Maintaining existing code without refactoring

### Basic Manual Scan Implementation

```csharp
using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Storage;

public class UsersTable
{
    private readonly DynamicTable _table;

    public UsersTable(IAmazonDynamoDB client, string tableName)
    {
        _table = new DynamicTable(client, tableName);
    }

    // Parameterless scan method
    public ScanRequestBuilder<DynamicEntity> Scan() => _table.Scan();

    // Expression-based scan method with filter
    public ScanRequestBuilder<DynamicEntity> Scan(string filterExpression, params object[] values)
    {
        var builder = Scan();
        return WithFilterExpressionExtensions.WithFilter(builder, filterExpression, values);
    }
}

// Usage
var table = new UsersTable(client, "users");

// Parameterless scan
var allUsers = await table.Scan()
    .ToListAsync();

// Scan with filter
var activeUsers = await table.Scan("status = {0}", "active")
    .ToListAsync();

// Scan with complex filter
var recentUsers = await table.Scan()
    .WithFilter("createdAt > {0} AND accountType = {1}",
        DateTime.UtcNow.AddDays(-30),
        "PREMIUM")
    .ToListAsync();
```

### Manual Scan with DynamicTable

If you don't want to create a custom table class, use `DynamicTable` directly, or construct the scan builder yourself:

```csharp
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Storage;

var table = new DynamicTable(client, "users");

// Scan through the table
var users = await table.Scan()
    .WithFilter("status = {0}", "active")
    .ToListAsync();

// Create the scan builder directly
var scanBuilder = new ScanRequestBuilder<DynamicEntity>(client).ForTable("users");

var activeUsers = await scanBuilder
    .WithFilter("status = {0}", "active")
    .ToListAsync();
```

### When Manual Implementation is Appropriate

**Use manual implementation when:**

1. **Dynamic table names** - Table name varies at runtime
   ```csharp
   public class MultiTenantTable
   {
       private readonly DynamicTable _table;

       public MultiTenantTable(IAmazonDynamoDB client, string tenantId)
       {
           _table = new DynamicTable(client, $"tenant-{tenantId}-data");
       }

       public ScanRequestBuilder<DynamicEntity> Scan() => _table.Scan();
   }
   ```

2. **Custom table logic** - Adding business logic to table operations
   ```csharp
   public interface IAuditLogger
   {
       void LogScanOperation(string tableName);
   }

   public class AuditedUsersTable
   {
       private readonly DynamicTable _table;
       private readonly IAuditLogger _auditLogger;

       public AuditedUsersTable(DynamicTable table, IAuditLogger auditLogger)
       {
           _table = table;
           _auditLogger = auditLogger;
       }

       public ScanRequestBuilder<DynamicEntity> Scan()
       {
           _auditLogger.LogScanOperation(_table.Name);
           return _table.Scan();
       }
   }
   ```

3. **Legacy code maintenance** - Existing code without source generation
   ```csharp
   // Existing table class without [Scannable] attribute
   public class LegacyTable
   {
       private readonly DynamicTable _table;

       public LegacyTable(IAmazonDynamoDB client)
       {
           _table = new DynamicTable(client, "legacy");
       }

       // Add scan support without refactoring to use source generation
       public ScanRequestBuilder<DynamicEntity> Scan() => _table.Scan();
   }
   ```

### Comparison: Manual vs Source Generation

**Manual Implementation:**
```csharp
public class UsersTable
{
    private readonly DynamicTable _table;

    public UsersTable(IAmazonDynamoDB client, string tableName)
    {
        _table = new DynamicTable(client, tableName);
    }

    public ScanRequestBuilder<DynamicEntity> Scan() => _table.Scan();

    public ScanRequestBuilder<DynamicEntity> Scan(string filterExpression, params object[] values)
    {
        var builder = Scan();
        return WithFilterExpressionExtensions.WithFilter(builder, filterExpression, values);
    }
}
```

**Source Generation (Recommended):**
```csharp
[DynamoDbTable("users")]
[Scannable]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}

// The generated table class (UsersTable) has a Users accessor with Scan() methods
var table = new UsersTable(client, "users");
var activeUsers = await table.Users.Scan()
    .WithFilter(x => x.Status == "active")
    .ToListAsync();
```

**Benefits of Source Generation:**
- No boilerplate code to write
- Consistent implementation across all tables
- Automatic updates when library patterns change
- Compile-time validation

**When Manual is Better:**
- Dynamic table names
- Custom business logic
- No access to source generator
- Gradual migration scenarios


## Manual Parameter Binding

Use `.WithValue()` and `.WithAttribute()` for manual parameter binding:

### Basic Parameter Binding

```csharp fixture=manual-patterns
// Manual parameter binding with .WithValue()
var response = await table.Users.Query()
    .Where("pk = :pk")
    .WithFilter("createdAt > :minDate")
    .WithValue(":pk", "USER#user123")
    .WithValue(":minDate", DateTime.UtcNow.AddDays(-7).ToString("o"))
    .ToListAsync();

// Compare with expression formatting (recommended)
var users = await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"{User.Fields.CreatedAt} > {{0:o}}", DateTime.UtcNow.AddDays(-7))
    .ToListAsync();
```

### Reserved Word Handling

```csharp fixture=manual-patterns
// Manual attribute name mapping for reserved words
var response = await table.Users.Query()
    .Where("pk = :pk")
    .WithFilter("#status = :status")
    .WithAttribute("#status", "status")  // "status" is a reserved word
    .WithValue(":pk", "USER#user123")
    .WithValue(":status", "active")
    .ToListAsync();

// Compare with lambda expressions (preferred)
var users = await table.Users.Query(x => x.UserId == User.Keys.Pk("user123"))
    .WithFilter(x => x.Status == "active")
    .ToListAsync();
// Lambda expressions alias attribute names automatically

// Format strings do not alias attribute names: declare the alias yourself
var usersByFormat = await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter("#status = {0}", "active")
    .WithAttribute("#status", User.Fields.Status)
    .ToListAsync();
```

### Complex Filter Expressions

```csharp fixture=manual-patterns
// Manual: Complex filter with multiple parameters
var response = await table.Users.Query()
    .Where("pk = :pk")
    .WithFilter("#status = :status AND #age > :minAge AND contains(#email, :domain)")
    .WithAttribute("#status", "status")
    .WithAttribute("#age", "age")
    .WithAttribute("#email", "email")
    .WithValue(":pk", "USER#user123")
    .WithValue(":status", "active")
    .WithValue(":minAge", 18)
    .WithValue(":domain", "@example.com")
    .ToListAsync();

// Compare with expression formatting (recommended)
var users = await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .WithFilter($"#status = {{0}} AND {User.Fields.Age} > {{1}} AND contains({User.Fields.Email}, {{2}})",
                "active", 18, "@example.com")
    .WithAttribute("#status", User.Fields.Status)
    .ToListAsync();
```

### Update Expressions

```csharp fixture=manual-patterns
// Manual: Update expression
await table.Users.Update(User.Keys.Pk("user123"))
    .Set("SET #name = :name, #age = :age, #updatedAt = :updatedAt")
    .WithAttribute("#name", "name")
    .WithAttribute("#age", "age")
    .WithAttribute("#updatedAt", "updatedAt")
    .WithValue(":name", "Jane Doe")
    .WithValue(":age", 31)
    .WithValue(":updatedAt", DateTime.UtcNow.ToString("o"))
    .UpdateAsync();

// Compare with expression formatting (recommended)
await table.Users.Update(User.Keys.Pk("user123"))
    .Set($"SET #name = {{0}}, {User.Fields.Age} = {{1}}, {User.Fields.UpdatedAt} = {{2:o}}",
         "Jane Doe", 31, DateTime.UtcNow)
    .WithAttribute("#name", User.Fields.Name)
    .UpdateAsync();
```

### Condition Expressions

```csharp fixture=manual-patterns
// Manual: Conditional put
await table.Users.Put(user)
    .Where("attribute_not_exists(pk) OR #version < :newVersion")
    .WithAttribute("#version", "version")
    .WithValue(":newVersion", 2)
    .PutAsync();

// Compare with expression formatting (recommended)
await table.Users.Put(user)
    .Where($"attribute_not_exists({User.Fields.UserId}) OR {User.Fields.Version} < {{0}}", 2)
    .PutAsync();
```

## When Manual Patterns Might Be Necessary

### Dynamic Query Building

```csharp
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Storage;

public class DynamicQueryService
{
    private readonly DynamicTable _table;

    public DynamicQueryService(DynamicTable table)
    {
        _table = table;
    }

    public async Task<List<DynamicEntity>> SearchUsersAsync(
        Dictionary<string, AttributeValue> filters)
    {
        var query = _table.Query()
            .Where("pk = :pk")
            .WithValue(":pk", "USER#");

        // Build filter expression dynamically
        var filterParts = new List<string>();
        var paramIndex = 0;

        foreach (var (field, value) in filters)
        {
            var paramName = $":param{paramIndex}";
            var attrName = $"#attr{paramIndex}";

            filterParts.Add($"{attrName} = {paramName}");
            query = query
                .WithAttribute(attrName, field)
                .WithValues(values => values[paramName] = value);

            paramIndex++;
        }

        if (filterParts.Any())
        {
            query = query.WithFilter(string.Join(" AND ", filterParts));
        }

        return await query.ToListAsync();
    }
}

// Usage
var service = new DynamicQueryService(new DynamicTable(client, "users"));

var filters = new Dictionary<string, AttributeValue>
{
    ["status"] = new AttributeValue { S = "active" },
    ["age"] = new AttributeValue { N = "25" },
    ["country"] = new AttributeValue { S = "US" }
};

var results = await service.SearchUsersAsync(filters);
```

### Runtime Schema Discovery

```csharp
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Storage;

public class SchemaDiscoveryService
{
    private readonly IAmazonDynamoDB _client;

    public SchemaDiscoveryService(IAmazonDynamoDB client)
    {
        _client = client;
    }

    public async Task<DynamicEntity?> GetItemAsync(
        string tableName,
        Dictionary<string, string> keys)
    {
        var table = new DynamicTable(_client, tableName);

        // Add keys dynamically
        var key = new Dictionary<string, AttributeValue>();
        foreach (var (keyName, keyValue) in keys)
        {
            key[keyName] = new AttributeValue { S = keyValue };
        }

        return await table.GetAsync(new GetItemRequest { TableName = tableName, Key = key });
    }
}

// Usage
var service = new SchemaDiscoveryService(client);

var item = await service.GetItemAsync(
    "users",
    new Dictionary<string, string>
    {
        ["pk"] = "USER#user123",
        ["sk"] = "PROFILE"
    });
```

### Migration Scenarios

```csharp fixture=manual-patterns
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Storage;

public class MigrationService
{
    private readonly DynamicTable _dynamicTable;
    private readonly UsersTable _table;

    public MigrationService(DynamicTable dynamicTable, UsersTable table)
    {
        _dynamicTable = dynamicTable;
        _table = table;
    }

    // Old approach (manual)
    public async Task<DynamicEntity?> GetUserOldWayAsync(string userId)
    {
        return await _dynamicTable.GetAsync(new AttributeValue { S = $"USER#{userId}" });
    }

    // New approach (source generation)
    public async Task<User?> GetUserNewWayAsync(string userId)
    {
        return await _table.Users.Get(User.Keys.Pk(userId)).GetItemAsync();
    }

    // Gradual migration: Support both
    public async Task<object?> GetUserAsync(string userId, bool useNewApproach = true)
    {
        if (useNewApproach)
        {
            return await GetUserNewWayAsync(userId);
        }
        else
        {
            return await GetUserOldWayAsync(userId);
        }
    }
}
```


## Examples for Dynamic Scenarios

### Example 1: Multi-Tenant Dynamic Tables

```csharp
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Storage;

public class MultiTenantRepository
{
    private readonly IAmazonDynamoDB _client;

    public MultiTenantRepository(IAmazonDynamoDB client)
    {
        _client = client;
    }

    public async Task<DynamicEntity?> GetItemAsync(
        string tenantId,
        string entityType,
        string entityId)
    {
        // Table name varies by tenant
        var tableName = $"tenant-{tenantId}-data";
        var table = new DynamicTable(_client, tableName);

        // Key format varies by entity type
        var pk = $"{entityType.ToUpper()}#{entityId}";

        return await table.GetAsync(new AttributeValue { S = pk });
    }

    public async Task PutItemAsync(
        string tenantId,
        string entityType,
        Dictionary<string, object> data)
    {
        var tableName = $"tenant-{tenantId}-data";
        var table = new DynamicTable(_client, tableName);

        // Convert data to AttributeValue dictionary
        var item = new Dictionary<string, AttributeValue>();

        foreach (var (key, value) in data)
        {
            item[key] = ConvertToAttributeValue(value);
        }

        await table.PutAsync(new DynamicEntity { DynamicFields = new DynamicFieldCollection(item) });
    }

    private AttributeValue ConvertToAttributeValue(object value)
    {
        return value switch
        {
            string s => new AttributeValue { S = s },
            int i => new AttributeValue { N = i.ToString() },
            long l => new AttributeValue { N = l.ToString() },
            decimal d => new AttributeValue { N = d.ToString() },
            bool b => new AttributeValue { BOOL = b },
            DateTime dt => new AttributeValue { S = dt.ToString("o") },
            List<string> list => new AttributeValue { SS = list },
            _ => throw new ArgumentException($"Unsupported type: {value.GetType()}")
        };
    }
}
```

### Example 2: Generic Repository Pattern

```csharp
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Storage;

public class GenericDynamoDbRepository<T> where T : class
{
    private readonly DynamicTable _table;
    private readonly Func<T, Dictionary<string, AttributeValue>> _toAttributeMap;
    private readonly Func<Dictionary<string, AttributeValue>, T> _fromAttributeMap;
    private readonly Func<T, string> _getPartitionKey;

    public GenericDynamoDbRepository(
        DynamicTable table,
        Func<T, Dictionary<string, AttributeValue>> toAttributeMap,
        Func<Dictionary<string, AttributeValue>, T> fromAttributeMap,
        Func<T, string> getPartitionKey)
    {
        _table = table;
        _toAttributeMap = toAttributeMap;
        _fromAttributeMap = fromAttributeMap;
        _getPartitionKey = getPartitionKey;
    }

    public async Task<T?> GetAsync(string partitionKey)
    {
        var response = await _table.GetAsync(new AttributeValue { S = partitionKey });

        return response != null ? _fromAttributeMap(ToAttributeMap(response)) : null;
    }

    public async Task PutAsync(T entity)
    {
        var item = _toAttributeMap(entity);

        await _table.PutAsync(new DynamicEntity { DynamicFields = new DynamicFieldCollection(item) });
    }

    public async Task<List<T>> QueryAsync(string partitionKey)
    {
        var response = await _table.Query()
            .Where("pk = :pk")
            .WithValue(":pk", partitionKey)
            .ToListAsync();

        return response.Select(item => _fromAttributeMap(ToAttributeMap(item))).ToList();
    }

    private static Dictionary<string, AttributeValue> ToAttributeMap(DynamicEntity entity) =>
        entity.DynamicFields.ToDictionary(field => field.Key, field => field.Value);
}

// The model and mapper from "Manual Model Conversion" above (shortened)
public class User
{
    public string UserId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
}

public static class UserMapper
{
    public static Dictionary<string, AttributeValue> ToAttributeMap(User user) => new()
    {
        ["pk"] = new AttributeValue { S = $"USER#{user.UserId}" },
        ["name"] = new AttributeValue { S = user.Name }
    };

    public static User FromAttributeMap(Dictionary<string, AttributeValue> item) => new()
    {
        UserId = item["pk"].S.Replace("USER#", ""),
        Name = item["name"].S
    };
}

// Usage
var userRepository = new GenericDynamoDbRepository<User>(
    new DynamicTable(client, "users"),
    UserMapper.ToAttributeMap,
    UserMapper.FromAttributeMap,
    user => $"USER#{user.UserId}");

var user = await userRepository.GetAsync("USER#user123");
```

### Example 3: Query Builder for User Input

```csharp
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Requests;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Storage;

public class UserInputQueryBuilder
{
    private readonly DynamicTable _table;

    public UserInputQueryBuilder(DynamicTable table)
    {
        _table = table;
    }

    public async Task<List<DynamicEntity>> SearchAsync(
        string partitionKey,
        List<FilterCriteria> filters,
        string? sortOrder = null)
    {
        var query = _table.Query()
            .Where("pk = :pk")
            .WithValue(":pk", partitionKey);

        // Build filter expression from user input
        if (filters.Any())
        {
            var filterParts = new List<string>();

            for (int i = 0; i < filters.Count; i++)
            {
                var filter = filters[i];
                var attrName = $"#attr{i}";
                var paramName = $":val{i}";

                var expression = filter.Operator switch
                {
                    "=" => $"{attrName} = {paramName}",
                    ">" => $"{attrName} > {paramName}",
                    "<" => $"{attrName} < {paramName}",
                    "contains" => $"contains({attrName}, {paramName})",
                    "begins_with" => $"begins_with({attrName}, {paramName})",
                    _ => throw new ArgumentException($"Unsupported operator: {filter.Operator}")
                };

                filterParts.Add(expression);
                query = query
                    .WithAttribute(attrName, filter.FieldName)
                    .WithValues(values => values[paramName] = filter.Value);
            }

            query = query.WithFilter(string.Join(" AND ", filterParts));
        }

        // Apply sort order
        if (sortOrder == "desc")
        {
            query = query.ScanIndexForward(false);
        }

        return await query.ToListAsync();
    }
}

public class FilterCriteria
{
    public string FieldName { get; set; } = string.Empty;
    public string Operator { get; set; } = "=";
    public AttributeValue Value { get; set; } = new AttributeValue { S = string.Empty };
}

// Usage
var builder = new UserInputQueryBuilder(new DynamicTable(client, "users"));

var filters = new List<FilterCriteria>
{
    new() { FieldName = "status", Operator = "=", Value = new AttributeValue { S = "active" } },
    new() { FieldName = "age", Operator = ">", Value = new AttributeValue { N = "18" } },
    new() { FieldName = "email", Operator = "contains", Value = new AttributeValue { S = "@example.com" } }
};

var results = await builder.SearchAsync("USER#", filters, "desc");
```

## Mixing Approaches

You can mix all three API styles in the same codebase. Here's how they compare:

### Scenario 1: Generated Entity - All Three Styles

```csharp
// Entity with source generation
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
}

var table = new UsersTable(client, "users");

// 1. PREFERRED: Lambda expression - type-safe with IntelliSense
var response = await table.Users
    .Query(x => x.UserId == User.Keys.Pk("user123"))
    .ToListAsync();

// 2. ALTERNATIVE: Format string - concise with placeholders
var users = await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .ToListAsync();

// 3. EXPLICIT CONTROL: Manual - for complex scenarios
var usersByManual = await table.Users.Query()
    .Where("#pk = :pk")
    .WithAttribute("#pk", "pk")
    .WithValue(":pk", User.Keys.Pk("user123"))
    .ToListAsync();
```

### Scenario 2: Manual Table with Format Strings

When you don't have source generation, format strings are the preferred alternative:

```csharp
// Manual table (no entity class)
var table = new DynamicTable(client, "dynamic-table");

// Use format strings with manual field names (preferred for manual tables)
const string PK = "pk";
const string Status = "status";
const string CreatedAt = "createdAt";

var response = await table.Query()
    .Where($"{PK} = {{0}}", "USER#user123")
    .WithFilter($"{CreatedAt} > {{0:o}} AND #status = {{1}}",
           DateTime.UtcNow.AddDays(-7),
           "active")
    .WithAttribute("#status", Status)
    .ToListAsync();
```

### Scenario 3: Gradual Migration

```csharp fixture=manual-patterns
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Storage;

public class HybridUserService
{
    private readonly DynamicTable _dynamicTable;
    private readonly UsersTable _table;

    public HybridUserService(DynamicTable dynamicTable, UsersTable table)
    {
        _dynamicTable = dynamicTable;
        _table = table;
    }

    // Legacy method (manual)
    public async Task<DynamicEntity?> GetUserLegacyAsync(string userId)
    {
        return await _dynamicTable.GetAsync(new AttributeValue { S = $"USER#{userId}" });
    }

    // New method (source generation)
    public async Task<User?> GetUserAsync(string userId)
    {
        return await _table.Users.Get(User.Keys.Pk(userId)).GetItemAsync();
    }

    // Wrapper for gradual migration
    public async Task<object?> GetUserFlexibleAsync(string userId, bool useNewApproach)
    {
        return useNewApproach
            ? await GetUserAsync(userId)
            : await GetUserLegacyAsync(userId);
    }
}
```

## Performance Considerations

### API Style Comparison

**Lambda Expressions (Preferred):**
- Compile-time type checking
- IntelliSense support
- Refactoring safety
- Automatic parameter generation
- Best for production code

**Format Strings (Alternative):**
- Concise syntax
- Automatic parameter generation
- Good balance of flexibility and safety
- Suitable when lambda expressions aren't available

**Manual Patterns (Explicit Control):**
- Runtime overhead for parameter binding
- Manual serialization/deserialization
- More error-prone
- Harder to maintain
- Use only when necessary

**Recommendation:** Use lambda expressions (preferred) or format strings (alternative) for production code. Reserve manual patterns for dynamic queries, complex scenarios, or legacy code migration.

### Optimization Tips for Manual Patterns

```csharp
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Storage;

var table = new DynamicTable(client, "users");

// ✅ Good: Reuse AttributeValue objects
var activeStatus = new AttributeValue { S = "active" };

for (int i = 0; i < 1000; i++)
{
    await table.PutAsync(new DynamicEntity
    {
        DynamicFields = new DynamicFieldCollection(new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = $"USER#{i}" },
            ["status"] = activeStatus  // Reuse
        })
    });
}

// ❌ Avoid: Creating new objects repeatedly
for (int i = 0; i < 1000; i++)
{
    await table.PutAsync(new DynamicEntity
    {
        DynamicFields = new DynamicFieldCollection(new Dictionary<string, AttributeValue>
        {
            ["pk"] = new AttributeValue { S = $"USER#{i}" },
            ["status"] = new AttributeValue { S = "active" }  // New object each time
        })
    });
}
```

## Best Practices

### 1. Prefer Lambda Expressions, Then Format Strings

```csharp
// ✅ PREFERRED: Lambda expressions - type-safe with IntelliSense
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}

var table = new UsersTable(client, "users");

await table.Users
    .Query(x => x.UserId == User.Keys.Pk("user123"))
    .ToListAsync();

// ✅ ALTERNATIVE: Format strings - concise with placeholders
var users = await table.Users.Query()
    .Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123"))
    .ToListAsync();

// ⚠️ EXPLICIT CONTROL: Manual patterns - use only when necessary
var dynamicTable = new DynamicTable(client, "dynamic-table");
var dynamicUsers = await dynamicTable.Query()
    .Where("#pk = :pk")
    .WithAttribute("#pk", "pk")
    .WithValue(":pk", "USER#user123")
    .ToListAsync();
```

### 2. Use Constants for Field Names

```csharp
using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb.Storage;

// ✅ Good: Constants prevent typos
public static class Fields
{
    public const string PartitionKey = "pk";
    public const string Email = "email";
}

var keyOptions = new DynamicTableKeyOptions
{
    PartitionKeyName = Fields.PartitionKey,
    PartitionKeyType = ScalarAttributeType.S
};
var table = new DynamicTable(client, "users", keyOptions);
var response = await table.GetAsync("USER#user123");

// ❌ Avoid: String literals
var literalKeyOptions = new DynamicTableKeyOptions
{
    PartitionKeyName = "pk",  // Typo-prone
    PartitionKeyType = ScalarAttributeType.S
};
```

### 3. Validate User Input

```csharp
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Requests.Extensions;
using Oproto.FluentDynamoDb.Storage;

public class UserSearchService
{
    private readonly DynamicTable _table;

    public UserSearchService(DynamicTable table)
    {
        _table = table;
    }

    // ✅ Good: Validate and sanitize
    public async Task<List<DynamicEntity>> SearchAsync(
        string fieldName,
        string value)
    {
        // Validate field name against whitelist
        var allowedFields = new[] { "status", "age", "email" };
        if (!allowedFields.Contains(fieldName))
        {
            throw new ArgumentException($"Invalid field name: {fieldName}");
        }

        // Sanitize value
        value = value.Trim();

        return await _table.Query()
            .Where("pk = :pk")
            .WithValue(":pk", "USER#")
            .WithFilter($"#{fieldName} = :value")
            .WithAttribute($"#{fieldName}", fieldName)
            .WithValue(":value", value)
            .ToListAsync();
    }
}
```

### 4. Document Manual Patterns

```csharp
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Storage;

public class TenantDataService
{
    private readonly IAmazonDynamoDB _client;

    public TenantDataService(IAmazonDynamoDB client)
    {
        _client = client;
    }

    // ✅ Good: Document why manual pattern is used
    /// <summary>
    /// Uses manual pattern because table name is determined at runtime
    /// based on tenant ID. Source generation not applicable here.
    /// </summary>
    public async Task<DynamicEntity?> GetTenantDataAsync(
        string tenantId,
        string dataId)
    {
        var tableName = $"tenant-{tenantId}-data";
        var table = new DynamicTable(_client, tableName);

        return await table.GetAsync(new AttributeValue { S = dataId });
    }
}
```

## Next Steps

> **Recommendation**: For most use cases, use the preferred approaches documented in these guides:

- **[Basic Operations](../core-features/BasicOperations.md)** - Standard CRUD operations with all three API styles
- **[Querying Data](../core-features/QueryingData.md)** - Query patterns with lambda expressions (preferred)
- **[Expression Formatting](../core-features/ExpressionFormatting.md)** - Format string approach (alternative)
- **[Entity Definition](../core-features/EntityDefinition.md)** - Source generation setup for type-safe operations

---

[Previous: Performance Optimization](PerformanceOptimization.md) | [Next: Advanced Topics](README.md)

**See Also:**
- [Source Generator Guide](../SourceGeneratorGuide.md)
- [Attribute Reference](../reference/AttributeReference.md)
- [Troubleshooting](../reference/Troubleshooting.md)
