---
title: "Maps and Lists"
category: "core-features"
order: 36
keywords: ["nested", "map", "list", "set", "collection", "DynamoDbMap", "DynamoDbEntity", "lambda", "expressions", "filter", "update"]
related: ["EntityDefinition.md", "LinqExpressions.md", "ExpressionBasedUpdates.md", "../reference/AttributeReference.md"]
---

[Documentation](../README.md) > [Core Features](README.md) > Maps and Lists

# Maps and Lists

[Previous: Expression-Based Updates](ExpressionBasedUpdates.md) | [Next: Projection Models](ProjectionModels.md)

---

This guide covers working with nested objects (maps), lists, and sets in FluentDynamoDb using type-safe lambda expressions. Learn how to define entities with complex structures, query nested properties, and perform collection operations.

## Table of Contents

- [Overview](#overview)
- [Entity Definition with Nested Objects](#entity-definition-with-nested-objects)
- [Query Patterns for Nested Properties](#query-patterns-for-nested-properties)
- [Update Patterns for Nested Properties](#update-patterns-for-nested-properties)
- [List Operations](#list-operations)
- [Set Operations](#set-operations)
- [Performance Considerations](#performance-considerations)
- [Common Patterns and Best Practices](#common-patterns-and-best-practices)
- [Troubleshooting](#troubleshooting)

---

## Overview

DynamoDB supports complex data types including maps (nested objects), lists, and sets. FluentDynamoDb provides type-safe lambda expression support for:

- **Filtering** on nested map properties
- **Filtering** on list elements by index
- **Updating** nested map properties
- **List operations**: append, prepend, update by index, remove by index
- **Set operations**: add elements, delete elements

### Key Concepts

| DynamoDB Type | C# Type | Description |
|---------------|---------|-------------|
| Map (M) | Class with `[DynamoDbEntity]` | Nested object with named attributes |
| List (L) | `List<T>` | Ordered collection, supports indexing |
| String Set (SS) | `HashSet<string>` | Unordered unique strings |
| Number Set (NS) | `HashSet<int>`, `HashSet<decimal>` | Unordered unique numbers |

A list property can also be declared as `IList<T>`, `ICollection<T>`, `IEnumerable<T>`, `IReadOnlyList<T>` or `IReadOnlyCollection<T>`, and a set property as `ISet<T>` or `IReadOnlySet<T>`. They are stored like `List<T>` and `HashSet<T>`, and a read creates a `List<T>` or a `HashSet<T>`. The list and set operations in update expressions (`Append`, `Prepend`, `SetAt`, `RemoveAt`, `Add`, `Delete`) are written on `List<T>` and `HashSet<T>` properties. An interface-typed property is assigned as a whole value in an update expression.

### Important Limitation

> ⚠️ **Nested property access is NOT supported in key condition expressions.**
>
> DynamoDB key conditions only support partition key and sort key attributes. Nested property access works in:
> - **Filter expressions** (`.WithFilter()`)
> - **Condition expressions** (`.Where()` on Put/Update/Delete)
> - **Update expressions** (`.Set()`)

---

## Entity Definition with Nested Objects

### Basic Nested Object

Use `[DynamoDbEntity]` for nested types and `[DynamoDbMap]` on the property:

```csharp
// Nested type - use [DynamoDbEntity]
[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("street")]
    public string Street { get; set; } = string.Empty;
    
    [DynamoDbAttribute("city")]
    public string City { get; set; } = string.Empty;
    
    [DynamoDbAttribute("state")]
    public string State { get; set; } = string.Empty;
    
    [DynamoDbAttribute("zipCode")]
    public string ZipCode { get; set; } = string.Empty;
}

// Parent entity - use [DynamoDbTable]
[DynamoDbTable("Customers")]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    
    [DynamoDbAttribute("version")]
    public int Version { get; set; }
    
    // Nested object property
    [DynamoDbMap]
    [DynamoDbAttribute("address")]
    public Address ShippingAddress { get; set; } = new();
}
```

### Multi-Level Nesting

Nested types can contain their own nested types:

```csharp
[DynamoDbEntity]
public partial class Country
{
    [DynamoDbAttribute("code")]
    public string Code { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}

[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("city")]
    public string City { get; set; } = string.Empty;
    
    [DynamoDbAttribute("state")]
    public string State { get; set; } = string.Empty;
    
    // Nested within nested
    [DynamoDbMap]
    [DynamoDbAttribute("country")]
    public Country Country { get; set; } = new();
}

[DynamoDbTable("Orders")]
[Scannable]  // Scan() is only generated for entities marked [Scannable]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
    
    [DynamoDbMap]
    [DynamoDbAttribute("shippingAddress")]
    public Address ShippingAddress { get; set; } = new();
}
```

### Entity with Lists and Sets

```csharp
[DynamoDbEntity]
public partial class LineItem
{
    [DynamoDbAttribute("productId")]
    public string ProductId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
    
    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }
}

[DynamoDbEntity]
public partial class Metadata
{
    [DynamoDbAttribute("keywords")]
    public List<string> Keywords { get; set; } = new();
    
    [DynamoDbAttribute("tags")]
    public HashSet<string> Tags { get; set; } = new();
}

[DynamoDbEntity]
public partial class Stats
{
    [DynamoDbAttribute("viewCount")]
    public int ViewCount { get; set; }
    
    [DynamoDbAttribute("likeCount")]
    public int LikeCount { get; set; }
}

[DynamoDbTable("Products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
    
    // List of strings
    [DynamoDbAttribute("tags")]
    public List<string> Tags { get; set; } = new();
    
    // Set of strings
    [DynamoDbAttribute("categories")]
    public HashSet<string> Categories { get; set; } = new();
    
    // Set of numbers
    [DynamoDbAttribute("relatedIds")]
    public HashSet<int> RelatedProductIds { get; set; } = new();
    
    // List of nested objects
    [DynamoDbMap]
    [DynamoDbAttribute("lineItems")]
    public List<LineItem> LineItems { get; set; } = new();
    
    // Nested object with collections
    [DynamoDbMap]
    [DynamoDbAttribute("metadata")]
    public Metadata Metadata { get; set; } = new();
    
    // Nested object with counters
    [DynamoDbMap]
    [DynamoDbAttribute("stats")]
    public Stats Stats { get; set; } = new();
}
```

### Entities Used in the Query Examples

The comparison and list-index examples below also use an `Item` entity (a list of tags and a nested `Metrics` object) and a `Setting` entity (a nested `Preferences` object):

```csharp
[DynamoDbEntity]
public partial class Metrics
{
    [DynamoDbAttribute("score")]
    public int Score { get; set; }
}

[DynamoDbEntity]
public partial class Preferences
{
    [DynamoDbAttribute("notificationsEnabled")]
    public bool NotificationsEnabled { get; set; }
}

[DynamoDbTable("Items")]
public partial class Item
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Category { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string ItemId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("tags")]
    public List<string> Tags { get; set; } = new();
    
    [DynamoDbMap]
    [DynamoDbAttribute("metrics")]
    public Metrics Metrics { get; set; } = new();
}

[DynamoDbTable("Settings")]
public partial class Setting
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbMap]
    [DynamoDbAttribute("preferences")]
    public Preferences Preferences { get; set; } = new();
}
```

---

## Query Patterns for Nested Properties

### Filter on Single-Level Nested Property

```csharp fixture=maps-lists
// Filter by nested property in query
var customers = await table.Customers
    .Query(x => x.CustomerId == customerId)  // Key condition
    .WithFilter(x => x.ShippingAddress.City == "Seattle")  // Filter on nested
    .ToListAsync();

// Generated filter expression: #address.#city = :v0
// Attribute names: { "#address": "address", "#city": "city" }
```

### Filter on Multi-Level Nested Property

```csharp fixture=maps-lists
// Filter by deeply nested property
var orders = await table.Orders
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.ShippingAddress.Country.Code == "US")
    .ToListAsync();

// Generated: #shippingAddress.#country.#code = :v0
```

### Filter with Comparison Operators

```csharp fixture=maps-lists
// Greater than
var highScoreItems = await table.Items
    .Query(x => x.Category == category)
    .WithFilter(x => x.Metrics.Score > 90)
    .ToListAsync();

// String prefix
var westCoastCustomers = await table.Customers
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.ShippingAddress.ZipCode.StartsWith("98"))
    .ToListAsync();

// Boolean
var enabledSettings = await table.Settings
    .Query(x => x.UserId == userId)
    .WithFilter(x => x.Preferences.NotificationsEnabled == true)
    .ToListAsync();
```

### Filter with Logical Operators

```csharp fixture=maps-lists
// AND
var seattleWaCustomers = await table.Customers
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.ShippingAddress.City == "Seattle" && x.ShippingAddress.State == "WA")
    .ToListAsync();

// OR
var pacificNwCustomers = await table.Customers
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.ShippingAddress.City == "Seattle" || x.ShippingAddress.City == "Portland")
    .ToListAsync();
```

### Filter on List Element by Index

```csharp fixture=maps-lists
// Filter by first element in list
var featuredItems = await table.Items
    .Query(x => x.Category == "electronics")
    .WithFilter(x => x.Tags[0] == "featured")
    .ToListAsync();

// Generated: #tags[0] = :v0
```

### Filter on Nested List

```csharp fixture=maps-lists
// Access list inside nested object
var saleItems = await table.Products
    .Query(x => x.ProductId == productId)
    .WithFilter(x => x.Metadata.Keywords[0] == "sale")
    .ToListAsync();

// Generated: #metadata.#keywords[0] = :v0
```

### Filter on Object Property in List

```csharp fixture=maps-lists
// Access property of object at list index
var productsWithLineItem = await table.Products
    .Query(x => x.ProductId == productId)
    .WithFilter(x => x.LineItems[0].ProductId == "SKU-100")
    .ToListAsync();

// Generated: #lineItems[0].#productId = :v0
```

### Condition Expressions on Writes

Nested property access works in condition expressions for Put, Update, and Delete:

```csharp fixture=maps-lists
// Condition on Put
await table.Customers.Put(customer)
    .Where(x => x.ShippingAddress.City == "Seattle")
    .PutAsync();

// Condition on Update
await table.Customers.Update(customerId)
    .Set(x => new CustomerUpdateModel { Status = "active" })
    .Where(x => x.ShippingAddress.State == "WA")
    .UpdateAsync();

// Condition on Delete
await table.Customers.Delete(customerId)
    .Where(x => x.ShippingAddress.Country.Code == "US")
    .DeleteAsync();
```

### Nested Conditions in Transactions

Since transactions use the same builders, nested property support works automatically:

```csharp fixture=maps-lists
await DynamoDbTransactions.Write
    .Add(table.Customers.Put(customer)
        .Where(x => x.ShippingAddress.City == "Seattle"))
    .Add(table.Orders.Update(customerId, orderId)
        .Set(x => new OrderUpdateModel { Status = "confirmed" })
        .Where(x => x.ShippingAddress.State == "WA"))
    .ExecuteAsync();
```

---

## Update Patterns for Nested Properties

The source generator creates `*UpdateModel` types for entities with `[DynamoDbMap]` properties, enabling type-safe nested updates.

### Update Single Nested Property

```csharp fixture=maps-lists
// Update just the city
await table.Customers.Update(customerId)
    .Set(x => new CustomerUpdateModel 
    { 
        ShippingAddress = new AddressUpdateModel { City = "Portland" } 
    })
    .UpdateAsync();

// Generated: SET #address.#city = :v0
```

### Update Multiple Nested Properties

```csharp fixture=maps-lists
// Update multiple properties in nested object
await table.Customers.Update(customerId)
    .Set(x => new CustomerUpdateModel 
    { 
        ShippingAddress = new AddressUpdateModel 
        { 
            City = "Portland",
            State = "OR",
            ZipCode = "97201"
        } 
    })
    .UpdateAsync();

// Generated: SET #address.#city = :v0, #address.#state = :v1, #address.#zipCode = :v2
```

### Multi-Level Nested Updates

```csharp fixture=maps-lists
// Update deeply nested property
await table.Orders.Update(customerId, orderId)
    .Set(x => new OrderUpdateModel 
    { 
        ShippingAddress = new AddressUpdateModel 
        { 
            Country = new CountryUpdateModel { Code = "CA" } 
        } 
    })
    .UpdateAsync();

// Generated: SET #shippingAddress.#country.#code = :v0
```

### Combined Top-Level and Nested Updates

```csharp fixture=maps-lists
// Update both top-level and nested properties
await table.Customers.Update(customerId)
    .Set(x => new CustomerUpdateModel 
    { 
        Name = "John Doe",  // Top-level
        ShippingAddress = new AddressUpdateModel { City = "Portland" }  // Nested
    })
    .UpdateAsync();

// Generated: SET #name = :v0, #address.#city = :v1
```

### Build the Nested Model Inline
A nested update model becomes nested paths only when it is written inline, as `new AddressUpdateModel { ... }` inside the `Set` lambda, because the translator reads the assigned members from the object initializer. A generated `*UpdateModel` instance that comes from anywhere else (a variable that the lambda captures, a field or property of another object, the result of a method, a subclass of the model, or `new AddressUpdateModel()` without an object initializer) throws `UnsupportedExpressionException` when `Set` is called, before any request is built. The message names the member and the type and shows the two ways out: build the model inline, or skip the member with `x.ShippingAddress.NoUpdate()`. Earlier versions wrote the type name of the model as a string into the map attribute.
```csharp skip
var address = new AddressUpdateModel { City = "Portland" };
await table.Customers.Update(customerId)
    .Set(x => new CustomerUpdateModel { ShippingAddress = address })  // ❌ throws UnsupportedExpressionException: build the model inline
    .UpdateAsync();
```
A captured `null` is still `SET attr = NULL` (see [Null vs NoUpdate() vs Remove()](ExpressionBasedUpdates.md#null-vs-noupdate-vs-remove)), which replaces the stored map with NULL.

To update a nested map only sometimes, write the inline model in one branch of a conditional and `x.ShippingAddress.NoUpdate()` in the other. `NoUpdate()` writes nothing, so the stored map keeps all its members. The condition must not read the entity parameter `x`: it is evaluated while `Set` translates the lambda. The model in the branch must be inline too. `NoUpdate()` exists on the update expressions class of every entity, so it also skips a map inside an inline nested model (`x.ShippingAddress.Country.NoUpdate()`). If an entity has its own property named `NoUpdate`, the generator emits no method and the property keeps its place.
```csharp fixture=maps-lists
// Update the address only when the request carries one
var updateAddress = true;
await table.Customers.Update(customerId)
    .Set(x => new CustomerUpdateModel
    {
        Name = "John Doe",
        ShippingAddress = updateAddress ? new AddressUpdateModel { City = "Portland" } : x.ShippingAddress.NoUpdate()
    })
    .UpdateAsync();
// updateAddress = true:  SET #name = :v0, #address.#city = :v1
// updateAddress = false: SET #name = :v0  (the stored address is not touched)
```
### Assign a Whole Dictionary

A `Dictionary<string, T>` property is a DynamoDB map. An update that assigns the whole dictionary stores a map with the values converted as `Put` converts them: strings, numbers in invariant text, `bool`, `Guid`, enums (their name), dates and times, `char`, `TimeSpan` (its ticks), `byte[]` and `AttributeValue`. A `DateTime` value takes the `DateTimeKind` and `Format` that the property declares. An empty dictionary stores an empty map (`M: {}`), and an empty list stores an empty list (`L: []`), as a `Put` does; an empty set stores `NULL`, because DynamoDB rejects an empty set. `null` stores `NULL`. A dictionary with another value type (a list, a nested entity) throws `UnsupportedExpressionException`; write the item with `Put` or update the entries through a nested map path.

```csharp fixture=maps-lists
// Build the dictionary first: an expression tree cannot contain a dictionary initializer
var specs = new Dictionary<string, string> { ["color"] = "red", ["size"] = "L" };
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel { Specs = specs })
    .UpdateAsync();
```

### Encrypted Members of a Nested Map

A nested type with an `[Encrypted]` member can not be stored by the entity (`Put` and reads fail), and an update does not encrypt a nested member, so assigning a value to such a member throws `UnsupportedExpressionException` that names the path (for example `Profile.TaxId`). `null`, `Remove()` and `NoUpdate()` on the member, and the members without `[Encrypted]`, work as above. Keep a sensitive value in an `[Encrypted]` property of the entity. A list whose elements are nested entities (`List<Line>`) cannot be assigned, appended to or set by index in an update, for any element type: the update throws `UnsupportedExpressionException` that names the element type. Write such items with `Put`. See [Updates Through a Nested Map](encryption-guide.md#updates-through-a-nested-map).

### Nested Updates in Transactions

```csharp fixture=maps-lists
await DynamoDbTransactions.Write
    .Add(table.Customers.Update(customerId)
        .Set(x => new CustomerUpdateModel 
        { 
            ShippingAddress = new AddressUpdateModel { City = "Portland" } 
        }))
    .Add(table.Orders.Update(customerId, orderId)
        .Set(x => new OrderUpdateModel { Status = "shipped" }))
    .ExecuteAsync();
```

---

## List Operations

FluentDynamoDb provides extension methods for common list operations. Import the namespace:

```csharp fixture=maps-lists
using Oproto.FluentDynamoDb.Expressions;
```

A list operation can be the whole body of `Set` (`Set(x => x.Tags.Append("a"))`), which updates that one property. To update several properties in one call, use the object initializer form, `Set(x => new ProductUpdateModel { Tags = x.Tags.Append("a"), Name = "renamed" })`. Both forms generate the same expressions.

### Append to List

Add elements to the end of a list:

```csharp fixture=maps-lists
// Append single element
await table.Products.Update(productId)
    .Set(x => x.Tags.Append("new-tag"))
    .UpdateAsync();

// Generated: SET #tags = list_append(#tags, :v0)
// Where :v0 = { L: [{ S: "new-tag" }] }
```

### Append Multiple Elements

```csharp fixture=maps-lists
// Append multiple elements
await table.Products.Update(productId)
    .Set(x => x.Tags.AppendRange(new[] { "tag1", "tag2", "tag3" }))
    .UpdateAsync();

// Generated: SET #tags = list_append(#tags, :v0)
// Where :v0 = { L: [{ S: "tag1" }, { S: "tag2" }, { S: "tag3" }] }
```

### Prepend to List

Add elements to the beginning of a list:

```csharp fixture=maps-lists
// Prepend single element
await table.Products.Update(productId)
    .Set(x => x.Tags.Prepend("priority-tag"))
    .UpdateAsync();

// Generated: SET #tags = list_append(:v0, #tags)
```

### Updating List Elements by Index

Use the `SetAt` extension method to update an element at a specific index:

```csharp fixture=maps-lists
// Update element at specific index
await table.Products.Update(productId)
    .Set(x => x.Tags.SetAt(0, "updated-first-tag"))
    .UpdateAsync();

// Generated: SET #tags[0] = :v0
```

### Removing List Elements by Index

Use the `RemoveAt` extension method to remove an element at a specific index:

```csharp fixture=maps-lists
// Remove element at specific index
await table.Products.Update(productId)
    .Set(x => x.Tags.RemoveAt(2))
    .UpdateAsync();

// Generated: REMOVE #tags[2]
```

### Nested List Operations
A `[DynamoDbMap]` property whose type is a `[DynamoDbEntity]` class exposes the members of that class in an update lambda. `x.Metadata.Keywords` is the `Keywords` list of the nested map, so the list operations work on it, in the single-operation form and inside the nested update model:
```csharp fixture=maps-lists
// Single operation on a list in a nested map
await table.Products.Update(productId)
    .Set(x => x.Metadata.Keywords.Append("sale"))
    .UpdateAsync();
// Generated: SET #metadata.#keywords = list_append(#metadata.#keywords, :v0)
await table.Products.Update(productId)
    .Set(x => x.Metadata.Keywords.SetAt(0, "updated"))
    .UpdateAsync();
// Generated: SET #metadata.#keywords[0] = :v0
await table.Products.Update(productId)
    .Set(x => x.Metadata.Keywords.RemoveAt(1))
    .UpdateAsync();
// Generated: REMOVE #metadata.#keywords[1]
// Inside the nested update model, next to other updates
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel
    {
        Name = "Summer sale",
        Metadata = new MetadataUpdateModel { Keywords = x.Metadata.Keywords.Append("sale") }
    })
    .UpdateAsync();
// Generated: SET #name = :v0, #metadata.#keywords = list_append(#metadata.#keywords, :v1)
```
A nested update model reads the member that it assigns: `Keywords = x.Metadata.Keywords.Append("sale")` is valid inside `Metadata = new MetadataUpdateModel { ... }`. A different member of the entity on the right side throws `UnsupportedExpressionException`.
The same operations work on sets of a nested map (`x.Metadata.Tags.Add("featured")`, `x.Metadata.Tags.Delete("clearance")`). To replace the complete nested list, assign it:
```csharp fixture=maps-lists
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel
    {
        Metadata = new MetadataUpdateModel { Keywords = new List<string> { "first", "sale" } }
    })
    .UpdateAsync();
// Generated: SET #metadata.#keywords = :v0
```
Nested members are addressed by the `[DynamoDbAttribute]` name of the nested type's property, the name the mapper writes for a `Put`, whatever its spelling (`[DynamoDbAttribute("view_count")]` on `ViewCount` is `view_count`). An assigned `DateTime` gets the declared `DateTimeKind` and `Format` of the nested property, as in a `Put`.
### Dynamic Index Support

List indices can be variables, method calls, or property accesses—not just constants. The index is evaluated at expression translation time.

#### Variable Index

```csharp fixture=maps-lists
int index = GetIndexToUpdate();
await table.Products.Update(productId)
    .Set(x => x.Tags.SetAt(index, "updated"))
    .UpdateAsync();

static int GetIndexToUpdate() => 1;

// Generated: SET #tags[N] = :v0 (where N is the evaluated index)
```

#### Method Call Index

```csharp fixture=maps-lists
await table.Products.Update(productId)
    .Set(x => x.Tags.SetAt(IndexHelper.GetTargetIndex(), "updated"))
    .UpdateAsync();

static class IndexHelper
{
    public static int GetTargetIndex() => 1;
}

// Generated: SET #tags[N] = :v0 (where N is the result of IndexHelper.GetTargetIndex())
```

#### Property Access Index

```csharp fixture=maps-lists
var config = new IndexConfig { TargetIndex = 1 };
await table.Products.Update(productId)
    .Set(x => x.Tags.SetAt(config.TargetIndex, "updated"))
    .UpdateAsync();

class IndexConfig
{
    public int TargetIndex { get; set; }
}

// Generated: SET #tags[N] = :v0 (where N is config.TargetIndex)
```

#### Dynamic Index in Filter Expressions

Dynamic indices also work in filter and condition expressions:

```csharp fixture=maps-lists
int index = 0;
var items = await table.Items.Query(x => x.Category == category)
    .WithFilter(x => x.Tags[index] == "featured")
    .ToListAsync();

// Generated: #tags[0] = :v0

// Method call index in filter
var itemsByMethod = await table.Items.Query(x => x.Category == category)
    .WithFilter(x => x.Tags[IndexHelper.GetPrimaryTagIndex()] == "featured")
    .ToListAsync();

// Property access index in filter
var config = new FilterConfig { PrimaryIndex = 0 };
var itemsByProperty = await table.Items.Query(x => x.Category == category)
    .WithFilter(x => x.Tags[config.PrimaryIndex] == "featured")
    .ToListAsync();

class FilterConfig
{
    public int PrimaryIndex { get; set; }
}

static class IndexHelper
{
    public static int GetPrimaryTagIndex() => 0;
}
```

#### Entity Parameter Restriction

> ⚠️ **Important**: The index expression **cannot reference the entity parameter**. The index must be evaluable without access to the entity being queried/updated.

```csharp skip
// ❌ NOT ALLOWED - index references entity parameter
.WithFilter(x => x.Tags[x.PrimaryIndex] == "featured")
// Throws UnsupportedExpressionException: "List index cannot reference the entity parameter"

// ❌ NOT ALLOWED - index references entity parameter
.Set(x => x.Tags.SetAt(x.LastIndex, "updated"))
// Throws UnsupportedExpressionException
```

```csharp fixture=maps-lists
// ✅ ALLOWED - index is a local variable
int primaryIndex = 0;  // Capture the value first
var items = await table.Items.Query(x => x.Category == category)
    .WithFilter(x => x.Tags[primaryIndex] == "featured")
    .ToListAsync();
```

#### Index Validation

Indices are validated at translation time:

```csharp fixture=maps-lists
int index = -1;

// Throws ArgumentOutOfRangeException: "List index must be non-negative. Got: -1"
await table.Products.Update(productId)
    .Set(x => x.Tags.SetAt(index, "updated"))
    .UpdateAsync();
```

### Chaining List Operations

Multiple `SetAt` calls can be chained to update different indices in a single operation:

```csharp fixture=maps-lists
// Update multiple indices in one operation
await table.Products.Update(productId)
    .Set(x => x.Tags.SetAt(0, "first").SetAt(1, "second").SetAt(2, "third"))
    .UpdateAsync();

// Generated: SET #tags[0] = :v0, #tags[1] = :v1, #tags[2] = :v2
```

#### DynamoDB Overlapping Path Limitation

> ⚠️ **DynamoDB Limitation**: DynamoDB does NOT allow multiple operations on overlapping document paths in a single update expression.

**Allowed chaining:**
- Multiple `SetAt` calls with **different indices**: `x.Tags.SetAt(0, "a").SetAt(1, "b")` ✅

**Disallowed chaining (throws `UnsupportedExpressionException`):**
- `SetAt` + `Append`: overlapping paths
- `SetAt` + `RemoveAt`: overlapping paths (SET + REMOVE on same attribute)
- `Append` + `RemoveAt`: overlapping paths
- Any combination mixing index operations with whole-list operations

```csharp skip
// ❌ NOT ALLOWED - SetAt + Append on same list
.Set(x => x.Tags.SetAt(0, "a").Append("new"))
// Throws UnsupportedExpressionException: overlapping document paths

// ❌ NOT ALLOWED - SetAt + RemoveAt on same list
.Set(x => x.Tags.SetAt(0, "a").RemoveAt(1))
// Throws UnsupportedExpressionException: overlapping document paths
```

```csharp fixture=maps-lists
// ✅ ALLOWED - Multiple SetAt with different indices
await table.Products.Update(productId)
    .Set(x => x.Tags.SetAt(0, "a").SetAt(1, "b"))
    .UpdateAsync();
```

### List Operations Quick Reference

| Operation | Method | DynamoDB Expression |
|-----------|--------|---------------------|
| Append single | `.Append(item)` | `SET #attr = list_append(#attr, :val)` |
| Append multiple | `.AppendRange(items)` | `SET #attr = list_append(#attr, :val)` |
| Prepend single | `.Prepend(item)` | `SET #attr = list_append(:val, #attr)` |
| Prepend multiple | `.PrependRange(items)` | `SET #attr = list_append(:val, #attr)` |
| Update by index | `.SetAt(index, value)` | `SET #attr[index] = :val` |
| Remove by index | `.RemoveAt(index)` | `REMOVE #attr[index]` |
| Chained SetAt | `.SetAt(0, a).SetAt(1, b)` | `SET #attr[0] = :v0, #attr[1] = :v1` |

---

## Set Operations

Sets in DynamoDB are unordered collections of unique values. FluentDynamoDb supports string sets (`HashSet<string>`) and number sets (`HashSet<int>`, `HashSet<decimal>`, etc.).

### Add to Set

As with lists, a set operation can be the whole body of `Set` (`Set(x => x.Categories.Add("electronics"))`) or one assignment in the object initializer.

```csharp fixture=maps-lists
// Add single element, bare form
await table.Products.Update(productId)
    .Set(x => x.Categories.Add("electronics"))
    .UpdateAsync();
// Add single element, object initializer form
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel { Categories = x.Categories.Add("electronics") })
    .UpdateAsync();

// Generated: ADD #categories :v0
// Where :v0 = { SS: ["electronics"] }
```

### Add Multiple Elements

```csharp fixture=maps-lists
// Add multiple elements
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel { Categories = x.Categories.Add("electronics", "sale", "featured") })
    .UpdateAsync();

// Generated: ADD #categories :v0
// Where :v0 = { SS: ["electronics", "sale", "featured"] }
```

### Delete from Set

```csharp fixture=maps-lists
// Delete single element
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel { Categories = x.Categories.Delete("clearance") })
    .UpdateAsync();

// Generated: DELETE #categories :v0
// Where :v0 = { SS: ["clearance"] }
```

### Delete Multiple Elements

```csharp fixture=maps-lists
// Delete multiple elements
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel { Categories = x.Categories.Delete("clearance", "discontinued") })
    .UpdateAsync();

// Generated: DELETE #categories :v0
```

### Numeric Set Operations

```csharp fixture=maps-lists
// Add to number set
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel { RelatedProductIds = x.RelatedProductIds.Add(42) })
    .UpdateAsync();

// Generated: ADD #relatedIds :v0
// Where :v0 = { NS: ["42"] }

// Add multiple numbers
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel { RelatedProductIds = x.RelatedProductIds.Add(100, 200, 300) })
    .UpdateAsync();
```

### Set Operations Reference

| Operation | Method | DynamoDB Expression |
|-----------|--------|---------------------|
| Add single | `x.Set.Add(value)` | `ADD #attr :val` |
| Add multiple | `x.Set.Add(value1, value2, ...)` | `ADD #attr :val` |
| Delete single | `x.Set.Delete(value)` | `DELETE #attr :val` |
| Delete multiple | `x.Set.Delete(value1, value2, ...)` | `DELETE #attr :val` |

Each row is the whole body of `Set(x => ...)`, or the right-hand side of one assignment inside `Set(x => new ProductUpdateModel { Set = ... })`. The update builders also have `AddToSet(x => x.Set, ...)` and `DeleteFromSet(x => x.Set, ...)`.

### Important Notes on Sets

- **ADD creates if not exists**: If the set attribute doesn't exist, ADD creates it
- **DELETE requires existing set**: DELETE on a non-existent attribute returns an error
- **Sets are unordered**: Elements have no guaranteed order
- **Sets contain unique values**: Duplicate values are automatically deduplicated

---

## Performance Considerations

### Document Path Building

- Document path building is O(n) where n is nesting depth
- No additional allocations for simple (non-nested) expressions
- Expression translation is cached for repeated queries

### Filter vs Key Conditions

```csharp fixture=maps-lists
// ✅ Efficient: Key condition reduces items read
var orders = await table.Orders
    .Query(x => x.CustomerId == customerId)  // Key condition - efficient
    .WithFilter(x => x.ShippingAddress.City == "Seattle")  // Filter - applied after read
    .ToListAsync();

// ⚠️ Less efficient: Filter alone reads all items first
var scannedOrders = await table.Orders
    .Scan()
    .WithFilter(x => x.ShippingAddress.City == "Seattle")  // Scans entire table
    .ToListAsync();
```

### Nested Updates vs Full Replacement

```csharp fixture=maps-lists
// ✅ Efficient: Update only changed properties
await table.Customers.Update(customerId)
    .Set(x => new CustomerUpdateModel 
    { 
        ShippingAddress = new AddressUpdateModel { City = "Portland" } 
    })
    .UpdateAsync();
// Only updates #address.#city

// Writing every member of the map still updates one path per member: the map is not replaced
await table.Customers.Update(customerId)
    .Set(x => new CustomerUpdateModel 
    { 
        ShippingAddress = new AddressUpdateModel { Street = "1 Pine St", City = "Portland", State = "OR", ZipCode = "97201" }
    })
    .UpdateAsync();
// Updates #address.#street, #address.#city, #address.#state and #address.#zipCode. To replace the whole map, Put the entity.
```

### List Operations Efficiency

| Operation | Efficiency | Notes |
|-----------|------------|-------|
| Append | O(1) | Efficient for adding to end |
| Prepend | O(n) | Requires rewriting list |
| Update by index | O(1) | Direct index access |
| Remove by index | O(n) | Shifts subsequent elements |

### Set Operations Efficiency

| Operation | Efficiency | Notes |
|-----------|------------|-------|
| Add | O(1) | Hash-based insertion |
| Delete | O(1) | Hash-based removal |

---

## Common Patterns and Best Practices

### Pattern: Conditional Nested Filter

```csharp fixture=maps-lists
var city = "Seattle";  // May be null

var customers = await table.Customers
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => string.IsNullOrEmpty(city) || x.ShippingAddress.City == city)
    .ToListAsync();

// If city is null/empty, filter is skipped
// If city has value, filter is applied
```

### Pattern: Optimistic Locking with Nested Condition

```csharp fixture=maps-lists
int expectedVersion = 3;  // Version read together with the item

await table.Customers.Update(customerId)
    .Set(x => new CustomerUpdateModel 
    { 
        ShippingAddress = new AddressUpdateModel { City = "Portland" },
        Version = x.Version + 1
    })
    .Where(x => x.Version == expectedVersion)
    .UpdateAsync();
```

### Pattern: Initialize List if Not Exists

```csharp fixture=maps-lists
// First, ensure the list exists
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel 
    { 
        Tags = x.Tags.IfNotExists(new List<string>())
    })
    .UpdateAsync();

// Then append to it
await table.Products.Update(productId)
    .Set(x => x.Tags.Append("new-tag"))
    .UpdateAsync();
```

### Pattern: Counter in a Nested Object
A nested number can be incremented in place, in the nested update model (`Add` also works as the whole body of `Set`). Use arithmetic (`SET`, fails when the attribute is missing) or `Add` (`ADD`, creates the attribute at the added value). Use a condition if a concurrent writer must not be overwritten. See [Expression-Based Updates](ExpressionBasedUpdates.md) for the top-level forms.
```csharp fixture=maps-lists
// Arithmetic on the nested number
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel
    {
        Stats = new StatsUpdateModel { ViewCount = x.Stats.ViewCount + 1 }
    })
    .UpdateAsync();
// Generated: SET #stats.#viewCount = #stats.#viewCount + :v0
// Atomic ADD, creates the attribute when it is missing
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel
    {
        Stats = new StatsUpdateModel { ViewCount = x.Stats.ViewCount.Add(1) }
    })
    .UpdateAsync();
// Generated: ADD #stats.#viewCount :v0
// The same ADD as the whole body of Set
await table.Products.Update(productId)
    .Set(x => x.Stats.ViewCount.Add(1))
    .UpdateAsync();
// Generated: ADD #stats.#viewCount :v0
// Start from a default when the attribute is missing
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel
    {
        Stats = new StatsUpdateModel { ViewCount = x.Stats.ViewCount.IfNotExists(0) + 1 }
    })
    .UpdateAsync();
// Generated: SET #stats.#viewCount = if_not_exists(#stats.#viewCount, :v0) + :v1
// Set the nested value to a known value
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel
    {
        Stats = new StatsUpdateModel { ViewCount = 11 }
    })
    .UpdateAsync();
// Generated: SET #stats.#viewCount = :v0
```
Arithmetic, `Add`, `Delete` and the list operations on a member of a nested map that is marked `[Encrypted]` throw `UnsupportedExpressionException` when the update is built. The value would be sent unencrypted, and DynamoDB cannot compute on ciphertext.
### Best Practices Summary

1. **Use `[DynamoDbEntity]` for nested types** - Not `[DynamoDbTable]`
2. **Use `[DynamoDbMap]` on nested properties** - Enables proper serialization
3. **Filter on nested properties, not key conditions** - DynamoDB limitation
4. **Update specific nested properties** - More efficient than replacing entire objects
5. **Use Append for adding to lists** - More efficient than Prepend
6. **Use Sets for unique values** - Automatic deduplication
7. **Combine with key conditions** - Reduce items scanned before filtering

---

## Troubleshooting

### Error: UnmappedPropertyException on Nested Property

**Problem**: `Property 'City' on type 'Address' does not map to a DynamoDB attribute.`

**Solution**: Add `[DynamoDbAttribute]` to the nested type's property:

```csharp
[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("city")]  // Add this
    public string City { get; set; } = string.Empty;
}
```

### Error: Nested Property in Key Condition

**Problem**: `Property 'ShippingAddress.City' cannot be used in key condition expression.`

**Solution**: Move nested property access to filter expression:

```csharp skip
// ❌ Wrong - nested in key condition
.Query(x => x.CustomerId == id && x.ShippingAddress.City == "Seattle")
```

```csharp fixture=maps-lists
// ✅ Correct - nested in filter
var customers = await table.Customers
    .Query(x => x.CustomerId == customerId)
    .WithFilter(x => x.ShippingAddress.City == "Seattle")
    .ToListAsync();
```

### Error: List Index Cannot Reference Entity Parameter

**Problem**: `List index cannot reference the entity parameter`

**Solution**: The index expression cannot depend on the entity being queried/updated. Capture the value in a local variable first:

```csharp skip
// ❌ Wrong - index references entity parameter
.WithFilter(x => x.Tags[x.PrimaryIndex] == "value")
```

```csharp fixture=maps-lists
// ✅ Correct - capture value in local variable
int index = 0;
var byVariable = await table.Items.Query(x => x.Category == category)
    .WithFilter(x => x.Tags[index] == "value")
    .ToListAsync();

// ✅ Also correct - use a constant, variable, method call, or property
var config = new { Index = 0 };
var byProperty = await table.Items.Query(x => x.Category == category)
    .WithFilter(x => x.Tags[config.Index] == "value")
    .ToListAsync();

var byMethod = await table.Items.Query(x => x.Category == category)
    .WithFilter(x => x.Tags[IndexHelper.GetTargetIndex()] == "value")
    .ToListAsync();

static class IndexHelper
{
    public static int GetTargetIndex() => 0;
}
```

### Error: List Index Must Be Non-Negative

**Problem**: `List index must be non-negative. Got: -1`

**Solution**: Ensure the index value is zero or positive:

```csharp skip
// ❌ Wrong - negative index
int index = -1;
.Set(x => x.Tags.SetAt(index, "value"))
```

```csharp fixture=maps-lists
// ✅ Correct - non-negative index
int index = 0;
await table.Products.Update(productId)
    .Set(x => x.Tags.SetAt(index, "value"))
    .UpdateAsync();
```

### Error: Overlapping Document Paths

**Problem**: `Two document paths overlap with each other` or `UnsupportedExpressionException` when chaining list operations

**Solution**: DynamoDB doesn't allow multiple operations on overlapping paths. Only chain `SetAt` calls with different indices:

```csharp skip
// ❌ Wrong - SetAt + Append overlap
.Set(x => x.Tags.SetAt(0, "a").Append("new"))

// ❌ Wrong - SetAt + RemoveAt overlap
.Set(x => x.Tags.SetAt(0, "a").RemoveAt(1))
```

```csharp fixture=maps-lists
// ✅ Correct - multiple SetAt with different indices
await table.Products.Update(productId)
    .Set(x => x.Tags.SetAt(0, "a").SetAt(1, "b"))
    .UpdateAsync();

// ✅ Correct - separate update calls
await table.Products.Update(productId).Set(x => x.Tags.SetAt(0, "a")).UpdateAsync();
await table.Products.Update(productId).Set(x => x.Tags.Append("new")).UpdateAsync();
```

### Error: Nested Update Model Is Not Built Inline
**Problem**: `Set` throws `UnsupportedExpressionException` with "is assigned an instance of AddressUpdateModel that is not built inline".

**Solution**: Write the nested model inside the lambda, `ShippingAddress = new AddressUpdateModel { City = "Portland" }`, or skip the member with `ShippingAddress = flag ? new AddressUpdateModel { City = "Portland" } : x.ShippingAddress.NoUpdate()`. See [Build the Nested Model Inline](#build-the-nested-model-inline).

### Error: Missing UpdateModel for Nested Type

**Problem**: `AddressUpdateModel` type not found.

**Solution**: Ensure the nested type has `[DynamoDbEntity]` attribute:

```csharp
[DynamoDbEntity]  // Required for UpdateModel generation
public partial class Address
{
    // ...
}
```

### Error: Set Operation on Non-Existent Attribute

**Problem**: DELETE operation fails when set doesn't exist.

**Solution**: Use ADD first to ensure the set exists, or handle the error:

```csharp fixture=maps-lists
// Option 1: Initialize with ADD first
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel { Categories = x.Categories.Add("initial-value") })
    .UpdateAsync();

// Option 2: Use conditional update
await table.Products.Update(productId)
    .Set(x => new ProductUpdateModel { Categories = x.Categories.Delete("value") })
    .Where(x => x.Categories.AttributeExists())
    .UpdateAsync();
```

---

## Next Steps

- **[Entity Definition](EntityDefinition.md)** - Complete entity attribute reference
- **[LINQ Expressions](LinqExpressions.md)** - Full expression support documentation
- **[Expression-Based Updates](ExpressionBasedUpdates.md)** - Advanced update patterns
- **[Attribute Reference](../reference/AttributeReference.md)** - All available attributes

---

[Previous: Expression-Based Updates](ExpressionBasedUpdates.md) | [Next: Projection Models](ProjectionModels.md)

**See Also:**
- [Composite Entities](../advanced-topics/CompositeEntities.md)
- [Troubleshooting Guide](../reference/Troubleshooting.md)
