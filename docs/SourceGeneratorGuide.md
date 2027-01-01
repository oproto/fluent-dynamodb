---
title: "Source Generator Guide"
category: "guide"
order: 2
keywords: ["source generator", "code generation", "entities", "attributes"]
related: ["EntityDefinition.md", "FirstEntity.md", "BasicOperations.md"]
---

[Documentation](README.md) > Source Generator Guide

# Source Generator Guide

The Oproto.FluentDynamoDb source generator automatically creates entity mapping code, field constants, key builders, and type-safe async methods to reduce boilerplate and provide a more EF/LINQ-like experience.

> **Quick Links**: [Quick Start](getting-started/QuickStart.md) | [First Entity](getting-started/FirstEntity.md) | [Entity Definition](core-features/EntityDefinition.md)

## Getting Started

### 1. Install the Package

```bash
dotnet add package Oproto.FluentDynamoDb
```

The source generator is automatically included as an analyzer and will run during compilation.

### 2. Define Your Entity

For the simplest case (one entity per table), see [Single-Entity Tables](getting-started/SingleEntityTables.md).

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("transactions")]
public partial class Transaction
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string TenantId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string TransactionId { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }

    [DynamoDbAttribute("description")]
    public string Description { get; set; } = string.Empty;

    // GSI with custom property name
    [GsiPartitionKey("status-index", Name = "StatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [GsiSortKey("status-index")]
    [DynamoDbAttribute("created_date")]
    public DateTime CreatedDate { get; set; }
}
```

**Important**: The class must be marked as `partial` for the source generator to extend it.

## Generated Code

The source generator creates several types of code for each entity:

### 1. Field Constants

The generator nests a `Fields` class with the attribute names in the entity (`Transaction.Fields.Status`). Constants are sorted by property name, and each GSI gets a nested class with its key attributes. The abridged output below shows the shape and is not code you write:

```csharp skip
// Abridged generated code (Transaction.g.cs)
public partial class Transaction
{
    public static partial class Fields
    {
        public const string Amount = "amount";
        public const string CreatedDate = "created_date";
        public const string Description = "description";
        public const string Status = "status";
        public const string TenantId = "pk";
        public const string TransactionId = "sk";

        public static partial class StatusIndex
        {
            public const string PartitionKey = "status";
            public const string SortKey = "created_date";
        }
    }
}
```

### 2. Key Builders

The generator nests a `Keys` class in the entity with `Pk()` and `Sk()` methods for keys that have a prefix or a `[Computed]` format. `Transaction` uses plain keys, so it gets no builders: pass the raw values. With `[PartitionKey(Prefix = "TENANT")]` on `TenantId`, the generator would emit (abridged, not code you write):

```csharp skip
// Abridged generated code (Transaction.g.cs)
public partial class Transaction
{
    public static partial class Keys
    {
        public static string Pk(string tenantId) => $"TENANT#{tenantId}";
    }
}
```

### 3. Entity Implementation

The source generator makes your `partial` entity class implement `IDynamoDbEntity` with mapping methods. Do not add the interface yourself. The abridged output below shows the shape of the generated members and is not code you write:

```csharp skip
// Abridged generated code (Transaction.g.cs); the generator adds ": IDynamoDbEntity"
public partial class Transaction : IDynamoDbEntity
{
    public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(
        TSelf entity, FluentDynamoDbOptions? options = null)
        where TSelf : IDynamoDbEntity
    {
        // Generated mapping logic
    }

    public static TSelf FromDynamoDb<TSelf>(
        IList<Dictionary<string, AttributeValue>> items, FluentDynamoDbOptions? options = null)
        where TSelf : IDynamoDbEntity
    {
        // Generated mapping logic
    }

    // Additional generated methods...
}
```

## Using Generated Code

The source generator creates table classes that provide type-safe access to DynamoDB operations. The generated code structure depends on whether you have a single entity or multiple entities per table.

### Single-Entity Tables

For tables with one entity, the generated table class provides table-level operations:

```csharp fixture=source-generator-guide
// Generated table class for single-entity table
// Table name is configurable at runtime for different environments
var transactionsTable = new TransactionsTable(client, "transactions");

// Create a transaction
var newTransaction = new Transaction
{
    TenantId = "tenant123",
    TransactionId = "txn456",
    Amount = 100.50m,
    Description = "Payment",
    Status = "pending",
    CreatedDate = DateTime.UtcNow
};

// Put item using table-level operation
await transactionsTable.Put(newTransaction)
    .PutAsync();

// Get item with strongly-typed response
var transaction = await transactionsTable.Get("tenant123", "txn456")
    .GetItemAsync();

if (transaction != null)
{
    Console.WriteLine($"Found transaction: {transaction.Description}");
}
```

See [Single-Entity Tables](getting-started/SingleEntityTables.md) for complete documentation.

### Multi-Entity Tables

For tables with multiple entities (single-table design), the generated table class provides entity-specific accessors:

```csharp
// Multiple entities sharing the same table
[DynamoDbTable("ecommerce", IsDefault = true)]
public partial class Order
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;
}

