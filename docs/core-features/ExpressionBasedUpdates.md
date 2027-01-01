---
title: "Expression-Based Update Operations"
category: "core-features"
order: 35
keywords: ["update", "expressions", "type-safe", "SET", "ADD", "REMOVE", "DELETE", "UpdateItem"]
---

[Documentation](../README.md) > [Core Features](README.md) > Expression-Based Updates

# Expression-Based Update Operations

Type-safe, expression-based update operations for DynamoDB UpdateItem requests with compile-time validation, IntelliSense support, and automatic parameter generation.

---

## Table of Contents

- [Overview](#overview)
- [Quick Start](#quick-start)
- [Source-Generated Classes](#source-generated-classes)
- [SET Operations](#set-operations)
- [ADD Operations](#add-operations)
- [REMOVE Operations](#remove-operations)
- [DELETE Operations](#delete-operations)
- [DynamoDB Functions](#dynamodb-functions)
- [Arithmetic Operations](#arithmetic-operations)
- [Combined Operations](#combined-operations)
- [Format Strings](#format-strings)
- [Field Encryption](#field-encryption)
- [Migration Guide](#migration-guide)
- [IntelliSense Experience](#intellisense-experience)
- [Error Handling](#error-handling)
- [Best Practices](#best-practices)

---

## Overview

Expression-based updates provide a type-safe alternative to string-based update expressions. Instead of writing raw DynamoDB expression strings, you write C# lambda expressions that are translated at runtime.

### Benefits

✅ **Type Safety** - Compile-time checking of property names and types
✅ **IntelliSense** - Full IDE support with autocomplete and documentation
✅ **Refactoring** - Rename properties safely across your codebase
✅ **Automatic Parameters** - No manual parameter binding required
✅ **Format Strings** - Automatic application of date/number formats
✅ **Encryption** - Transparent field-level encryption support
✅ **AOT Compatible** - Works with Native AOT compilation

### Comparison with String-Based Approach

**String-Based (Traditional)**
```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set("SET #name = {0}, login_count = login_count + {1}", "John Doe", 1)
    .WithAttribute("#name", "name")
    .UpdateAsync();
```

**Expression-Based (New)**
```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        Name = "John Doe",
        LoginCount = x.LoginCount.Add(1)
    })
    .UpdateAsync();
```

---

## Quick Start

### 1. Define Your Entity

The examples on this page use the `User` entity below (and a `Product` entity, shown where it is first used). The source generator creates a `UsersTable` class for it, and the examples call it through a `usersTable` variable.

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    
    [DynamoDbAttribute("description")]
    public string? Description { get; set; }
    
    [DynamoDbAttribute("middle_name")]
    public string? MiddleName { get; set; }
    
    [DynamoDbAttribute("temp_data")]
    public string? TempData { get; set; }
    
    [DynamoDbAttribute("cached_value")]
    public string? CachedValue { get; set; }
    
    [DynamoDbAttribute("login_count")]
    public int LoginCount { get; set; }
    
    [DynamoDbAttribute("view_count")]
    public int ViewCount { get; set; }
    
    [DynamoDbAttribute("credits")]
    public int Credits { get; set; }
    
    [DynamoDbAttribute("count")]
    public int Count { get; set; }
    
    [DynamoDbAttribute("score")]
    public int Score { get; set; }
    
    [DynamoDbAttribute("base_score")]
    public int BaseScore { get; set; }
    
    [DynamoDbAttribute("bonus_score")]
    public int BonusScore { get; set; }
    
    [DynamoDbAttribute("total_score")]
    public int TotalScore { get; set; }
    
    [DynamoDbAttribute("balance")]
    public decimal Balance { get; set; }
    
    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags { get; set; } = new();
    
    [DynamoDbAttribute("history")]
    public List<string> History { get; set; } = new();
    
    [DynamoDbAttribute("recent_activity")]
    public List<string> RecentActivity { get; set; } = new();
    
    [DynamoDbAttribute("created_at")]
    public DateTime CreatedAt { get; set; }
    
    [DynamoDbAttribute("updated_at")]
    public DateTime UpdatedAt { get; set; }
}
```

### 2. Use Generated Classes

The source generator automatically creates two helper classes:

- `UserUpdateExpressions` - Parameter type with wrapped properties
- `UserUpdateModel` - Return type with nullable properties

### 3. Write Type-Safe Updates

```csharp fixture=expression-updates
// The generated table class takes the client and the table name
var usersTable = new UsersTable(client, "users");

await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        Name = "John Doe",
        LoginCount = x.LoginCount.Add(1)
    })
    .UpdateAsync();
```

---

## Source-Generated Classes

For each entity, the source generator creates helper classes that enable type-safe update expressions.

### UpdateExpressions Class

Contains properties wrapped in `UpdateExpressionProperty<T>` to enable extension methods:

```csharp
// Generated automatically
public partial class UserUpdateExpressions
{
    public UpdateExpressionProperty<string> Name { get; } = new();
    public UpdateExpressionProperty<int> LoginCount { get; } = new();
    public UpdateExpressionProperty<HashSet<string>> Tags { get; } = new();
}
```

### UpdateModel Class

Contains nullable versions of all properties for the return type:

```csharp
// Generated automatically
public partial class UserUpdateModel
{
    public string? Name { get; set; }
    public int? LoginCount { get; set; }
    public HashSet<string>? Tags { get; set; }
}
```

### How It Works

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        //  ^-- UserUpdateExpressions parameter
        //      Provides access to wrapped properties
        
        Name = "John",
        //     ^-- Simple value assignment → SET operation
        
        LoginCount = x.LoginCount.Add(1)
        //           ^-- Extension method → ADD operation
    })
    .UpdateAsync();
```

### Single-Operation Form

When you update one list or set property with one of the operations below, the operation can be the whole body of `Set`. The object initializer form gives the same result and also updates several properties in one call.

```csharp fixture=expression-updates
// Single-operation form: one property, one operation
await usersTable.Update("user123")
    .Set(x => x.History.Append("login"))
    .UpdateAsync();
// Generated: SET #history = list_append(#history, :p0)
await usersTable.Update("user123")
    .Set(x => x.Tags.Add("premium"))
    .UpdateAsync();
// Generated: ADD #tags :p0
// Object initializer form: the same operation, with other properties
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel { History = x.History.Append("login"), Name = "John" })
    .UpdateAsync();
```

The single-operation form accepts the extension methods on an update property: `Append`, `Prepend`, `AppendRange`, `PrependRange`, `ListAppend`, `ListPrepend`, `SetAt` (also chained: `x.History.SetAt(0, "a").SetAt(1, "b")`), `RemoveAt`, and `Add` and `Delete` on a set. A body that is anything else (a constant, a call on a local variable, a property read, or another helper such as numeric `Add`, `Remove`, `IfNotExists` or `NoUpdate`; use the object initializer for those) throws `UnsupportedExpressionException` as soon as `Set(...)` translates the lambda (not when `UpdateAsync()` runs), and the message shows the object initializer form.

---

## SET Operations

SET operations assign values to attributes. This is the most common update operation.

### Simple Value Assignment

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        Name = "John Doe",
        Email = "john@example.com",
        Status = "active"
    })
    .UpdateAsync();
```

**Generated Expression:**
```
SET #name = :p0, #email = :p1, #status = :p2
```

> The expression listings on this page use readable attribute names such as `#name` and `#login_count`. The translator itself numbers the placeholders (`#attr0`, `#attr1`, ... and `:p0`, `:p1`, ...), so a logged request shows `SET #attr0 = :p0, #attr1 = :p1, #attr2 = :p2`.

### Using Variables

```csharp fixture=expression-updates
var newName = "John Doe";
var timestamp = DateTime.UtcNow;

await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        Name = newName,
        UpdatedAt = timestamp
    })
    .UpdateAsync();
```

### Conditional Assignment with if_not_exists

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        ViewCount = x.ViewCount.IfNotExists(0)
    })
    .UpdateAsync();
```

**Generated Expression:**
```
SET #view_count = if_not_exists(#view_count, :p0)
```

---

## ADD Operations

ADD operations atomically increment numbers or add elements to sets.

### Atomic Increment

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        LoginCount = x.LoginCount.Add(1),
        ViewCount = x.ViewCount.Add(5)
    })
    .UpdateAsync();
```

**Generated Expression:**
```
ADD #login_count :p0, #view_count :p1
```

### Atomic Decrement

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        Credits = x.Credits.Add(-10)  // Subtract 10
    })
    .UpdateAsync();
```

### Add to Set

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        Tags = x.Tags.Add("premium", "verified")
    })
    .UpdateAsync();
```

**Generated Expression:**
```
ADD #tags :p0
```

Where `:p0` is a string set containing `["premium", "verified"]`.

### Nullable Property Support

ADD operations work seamlessly with nullable properties:

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("login_count")]
    public int? LoginCount { get; set; }  // Nullable
    
    [DynamoDbAttribute("tags")]
    public HashSet<string>? Tags { get; set; }  // Nullable
}

// Usage - works with nullable properties
var usersTable = new UsersTable(client, "users");

await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        LoginCount = x.LoginCount.Add(1),  // Works with int?
        Tags = x.Tags.Add("new-tag")  // Works with HashSet<string>?
    })
    .UpdateAsync();
```

**How It Works:**
- Extension methods have overloads for both `T` and `T?` types
- DynamoDB's ADD operation creates the attribute if it doesn't exist
- For numbers: initializes to 0, then adds the value
- For sets: creates an empty set, then adds the elements

---

## REMOVE Operations

REMOVE operations delete entire attributes from an item.

### Remove Single Attribute

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        TempData = x.TempData.Remove()
    })
    .UpdateAsync();
```

**Generated Expression:**
```
REMOVE #temp_data
```

### Remove Multiple Attributes

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        TempData = x.TempData.Remove(),
        CachedValue = x.CachedValue.Remove()
    })
    .UpdateAsync();
```

**Generated Expression:**
```
REMOVE #temp_data, #cached_value
```

### Important Notes

⚠️ **Cannot Remove Key Attributes** - Partition and sort keys cannot be removed
⚠️ **Different from Setting Null** - REMOVE deletes the attribute entirely
⚠️ **Idempotent** - Safe to call even if attribute doesn't exist

---

## DELETE Operations

DELETE operations remove specific elements from sets (not to be confused with REMOVE which deletes entire attributes).

### Delete from String Set

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        Tags = x.Tags.Delete("old-tag", "deprecated")
    })
    .UpdateAsync();
```

**Generated Expression:**
```
DELETE #tags :p0
```

Where `:p0` is a string set containing `["old-tag", "deprecated"]`.

### Delete from Number Set

The `Product` entity used here has a `HashSet<int> CategoryIds` property (`[DynamoDbAttribute("category_ids")]`) next to its `ProductId` partition key and the `Price` and `Discount` properties.

```csharp fixture=expression-updates
await productsTable.Update("prod123")
    .Set(x => new ProductUpdateModel 
    {
        CategoryIds = x.CategoryIds.Delete(5, 10)
    })
    .UpdateAsync();
```

### Nullable Property Support

DELETE operations work with nullable set properties:

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("product_id")]
    public string ProductId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("category_ids")]
    public HashSet<int>? CategoryIds { get; set; }  // Nullable
}

