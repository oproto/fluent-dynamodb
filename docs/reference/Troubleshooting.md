---
title: "Troubleshooting Guide"
category: "reference"
order: 4
keywords: ["troubleshooting", "issues", "errors", "source generator", "build", "compilation", "debugging"]
related: ["ErrorHandling.md", "AttributeReference.md"]
---

[Documentation](../README.md) > [Reference](README.md) > Troubleshooting

# Troubleshooting Guide

---

This guide helps you diagnose and resolve common issues when using Oproto.FluentDynamoDb. Each issue includes the error message, cause, solution, and related documentation.

## Source Generator Issues

### Source Generator Not Running

**Symptoms:**
- No generated code appears
- Field constants and key builders are missing
- Compiler errors about missing types

**Error Message:**
```
error CS0117: 'User' does not contain a definition for 'Keys'
error CS0117: 'User' does not contain a definition for 'Fields'
```

**Cause:**
- Source generator not installed or not running
- Entity class not marked as `partial`
- Missing `[DynamoDbTable]` attribute
- Build cache issues

**Solution:**

1. **Verify the main package is installed (source generator is bundled):**
```bash
dotnet list package | grep Oproto.FluentDynamoDb
```

If not installed:
```bash
dotnet add package Oproto.FluentDynamoDb
```

2. **Ensure your entity class is marked as `partial`:**
```csharp skip
// ❌ Wrong
[DynamoDbTable("users")]
public class User
{
    // ...
}
```

```csharp
// ✅ Correct
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}
```

3. **Clean and rebuild:**
```bash
dotnet clean
dotnet build
```

4. **Check IDE-specific issues:**

**Visual Studio:**
- Close and reopen the solution
- Delete `.vs` folder and restart
- Check Tools → Options → Text Editor → C# → Advanced → Enable source generators

**Rider:**
- Invalidate caches: File → Invalidate Caches / Restart
- Ensure source generators are enabled in settings

**VS Code:**
- Reload window (Cmd/Ctrl + Shift + P → "Reload Window")
- Delete `obj` and `bin` folders

**See Also:**
- [Installation Guide](../getting-started/Installation.md)
- [First Entity Guide](../getting-started/FirstEntity.md)


### Partial Class Required Error

**Error Message:**
```
error DYNDB010: Entity class 'User' must be declared as 'partial' to support source generation
```

**Cause:**
The source generator requires classes to be `partial` so it can extend them with generated code.

**Solution:**

Add the `partial` keyword to your class declaration:

```csharp skip
// Before
[DynamoDbTable("users")]
public class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}
```

```csharp
// After
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}
```

**See Also:**
- [First Entity Guide](../getting-started/FirstEntity.md#the-partial-keyword)

### Missing Partition Key Error

**Error Message:**
```
error DYNDB001: Entity 'User' must have exactly one property marked with [PartitionKey]
```

**Cause:**
Every DynamoDB entity requires exactly one partition key.

**Solution:**

Add the `[PartitionKey]` attribute to one property:

```csharp
[DynamoDbTable("users")]
public partial class User
{
    // Add [PartitionKey] attribute
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
}
```

**See Also:**
- [Attribute Reference](AttributeReference.md#partitionkey)

### Multiple Partition Keys Error

**Error Message:**
```
error DYNDB002: Entity 'User' has multiple properties marked with [PartitionKey]. Only one is allowed.
```

**Cause:**
An entity can only have one partition key.

**Solution:**

Remove `[PartitionKey]` from all but one property. If you need a composite key, use `[Computed]`:

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [DynamoDbAttribute("tenant_id")]
    public string TenantId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; } = string.Empty;
    
    // Composite partition key
    [PartitionKey]
    [Computed(nameof(TenantId), nameof(UserId), Format = "{0}#{1}")]
    [DynamoDbAttribute("pk")]
    public string PartitionKey { get; set; } = string.Empty;
}
```

**See Also:**
- [Computed Attribute](AttributeReference.md#computed)
- [Entity Definition](../core-features/EntityDefinition.md)


### Generated Code Not Visible

**Symptoms:**
- Build succeeds but generated types aren't available
- IntelliSense doesn't show generated members
- Code compiles but IDE shows errors

**Cause:**
- IDE not recognizing generated code
- Namespace mismatch
- Generated files not included in compilation

**Solution:**

1. **Check the generated files exist:**

Look in `obj/Debug/net8.0/generated/` for files like:
- `User.g.cs` (the entity's mapping code, with the nested `Fields` and `Keys` classes)
- `UserUpdateModel.g.cs` and `UserUpdateExpressions.g.cs` (expression-based updates)
- `UsersTable.g.cs` (the generated table class)

2. **Verify namespace matches:**

Generated code uses the same namespace as your entity. Ensure you're using the correct namespace:

```csharp
using Oproto.FluentDynamoDb.Attributes;

namespace YourNamespace
{
    [DynamoDbTable("users")]
    public partial class User
    {
        [PartitionKey]
        [DynamoDbAttribute("pk")]
        public string UserId { get; set; } = string.Empty;
    }
}

namespace YourApplication
{
    using YourNamespace; // Must match the entity's namespace