[DynamoDbTable("ecommerce")]
public partial class OrderLine
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey(Prefix = "LINE")]
    [DynamoDbAttribute("sk")]
    public string LineId { get; set; } = string.Empty;
}

// Generated table class with entity accessors
var ecommerceTable = new EcommerceTable(client, "ecommerce");

var order = new Order { CustomerId = "customer123", OrderId = "order456" };
var orderLine = new OrderLine { CustomerId = "customer123", LineId = "line1" };

// Access operations via entity accessors
await ecommerceTable.Orders.Put(order)
    .PutAsync();

await ecommerceTable.OrderLines.Put(orderLine)
    .PutAsync();

// Query specific entity type
var orders = await ecommerceTable.Orders
    .Query(x => x.CustomerId == Order.Keys.Pk("customer123"))
    .ToListAsync();

// Table-level operations use the default entity (Order)
var defaultOrder = await ecommerceTable.Get(Order.Keys.Pk("customer123"), Order.Keys.Sk("order456"))
    .GetItemAsync();
```

See [Multi-Entity Tables](advanced-topics/MultiEntityTables.md) for complete documentation.

### 1. Basic Operations

Operations run on the generated table class (`TransactionsTable` for the `Transaction` entity above):

```csharp fixture=source-generator-guide
var table = new TransactionsTable(client, "transactions");

// Put item using generated mapping
await table.Transactions.Put(transaction)
    .PutAsync();

// Get item with strongly-typed response
var loaded = await table.Transactions.Get("tenant123", "txn456")
    .GetItemAsync();
```

### 2. Query Operations

```csharp fixture=source-generator-guide
// Query with strongly-typed results
var transactions = await table.Transactions
    .Query(x => x.TenantId == "tenant123")
    .ToListAsync();

foreach (var item in transactions)
{
    Console.WriteLine($"Transaction: {item.Description} - {item.Amount}");
}
```

### 3. Global Secondary Index Queries

```csharp fixture=source-generator-guide
// Query GSI using custom-named index property
var pendingTransactions = await table.StatusIndex.Query<Transaction>(x => x.Status == "pending")
    .ToListAsync();

// Query GSI using generated field constants (alternative); "status" is a DynamoDB reserved word, so it is aliased
var pendingTransactionsAlt = await table.StatusIndex.Query<Transaction>()
    .Where($"#status = {{0}}", "pending")
    .WithAttribute("#status", Transaction.Fields.Status)
    .ToListAsync();
```

### 4. Custom Index Property Names

Use the `Name` property on `[GsiPartitionKey]`, `[GsiSortKey]` or `[LsiSortKey]` to customize the generated property name:

```csharp
// Custom name: generates table.OrderStatusIndex
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [GsiPartitionKey("status-index", Name = "OrderStatusIndex")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}
```

Without `Name`, the property name derives from the DynamoDB index name by PascalCase conversion: `"status-index"` becomes `StatusIndex`.

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // Generates table.StatusIndex
    [GsiPartitionKey("status-index")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}
```

### 5. Type-Based Table References

For compile-time safe table class references, use `typeof()` instead of string names:

```csharp
// Define your table class as partial
public partial class OrdersTable { }

// Reference it in entity definition
[DynamoDbTable(typeof(OrdersTable))]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
}
```

The string-based reference (existing behavior) names the table directly:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;
}
```

Type-based references provide:
- Compile-time validation (referenced type must exist)
- Refactoring support (rename propagates automatically)
- Diagnostic error if referenced type is not `partial`

## Advanced Features

### Multi-Item Entities

For entities that span multiple DynamoDB items:

```csharp
[DynamoDbTable("transactions", IsDefault = true)]
public partial class TransactionWithEntries
{
    [PartitionKey(Prefix = "TENANT")]
    [DynamoDbAttribute("pk")]
    public string TenantId { get; set; } = string.Empty;