// Usage - works with nullable properties
var productsTable = new ProductsTable(client, "products");

await productsTable.Update("prod123")
    .Set(x => new ProductUpdateModel 
    {
        CategoryIds = x.CategoryIds.Delete(5, 10)  // Works with HashSet<int>?
    })
    .UpdateAsync();
```

### Important Notes

⚠️ **Only for Sets** - DELETE only works with `HashSet<T>` and `HashSet<T>?` properties
⚠️ **Set Remains** - Unlike REMOVE, the attribute remains (as an empty set if all elements deleted)
⚠️ **Idempotent** - Safe to call even if elements don't exist in the set
⚠️ **Requires Existing Set** - If the attribute doesn't exist, DynamoDB returns an error

---

## DynamoDB Functions

DynamoDB provides built-in functions that can be used in update expressions.

### if_not_exists

Sets a value only if the attribute doesn't exist:

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        ViewCount = x.ViewCount.IfNotExists(0),
        CreatedAt = x.CreatedAt.IfNotExists(DateTime.UtcNow)
    })
    .UpdateAsync();
```

**Use Cases:**
- Initialize counters on first access
- Set default values for optional fields
- Prevent overwriting existing data

**Nullable Property Support:**
```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("view_count")]
    public int? ViewCount { get; set; }  // Nullable
}

var usersTable = new UsersTable(client, "users");

// Works with nullable properties
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel { ViewCount = x.ViewCount.IfNotExists(0) })
    .UpdateAsync();
```