    public static class Example
    {
        // The nested Fields class holds the attribute names: should work
        public static readonly string UserIdAttribute = User.Fields.UserId;
    }
}
```

3. **Rebuild the project:**
```bash
dotnet clean
dotnet build
```

4. **Check for compilation errors:**

Generated code won't be available if there are compilation errors. Fix all errors and rebuild.

**See Also:**
- [Source Generator Guide](../getting-started/FirstEntity.md#generated-code-overview)

## Runtime Errors

### Mapping Errors

**Error Message:**
```
DynamoDbMappingException: Failed to map property 'CreatedAt' from DynamoDB attribute 'created_at'. 
Expected type DateTime but got String.
```

**Cause:**
- Type mismatch between entity property and DynamoDB attribute
- Missing or incorrect data in DynamoDB
- Incompatible type conversion

**Solution:**

1. **Verify property types match DynamoDB data:**

```csharp
// If DynamoDB stores ISO 8601 strings
[DynamoDbAttribute("created_at")]
public DateTime CreatedAt { get; set; }

// If DynamoDB stores Unix timestamps (numbers)
[DynamoDbAttribute("created_at")]
public long CreatedAtTimestamp { get; set; }
```

2. **Use nullable types for optional data:**

```csharp
// If the attribute might not exist
[DynamoDbAttribute("last_login")]
public DateTime? LastLogin { get; set; }
```

3. **Check DynamoDB data format:**

Use AWS Console or CLI to inspect the actual data:
```bash
aws dynamodb get-item \
    --table-name users \
    --key '{"pk": {"S": "USER#user123"}}'
```

**See Also:**
- [Entity Definition](../core-features/EntityDefinition.md)
- [Error Handling](ErrorHandling.md#dynamodbmappingexception)
- [Projection Errors](#projection-errors) (missing required attribute, encrypted properties)

### Type Conversion Errors

**Error Message:**
```
InvalidCastException: Unable to cast object of type 'System.String' to type 'System.Int32'
```

**Cause:**
DynamoDB attribute type doesn't match entity property type.

**Solution:**

Ensure property types match DynamoDB attribute types:

| DynamoDB Type | C# Type |
|---------------|---------|
| String (S) | `string` |
| Number (N) | `int`, `long`, `decimal`, `double` |
| Binary (B) | `byte[]` |
| Boolean (BOOL) | `bool` |
| Null (NULL) | Nullable types |
| List (L) | `List<T>` |
| Map (M) | Complex objects |
| String Set (SS) | `HashSet<string>` |
| Number Set (NS) | `HashSet<int>`, `HashSet<long>` |

```csharp
// Correct type mappings
[DynamoDbAttribute("age")]
public int Age { get; set; } // DynamoDB Number

[DynamoDbAttribute("tags")]
public HashSet<string> Tags { get; set; } = new(); // DynamoDB String Set

[DynamoDbAttribute("metadata")]
public Dictionary<string, string> Metadata { get; set; } = new(); // DynamoDB Map
```


### Expression Format Errors

**Error Message:**
```
FormatException: Format string contains invalid parameter indices: -1. 
Parameter indices must be non-negative integers.
```

**Cause:**
Invalid format string syntax in expression formatting.

**Solution:**

Use correct placeholder syntax:

```csharp
// ❌ Wrong - negative index
table.Users.Query().Where("email = {-1}", "user@example.com");

// ✅ Correct - zero-based positive index
table.Users.Query().Where("email = {0}", "user@example.com");

// ❌ Wrong - missing closing brace
table.Users.Query().Where("email = {0", "user@example.com");

// ✅ Correct - properly closed
table.Users.Query().Where("email = {0}", "user@example.com");

// ❌ Wrong - not enough arguments
table.Users.Query().Where("email = {0} AND age = {1}", "user@example.com");

// ✅ Correct - matching arguments
table.Users.Query().Where("email = {0} AND age = {1}", "user@example.com", 30);
```

**See Also:**
- [Format Specifiers Reference](FormatSpecifiers.md)
- [Expression Formatting Guide](../core-features/ExpressionFormatting.md)

## Projection Errors

A projection model is a class marked `[DynamoDbProjection(typeof(Entity))]`. See [Projection Models](../core-features/ProjectionModels.md) for how projections work. The declaration diagnostics (`PROJ001`, `PROJ002`, `PROJ004`, `PROJ007`, `PROJ008`) are in the [Troubleshooting Guide](../TroubleshootingGuide.md#proj001-proj002-proj004-proj007-proj008-projection-declarations), and a missing required attribute is covered under [DynamoDbMappingException](../TroubleshootingGuide.md#dynamodbmappingexception).

### Reserved Word in a Manual Projection

**Error Message:**
```
DynamoDbMappingException: Failed to execute Query operation and map to Product. Error: Invalid ProjectionExpression: Attribute name is a reserved keyword; reserved keyword: name
```
The inner exception is an `AmazonDynamoDBException` with the same text. A `Get` builder throws the same error as a `DynamoDbMappingException` that names the GetItem operation.

**Cause:**
A string given to `WithProjection` is sent as written. The names that a projection result type requests are aliased for you, so the error only comes from a hand-written string.

**Solution:**
Query a projection type, or alias the reserved word and add the alias with `WithAttribute`:
```csharp skip
// ❌ Wrong - 'name' is a reserved word
var failing = await productsTable.Products.Query(x => x.Id == "p1")
    .WithProjection("id, name, price")
    .ToListAsync();
```
```csharp fixture=projection-models
// ✅ Correct - the projection type requests aliased names
var items = await productsTable.Products.Query(x => x.Id == "p1")
    .ToListAsync<Product, ProductListItem>();