    [SortKey(Prefix = "TXN")]
    [DynamoDbAttribute("sk")]
    public string TransactionId { get; set; } = string.Empty;

    // This collection will be mapped to separate DynamoDB items
    [RelatedEntity]
    public List<LedgerEntry> LedgerEntries { get; set; } = new();
}

[DynamoDbTable("transactions")]
public partial class LedgerEntry
{
    [PartitionKey(Prefix = "TENANT")]
    [DynamoDbAttribute("pk")]
    public string TenantId { get; set; } = string.Empty;

    [SortKey(Prefix = "LEDGER")]
    [DynamoDbAttribute("sk")]
    public string EntryId { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
}

// Query automatically groups items by partition key
var transactionsTable = new TransactionsTable(client, "transactions");

var transactionWithEntries = await transactionsTable
    .Query(x => x.TenantId == TransactionWithEntries.Keys.Pk("tenant123"))
    .ToCompositeEntityAsync<TransactionWithEntries>();

// The transaction contains all related LedgerEntry items
```

### Related Entities

Define related entities that are automatically populated based on query results:

```csharp
[DynamoDbTable("transactions")]
public partial class TransactionWithRelated
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string TenantId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string TransactionId { get; set; } = string.Empty;

    // Related entities populated based on sort key patterns
    [RelatedEntity(SortKeyPattern = "audit#*")]
    public List<AuditEntry>? AuditEntries { get; set; }

    [RelatedEntity(SortKeyPattern = "summary")]
    public TransactionSummary? Summary { get; set; }
}
```

### STS Scoped Client Support

All generated methods support scoped clients for tenant isolation:

```csharp fixture=source-generator-guide
using System.Security.Claims;
using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Your own service that returns a DynamoDB client scoped to a tenant (see the Scoped Security guide)
public interface IStsTokenService
{
    Task<IAmazonDynamoDB> CreateClientForTenant(string tenantId, IEnumerable<Claim> claims);
}

public class TransactionService
{
    private readonly TransactionsTable _table;
    private readonly IStsTokenService _stsService;

    public TransactionService(TransactionsTable table, IStsTokenService stsService)
    {
        _table = table;
        _stsService = stsService;
    }

    public async Task<Transaction?> GetTransactionAsync(string tenantId, string transactionId, ClaimsPrincipal user)
    {
        // Generate tenant-scoped client
        var scopedClient = await _stsService.CreateClientForTenant(tenantId, user.Claims);

        // Use scoped client for the operation
        var transaction = await _table.Transactions.Get(tenantId, transactionId)
            .WithClient(scopedClient)
            .GetItemAsync();

        return transaction;
    }
}
```

## FluentResults Integration

Install the optional FluentResults package for Result<T> return patterns:

```bash
dotnet add package Oproto.FluentDynamoDb.FluentResults
```

```csharp fixture=source-generator-guide
using Oproto.FluentDynamoDb.FluentResults;

// Returns Result<Transaction?> instead of throwing exceptions
var result = await table.Transactions.Get("tenant123", "txn456")
    .GetItemAsyncResult();