### if_not_exists with Arithmetic

Combines `IfNotExists()` with arithmetic for counter patterns with non-zero defaults:

```csharp fixture=expression-updates
// Initialize to 100 if missing, then increment by 1
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        Count = x.Count.IfNotExists(100) + 1
    })
    .UpdateAsync();
```

**Generated Expression:**
```
SET #count = if_not_exists(#count, :p0) + :p1
```
Where `:p0` = 100 (default) and `:p1` = 1 (increment).

**Behavior:**
- If `Count` doesn't exist: sets to 101 (100 + 1)
- If `Count` exists with value 50: sets to 51 (50 + 1)

**Subtraction is also supported:**
```csharp fixture=expression-updates
// Initialize balance to 1000 if missing, then deduct 50
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel { Balance = x.Balance.IfNotExists(1000m) - 50m })
    .UpdateAsync();
```

**Counter Pattern Comparison:**

| Pattern | Use Case | Behavior if Missing |
|---------|----------|---------------------|
| `x.Count.Add(1)` | Simple counter | Creates with value 1 (ADD operation) |
| `x.Count + 1` | Increment existing | Fails (attribute must exist) |
| `x.Count.IfNotExists(0) + 1` | Counter with explicit zero default | Creates with value 1 |
| `x.Count.IfNotExists(100) + 1` | Counter with non-zero default | Creates with value 101 |

> **Tip:** For simple counters starting at zero, use `x.Count.Add(1)` which generates a DynamoDB `ADD` operation that automatically initializes missing attributes to 0.

### list_append

Appends elements to the end of a list:

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        History = x.History.ListAppend("login", "profile-view")
    })
    .UpdateAsync();
```

**Generated Expression:**
```
SET #history = list_append(#history, :p0)
```

**Nullable Property Support:**
```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("history")]
    public List<string>? History { get; set; }  // Nullable
}

var usersTable = new UsersTable(client, "users");

// Works with nullable properties
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel { History = x.History.ListAppend("new-event") })
    .UpdateAsync();
```

### list_prepend

Prepends elements to the beginning of a list:

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        RecentActivity = x.RecentActivity.ListPrepend("new-event")
    })
    .UpdateAsync();
```

**Generated Expression:**
```
SET #recent_activity = list_append(:p0, #recent_activity)
```

**Nullable Property Support:**
```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("recent_activity")]
    public List<string>? RecentActivity { get; set; }  // Nullable
}

var usersTable = new UsersTable(client, "users");

// Works with nullable properties
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel { RecentActivity = x.RecentActivity.ListPrepend("new-event") })
    .UpdateAsync();
```

---

## Arithmetic Operations

Perform arithmetic directly in SET clauses for intuitive syntax.

### Addition in SET

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        Score = x.Score + 10,
        Balance = x.Balance + 50.00m
    })
    .UpdateAsync();
```

**Generated Expression:**
```
SET #score = #score + :p0, #balance = #balance + :p1
```

### Subtraction in SET

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        Credits = x.Credits - 5
    })
    .UpdateAsync();
```

### Property-to-Property Arithmetic

Arithmetic operators take a property on the left and a value on the right (`x.Score + 10`). The operators are not defined between two properties, so `x.BaseScore + x.BonusScore` does not compile (CS0019). Compute the value in your code first and assign it:

```csharp fixture=expression-updates
var baseScore = 80;
var bonusScore = 15;

await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        TotalScore = baseScore + bonusScore
    })
    .UpdateAsync();
```

**Generated Expression:**
```
SET #total_score = :p0
```

### ADD vs Arithmetic

Both approaches work, but have subtle differences:

**Using ADD (Recommended for counters)**
```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel { LoginCount = x.LoginCount.Add(1) })
    .UpdateAsync();
```
- ✅ Creates attribute if it doesn't exist (initializes to 0)
- ✅ Atomic operation
- ✅ Traditional DynamoDB pattern
- ✅ Works with nullable properties

**Using Arithmetic (More intuitive)**
```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel { LoginCount = x.LoginCount + 1 })
    .UpdateAsync();
```
- ⚠️ Requires attribute to exist (DynamoDB rejects the update if it is missing)
- ✅ More readable for developers
- ✅ Familiar C# syntax
- ⚠️ Only property-and-value arithmetic (no operator between two properties)

**Recommendation**: Use ADD for counters that may not exist yet. Use arithmetic for calculations on existing values.

---

## Combined Operations

You can combine multiple operation types in a single update expression.

### SET + ADD + REMOVE

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        // SET operations
        Name = "John Doe",
        Status = "active",
        
        // ADD operations
        LoginCount = x.LoginCount.Add(1),
        
        // REMOVE operations
        TempData = x.TempData.Remove()
    })
    .UpdateAsync();
```

**Generated Expression:**
```
SET #name = :p0, #status = :p1 
ADD #login_count :p2 
REMOVE #temp_data
```

### SET + DELETE

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        // SET operations
        Name = "John Doe",
        
        // DELETE operations
        Tags = x.Tags.Delete("old-tag")
    })
    .UpdateAsync();
```

### Complex Example

```csharp fixture=expression-updates
var timestamp = DateTime.UtcNow;

await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        // Simple SET
        Name = "John Doe",
        UpdatedAt = timestamp,
        
        // Conditional SET
        ViewCount = x.ViewCount.IfNotExists(0),
        
        // Arithmetic
        Score = x.Score + 10,
        
        // ADD to counter
        LoginCount = x.LoginCount.Add(1),
        
        // ADD to set
        Tags = x.Tags.Add("premium"),
        
        // List operations
        History = x.History.ListAppend("profile-update"),
        
        // REMOVE
        TempData = x.TempData.Remove()
    })
    .UpdateAsync();
```