// ✅ Correct - an alias for the reserved word
var manual = await productsTable.Products.Query(x => x.Id == "p1")
    .WithProjection("id, #n, price")
    .WithAttribute("#n", "name")
    .ToListAsync();
```

### Empty List With a Manual Projection

**Symptoms:**
An entity query with `WithProjection(...)` returns an empty list and throws nothing, although the items exist.

**Cause:**
The entity mapper only accepts items that carry the key attributes of the entity (and the discriminator attribute, if it has one). A projection string that leaves them out returns items that the mapper skips.

**Solution:**
Include the key attributes in the string, or query a projection type:
```csharp fixture=projection-models
// ❌ Returns an empty list: the key attribute "id" is not requested
var none = await table.Transactions.Query(x => x.Id == transactionId)
    .WithProjection("amount")
    .ToListAsync();

// ✅ The key attribute is requested
var items = await table.Transactions.Query(x => x.Id == transactionId)
    .WithProjection("id, amount")
    .ToListAsync();

// ✅ A projection type requests what it needs
var summaries = await table.Transactions.Query(x => x.Id == transactionId)
    .ToListAsync<Transaction, TransactionSummary>();
```

### Index Does Not Project an Attribute

**Error Message:**
```
DynamoDbMappingException: Failed to execute Query operation and map to UserSummary. Error: One or more parameter values were invalid: Global secondary index status-index does not project [name, email]
```
The inner exception is an `AmazonDynamoDBException`.

**Cause:**
The projection type reads attributes that the index does not store. A keys-only index stores the keys of the index and the table.

**Solution:**
Query a type that reads only projected attributes, such as the generated keys-only record, or give the index a projection type that includes the attributes. See [Keys-Only Records](../core-features/ProjectionModels.md#keys-only-records) and [Global Secondary Indexes](../advanced-topics/GlobalSecondaryIndexes.md).

### Encrypted Property in a Projection

**Error Message (no field encryptor configured):**
```
DynamoDbMappingException: Failed to execute Query operation and map to EmployeeProfile. Error: Property SocialSecurityNumber is marked with [Encrypted] but no IFieldEncryptor is configured. Add the Oproto.FluentDynamoDb.Encryption.Kms package and configure encryption.
```
The inner exception is an `InvalidOperationException` with the same text.

**Error Message (context-bound encryptor without an ambient context id):**
```
DynamoDbMappingException: Failed to execute Query operation and map to EmployeeProfile. Error: Failed to convert DynamoDB attribute 'SocialSecurityNumber' to String. ...
```
The innermost exception comes from your encryptor, because it was called without the context id that encrypted the value.

**Cause:**
A projection decrypts the encrypted properties of its source entity with the encryptor of the table's options. A context-bound encryptor (for example KMS) reads the ambient `DynamoDbOperationContext.EncryptionContextId`.

**Solution:**
Configure the encryptor, and set the ambient context id before the query:
```csharp fixture=projection-models
var options = new FluentDynamoDbOptions().WithEncryption(fieldEncryptor);
var employees = new EmployeesTable(client, "Employees", options);

DynamoDbOperationContext.EncryptionContextId = "tenant-1";

var profiles = await employees.Employees.Query(x => x.Id == employeeId)
    .ToListAsync<Employee, EmployeeProfile>();
```
See [Encrypted, Blob and JSON Blob Properties](../core-features/ProjectionModels.md#encrypted-blob-and-json-blob-properties) and the [Encryption Guide](../core-features/encryption-guide.md).

### Compile Errors With Projection Types

| Code | Message | Cause and Fix |
|------|---------|---------------|
| CS0311 or CS1503 | `The type 'TransactionSummary' cannot be used as type parameter 'TEntity' ...` or `Argument 1: cannot convert from 'TransactionSummary' to 'Transaction'` | A projection is read-only. Pass `Put`, `Update` and `Delete` the entity. |
| CS0311 | `The type 'TransactionSummary' cannot be used as type parameter 'T' in ... GetItemAsync<T>` | `GetItemAsync()` returns entities. Read a projection with `Query(...)` and `ToListAsync<Transaction, TransactionSummary>()`. |
| CS1660 | `Cannot convert lambda expression to type 'string' because it is not a delegate type` | `WithProjection` takes a string of attribute names. Query a projection type to select attributes with C# types. |
| CS0117 | `'TransactionSummary' does not contain a definition for 'ProjectionExpression'` | The generated member is `ProjectedAttributeNames`, a list of attribute names. |
| CS1729 | `'DynamoDbIndex<TransactionSummary>' does not contain a constructor that takes 3 arguments` | The index constructors take the table and the index name. Choose the result type with the projection type, or call `WithProjection(...)` on the query. |

```csharp fixture=projection-models
// ✅ Write the entity
await table.Transactions.PutAsync(new Transaction { Id = transactionId, Amount = 10m, Status = "ACTIVE" });

// ✅ Read one item as a projection
var summary = (await table.Transactions.Query(x => x.Id == transactionId)
    .ToListAsync<Transaction, TransactionSummary>()).FirstOrDefault();

// ✅ Names of the attributes a projection requests
IReadOnlyList<string> names = TransactionSummary.ProjectedAttributeNames;