if (result.IsSuccess)
{
    var found = result.Value;
    // Handle success
}
else
{
    // Handle failure without exceptions
    Console.WriteLine($"Error: {result.Errors.First().Message}");
}
```

## Architecture

The DynamoDB Source Generator consists of four main components that work together to analyze your entity classes and generate optimized mapping code:

### 1. EntityAnalyzer

**Purpose**: Analyzes class declarations to extract DynamoDB entity information.

**Location**: `Oproto.FluentDynamoDb.SourceGenerator/Analysis/EntityAnalyzer.cs`

**Responsibilities**:
- Parses class declarations with `[DynamoDbTable]` attributes
- Extracts property information including keys, attributes, and relationships
- Validates entity configuration (partition key requirements, conflicting patterns)
- Reports diagnostic errors and warnings for configuration issues
- Produces `EntityModel` data structures for code generation

**Key Features**:
- Detects partition and sort keys
- Identifies Global Secondary Index configurations
- Analyzes related entity relationships
- Validates computed and extracted key patterns
- Ensures classes are marked as `partial`

### 2. MapperGenerator

**Purpose**: Generates entity mapping code for converting between C# objects and DynamoDB AttributeValue dictionaries.

**Location**: `Oproto.FluentDynamoDb.SourceGenerator/Generators/MapperGenerator.cs`

**Responsibilities**:
- Generates `ToDynamoDb<TSelf>()` method for entity-to-DynamoDB conversion
- Generates `FromDynamoDb<TSelf>()` methods (single-item and multi-item overloads)
- Generates `GetPartitionKey()` method for extracting partition keys
- Generates `MatchesEntity()` method for entity type discrimination
- Generates `GetEntityMetadata()` method for future LINQ support

**Performance Optimizations**:
- **Pre-allocated dictionaries**: Dictionary capacity is calculated at compile time to avoid resizing
- **Aggressive inlining**: Methods marked with `[MethodImpl(MethodImplOptions.AggressiveInlining)]`
- **Direct property access**: No reflection overhead at runtime
- **Efficient type conversions**: Optimized conversion logic for common types

**Generated Code Structure** (abridged, not code you write):
```csharp skip
public partial class YourEntity
{
    // High-performance conversion with pre-allocated capacity
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity)
    {
        // Pre-allocate with exact capacity (no resizing needed)
        var item = new Dictionary<string, AttributeValue>(propertyCount);
        
        // Direct property access (no reflection)
        item["pk"] = new AttributeValue { S = typedEntity.PartitionKey };
        // ... more mappings
        
        return item;
    }
    
    // Additional generated methods...
}
```

### 3. KeysGenerator

**Purpose**: Generates static key builder methods for DynamoDB entities.

**Location**: `Oproto.FluentDynamoDb.SourceGenerator/Generators/KeysGenerator.cs`

**Responsibilities**:
- Generates partition key and sort key builder methods
- Handles composite keys with multiple components, prefixes, and separators
- Generates separate key builders for each Global Secondary Index
- Creates extraction helper methods for composite keys
- Ensures type safety for all key builder parameters

**Generated Code Structure**:
```csharp
public static partial class YourEntityKeys
{
    // Main table keys
    public static string Pk(string tenantId, string customerId) 
        => $"{tenantId}#{customerId}";
    
    public static string Sk(DateTime date) 
        => date.ToString("yyyy-MM-dd");
    
    // GSI keys
    public static partial class StatusIndex
    {
        public static string Pk(string status) => $"STATUS#{status}";
    }
    
    // Extraction helpers
    public static (string TenantId, string CustomerId) ExtractPkComponents(string pk)
    {
        var parts = pk.Split('#');
        return (parts[0], parts[1]);
    }
}
```

### 4. FieldsGenerator

**Purpose**: Generates static field name constant classes for DynamoDB entities.

**Location**: `Oproto.FluentDynamoDb.SourceGenerator/Generators/FieldsGenerator.cs`

**Responsibilities**:
- Generates string constants for all DynamoDB attribute names
- Creates nested classes for Global Secondary Index fields
- Provides compile-time safety when referencing attribute names
- Handles reserved word mapping and special cases

**Generated Code Structure**:
```csharp
public static partial class YourEntityFields
{
    // Main table fields
    public const string PartitionKey = "pk";
    public const string SortKey = "sk";
    public const string Amount = "amount";
    public const string Status = "status";
    