---

## Conditional Updates

Conditional expressions (ternary operators) allow you to selectively update properties based on runtime conditions. Use `NoUpdate()` to skip updating a property when a condition is false.

### Skip Update with NoUpdate()

Use `x.Property.NoUpdate()` to skip updating a property based on a runtime condition:

```csharp fixture=expression-updates
var updateName = true;
var updateEmail = false;
var newName = "John Doe";
var newEmail = "john@example.com";

await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        // Updated because updateName is true
        Name = updateName ? newName : x.Name.NoUpdate(),
        
        // Skipped because updateEmail is false
        Email = updateEmail ? newEmail : x.Email.NoUpdate()
    })
    .UpdateAsync();

// Generated Expression (Email is completely omitted):
// SET #name = :p0
```

**Key Behavior:**
- When condition is `true`: The value is set normally
- When condition is `false` with `NoUpdate()`: The property is **skipped entirely**
- No SET, ADD, or REMOVE operation is generated for skipped properties
- A nested map member has its own `NoUpdate()`: `Address = flag ? new AddressUpdateModel { City = "Portland" } : x.Address.NoUpdate()`. The nested model must be built inline; see [Build the Nested Model Inline](MapsAndLists.md#build-the-nested-model-inline)

### Null Assignment Sets DynamoDB NULL

Assigning `null` to a property sets it to DynamoDB's NULL type (not skip):

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        // Sets MiddleName to DynamoDB NULL type
        MiddleName = null
    })
    .UpdateAsync();

// Generated Expression:
// SET #middle_name = :p0
// Where :p0 = { NULL: true }
```

### Null vs NoUpdate() vs Remove()

Understanding the difference between these three approaches is important:

| Method | DynamoDB Result | Use Case |
|--------|-----------------|----------|
| `= null` | SET attr = NULL | Set attribute to DynamoDB NULL type |
| `.NoUpdate()` | No operation | Skip updating this property conditionally |
| `.Remove()` | REMOVE attr | Delete the attribute entirely |

```csharp fixture=expression-updates
var condition = false;
var value = "new@example.com";

await usersTable.Update("user123")
    .Set(x => new UserUpdateModel
    {
        // null → SET NULL (attribute exists with NULL value)
        MiddleName = null,
        
        // NoUpdate() → Skip (attribute unchanged)
        Email = condition ? value : x.Email.NoUpdate(),
        
        // Remove() → REMOVE (attribute deleted)
        TempData = x.TempData.Remove()
    })
    .UpdateAsync();
```

### Conditional Value Selection

When both branches have non-null values, the appropriate value is selected:

```csharp fixture=expression-updates
var isPremium = true;
var premiumDiscount = 0.20m;
var standardDiscount = 0.10m;

await productsTable.Update("prod123")
    .Set(x => new ProductUpdateModel 
    {
        // Selects premiumDiscount (0.20) because isPremium is true
        Discount = isPremium ? premiumDiscount : standardDiscount
    })
    .UpdateAsync();

// Generated Expression:
// SET #discount = :p0
// Where :p0 = 0.20
```

### Practical Use Cases

#### Optional Field Updates

```csharp fixture=expression-updates
public class UserUpdater(UsersTable usersTable)
{
    public async Task UpdateUser(string userId, string? newName, string? newEmail)
    {
        await usersTable.Update(userId)
            .Set(x => new UserUpdateModel 
            {
                // Only update if new value provided
                Name = newName != null ? newName : x.Name.NoUpdate(),
                Email = newEmail != null ? newEmail : x.Email.NoUpdate(),
                UpdatedAt = DateTime.UtcNow  // Always update timestamp
            })
            .UpdateAsync();
    }
}

// Call with only name update:
var updater = new UserUpdater(usersTable);
await updater.UpdateUser("user123", "New Name", null);
// Generated: SET #name = :p0, #updated_at = :p1
// (Email is skipped)
```

#### Feature Flag Updates

```csharp fixture=expression-updates
var enableNewFeature = true;  // for example, read from your feature-flag provider

await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        // Only update score if feature is enabled
        Score = enableNewFeature ? x.Score.Add(10) : x.Score.NoUpdate(),
        
        // Always update login count
        LoginCount = x.LoginCount.Add(1)
    })
    .UpdateAsync();
```

### Important Rules for Conditional Updates

1. **Condition must not reference entity properties**
   ```csharp skip
   // ✗ Invalid: Condition references an entity property (throws UnsupportedExpressionException)
   Name = x.IsAdmin ? "Admin" : "User"
   ```
   ```csharp fixture=expression-updates
   // ✓ Valid: Condition uses a captured variable
   var isAdmin = true;  // evaluated before the expression is translated
   
   await usersTable.Update("user123")
       .Set(x => new UserUpdateModel { Name = isAdmin ? "Admin" : "User" })
       .UpdateAsync();
   ```

2. **Use NoUpdate() to skip, null sets NULL**
   ```csharp fixture=expression-updates
   var flag = false;
   var newName = "John Doe";
   
   await usersTable.Update("user123")
       .Set(x => new UserUpdateModel
       {
           // Property is SKIPPED (not updated)
           Name = flag ? newName : x.Name.NoUpdate(),
           
           // Property is SET to NULL
           MiddleName = flag ? newName : null,
           
           // To REMOVE a property, use Remove() explicitly
           TempData = x.TempData.Remove()
       })
       .UpdateAsync();
   ```

3. **Both branches can use update operations**
   ```csharp fixture=expression-updates
   var isPremium = true;
   
   await usersTable.Update("user123")
       .Set(x => new UserUpdateModel
       {
           // Valid: Different operations based on condition
           Score = isPremium ? x.Score.Add(100) : x.Score.Add(10)
       })
       .UpdateAsync();
   ```

4. **NoUpdate() throws if called directly**
   ```csharp skip
   // ✗ Invalid: Direct call throws InvalidOperationException
   var result = user.Name.NoUpdate();
   ```
   ```csharp fixture=expression-updates
   // ✓ Valid: Only use within update expressions
   var condition = true;
   var value = "John Doe";
   
   await usersTable.Update("user123")
       .Set(x => new UserUpdateModel { Name = condition ? value : x.Name.NoUpdate() })
       .UpdateAsync();
   ```

---

## Format Strings

Format strings defined in entity metadata are automatically applied to update values, ensuring consistent formatting across all operations.

### DateTime Formatting

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("created_at", Format = "o")]  // ISO 8601
    public DateTime CreatedAt { get; set; }
    
    [DynamoDbAttribute("birth_date", Format = "yyyy-MM-dd")]
    public DateTime BirthDate { get; set; }
    
    [DynamoDbAttribute("last_login", Format = "yyyy-MM-dd HH:mm:ss")]
    public DateTime? LastLogin { get; set; }
}

// Usage
var usersTable = new UsersTable(client, "users");

await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        CreatedAt = DateTime.UtcNow,  // Automatically formatted as ISO 8601
        BirthDate = new DateTime(1990, 5, 15),  // Formatted as "1990-05-15"
        LastLogin = DateTime.Now  // Formatted as "2024-03-15 14:30:00"
    })
    .UpdateAsync();
```