// ✅ An index with a default result type
var summaryIndex = new DynamoDbIndex<TransactionSummary>(table, "StatusIndex");
```

## LINQ Expression Errors

### InvalidKeyExpressionException

**Error Message:**
```
InvalidKeyExpressionException: Property 'Status' is not a key attribute and cannot be used in Query().Where(). 
Use WithFilter() to filter on non-key attributes.
```

**Cause:**
Attempting to use a non-key property in a Query().Where() expression. Key condition expressions can only reference partition key and sort key properties.

**Solution:**

Move non-key properties to WithFilter():

```csharp fixture=linq-expressions
// ❌ Wrong - Status is not a key attribute
await table.Users.Query()
    .Where(x => x.PartitionKey == userId && x.Status == "active")
    .ToListAsync();

// ✅ Correct - Move Status to filter
await table.Users.Query()
    .Where(x => x.PartitionKey == userId)
    .WithFilter(x => x.Status == "active")
    .ToListAsync();
```

**Understanding the Difference:**
- **Where()** - Key condition expression (partition key and sort key only)
- **WithFilter()** - Filter expression (any property)

**See Also:**
- [LINQ Expressions Guide](../core-features/LinqExpressions.md#query-vs-filter-expressions)
- [Querying Data](../core-features/QueryingData.md)

### UnmappedPropertyException

**Error Message:**
```
UnmappedPropertyException: Property 'Email' on type 'User' does not map to a DynamoDB attribute.
```

**Cause:**
The property referenced in the expression doesn't have a `[DynamoDbAttribute]` mapping.

**Solution:**

Add the `[DynamoDbAttribute]` to the property:

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    // Add [DynamoDbAttribute] to make it queryable
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
}

// Now this works
var usersTable = new UsersTable(client, "users");
var admins = await usersTable.Query(x => x.UserId == "user-123")
    .WithFilter(x => x.Email.StartsWith("admin@"))
    .ToListAsync();
```

**See Also:**
- [Entity Definition](../core-features/EntityDefinition.md)
- [Attribute Reference](AttributeReference.md)

### UnsupportedExpressionException - Method Calls on Entity Properties

**Error Message:**
```
UnsupportedExpressionException: Method 'ToUpper' cannot be used on entity properties in DynamoDB expressions. 
DynamoDB expressions cannot execute C# methods on data.
```

**Cause:**
Attempting to call a C# method on an entity property. DynamoDB can't execute C# code on stored data.

**Solution:**

Transform values before the query:

```csharp fixture=linq-expressions
// ❌ Wrong - Can't call ToUpper() on entity property
await table.Users.Query(x => x.PartitionKey == userId)
    .WithFilter(x => x.Name.ToUpper() == "JOHN")
    .ToListAsync();

// ✅ Correct - Transform the comparison value
var upperName = "JOHN";
await table.Users.Query(x => x.PartitionKey == userId)
    .WithFilter(x => x.Name == upperName)
    .ToListAsync();
```

```csharp
// ✅ Alternative - Store normalized data
// Keep a second attribute with the normalized value and set it when you save the item:
// user.NameUpper = user.Name.ToUpperInvariant();
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("name_upper")]
    public string NameUpper { get; set; } = string.Empty;
}

// Then query the normalized field
var usersTable = new UsersTable(client, "users");
var johns = await usersTable.Query(x => x.UserId == "user-123")
    .WithFilter(x => x.NameUpper == "JOHN")
    .ToListAsync();
```