    // GSI fields
    public static partial class StatusIndex
    {
        public const string Status = "status";
        public const string CreatedDate = "created_date";
    }
}
```

### Code Generation Pipeline

1. **Syntax Analysis**: The source generator identifies classes with `[DynamoDbTable]` attributes
2. **Entity Analysis**: `EntityAnalyzer` parses the class and creates an `EntityModel`
3. **Validation**: Configuration is validated and diagnostics are reported
4. **Code Generation**: Three generators produce separate files:
   - `MapperGenerator` → `YourEntity.g.cs` (entity implementation)
   - `KeysGenerator` → `YourEntityKeys.g.cs` (key builders)
   - `FieldsGenerator` → `YourEntityFields.g.cs` (field constants)
5. **Compilation**: Generated code is compiled with your project

### Design Principles

**Single Responsibility**: Each generator has a focused purpose and generates one type of code.

**Performance First**: Generated code is optimized for minimal allocations and maximum throughput:
- Pre-allocated collections with exact capacity
- Aggressive inlining for hot paths
- Direct property access (no reflection)
- Efficient string operations

**AOT Compatibility**: All code generation produces AOT-safe code:
- No runtime reflection
- All types resolved at compile time
- Trimmer-safe implementations

**Maintainability**: Clear separation of concerns makes the codebase easy to understand and extend:
- `EntityAnalyzer` handles all parsing and validation
- Each generator focuses on one output type
- No circular dependencies between components

## Field-Level Security

The source generator supports field-level security through the `[Sensitive]` and `[Encrypted]` attributes.

### Sensitive Fields (Logging Redaction)

Mark fields with `[Sensitive]` to exclude their values from log output:

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    
    [Sensitive]  // Redacted from logs
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    
    [Sensitive]  // Redacted from logs
    [DynamoDbAttribute("phone")]
    public string PhoneNumber { get; set; } = string.Empty;
}
```

**Generated Code:**

The source generator creates a static set of sensitive field names:

```csharp
// Generated: UserMetadata.g.cs
public static partial class UserMetadata
{
    private static readonly HashSet<string> SensitiveFields = new()
    {
        "email",
        "phone"
    };
    
    public static bool IsSensitiveField(string fieldName) 
        => SensitiveFields.Contains(fieldName);
}
```

This metadata is used by the logging infrastructure to replace sensitive values with `[REDACTED]`.

### Encrypted Fields

Mark fields with `[Encrypted]` for encryption at rest using AWS KMS:

```csharp
[DynamoDbTable("customers")]
public partial class CustomerData
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    [Encrypted]  // Encrypted at rest
    [Sensitive]  // Also redacted from logs
    [DynamoDbAttribute("ssn")]
    public string SocialSecurityNumber { get; set; } = string.Empty;
    
    [Encrypted(CacheTtlSeconds = 600)]  // Custom cache TTL
    [Sensitive]
    [DynamoDbAttribute("cc")]
    public string CreditCardNumber { get; set; } = string.Empty;
}
```

**Generated Code:**

The source generator modifies the `ToDynamoDb` and `FromDynamoDb` methods to include encryption/decryption calls:

```csharp skip
// Generated: CustomerData.g.cs (abridged, not code you write)
public static Dictionary<string, AttributeValue> ToDynamoDb<TSelf>(TSelf entity)
{
    var typedEntity = (CustomerData)(object)entity;
    var item = new Dictionary<string, AttributeValue>(propertyCount);
    
    // Regular field
    item["pk"] = new AttributeValue { S = typedEntity.CustomerId };
    
    // Encrypted field - calls IFieldEncryptor if available
    if (_fieldEncryptor != null)
    {
        var plaintext = Encoding.UTF8.GetBytes(typedEntity.SocialSecurityNumber);
        var context = new FieldEncryptionContext
        {
            ContextId = _encryptionContext,
            CacheTtlSeconds = 300  // From attribute
        };
        var ciphertext = await _fieldEncryptor.EncryptAsync(
            plaintext, 
            "ssn", 
            context, 
            cancellationToken);
        item["ssn"] = new AttributeValue { B = new MemoryStream(ciphertext) };
    }
    else
    {
        // Fallback to plaintext if no encryptor configured
        item["ssn"] = new AttributeValue { S = typedEntity.SocialSecurityNumber };
    }
    
    return item;
}

public static TSelf FromDynamoDb<TSelf>(Dictionary<string, AttributeValue> item)
{
    var entity = new CustomerData();
    
    // Regular field
    if (item.TryGetValue("pk", out var pkValue))
        entity.CustomerId = pkValue.S;
    
    // Encrypted field - calls IFieldEncryptor if available
    if (item.TryGetValue("ssn", out var ssnValue))
    {
        if (_fieldEncryptor != null && ssnValue.B != null)
        {
            var context = new FieldEncryptionContext
            {
                ContextId = _encryptionContext,
                CacheTtlSeconds = 300
            };
            var plaintext = await _fieldEncryptor.DecryptAsync(
                ssnValue.B.ToArray(), 
                "ssn", 
                context, 
                cancellationToken);
            entity.SocialSecurityNumber = Encoding.UTF8.GetString(plaintext);
        }
        else if (ssnValue.S != null)
        {
            // Fallback for plaintext data
            entity.SocialSecurityNumber = ssnValue.S;
        }
    }
    
    return (TSelf)(object)entity;
}
```