### Numeric Formatting

```csharp
[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("product_id")]
    public string ProductId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("price", Format = "F2")]  // 2 decimal places
    public decimal Price { get; set; }
    
    [DynamoDbAttribute("quantity", Format = "D5")]  // 5-digit zero-padded
    public int Quantity { get; set; }
    
    [DynamoDbAttribute("discount", Format = "P1")]  // Percentage with 1 decimal
    public decimal? Discount { get; set; }
}

// Usage
var productsTable = new ProductsTable(client, "products");

await productsTable.Update("prod123")
    .Set(x => new ProductUpdateModel 
    {
        Price = 19.99m,  // Stored as "19.99"
        Quantity = 42,  // Stored as "00042"
        Discount = 0.15m  // Stored as "15.0%"
    })
    .UpdateAsync();
```

### Common Format Specifiers

| Type | Format | Example Input | Stored Value | Description |
|------|--------|---------------|--------------|-------------|
| DateTime | `"o"` | `DateTime.UtcNow` | `"2024-03-15T14:30:00.0000000Z"` | ISO 8601 round-trip |
| DateTime | `"yyyy-MM-dd"` | `new DateTime(2024, 3, 15)` | `"2024-03-15"` | Date only |
| DateTime | `"yyyy-MM-dd HH:mm:ss"` | `DateTime.Now` | `"2024-03-15 14:30:00"` | Date and time |
| Decimal | `"F2"` | `19.99m` | `"19.99"` | Fixed-point, 2 decimals |
| Decimal | `"C"` | `19.99m` | `"$19.99"` | Currency |
| Int | `"D5"` | `42` | `"00042"` | Zero-padded, 5 digits |
| Double | `"E2"` | `1234.5` | `"1.23E+003"` | Scientific notation |

### Automatic Application

Format strings are applied automatically during translation:

1. **Value Extraction** - The translator extracts the value from the expression
2. **Format Application** - If a format string exists in metadata, it's applied using `IFormattable.ToString(format, CultureInfo.InvariantCulture)`
3. **AttributeValue Creation** - The formatted value is converted to AttributeValue
4. **Parameter Generation** - A parameter placeholder is created

**No manual formatting required!**

### Consistency Across Operations

Format strings work consistently across all operations:

```csharp fixture=expression-updates
// Put - formats on write
await usersTable.Put(new User 
{ 
    UserId = "user123",
    CreatedAt = DateTime.UtcNow  // Formatted with "o"
})
.PutAsync();

// UpdateItem - formats on write
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        CreatedAt = DateTime.UtcNow  // Formatted with "o"
    })
    .UpdateAsync();

// GetItem - parses on read
var loaded = await usersTable.Get("user123").GetItemAsync();
// loaded.CreatedAt is parsed back to DateTime
```

### Nullable Property Support

Format strings work with nullable properties:

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("optional_date", Format = "yyyy-MM-dd")]
    public DateTime? OptionalDate { get; set; }
}

// Usage
var usersTable = new UsersTable(client, "users");

await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        OptionalDate = DateTime.Now  // Formatted even though property is nullable
    })
    .UpdateAsync();
```

---

## Field Encryption

Properties marked `[Encrypted]` are encrypted when they are assigned in an expression-based update. The translator marks the parameter that holds the value, and `UpdateAsync()` encrypts it with the table's `IFieldEncryptor` before the request is sent to DynamoDB.

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("ssn")]
    [Encrypted]
    public string SocialSecurityNumber { get; set; } = string.Empty;
}

// Register the encryptor once, when the table is created
var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
var usersTable = new UsersTable(client, "users", options);

// The value is encrypted automatically
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel { SocialSecurityNumber = "123-45-6789" })
    .UpdateAsync();
```

### Important Notes