**See Also:**
- [LINQ Expressions Guide](../core-features/LinqExpressions.md#valid-vs-invalid-patterns)

### UnsupportedExpressionException - Method References Entity Parameter

**Error Message:**
```
UnsupportedExpressionException: Method 'myFunction' cannot reference the entity parameter or its properties. 
DynamoDB expressions cannot execute C# methods with entity data.
```

**Cause:**
Attempting to pass the entity parameter or its properties to a method call. DynamoDB can't execute your C# methods.

**Solution:**

Evaluate the method before the query:

```csharp fixture=linq-expressions
// ❌ Wrong - Method references entity parameter
await table.Users.Query()
    .Where(x => x.PartitionKey == Ids.ComputeId(x))
    .ToListAsync();

// ❌ Wrong - Method references entity property
await table.Users.Query()
    .Where(x => x.PartitionKey == Ids.ComputeId(x.Name))
    .ToListAsync();

// ✅ Correct - Evaluate method with captured values
var currentUserId = Ids.GetCurrentUserId();
var computedId = Ids.ComputeId(currentUserId);
await table.Users.Query()
    .Where(x => x.PartitionKey == computedId)
    .ToListAsync();

public static class Ids
{
    public static string ComputeId(User user) => $"USER#{user.Name}";
    public static string ComputeId(string value) => $"USER#{value}";
    public static string GetCurrentUserId() => "123";
}
```

**Valid Method Calls:**
You CAN call methods on captured values (not entity properties):

```csharp fixture=linq-expressions
// ✅ Valid - Method call on captured value
var currentUserId = GetUserId();
await table.Users.Query()
    .Where(x => x.PartitionKey == currentUserId.ToString())
    .ToListAsync();

// ✅ Valid - Complex expression on captured value
var date = DateTime.Now;
await table.Orders.Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.CreatedDate > date.AddDays(-30))
    .ToListAsync();

static string GetUserId() => "USER#123";
```

**See Also:**
- [LINQ Expressions Guide](../core-features/LinqExpressions.md#value-capture)

### UnsupportedExpressionException - Assignment Expression

**Error Message:**
```
UnsupportedExpressionException: Assignment expressions are not supported in DynamoDB queries. 
Use comparison operators (==, <, >, etc.) instead of assignment (=).
```

**Cause:**
Using assignment operator (=) instead of comparison operator (==).

**Solution:**

Use comparison operators:

```csharp skip
// ❌ Wrong - Assignment operator (does not compile: an expression tree cannot contain an assignment)
await table.Users.Query()
    .Where(x => x.PartitionKey = "user123")
    .ToListAsync();
```

```csharp fixture=linq-expressions
// ✅ Correct - Comparison operator
await table.Users.Query()
    .Where(x => x.PartitionKey == "user123")
    .ToListAsync();
```

**See Also:**
- [LINQ Expressions Guide](../core-features/LinqExpressions.md#supported-operators)

### UnsupportedExpressionException - Unsupported Operator

**Error Message:**
```
UnsupportedExpressionException: The operator 'Modulo' is not supported in DynamoDB expressions. 
Supported operators: ==, !=, <, >, <=, >=, &&, ||, !
```

**Cause:**
Using an operator that DynamoDB doesn't support (like modulo %, bitwise operators, etc.).

**Solution:**

Filter in application code after retrieval:

```csharp fixture=linq-expressions
// ❌ Wrong - Modulo not supported
await table.Users.Query(x => x.PartitionKey == userId)
    .WithFilter(x => x.Age % 2 == 0)
    .ToListAsync();

// ✅ Correct - Filter in application code
var users = await table.Users.Query(x => x.PartitionKey == userId).ToListAsync();
var evenAgeUsers = users
    .Where(u => u.Age % 2 == 0)
    .ToList();
```

**Supported Operators:**
- Comparison: `==`, `!=`, `<`, `>`, `<=`, `>=`
- Logical: `&&`, `||`, `!`
- DynamoDB functions: `StartsWith()`, `Contains()`, `Between()`, `AttributeExists()`, `AttributeNotExists()`, `Size()`

**See Also:**
- [LINQ Expressions Guide](../core-features/LinqExpressions.md#supported-operators)

### UnsupportedExpressionException - Encrypted Property

**Error Message:**
```
UnsupportedExpressionException: Property 'Ssn' is marked [Encrypted] and cannot be compared in a key, filter or condition expression. ...
```

**Cause:**
A lambda compares an `[Encrypted]` property (or a nested map member that has `[Encrypted]`) with a value or with another property, applies `StartsWith`, `Contains`, `Between`, `CompareTo` or `Size()` to it (also with a `null` argument), reads a member or an element of it, or uses it as a bare `bool`. An update expression that gives an `[Encrypted]` property a collection or byte array (`Set()` of a list or set, `Add`, `Delete`, `ListAppend`, `ListPrepend`) or calls `Append`, `Prepend`, `AppendRange`, `PrependRange` or `SetAt` on it throws the same exception. The stored attribute is ciphertext that changes with every write, so the comparison could never match, and the value would be sent to DynamoDB as plaintext. The exception is thrown when the expression is built.

**Solution:**
Remove the comparison and filter the decrypted items in your code, or query a separate attribute that is not encrypted. `AttributeExists()`, `AttributeNotExists()` and comparisons with `null` are allowed. A format string or `WithValue()` is not checked, so a value passed there is sent as given. See [Encrypted Properties in Expressions](../core-features/encryption-guide.md#encrypted-properties-in-expressions).

### ExpressionTranslationException - Complex Expression

**Error Message:**
```
ExpressionTranslationException: Expression is too complex to translate. 
Consider using string-based expressions with Where(string) or WithFilter(string) for complex scenarios.
```

**Cause:**
The expression is too complex for the translator to handle.

**Solution:**

Use string-based expressions for complex scenarios:

```csharp fixture=linq-expressions
// ❌ Too complex for expression translator
await table.Users.Query(x => x.PartitionKey == userId)
    .WithFilter(x => x.Items.Select(i => i.Length).Sum() > 100)
    .ToListAsync();

// ✅ Use string-based expression
await table.Users.Query(x => x.PartitionKey == userId)
    .WithFilter("size(items) > {0}", 0)
    .ToListAsync();

// Then filter in application code
var users = await table.Users.Query(x => x.PartitionKey == userId).ToListAsync();
var filtered = users
    .Where(u => u.Items.Select(i => i.Length).Sum() > 100)
    .ToList();
```

**See Also:**
- [LINQ Expressions Guide](../core-features/LinqExpressions.md#when-to-keep-string-based)
- [Expression Formatting Guide](../core-features/ExpressionFormatting.md)

### Reserved Word Errors

**Error Message:**
```
ValidationException: Invalid UpdateExpression: Attribute name is a reserved keyword; 
reserved keyword: status
```

**Cause:**
Using a DynamoDB reserved word without an attribute name placeholder.

**Solution:**

Use `WithAttribute` to map a `#` placeholder to the attribute name:

```csharp
// ❌ Wrong - 'status' is a reserved word
var failing = await table.Users.Query("pk = {0}", User.Keys.Pk("user123"))
    .WithFilter("status = {0}", "active")
    .ToListAsync();

// ✅ Correct - use an attribute name placeholder
var users = await table.Users.Query("pk = {0}", User.Keys.Pk("user123"))
    .WithFilter("#status = {0}", "active")
    .WithAttribute("#status", "status")
    .ToListAsync();

// ✅ Lambda expressions alias attribute names for you
var activeUsers = await table.Users.Query(x => x.UserId == "user123")
    .WithFilter(x => x.Status == "active")
    .ToListAsync();
```

**Common Reserved Words:**
- `status`, `name`, `type`, `data`, `timestamp`
- `year`, `month`, `day`, `hour`, `minute`
- `order`, `date`, `time`, `value`, `key`

**See Also:**
- [AWS DynamoDB Reserved Words](https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/ReservedWords.html)
- [Expression Formatting](../core-features/ExpressionFormatting.md#reserved-word-handling)
- [Reserved Word in a Manual Projection](#reserved-word-in-a-manual-projection)

## Performance Issues

### Slow Query Performance

**Symptoms:**
- Queries taking longer than expected
- High consumed capacity units
- Timeout errors

**Cause:**
- Scanning instead of querying
- Missing or inefficient indexes
- Large result sets without pagination
- Inefficient filter expressions

**Solution:**

1. **Use Query instead of Scan:**

```csharp fixture=quick-reference
// ❌ Slow - scans entire table
var slow = await productsTable.Products.Scan()
    .WithFilter(x => x.Category == "electronics")
    .ToListAsync();

// ✅ Fast - queries the GSI with its partition key
var fast = await productsTable.CategoryIndex
    .Query<Product>(x => x.Category == "electronics")
    .ToListAsync();
```

2. **Add appropriate indexes:**

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    // Add GSI for querying by status
    [GsiPartitionKey("status-index")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}
```

3. **Use pagination:**

```csharp fixture=quick-reference
// ❌ Loads all results at once
var all = await productsTable.CategoryIndex
    .Query<Product>(x => x.Category == "electronics")
    .ToListAsync();

// ✅ Paginate results
var query = productsTable.CategoryIndex
    .Query<Product>(x => x.Category == "electronics")
    .Take(100); // Limit page size

var items = await query.ToListAsync();

// Access pagination metadata via query.Response
if (query.Response?.HasMorePages == true)
{
    var nextItems = await productsTable.CategoryIndex
        .Query<Product>(x => x.Category == "electronics")
        .Take(100)
        .StartAt(query.Response.LastEvaluatedKey!)
        .ToListAsync();
}
```

4. **Use a projection model or a projection expression:**

```csharp fixture=projection-models
// ✅ The projection type decides which attributes are retrieved
var summaries = await table.Transactions.Query(x => x.Id == transactionId)
    .ToListAsync<Transaction, TransactionSummary>();
```

```csharp fixture=quick-reference
// ❌ Retrieves all attributes
var all = await usersTable.Query(x => x.UserId == userId).ToListAsync();

// ✅ Only retrieves needed attributes (attribute names, not property names)
var projected = await usersTable.Query(x => x.UserId == userId)
    .WithProjection("pk, email, #name")
    .WithAttribute("#name", "name")
    .ToListAsync();
```

**See Also:**
- [Performance Optimization](../advanced-topics/PerformanceOptimization.md)
- [Querying Data](../core-features/QueryingData.md)
- [Projection Models](../core-features/ProjectionModels.md)


### High Consumed Capacity

**Symptoms:**
- Unexpectedly high read/write capacity consumption
- Throttling errors
- High AWS costs

**Cause:**
- Inefficient queries or scans
- Not using batch operations
- Consistent reads when not needed
- Large items

**Solution:**

1. **Use batch operations:**

```csharp fixture=quick-reference
var userIds = new[] { "user-1", "user-2", "user-3" };

// ❌ Multiple individual requests
foreach (var id in userIds)
{
    await usersTable.Get(id).GetItemAsync();
}

// ✅ Single batch request using static entry point
var batch = DynamoDbBatch.Get;
foreach (var id in userIds)
{
    batch = batch.Add(usersTable.Get(id));
}
var response = await batch.ExecuteAsync();
```

2. **Use eventually consistent reads:**

```csharp fixture=quick-reference
// ❌ Consistent read (2x capacity)
var consistent = await usersTable.Get(userId)
    .UsingConsistentRead(true)
    .GetItemAsync();

// ✅ Eventually consistent read (1x capacity)
var eventual = await usersTable.Get(userId)
    .GetItemAsync(); // Consistent read is false by default
```

3. **Monitor item sizes:**

```csharp fixture=quick-reference
using Amazon.DynamoDBv2;

// Check consumed capacity
var response = await usersTable.Put(user)
    .ReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL)
    .ToDynamoDbResponseAsync();

Console.WriteLine($"Consumed capacity: {response.ConsumedCapacity.CapacityUnits}");
```

**See Also:**
- [Performance Optimization](../advanced-topics/PerformanceOptimization.md)
- [Batch Operations](../core-features/BatchOperations.md)

## Build and Compilation Issues

### Package Version Conflicts

**Error Message:**
```
error NU1107: Version conflict detected for AWSSDK.DynamoDBv2
```

**Cause:**
Multiple packages requiring different versions of AWS SDK.

**Solution:**

1. **Check installed packages:**
```bash
dotnet list package --include-transitive | grep AWSSDK
```

2. **Explicitly specify AWS SDK version:**
```xml
<ItemGroup>
  <PackageReference Include="AWSSDK.DynamoDBv2" Version="3.7.300" />
  <PackageReference Include="Oproto.FluentDynamoDb" Version="0.3.0" />
</ItemGroup>
```

3. **Update all packages:**
```bash
dotnet add package AWSSDK.DynamoDBv2
dotnet add package Oproto.FluentDynamoDb
```

### AOT Compatibility Issues

**Error Message:**
```
warning IL2026: Using member 'System.Reflection.MethodInfo.Invoke' which has 'RequiresUnreferencedCodeAttribute'
```

**Cause:**
Using reflection-based features incompatible with AOT compilation.

**Solution:**

The library is AOT-compatible when using source generation. Ensure you're:

1. **Using source-generated code:**
```csharp fixture=quick-reference
// ✅ AOT-compatible - uses generated code
var user = await usersTable.Get(userId).GetItemAsync();
```

2. **Avoiding reflection-based patterns:**
```csharp
// ❌ Not AOT-compatible
var propertyInfo = typeof(User).GetProperty("UserId");
propertyInfo.SetValue(user, "user123");

// ✅ AOT-compatible
user.UserId = "user123";
```

**See Also:**
- [Installation Guide](../getting-started/Installation.md)

### Missing Dependencies

**Error Message:**
```
error CS0246: The type or namespace name 'Amazon' could not be found
```

**Cause:**
AWS SDK not installed.

**Solution:**

Install required packages:
```bash
dotnet add package AWSSDK.DynamoDBv2
dotnet add package Oproto.FluentDynamoDb
```

Note: The source generator is bundled with the main package.

Verify installation:
```bash
dotnet list package
```


## Common Patterns and Solutions

### Debugging Generated Code

To inspect generated code:

1. **Enable source generator output:**

Add to your `.csproj`:
```xml
<PropertyGroup>
  <EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>
  <CompilerGeneratedFilesOutputPath>$(BaseIntermediateOutputPath)Generated</CompilerGeneratedFilesOutputPath>
</PropertyGroup>
```

2. **View generated files:**

After building, check:
```
obj/Generated/Oproto.FluentDynamoDb.SourceGenerator/
```

3. **Add generated files to source control (optional):**
```xml
<ItemGroup>
  <Compile Include="$(CompilerGeneratedFilesOutputPath)/**/*.cs" Visible="true" />
</ItemGroup>
```

### Testing with Local DynamoDB

For local development and testing:

1. **Install DynamoDB Local:**
```bash
docker run -p 8000:8000 amazon/dynamodb-local
```

2. **Configure client for local endpoint:**
```csharp fixture=quick-reference
var config = new AmazonDynamoDBConfig
{
    ServiceURL = "http://localhost:8000"
};
var localClient = new AmazonDynamoDBClient(config);
var usersTable = new UsersTable(localClient, "users");
```

3. **Create test tables:**
```bash
aws dynamodb create-table \
    --table-name users \
    --attribute-definitions AttributeName=pk,AttributeType=S \
    --key-schema AttributeName=pk,KeyType=HASH \
    --billing-mode PAY_PER_REQUEST \
    --endpoint-url http://localhost:8000
```

### Handling Null Values

**Problem:** Null values causing issues in queries or updates.

**Solution:**

1. **Use nullable types:**
```csharp
[DynamoDbAttribute("middle_name")]
public string? MiddleName { get; set; }
```

2. **Check for null before operations:**
```csharp fixture=quick-reference
if (user.MiddleName != null)
{
    await usersTable.Update(user.UserId)
        .Set(x => new UserUpdateModel { MiddleName = user.MiddleName })
        .UpdateAsync();
}
```

3. **Use attribute_exists for conditional operations:**
```csharp fixture=quick-reference
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel { Name = "New Name" })
    .Where(x => x.UserId.AttributeExists())
    .UpdateAsync();
```

### Working with Complex Types

**Problem:** Serializing complex objects to DynamoDB.

**Solution:**

DynamoDB supports nested objects (Maps):

```csharp
// Nested types are mapped with [DynamoDbEntity] (AOT-compatible, no reflection)
[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("street")]
    public string Street { get; set; } = string.Empty;

    [DynamoDbAttribute("city")]
    public string City { get; set; } = string.Empty;

    [DynamoDbAttribute("zip_code")]
    public string ZipCode { get; set; } = string.Empty;
}

[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    // Complex type stored as DynamoDB Map
    [DynamoDbMap]
    [DynamoDbAttribute("address")]
    public Address Address { get; set; } = new();

    // List of complex types
    [DynamoDbMap]
    [DynamoDbAttribute("previous_addresses")]
    public List<Address> PreviousAddresses { get; set; } = new();
}
```

## Testing Operation Context Assignments

### `DynamoDbOperationContext.Current` is null or not the context of my call

**Symptoms**
- After awaiting `GetItemAsync`, `ToListAsync`, `PutAsync`, etc., `DynamoDbOperationContext.Current` is `null`, or it is the context of an earlier call
- Assertions on `RawItems`, `ConsumedCapacity` or `PreOperationValues` fail

**Cause**
A builder terminal installs a new `OperationContextData` in the calling async flow when it starts and fills it when the call completes. `DynamoDbOperationContext` uses an `AsyncLocal`, and a change made inside an async method does not flow back to its caller, so `Current` is not set for the code that calls the terminal in these cases:

- The terminal is awaited inside another async method, and `Current` is read in the caller of that method (a helper `async Task` of your own). Read `Current` in the method that awaits the terminal. The generated convenience methods (`table.Users.GetAsync(id)`, `table.Users.PutAsync(user)`) are not such a method: `Current` is readable after you await them.
- Several calls were started from one flow (`Task.WhenAll`). `Current` points at the call that started last. Read the `Response` of each builder, or run each call in its own flow.
- The call failed, also at the mapping of the response to entities. `Current` keeps the previous operation.
- The terminal does not set the context: `ToDynamoDbResponseAsync()`. The batch get, batch write, transaction get and transaction write builders set `OperationType`, `EncryptionContextId`, the first `ConsumedCapacity` and `ResponseMetadata` only; read the items from their response.

**Solution**
Read `Current` in the method that awaits the builder terminal. See [Operation Context](../core-features/BasicOperations.md#operation-context).

```csharp
var orders = await table.Orders.Query(x => x.CustomerId == "c1").ToListAsync();
var rawItems = DynamoDbOperationContext.Current?.RawItems;
```

To observe the object that each of several parallel calls produced, subscribe to the internal diagnostics event before invoking the operations. The event fires once per completed call, in the flow of that call, with the object that the call filled. Unsubscribe in a `finally` block.

```csharp
using Oproto.FluentDynamoDb.Context;

OperationContextData? captured = null;
void Handler(OperationContextData? ctx) => captured = ctx;

DynamoDbOperationContextDiagnostics.ContextAssigned += Handler;
try
{
    await builder.ToListAsync<MyEntity>();

    captured.Should().NotBeNull();
    captured!.RawItems.Should().NotBeNull();
}
finally
{
    DynamoDbOperationContextDiagnostics.ContextAssigned -= Handler;
}
```

> **Warning**  
> `DynamoDbOperationContextDiagnostics` is intended for diagnostics and test scenarios only. Production code reads the metadata from `DynamoDbOperationContext.Current`.

## Third-Party Analyzer False Positives

### SonarQube S6966: "Await PutAsync instead" in Transaction Composition

**Symptoms:**
- SonarQube/SonarCloud reports warning S6966 on each `.Add()` call inside a transaction
- Message: "Await PutAsync instead" (or UpdateAsync, DeleteAsync)

**Example triggering the warning:**
```csharp fixture=quick-reference
var line = new OrderLine { CustomerId = customerId, LineId = "line-1" };

await DynamoDbTransactions.Write
    .Add(ordersTable.OrderLines.Put(line))  // ⚠ S6966: "Await PutAsync instead"
    .Add(ordersTable.Orders.Update(Order.Keys.Pk(customerId), Order.Keys.Sk("order-1")).Set(x => new OrderUpdateModel { Status = "shipped" }))  // ⚠ S6966
    .ExecuteAsync();
```

**Cause:**
SonarQube rule S6966 ("Awaitable method should be used") detects that `PutItemRequestBuilder<T>` has a `PutAsync()` extension method available and suggests awaiting it. The analyzer doesn't understand the compositional builder pattern — in this context, `Put(entity)` creates a builder object that gets composed into the transaction via `.Add()`, not one that should be executed independently.

**Why it's a false positive:**
Calling `.PutAsync()` on the individual builder would execute the Put operation **outside** the transaction, which defeats the purpose of using a transaction. The correct execution point is `.ExecuteAsync()` on the `TransactionWriteBuilder`, which executes all operations atomically.

This is the same category of false positive that affects other .NET libraries with builder patterns (e.g., EF Core's `DbContext.Add` vs `AddAsync`).

**Solution:**

Suppress S6966 at the call site:

```csharp fixture=quick-reference
var line = new OrderLine { CustomerId = customerId, LineId = "line-1" };

#pragma warning disable S6966 // Builders are composed into transaction, not executed individually
await DynamoDbTransactions.Write
    .Add(ordersTable.OrderLines.Put(line))
    .Add(ordersTable.Orders.Update(Order.Keys.Pk(customerId), Order.Keys.Sk("order-1")).Set(x => new OrderUpdateModel { Status = "shipped" }))
    .ExecuteAsync();
#pragma warning restore S6966
```

Or suppress for a file or project in your `.editorconfig`:
```ini
[*.cs]
dotnet_diagnostic.S6966.severity = suggestion
```

**Note:** This warning comes from SonarAnalyzer.CSharp, not from Oproto.FluentDynamoDb. The library itself does not produce this warning.

**See Also:**
- [SonarSource Community — S6966 false positives](https://community.sonarsource.com/t/csharpsquid-s6966-should-not-be-given-for-dbcontext-add/117655)


## Getting Help

If you're still experiencing issues:

1. **Check existing issues:**
   - [GitHub Issues](https://github.com/oproto/Oproto.FluentDynamoDb/issues)

2. **Create a minimal reproduction:**
   - Isolate the problem
   - Create a small, complete example
   - Include error messages and stack traces

3. **Provide context:**
   - Library version
   - .NET version
   - AWS SDK version
   - Operating system
   - IDE and version

4. **Review documentation:**
   - [Getting Started](../getting-started/README.md)
   - [Core Features](../core-features/README.md)
   - [Advanced Topics](../advanced-topics/README.md)

## See Also

- [Error Handling Guide](ErrorHandling.md)
- [Attribute Reference](AttributeReference.md)
- [Format Specifiers](FormatSpecifiers.md)
- [Performance Optimization](../advanced-topics/PerformanceOptimization.md)
- [AWS DynamoDB Troubleshooting](https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/Programming.Errors.html)