### Diagnostic Warning

If you use `[Encrypted]` without the `Oproto.FluentDynamoDb.Encryption.Kms` package, the source generator emits a warning:

```
Warning FDDB4001: Property 'SocialSecurityNumber' has [Encrypted] attribute but Oproto.FluentDynamoDb.Encryption.Kms package is not referenced. 
Add the package to enable field encryption: dotnet add package Oproto.FluentDynamoDb.Encryption.Kms
```

**Solution:**

```bash
dotnet add package Oproto.FluentDynamoDb.Encryption.Kms
```

### Combined Attributes

You can combine `[Sensitive]` and `[Encrypted]` for maximum protection:

```csharp
[Encrypted]  // Encrypted at rest in DynamoDB
[Sensitive]  // Redacted from logs
[DynamoDbAttribute("ssn")]
public string SocialSecurityNumber { get; set; } = string.Empty;
```

The source generator applies both features:
1. **Encryption**: Data is encrypted before storing in DynamoDB
2. **Logging Redaction**: Field value is replaced with `[REDACTED]` in logs

### Storage Format

Encrypted fields are stored as Binary (B) attribute type in DynamoDB using the AWS Encryption SDK message format:

```json
{
  "pk": { "S": "customer-123" },
  "ssn": { "B": "<AWS Encryption SDK binary message>" }
}
```

The AWS Encryption SDK format includes:
- Algorithm suite identifier
- Encrypted data key(s)
- Initialization vector (IV)
- Encrypted content
- Authentication tag
- Digital signature (only with the signed default suite)

### See Also

- **[Field-Level Security Guide](advanced-topics/FieldLevelSecurity.md)** - Complete security guide
- **[Encryption.Kms Package](../Oproto.FluentDynamoDb.Encryption.Kms/README.md)** - Encryption package documentation
- **[Attribute Reference](reference/AttributeReference.md)** - Complete attribute documentation

## Compatibility

### .NET Versions
- .NET 6.0 and later
- .NET Framework is not supported (source generators require modern .NET)

### AOT Compatibility
The generated code is fully AOT-compatible:
- No reflection at runtime
- All type information resolved at compile time
- Trimmer-safe and ready for Native AOT deployment

### Build Requirements
- C# 11.0 or later (for static abstract interface members)
- Source generators require the Roslyn compiler

## Troubleshooting

### Common Issues

1. **"Partial class required"**: Ensure your entity class is marked as `partial`
2. **"Missing partition key"**: Every entity must have exactly one `[PartitionKey]` property
3. **"Source generator not running"**: Clean and rebuild the solution
4. **"Generated code not found"**: Check that the entity is in a `partial` class and has `[DynamoDbTable]`

### Debugging Generated Code

Generated files are available in your IDE:
- Visual Studio: Dependencies → Analyzers → Oproto.FluentDynamoDb.SourceGenerator
- Rider: External Libraries → Generated Files

### Performance Considerations

- Generated mapping code is optimized for performance
- No reflection overhead at runtime
- Minimal memory allocations during mapping
- Incremental source generation for fast builds

## Migration from Manual Mapping

1. Add `[DynamoDbTable]` and property attributes to existing entities
2. Mark classes as `partial`
3. Replace manual mapping code with generated type-safe async methods (`GetItemAsync()`, `PutAsync()`, `ToListAsync()`, etc.)
4. Update field references to use generated constants
5. Replace manual key construction with generated key builders

The fluent API remains fully compatible, so you can migrate incrementally.

See [Adoption Guide](reference/AdoptionGuide.md) for detailed migration strategies.

## See Also

- [Quick Start](getting-started/QuickStart.md) - Get started in 5 minutes
- [First Entity](getting-started/FirstEntity.md) - Deep dive into entity definition
- [Entity Definition](core-features/EntityDefinition.md) - Complete entity definition guide
- [Basic Operations](core-features/BasicOperations.md) - CRUD operations
- [Expression Formatting](core-features/ExpressionFormatting.md) - Format string reference
- [Adoption Guide](reference/AdoptionGuide.md) - Migration strategies
- [Troubleshooting](reference/Troubleshooting.md) - Common issues and solutions

---

[Back to Documentation Hub](README.md)