⚠️ **Encryptor Required** - If an update assigns an `[Encrypted]` property and no `IFieldEncryptor` is configured, `UpdateAsync()` throws an `InvalidOperationException` that names the properties and explains how to configure the encryptor.
⚠️ **Values** - The request builder encrypts the text of the value, and the stored attribute is binary (`B`) whatever the property type. A number, a boolean or a `TimeSpan` is converted to the text the generated mapper encrypts on a Put (`ToString(CultureInfo.InvariantCulture)` of a number, `True` or `False` for a boolean, the tick count for a `TimeSpan`, and `ToString("O", CultureInfo.InvariantCulture)` for a `DateTime`, `DateTimeOffset`, `DateOnly` and `TimeOnly`; the text of its `Format` when the property declares one, for a type that applies a `Format`), and the generated read mapper parses it after decrypting. The text does not depend on the current culture, and an update writes the same text as a Put (see [The Text of an Encrypted Value](encryption-guide.md#the-text-of-an-encrypted-value)). A null or empty string is sent as it is. A `byte[]` assigned to an `[Encrypted]` `byte[]` property is encrypted as its raw bytes (an empty array too), like a `Put`, and `null` is sent as DynamoDB `NULL`. A collection (`Set()` of a list or set, `Add`, `Delete`, `ListAppend`, `ListPrepend`, `Append`, `Prepend`, `AppendRange`, `PrependRange`, `SetAt`) cannot be encrypted as one value, so the expression throws `UnsupportedExpressionException`. Keep sensitive values in `[Encrypted]` string properties, or in one encrypted string such as serialized JSON.
⚠️ **String-Based Alternative** - With a string-based `Set()` you encrypt the value yourself and pass the encrypted value.

**See Also:** [Field-Level Security](../advanced-topics/FieldLevelSecurity.md)

---

## Migration Guide

Migrating from string-based to expression-based updates is straightforward.

### Before: String-Based

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set("SET #name = {0}, #status = {1} ADD login_count {2} REMOVE temp_data",
         "John Doe", "active", 1)
    .WithAttribute("#name", "name")
    .WithAttribute("#status", "status")
    .UpdateAsync();
```

### After: Expression-Based

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        Name = "John Doe",
        Status = "active",
        LoginCount = x.LoginCount.Add(1),
        TempData = x.TempData.Remove()
    })
    .UpdateAsync();
```

### Migration Steps

1. **Identify Update Operations** - Find all `.Set()` calls with string expressions
2. **Convert to Lambda** - Replace with lambda expression using UpdateModel
3. **Map Operations** - Convert string operations to extension methods:
   - `SET` → Simple assignment
   - `ADD` → `.Add()` method
   - `REMOVE` → `.Remove()` method
   - `DELETE` → `.Delete()` method
4. **Test Thoroughly** - Verify generated expressions match expected behavior

### Gradual Migration

You can use both approaches in the same code base while you migrate, as long as each update uses one of them:

```csharp fixture=expression-updates
// Expression-based
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        Name = "John Doe",
        LoginCount = x.LoginCount.Add(1)
    })
    .UpdateAsync();

// String-based (still works), on its own builder
await usersTable.Update("user123")
    .Set("SET legacy_field = {0}", "value")
    .UpdateAsync();
```

⚠️ **Note:** Mixing approaches on the same builder is not supported. Calling a string-based `Set()` after an expression-based `Set()` (or the other way around) throws an `InvalidOperationException`. Use a separate builder for each update.

### When to Use Each Approach

**Use Expression-Based When:**
- ✅ Working with new code
- ✅ Type safety is important
- ✅ Refactoring is common
- ✅ Team prefers strongly-typed APIs

**Use String-Based When:**
- ✅ Complex expressions not yet supported
- ✅ Dynamic expression building required
- ✅ Legacy code maintenance
- ✅ Maximum control over expression syntax

---

## IntelliSense Experience

One of the key benefits of expression-based updates is the excellent IntelliSense support.

### Property Discovery

When you type `x.` in the lambda expression, IntelliSense shows all available properties:

```csharp skip
.Set(x => new UserUpdateModel 
{
    // Type "x." and see:
    // - Name
    // - Email
    // - LoginCount
    // - Tags
    // - etc.
})
```

### Operation Discovery

When you type `x.PropertyName.` on a property, IntelliSense shows available operations based on the property type:

**Numeric Properties:**
```csharp skip
x.LoginCount.
// Shows:
// - Add(int value)
// - IfNotExists(int defaultValue)
// - Remove()
// - NoUpdate()
```

**Set Properties:**
```csharp skip
x.Tags.
// Shows:
// - Add(params string[] elements)
// - Delete(params string[] elements)
// - IfNotExists(HashSet<string> defaultValue)
// - Remove()
// - NoUpdate()
```

**List Properties:**
```csharp skip
x.History.
// Shows:
// - ListAppend(params string[] elements)
// - ListPrepend(params string[] elements)
// - Append(string item), Prepend(string item)
// - AppendRange(items), PrependRange(items)
// - SetAt(int index, string value), RemoveAt(int index)
// - IfNotExists(List<string> defaultValue)
// - Remove()
// - NoUpdate()
```

### Documentation Tooltips

Hovering over any method shows comprehensive documentation:

```csharp skip
x.LoginCount.Add(1)
//           ^-- Hover shows:
// "Performs an atomic ADD operation for numeric properties.
//  Translates to DynamoDB ADD action: ADD #attr :val
//  
//  Parameters:
//    value: The value to add (use negative for decrement)
//  
//  Example:
//    .Set(x => new UserUpdateModel { 
//        LoginCount = x.LoginCount.Add(1) 
//    })"
```

### Type Safety

IntelliSense prevents invalid operations at compile time:

```csharp skip
x.Name.Add(1)  // ❌ Compile error: Add() not available on string
x.LoginCount.Delete("tag")  // ❌ Compile error: Delete() not available on int
x.Tags.ListAppend("item")  // ❌ Compile error: ListAppend() not available on HashSet
```

---

## Error Handling

Most mistakes in an update expression are compile errors, because `UserUpdateModel` is generated from the entity.

### Mistakes the Compiler Catches

```csharp skip
.Set(x => new UserUpdateModel 
{
    UserId = "new-id",              // ❌ CS0117: key properties are not part of UserUpdateModel
    NonExistentProperty = "value",  // ❌ CS0117: UserUpdateModel has no such property
    Name = x.Name.ToUpper()         // ❌ Compile error: x.Name is an UpdateExpressionProperty<string>, not a string
})
```

- **Key properties** (partition key, sort key, and properties extracted from them) are not generated on the update model, so a key cannot be assigned. To change a key, delete the item and put a new one.
- **Unmapped properties** (no `[DynamoDbAttribute]`) are not generated either.
- **Operations that do not fit the property type** do not compile, for example `x.Name.Add(1)` or `x.Tags.ListAppend("item")`.

### Translation Errors

When the translator meets an expression it cannot translate, it throws a subclass of `ExpressionTranslationException` when you call `UpdateAsync()`:

```csharp fixture=expression-updates
try
{
    await usersTable.Update("user123")
        .Set(x => new UserUpdateModel { Name = "John" })
        .UpdateAsync();
}
catch (UnsupportedExpressionException ex)
{
    // An expression pattern the translator does not support
    Console.WriteLine(ex.Message);
}
catch (ExpressionTranslationException ex)
{
    // Any other translation error (for example InvalidUpdateOperationException or UnmappedPropertyException)
    Console.WriteLine(ex.Message);
}
```

### Encryption Required

An `[Encrypted]` property that is assigned without a configured `IFieldEncryptor` fails when the request is executed, not when the expression is translated:

```csharp fixture=expression-updates
// usersTable was created without FluentDynamoDbOptions.WithEncryption(...)
try
{
    await usersTable.Update("user123")
        .Set(x => new UserUpdateModel { Name = "John" })
        .UpdateAsync();
}
catch (InvalidOperationException ex)
{
    // "Field encryption is required for properties [SocialSecurityNumber] ... but no IFieldEncryptor is configured. ..."
    Console.WriteLine(ex.Message);
}
```

### Common Exceptions

| Exception | Cause | Solution |
|-----------|-------|----------|
| `UnsupportedExpressionException` | Expression pattern not supported, for example a conditional whose test references the entity parameter | Use a captured variable, a simpler expression or the string-based approach |
| `InvalidUpdateOperationException` | The translator detected an update of a key property | Remove the key property from the update (the generated update model does not expose key properties) |
| `UnmappedPropertyException` | Property not in entity metadata | Add `[DynamoDbAttribute]` to the property |
| `ExpressionTranslationException` | Base class of the exceptions above, also thrown for general translation errors | Check expression syntax |
| `InvalidOperationException` | `UpdateAsync()` found an `[Encrypted]` property but no `IFieldEncryptor` is configured, or string-based and expression-based `Set()` were mixed on one builder | Configure the encryptor with `FluentDynamoDbOptions.WithEncryption(...)`, or use one approach per builder |

**See Also:** [Error Handling](../reference/ErrorHandling.md)

---

## Troubleshooting

### Common Issues and Solutions

#### Issue: Extension Method Not Available

**Problem**: IntelliSense doesn't show `Add()`, `Delete()`, or other extension methods.

**Possible Causes:**

1. **Property type mismatch**
   ```csharp skip
   // ❌ Wrong: Add() not available on string
   Name = x.Name.Add(1)
   ```
   ```csharp fixture=expression-updates
   // ✅ Correct: Add() is available on numeric types and on sets
   await usersTable.Update("user123")
       .Set(x => new UserUpdateModel { LoginCount = x.LoginCount.Add(1) })
       .UpdateAsync();
   ```

2. **Missing using directive**
   ```csharp
   // Add this at the top of your file
   using Oproto.FluentDynamoDb.Expressions;
   ```

#### Issue: "Cannot mix string-based and expression-based Set() methods"

**Problem**: Error when using both approaches in the same builder.

```csharp skip
// ❌ Wrong: Mixing approaches (throws InvalidOperationException)
usersTable.Update("user123")
    .Set(x => new UserUpdateModel { Name = "John" })
    .Set("SET description = :desc")  // Error!
```

**Solution**: Use one approach consistently.

```csharp fixture=expression-updates
// ✅ Option 1: Expression-based only
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        Name = "John",
        Description = "New description"
    })
    .UpdateAsync();

// ✅ Option 2: String-based only
await usersTable.Update("user123")
    .Set("SET #name = :name, #desc = :desc")
    .WithAttribute("#name", "name")
    .WithAttribute("#desc", "description")
    .WithValue(":name", "John")
    .WithValue(":desc", "New description")
    .UpdateAsync();
```

**See Also:** [Mixing Update Expression Approaches](MixingUpdateExpressionApproaches.md)

#### Issue: "Cannot update key property"

**Problem**: Attempting to update partition key or sort key.

```csharp skip
// ❌ Wrong: Cannot update key properties (CS0117, key properties are not on UserUpdateModel)
.Set(x => new UserUpdateModel 
{
    UserId = "new-id"  // UserId is partition key
})
```

**Solution**: Key properties cannot be modified. Create a new item instead.

```csharp fixture=expression-updates
// ✅ Correct: Create new item with new key
await usersTable.Put(new User 
{
    UserId = "new-id",
    // ... other properties
})
.PutAsync();
```

#### Issue: Format String Not Applied

**Problem**: Values not formatted as expected.

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("created_date", Format = "yyyy-MM-dd")]
    public DateTime CreatedDate { get; set; }
}

