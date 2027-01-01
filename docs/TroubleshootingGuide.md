# Troubleshooting Guide

This guide helps you diagnose and resolve common issues when using the DynamoDB source generator.

## Table of Contents
- [Source Generator Issues](#source-generator-issues)
- [Compilation Errors](#compilation-errors)
- [Runtime Errors](#runtime-errors)
- [Performance Issues](#performance-issues)
- [Configuration Problems](#configuration-problems)
- [Diagnostic Messages](#diagnostic-messages)

## Source Generator Issues

### Source Generator Not Running

**Symptoms:**
- No generated code files appear
- IntelliSense doesn't show generated methods
- Build succeeds but generated functionality is missing

**Causes and Solutions:**

#### 1. Missing `partial` Keyword
```csharp skip
// ❌ Wrong - missing partial keyword
[DynamoDbTable("users")]
public class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; }
}
```

```csharp
// ✅ Correct - class marked as partial
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; }
}
```

#### 2. Missing DynamoDbTable Attribute
```csharp skip
// ❌ Wrong - no table attribute
public partial class User
{
    [PartitionKey]
    public string Id { get; set; }
}
```

```csharp
// ✅ Correct - table attribute present
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; }
}
```

#### 3. Clean and Rebuild
```bash
# Clean solution
dotnet clean

# Restore packages
dotnet restore

# Rebuild
dotnet build
```

#### 4. Check Generated Files Location
Generated files are typically located at:
- **Visual Studio**: Dependencies → Analyzers → Oproto.FluentDynamoDb.SourceGenerator
- **Rider**: External Libraries → Generated Files
- **VS Code**: Check `.generated` folder in project directory

### Source Generator Crashes

**Symptoms:**
- Build fails with analyzer errors
- "Source generator threw an exception" messages

**Diagnostic Steps:**

#### 1. Enable Detailed Logging
Add to your `.csproj` file:
```xml
<PropertyGroup>
    <EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>
    <CompilerGeneratedFilesOutputPath>Generated</CompilerGeneratedFilesOutputPath>
</PropertyGroup>
```

#### 2. Check MSBuild Output
```bash
dotnet build -v detailed
```

Look for source generator error messages in the output.

#### 3. Isolate the Problem
Create a minimal test entity:
```csharp
[DynamoDbTable("test")]
public partial class TestEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
}
```

If this works, gradually add complexity to identify the problematic configuration.

## Compilation Errors

### CS0246: Type or Namespace Not Found

**Error Message:**
```
CS0246: The type or namespace name 'UserFields' could not be found
```

**Cause:** There is no top-level `UserFields` type. The generator emits the nested classes `User.Fields` and `User.Keys` inside the entity, so write `User.Fields.Id`. If `User.Fields` is missing too, the source generator didn't run or the generated code wasn't included in the compilation.

**Solutions:**

#### 1. Verify Entity Configuration
```csharp
// Ensure all required attributes are present
[DynamoDbTable("users")]  // ✅ Required
public partial class User  // ✅ Must be partial
{
    [PartitionKey]           // ✅ Required - exactly one per entity
    [DynamoDbAttribute("pk")] // ✅ Required for mapped properties
    public string Id { get; set; } = string.Empty;
}
```

#### 2. Check Build Order
Ensure the source generator project builds before projects that use it:
```xml
<ProjectReference Include="..\Oproto.FluentDynamoDb\Oproto.FluentDynamoDb.csproj" />
```

#### 3. Force Regeneration
```bash
# Delete bin and obj folders
rm -rf bin obj

# Rebuild
dotnet build
```

### CS0103: Name Does Not Exist in Current Context

**Error Message:**
```
CS0103: The name 'UserKeys' does not exist in the current context
```

**Cause:** There is no top-level `UserKeys` class. The generator emits the key builder as the nested class `User.Keys`, and only creates `Pk()` and `Sk()` for keys that have a `Prefix` or are `[Computed]`.

**Solution:**
Use `User.Keys` and verify the entity has prefixed key attributes:
```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey(Prefix = "USER")]  // ✅ This generates User.Keys.Pk() method
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;

    [SortKey(Prefix = "PROFILE")]    // ✅ This generates User.Keys.Sk() method
    [DynamoDbAttribute("sk")]
    public string SortKey { get; set; } = string.Empty;
}

// Generated User.Keys class will be available
var pk = User.Keys.Pk("user123");   // "USER#user123"
var sk = User.Keys.Sk("main");      // "PROFILE#main"
```

### CS0534: Does Not Implement Interface Member

**Error Message:**
```
CS0534: 'User' does not implement interface member 'IDynamoDbEntity.ToDynamoDb<TSelf>(TSelf)'
```

**Cause:** Entity class doesn't properly implement `IDynamoDbEntity` interface.

**Solution:**
Ensure the entity is properly configured for source generation:
```csharp
[DynamoDbTable("users")]
public partial class User  // ✅ Must be partial for interface implementation
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;

    // Source generator will implement IDynamoDbEntity methods
}
```

## Runtime Errors

### DynamoDbMappingException

**Error Message:**
```
DynamoDbMappingException: Failed to execute Query operation and map to User. Error: Failed to convert DynamoDB attribute 'LoginCount' to Int32. Attribute type: String, Attribute value: "abc"
```

**Causes and Solutions:**

#### 1. Required Attribute Missing in a Projection

An entity read leaves a property at its initial value when the item has no such attribute. A projection property whose type is a non-nullable value-type scalar or enum (for example `int`) throws instead, because a missing attribute would look like a stored `0`:

```
DynamoDbMappingException: Failed to execute Query operation and map to UserLogins. Error: Required attribute 'loginCount' is missing from DynamoDB item. Property 'LoginCount' on type UserLogins is not nullable and requires this attribute.
```

```csharp skip
// ❌ Problem: an item without "loginCount" throws
[DynamoDbProjection(typeof(User))]
public partial class UserLogins
{
    public string UserId { get; set; } = string.Empty;
    public int LoginCount { get; set; }
}
```

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("loginCount")]
    public int LoginCount { get; set; }
}

// ✅ Solution: make the projection property nullable if the attribute might be missing
[DynamoDbProjection(typeof(User))]
public partial class UserLogins
{
    public string UserId { get; set; } = string.Empty;
    public int? LoginCount { get; set; }
}
```

A manual `.WithProjection(...)` that leaves out the attribute causes the same error. Include the attribute in the string. See [Projection Models](core-features/ProjectionModels.md#nullable-properties-and-required-attributes) for the types that this applies to.

#### 2. Attribute Name Mismatch

A name that matches no attribute of the item does not throw on read: the property keeps its initial value. Compare the `[DynamoDbAttribute]` names with the stored names when a property comes back empty.

```csharp
// ❌ Problem: Attribute name doesn't match DynamoDB
[DynamoDbAttribute("user_name")]  // DynamoDB has "name"
public string Name { get; set; } = string.Empty;
```

```csharp
// ✅ Solution: Use correct attribute name
[DynamoDbAttribute("name")]       // Matches DynamoDB attribute
public string Name { get; set; } = string.Empty;
```

#### 3. Type Conversion Issues

The stored attribute type differs from the property type, for example a string stored where the property is an `int`. Fix the stored data or the property type.

```csharp
// ❌ Problem: Type mismatch
[DynamoDbAttribute("created_at")]
public DateTime CreatedAt { get; set; }  // DynamoDB stores as string
```

```csharp
// ✅ Solution: Handle type conversion properly
[DynamoDbAttribute("created_at")]
public DateTime CreatedAt { get; set; }  // Generator handles ISO string conversion
```

### InvalidOperationException: Multiple Partition Keys

**Error Message:**
```
InvalidOperationException: Entity 'User' has multiple partition keys defined
```

**Cause:** More than one property marked with `[PartitionKey]`.

**Solution:**
```csharp skip
// ❌ Wrong - multiple partition keys
public partial class User
{
    [PartitionKey]
    public string TenantId { get; set; } = string.Empty;

    [PartitionKey]  // ❌ Second partition key
    public string UserId { get; set; } = string.Empty;
}
```

```csharp
// ✅ Correct - use computed composite key
[DynamoDbTable("users")]
public partial class User
{
    public string TenantId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;

    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed(nameof(TenantId), nameof(UserId))]
    public string Pk { get; set; } = string.Empty;
}
```

### ArgumentException: Invalid Key Format

**Error Message:**
```
ArgumentException: Invalid key format for computed property 'Pk'
```

**Cause:** Computed key source properties are null or invalid.

**Solution:**
```csharp
// ✅ Validate source properties before mapping
public async Task<User> CreateUserAsync(User user)
{
    if (string.IsNullOrEmpty(user.TenantId))
        throw new ArgumentException("TenantId is required");
    
    if (string.IsNullOrEmpty(user.UserId))
        throw new ArgumentException("UserId is required");

    await _table.Put().WithItem(user).PutAsync();
    return user;
}
```

### ConditionalCheckFailedException

**Error Message:**
```
ConditionalCheckFailedException: The conditional request failed
```

**Cause:** Condition expression evaluated to false.

**Common Scenarios and Solutions:**

#### 1. Item Already Exists
```csharp fixture=troubleshooting-guide
try
{
    await _table.Users.Put(user)
        .Where(x => x.Id.AttributeNotExists())
        .PutAsync();
}
catch (DynamoDbMappingException ex) when (ex.InnerException is ConditionalCheckFailedException)
{
    throw new InvalidOperationException($"User with ID {user.Id} already exists");
}
```

#### 2. Item Doesn't Exist for Update
```csharp fixture=troubleshooting-guide
try
{
    await _table.Users.Update(User.Keys.Pk(userId))
        .Set(x => new UserUpdateModel { Name = newName })
        .Where(x => x.Id.AttributeExists())
        .UpdateAsync();
}
catch (DynamoDbMappingException ex) when (ex.InnerException is ConditionalCheckFailedException)
{
    throw new InvalidOperationException($"User with ID {userId} not found");
}
```

#### 3. Version Conflict (Optimistic Locking)
```csharp fixture=troubleshooting-guide
try
{
    await _table.Users.Update(User.Keys.Pk(userId))
        .Set(x => new UserUpdateModel { Name = newName, Version = currentVersion + 1 })
        .Where(x => x.Version == currentVersion)
        .UpdateAsync();
}
catch (DynamoDbMappingException ex) when (ex.InnerException is ConditionalCheckFailedException)
{
    throw new InvalidOperationException("User was modified by another process. Please refresh and try again.");
}
```

## Performance Issues

### Slow Query Performance

**Symptoms:**
- Queries take longer than expected
- High consumed capacity units

**Diagnostic Steps:**

#### 1. Enable Capacity Monitoring
```csharp fixture=troubleshooting-guide
var query = _table.TenantIndex.Query<User>(x => x.TenantId == tenantId)
    .ReturnTotalConsumedCapacity();

var users = await query.ToListAsync();

// Access capacity via builder.Response
Console.WriteLine($"Consumed RCU: {query.Response?.ConsumedCapacity?.ReadCapacityUnits}");
Console.WriteLine($"Items returned: {users.Count}");
```

#### 2. Check Query Patterns
```csharp fixture=troubleshooting-guide
// ❌ Inefficient - scan operation (requires [Scannable] attribute)
var scannedUsers = await _table.Users.Scan()
    .WithFilter(x => x.Status == "active")
    .ToListAsync();

// ✅ Efficient - query with GSI
var activeUsers = await _table.StatusIndex.Query<User>(x => x.Status == "active")
    .ToListAsync();
```

#### 3. Optimize Projections

```csharp fixture=troubleshooting-guide
// ❌ Inefficient - returns all attributes
var users = await _table.TenantIndex.Query<User>(x => x.TenantId == tenantId)
    .ToListAsync();

// ✅ Efficient - a projection model requests only the attributes it reads
var userSummaries = await _table.TenantIndex.Query<UserSummary>(x => x.TenantId == tenantId)
    .ToListAsync();
```

A manual projection is the alternative. The string is sent as written, so alias reserved words such as `name` and include the key attributes (without them an entity query returns an empty list):

```csharp fixture=troubleshooting-guide
var manualSummaries = await _table.TenantIndex.Query<User>(x => x.TenantId == tenantId)
    .WithProjection("pk, #n, email")
    .WithAttribute("#n", "name")
    .ToListAsync();
```

See [Projection Models](core-features/ProjectionModels.md) and [Troubleshooting: Projection Errors](reference/Troubleshooting.md#projection-errors).

### Memory Usage Issues

**Symptoms:**
- High memory consumption
- OutOfMemoryException with large result sets

**Solutions:**

#### 1. Use Pagination
```csharp fixture=troubleshooting-guide
public async Task<List<User>> GetAllUsersPagedAsync(string tenantId)
{
    var allUsers = new List<User>();
    Dictionary<string, AttributeValue>? lastEvaluatedKey = null;

    do
    {
        var query = _table.TenantIndex.Query<User>(x => x.TenantId == tenantId)
            .Take(100); // Process in batches

        if (lastEvaluatedKey != null)
        {
            query = query.StartAt(lastEvaluatedKey);
        }

        var users = await query.ToListAsync();
        allUsers.AddRange(users);

        // Access pagination key via builder.Response
        lastEvaluatedKey = query.Response?.LastEvaluatedKey;

    } while (lastEvaluatedKey?.Count > 0);

    return allUsers;
}
```

#### 2. Stream Processing
```csharp fixture=troubleshooting-guide
public async IAsyncEnumerable<User> GetUsersStreamAsync(string tenantId)
{
    Dictionary<string, AttributeValue>? lastEvaluatedKey = null;

    do
    {
        var query = _table.TenantIndex.Query<User>(x => x.TenantId == tenantId)
            .Take(50);

        if (lastEvaluatedKey != null)
        {
            query = query.StartAt(lastEvaluatedKey);
        }

        var users = await query.ToListAsync();
        
        foreach (var user in users)
        {
            yield return user;
        }

        // Access pagination key via builder.Response
        lastEvaluatedKey = query.Response?.LastEvaluatedKey;

    } while (lastEvaluatedKey?.Count > 0);
}


// Usage
public async Task PrintUsersAsync(string tenantId)
{
    await foreach (var user in GetUsersStreamAsync(tenantId))
    {
        // Process one user at a time
        Console.WriteLine($"Processing {user.Name}");
    }
}
```

## Configuration Problems

### Missing Package References

**Error Message:**
```
CS0246: The type or namespace name 'DynamoDbTableAttribute' could not be found
```

**Solution:**
Ensure proper package references in `.csproj`:
```xml
<PackageReference Include="Oproto.FluentDynamoDb" Version="0.2.0" />
```

### Wrong Target Framework

**Error Message:**
```
Source generators require .NET 5.0 or later
```

**Solution:**
Update target framework in `.csproj`:
```xml
<PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>  <!-- ✅ .NET 8 or later -->
    <!-- <TargetFramework>netstandard2.1</TargetFramework>  ❌ Too old -->
</PropertyGroup>
```

### Missing Using Statements

**Error Message:**
```
CS0246: The type or namespace name 'DynamoDbTableAttribute' could not be found
```

**Solution:**
Add required using statements:
```csharp
using Oproto.FluentDynamoDb.Attributes;  // ✅ For attributes
using Oproto.FluentDynamoDb.Entities;    // ✅ For IDynamoDbEntity
```

Or enable global usings in `.csproj`:
```xml
<PropertyGroup>
    <ImplicitUsings>enable</ImplicitUsings>
</PropertyGroup>
```

## Diagnostic Messages

The source generator provides diagnostic messages to help identify configuration issues:

### DYNDB001: Missing Partition Key

**Message:** `Entity 'User' must have exactly one property marked with [PartitionKey]`

**Solution:**
```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]  // ✅ Add this
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
}
```

### DYNDB002: Multiple Partition Keys

**Message:** `Entity 'User' has multiple partition keys defined`

**Solution:**
Use computed composite key instead:
```csharp
[DynamoDbTable("users")]
public partial class User
{
    public string TenantId { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;

    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed(nameof(TenantId), nameof(UserId))]
    public string Pk { get; set; } = string.Empty;
}
```

### DYNDB021: Reserved Word Usage

**Message:** `Property 'Status' uses DynamoDB reserved word. Consider using [DynamoDbAttribute] with different name`

**Solution:**
```csharp
// ✅ Use attribute to map to different name
[DynamoDbAttribute("item_status")]  // Avoid reserved word "status"
public string Status { get; set; } = string.Empty;
```

### DYNDB027: Scalability Warning

**Message:** `Entity 'User' may have scalability issues. Consider using composite partition keys for better distribution`

**Solution:**
```csharp
// ❌ Potential hot partition
[PartitionKey]
[DynamoDbAttribute("pk")]
public string Status { get; set; } = string.Empty;  // All items have same PK
```

```csharp
// ✅ Better distribution
[DynamoDbTable("users")]
public partial class User
{
    public string TenantId { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;

    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed(nameof(TenantId), nameof(Status))]
    public string Pk { get; set; } = string.Empty;  // Distributed across tenants
}
```

### DYNDB010: Non-Partial Class

**Message:** `Class 'User' must be marked as partial for source generation`

**Solution:**
```csharp skip
// ❌ Missing partial keyword
[DynamoDbTable("users")]
public class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
}
```

```csharp
// ✅ Add partial keyword
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
}
```

### PROJ001, PROJ002, PROJ004, PROJ007, PROJ008: Projection Declarations

A class marked `[DynamoDbProjection(typeof(Source))]` is checked against its source entity at compile time:

| Code | Message | Fix |
|------|---------|-----|
| [PROJ001](diagnostics/PROJ/PROJ001.md) | `Property 'Nope' on projection 'UserSummary' does not exist on source entity 'User'` | Rename the property to match a property of the source entity (case-sensitive). |
| [PROJ002](diagnostics/PROJ/PROJ002.md) | `Property 'Name' type 'int' on projection 'UserSummary' does not match source entity type 'string'` | Use the source property's type. Only nullability may differ. |
| [PROJ004](diagnostics/PROJ/PROJ004.md) | `Projection class 'UserSummary' must be declared as 'partial' to support source generation` | Add `partial`. |
| [PROJ007](diagnostics/PROJ/PROJ007.md) | `Property 'UserId' on projection 'UserSummary' cannot be mapped: its setter is 'init', which the generated mapper cannot call. Declare it with '{ get; set; }'` | Use `{ get; set; }`. The same code reports a `record` projection: declare a `partial class`. |
| [PROJ008](diagnostics/PROJ/PROJ008.md) (warning) | `Attribute 'DynamoDbAttribute' on projection property 'Name' is ignored. Mapping settings come from source property 'Name'.` | Remove the attribute from the projection property. Change the source property instead. |

See [Projection Models](core-features/ProjectionModels.md#mapping-rules) for all mapping rules.

### DYNDB133: [Encrypted] on a Collection, Map or Nested Entity
`[Encrypted]` encrypts one value per property. On a `List<T>`, `HashSet<T>`, array, dictionary, nested entity, `GeoLocation` or `[JsonBlob]` property the generator reports [DYNDB133](diagnostics/DYNDB/DYNDB133.md) and generates no code for the entity. Before this diagnostic existed the build failed with `CS0117` (`Parse`) or `CS1525` in a generated file.
**Fix:** mark one property per value with `[Encrypted]`, or serialize the value to one string and encrypt that string. A `byte[]` can be encrypted as it is.
### DYNDB134 to DYNDB141, DYNDB160 and DYNDB161: Property and Entity Shapes
Each of these shapes failed with errors in a generated file (`CS0117`, `CS1503`, `CS8852`, `CS0029`). The generator now reports one error that names the property or the type, and generates no code for the entity:
| Code | Shape | Fix |
|------|-------|-----|
| [DYNDB134](diagnostics/DYNDB/DYNDB134.md) | A map key that is not a string, a map value or list element that is a nested entity, list, dictionary or nullable value (`Dictionary<int, string>`, `List<int?>`) | Use a `string` key and a supported value or element type, a `[DynamoDbMap]` nested type, or `[JsonBlob]`. |
| [DYNDB135](diagnostics/DYNDB/DYNDB135.md) | A nested entity, or a `List<T>` of nested entities, without `[DynamoDbMap]` | Add `[DynamoDbMap]` to the property. |
| [DYNDB136](diagnostics/DYNDB/DYNDB136.md) | A mapped property with an `init` accessor, without a setter, or with `required` | Declare it with `{ get; set; }` and without `required`. |
| [DYNDB137](diagnostics/DYNDB/DYNDB137.md) | A struct, an abstract class, or a positional record or class whose constructors all need arguments | Declare a class or record class with the properties in its body. |
| [DYNDB138](diagnostics/DYNDB/DYNDB138.md) | An enum with a `Format` other than `G`, `F` or `D` | Use `D`, `G` or `F`, or remove the `Format`. |
| [DYNDB139](diagnostics/DYNDB/DYNDB139.md) | An entity that uses (`[DynamoDbMap]` or `[RelatedEntity]`) an entity that has one of these errors | Fix the error of the used entity. |
| [DYNDB140](diagnostics/DYNDB/DYNDB140.md) | `[BlobStorage]` and `[Encrypted]` on one property | Keep `[BlobStorage]` with `[Sensitive]` and encrypt the content in the blob provider (for example S3 server-side encryption), or use `[Encrypted]` on an inline property. |
| [DYNDB141](diagnostics/DYNDB/DYNDB141.md) | A `[RelatedEntity]` with a sort key pattern whose type (the property type, the element of the collection or `EntityType`) is not an entity, such as a plain class | Mark the type with `[DynamoDbTable]` for the same table, or remove `[RelatedEntity]`. |
| [DYNDB160](diagnostics/DYNDB/DYNDB160.md) | A projection of an entity that has one of these errors | Fix the error of the source entity. |
| [DYNDB161](diagnostics/DYNDB/DYNDB161.md) | An index with `[UseProjection]` of a projection that has an error (PROJ001, PROJ002 and others) | Fix the error of the projection. |
A mapped property of an unknown type (`string[]`, `Uri`, `object`, a class that is not a `[DynamoDbEntity]`) is [DYNDB009](diagnostics/DYNDB/DYNDB009.md) and also stops generation for the entity. A property without `[DynamoDbAttribute]` is not checked.
## Getting Help

### Enable Verbose Logging

Add to your application configuration:
```json
{
  "Logging": {
    "LogLevel": {
      "Oproto.FluentDynamoDb": "Debug",
      "Amazon.DynamoDBv2": "Information"
    }
  }
}
```

### Collect Diagnostic Information

When reporting issues, include:

1. **Entity Definition:**
```csharp
// Include your complete entity class
[DynamoDbTable("table-name")]
public partial class YourEntity
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;

    // All other properties with attributes
}
```

2. **Generated Code:**
Check the generated files in your IDE and include relevant snippets.

3. **Error Messages:**
Include complete error messages and stack traces.

4. **Environment Information:**
- .NET version
- Package versions
- IDE/Editor used

5. **Minimal Reproduction:**
Create the smallest possible example that reproduces the issue.

### Common Debugging Steps

1. **Start Simple:** Create a minimal entity and verify it works
2. **Add Complexity Gradually:** Add one feature at a time
3. **Check Generated Code:** Examine what the source generator produces
4. **Enable Logging:** Use verbose logging to see what's happening
5. **Compare Working Examples:** Use the code examples in this documentation as reference

This troubleshooting guide should help you resolve most common issues with the DynamoDB source generator. If you encounter issues not covered here, consider creating a minimal reproduction case and seeking help from the community.