// Ensure you're using the latest version
```

**Solution**: Format strings are automatically applied in expression-based updates. If not working, verify:

1. Format string is correctly specified in `[DynamoDbAttribute]`
2. You're using expression-based Set() (not string-based)
3. You have the latest version of the library

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("created_date", Format = "yyyy-MM-dd")]
    public DateTime CreatedDate { get; set; }
}

var usersTable = new UsersTable(client, "users");

// Format applied automatically
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel { CreatedDate = DateTime.Now })
    .UpdateAsync();
```

#### Issue: Arithmetic Operation Not Working

**Problem**: Arithmetic expressions not translating correctly.

```csharp fixture=expression-updates
// Should work
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel { Score = x.Score + 10 })
    .UpdateAsync();
```

**Solution**: Arithmetic operations are supported. If not working, verify:

1. You're using expression-based Set() (not string-based)
2. The property exists (arithmetic requires existing attribute)
3. You have the latest version of the library

```csharp fixture=expression-updates
// ✅ Arithmetic (requires attribute to exist)
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel { Score = x.Score + 10 })
    .UpdateAsync();

// ✅ ADD (creates attribute if missing)
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel { Score = x.Score.Add(10) })
    .UpdateAsync();
```

#### Issue: Encrypted Property Update Fails

**Problem**: `UpdateAsync()` throws an `InvalidOperationException` that says "Field encryption is required for properties [...] but no IFieldEncryptor is configured".

```csharp
[DynamoDbAttribute("ssn")]
[Encrypted]
public string SocialSecurityNumber { get; set; } = string.Empty;
```

**Solution**: Register an `IFieldEncryptor` with the table options. Encrypted properties that are assigned in an expression-based update are then encrypted automatically (see [Field Encryption](#field-encryption)).

```csharp fixture=expression-updates
var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
var usersTable = new UsersTable(client, "users", options);
```

#### Issue: "Unsupported expression pattern"

**Problem**: Using unsupported C# syntax in expression.

```csharp skip
// ❌ Wrong: Method calls on entity properties not supported
Name = x.Name.ToUpper()

// ❌ Wrong: LINQ operations not supported
Tags = x.Tags.Where(t => t.StartsWith("A")).ToList()
```

**Solution**: Evaluate expressions outside the lambda.

```csharp fixture=expression-updates
var existingName = "john doe";
var existingTags = new HashSet<string> { "Alpha", "beta", "Apple" };

// ✅ Correct: Evaluate before the expression
var upperName = existingName.ToUpper();

// ✅ Correct: Filter in application code
var filteredTags = existingTags.Where(t => t.StartsWith("A")).ToHashSet();

await usersTable.Update("user123")
    .Set(x => new UserUpdateModel { Name = upperName, Tags = filteredTags })
    .UpdateAsync();
```

#### Issue: Performance Degradation

**Problem**: Update operations slower than expected.

**Possible Causes:**

1. **Too many operations in one expression**
   - Solution: Split into multiple updates if needed

2. **Encryption overhead**
   - Solution: Only encrypt sensitive fields

3. **Complex expression translation**
   - Solution: Use string-based Set() for complex scenarios

**Debugging:**
```csharp fixture=expression-updates
// Enable logging to see the translated expressions and their parameters
// (logged at Debug level)
var options = new FluentDynamoDbOptions()
    .WithLogger(new MicrosoftExtensionsLoggingAdapter(logger));
var usersTable = new UsersTable(client, "users", options);
```

### Getting Help

If you encounter issues not covered here:

1. **Check the documentation** - Review [Core Features](README.md) and [API Reference](../reference/README.md)
2. **Search existing issues** - Check the GitHub repository for similar problems
3. **Create a minimal reproduction** - Isolate the problem in a small code sample
4. **Report the issue** - Open a GitHub issue with your reproduction case

## Best Practices

### 1. Use Expression-Based for New Code

Expression-based updates provide better type safety and maintainability:

```csharp fixture=expression-updates
// ✅ Recommended
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel { Name = "John", Status = "active" })
    .UpdateAsync();
```

```csharp fixture=expression-updates
// ❌ Avoid for new code
await usersTable.Update("user123")
    .Set("SET #name = {0}, #status = {1}", "John", "active")
    .WithAttribute("#name", "name")
    .WithAttribute("#status", "status")
    .UpdateAsync();
```

### 2. Leverage IntelliSense

Let IntelliSense guide you to available operations:

```csharp fixture=expression-updates
// Type "x.LoginCount." and see available operations
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        LoginCount = x.LoginCount.Add(1)  // IntelliSense suggested this
    })
    .UpdateAsync();
```

### 3. Use Appropriate Operations

Choose the right operation for your use case:

```csharp fixture=expression-updates
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        // ✅ Use ADD for counters (creates if not exists)
        LoginCount = x.LoginCount.Add(1),
        
        // ✅ Use arithmetic for existing values
        Score = x.Score + 10,
        
        // ✅ Use IfNotExists for initialization
        ViewCount = x.ViewCount.IfNotExists(0),
        
        // ✅ Use REMOVE to delete attributes
        TempData = x.TempData.Remove(),
        
        // ✅ Use DELETE to remove set elements
        Tags = x.Tags.Delete("old-tag")
    })
    .UpdateAsync();
```

### 4. Combine Operations Efficiently

Group related updates in a single expression:

```csharp fixture=expression-updates
// ✅ Good - single update expression
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        Name = "John",
        Status = "active",
        LoginCount = x.LoginCount.Add(1),
        UpdatedAt = DateTime.UtcNow
    })
    .UpdateAsync();
```

```csharp skip
// ❌ Avoid - multiple Set() calls on one builder. Each call replaces the previous
// update expression, so only the last one (LoginCount) would be sent.
usersTable.Update("user123")
    .Set(x => new UserUpdateModel { Name = "John" })
    .Set(x => new UserUpdateModel { Status = "active" })
    .Set(x => new UserUpdateModel { LoginCount = x.LoginCount.Add(1) })
```

### 5. Handle Errors Gracefully

Catch specific exceptions for better error handling:

```csharp fixture=expression-updates
using Microsoft.Extensions.Logging;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;

try
{
    await usersTable.Update("user123")
        .Set(x => new UserUpdateModel { Name = "John" })
        .UpdateAsync();
}
catch (InvalidUpdateOperationException ex)
{
    // Handle key update attempts
    logger.LogError(ex, "Attempted to update key property");
}
catch (UnsupportedExpressionException ex)
{
    // Handle unsupported expressions
    logger.LogError(ex, "Unsupported expression pattern");
}
```

### 6. Use Format Strings Consistently

Define format strings in entity metadata for consistent formatting:

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("created_at", Format = "o")]
    public DateTime CreatedAt { get; set; }
}

var usersTable = new UsersTable(client, "users");

// Format is applied automatically
await usersTable.Update("user123")
    .Set(x => new UserUpdateModel { CreatedAt = DateTime.UtcNow })
    .UpdateAsync();
```

### 7. Test Update Expressions

Verify generated expressions match expectations. `ToUpdateItemRequest()` builds the request without sending it, so a unit test needs no DynamoDB connection:

```csharp fixture=expression-updates
// Act
var request = usersTable.Update("user123")
    .Set(x => new UserUpdateModel 
    {
        Name = "John",
        LoginCount = x.LoginCount.Add(1)
    })
    .ToUpdateItemRequest();

// Assert - inspect the translated expression and its placeholders
Console.WriteLine(request.UpdateExpression);
Console.WriteLine(string.Join(", ", request.ExpressionAttributeNames.Keys));
Console.WriteLine(string.Join(", ", request.ExpressionAttributeValues.Keys));
```

---

## See Also

- **[Computed Field Updates](ComputedFieldUpdates.md)** - Source-property-based updates for computed fields
- **[Basic Operations](BasicOperations.md)** - Traditional string-based update operations
- **[Expression Formatting](ExpressionFormatting.md)** - Format string syntax and examples
- **[Entity Definition](EntityDefinition.md)** - Define entities with attributes
- **[Field-Level Security](../advanced-topics/FieldLevelSecurity.md)** - Encryption and sensitive data
- **[Error Handling](../reference/ErrorHandling.md)** - Exception handling patterns
- **[Format Specifiers](../reference/FormatSpecifiers.md)** - Complete format reference

---

[Back to Core Features](README.md) | [Back to Documentation Home](../README.md)
