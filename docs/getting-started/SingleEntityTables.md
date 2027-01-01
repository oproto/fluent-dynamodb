---
title: "Single-Entity Tables"
category: "getting-started"
order: 4
keywords: ["single entity", "table generation", "simple tables", "basic usage"]
related: ["FirstEntity.md", "QuickStart.md", "../core-features/BasicOperations.md"]
---

[Documentation](../README.md) > [Getting Started](README.md) > Single-Entity Tables

# Single-Entity Tables

[Previous: First Entity](FirstEntity.md) | [Next: Basic Operations](../core-features/BasicOperations.md)

---

This guide covers the most common scenario: one entity per DynamoDB table. This is the simplest pattern and requires minimal configuration.

## Overview

In a single-entity table design, each DynamoDB table stores one type of entity. This is the traditional approach and works well for:

- Simple applications with clear entity boundaries
- Microservices where each service owns its tables
- Applications migrating from relational databases
- Scenarios where entities don't share access patterns

**Key Benefits:**
- Simple to understand and maintain
- No need to specify default entities
- Table-level operations work directly
- Straightforward migration path

## Basic Single-Entity Table

The simplest possible entity definition:

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
```

**What Gets Generated:**

The source generator creates a table class named `UsersTable` with an entity accessor:

```csharp skip
// Generated: UsersTable.g.cs (abridged: member names only, bodies and overloads omitted)
public partial class UsersTable : IDynamoDbTable
{
    public UsersTable(IAmazonDynamoDB client, string tableName, FluentDynamoDbOptions? options = null) { ... }

    // Entity accessor - provides operations without generic parameters
    public UserAccessor Users { get; }

    // Entity accessor class: builders and one-shot convenience methods
    public class UserAccessor
    {
        public GetItemRequestBuilder<User> Get(string userId, KeyInputMode keyInputMode = KeyInputMode.Default) { ... }
        public Task<User?> GetAsync(string userId, KeyInputMode keyInputMode = KeyInputMode.Default, CancellationToken cancellationToken = default) { ... }
        public QueryRequestBuilder<User> Query() { ... }
        public QueryRequestBuilder<User> Query(Expression<Func<User, bool>> keyCondition) { ... }
        public PutItemRequestBuilder<User> Put(User item) { ... }
        public Task PutAsync(User item, ...) { ... }
        public UpdateItemRequestBuilder<User> Update(string userId, ...) { ... }
        public DeleteItemRequestBuilder<User> Delete(string userId, ...) { ... }
        public Task DeleteAsync(string userId, ...) { ... }
    }

    // Table-level shortcuts for the default entity (Get, Query, Put, Update, Delete, GetAsync, PutAsync, ...)
    // and generic table-level builders (Get<TEntity>(), Query<TEntity>(), Put<TEntity>(), ...)
}
```

**Key Points:**
- `Users` accessor provides entity-specific operations with key parameters built-in
- Generic methods (`Get<User>()`, `Query<User>()`) are also available for flexibility
- Entity accessor methods accept key values directly (e.g., `Get(userId)` instead of `Get<User>().WithKey(...)`)

## Using Single-Entity Tables

### Creating the Table Instance

```csharp fixture=getting-started
using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb.Requests.Extensions;

var client = new AmazonDynamoDBClient();
var usersTable = new UsersTable(client, "users");
```

### Basic CRUD Operations

All operations work directly on the table instance. You can use either the entity accessors or the generic table-level methods:

```csharp fixture=getting-started
// Create a user
var newUser = new User
{
    UserId = "user123",
    Email = "john@example.com",
    Name = "John Doe"
};

// Option 1: Entity accessor (recommended - no generic parameter needed)
await usersTable.Users.Put(newUser).PutAsync();

// Option 2: Entity accessor, one-shot convenience method
await usersTable.Users.PutAsync(newUser);

// Option 3: Generic table-level method
await usersTable.Put(newUser).PutAsync();

// Get a user - using entity accessor
var found = await usersTable.Users.Get("user123").GetItemAsync();

// Or with explicit field names (string literals work too!)
var foundByKey = await usersTable.Get<User>()
    .WithKey("pk", "user123")  // Can use User.Fields.UserId instead of the string literal
    .GetItemAsync();

if (found != null)
{
    Console.WriteLine($"Found: {found.Name}");
}

// Query users
var users = await usersTable.Users.Query(x => x.UserId == "user123").ToListAsync();

// Update a user
await usersTable.Users.Update("user123")
    .Set(x => new UserUpdateModel { Name = "Jane Doe" })
    .UpdateAsync();

// Delete a user
await usersTable.Users.Delete("user123").DeleteAsync();
```

**Entity Accessors:** Generated tables include entity-specific accessors (like `usersTable.Users`) that provide operations without requiring generic type parameters. The accessor methods accept key values directly, making the code cleaner.

## Single-Entity Table with Key Prefixes

Use the `Prefix` property on key attributes for consistent key formatting:

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("users")]
public partial class User
{
    // Generates keys like "USER#user123"
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;
}
```

**Usage with Generated Key Builders:**

```csharp fixture=getting-started
var usersTable = new UsersTable(client, "users");

// Use generated key builder for consistent formatting
var pk = User.Keys.Pk("user123");  // Returns "USER#user123"

// Get user using the generated key
var found = await usersTable.Users.Get(User.Keys.Pk("user123")).GetItemAsync();

// Raw values also work: the default key input mode adds the "USER#" prefix when it is missing
var sameUser = await usersTable.Users.Get("user123").GetItemAsync();
```

**Key Prefix Properties:**

| Property | Default | Description |
|----------|---------|-------------|
| `Prefix` | `null` | Optional prefix prepended to key values |
| `Separator` | `"#"` | Separator between prefix and value |

## Single-Entity Table with Sort Key

For composite primary keys:

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("orders")]
public partial class Order
{
    // Generates keys like "CUSTOMER#cust123"
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    
    // Generates keys like "ORDER#order456"
    [SortKey(Prefix = "ORDER")]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
    
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
    
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
```

**Usage with Generated Key Builders:**

```csharp fixture=getting-started
var ordersTable = new OrdersTable(client, "orders");

// Create an order - set key values with prefixes
var newOrder = new Order
{
    CustomerId = Order.Keys.Pk("customer123"),  // "CUSTOMER#customer123"
    OrderId = Order.Keys.Sk("order456"),        // "ORDER#order456"
    Total = 99.99m,
    Status = "pending"
};

await ordersTable.Orders.PutAsync(newOrder);

// Get a specific order using generated key builders
var found = await ordersTable.Orders.GetAsync(Order.Keys.Pk("customer123"), Order.Keys.Sk("order456"));

// Query all orders for a customer
var customerOrders = await ordersTable.Orders.Query(x => x.CustomerId == Order.Keys.Pk("customer123")).ToListAsync();

foreach (var customerOrder in customerOrders)
{
    Console.WriteLine($"Order {customerOrder.OrderId}: ${customerOrder.Total}");
}

// Query orders with sort key prefix (begins_with)
var recentOrders = await ordersTable.Orders
    .Query(x => x.CustomerId == Order.Keys.Pk("customer123") && x.OrderId.StartsWith("ORDER#"))
    .ToListAsync();
```

## Single-Entity Table with GSI

Add Global Secondary Indexes for alternative access patterns:

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("products")]
public partial class Product
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;
    
    // Sort key of the CategoryIndex GSI
    [GsiSortKey("CategoryIndex")]
    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("price")]
    public decimal Price { get; set; }

    // GSI for querying by category
    [GsiPartitionKey("CategoryIndex")]
    [DynamoDbAttribute("category")]
    public string Category { get; set; } = string.Empty;
}
```

**Usage:**

```csharp fixture=getting-started
var productsTable = new ProductsTable(client, "products");

// Get by primary key
var found = await productsTable.Products.GetAsync("prod123");

// Query by category using the generated CategoryIndex property
var electronicsProducts = await productsTable.CategoryIndex
    .Query<Product>(x => x.Category == "Electronics")
    .ToListAsync();

foreach (var prod in electronicsProducts)
{
    Console.WriteLine($"{prod.Name}: ${prod.Price}");
}
```

## No IsDefault Required

**Important:** For single-entity tables, you don't need to specify `IsDefault = true` on the `[DynamoDbTable]` attribute. The source generator automatically treats the single entity as the default.

```csharp
using Oproto.FluentDynamoDb.Attributes;

// ✅ Correct - no IsDefault needed for single entity
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}
```

```csharp
using Oproto.FluentDynamoDb.Attributes;

// ✅ Also correct - explicit IsDefault is optional but allowed
[DynamoDbTable("users", IsDefault = true)]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
}
```

Both approaches work identically. The `IsDefault` property is only required when multiple entities share the same table name.

## Table-Level Operations Work As Before

Single-entity tables maintain backward compatibility with the previous table generation model. All operations work exactly as they did before:

```csharp fixture=getting-started
var table = new UsersTable(client, "users");

// All these operations work directly on the table
await table.Get<User>().WithKey(User.Fields.UserId, User.Keys.Pk("user123")).GetItemAsync();
await table.Query<User>().Where($"{User.Fields.UserId} = {{0}}", User.Keys.Pk("user123")).ToListAsync();
await table.Put(user).PutAsync();
await table.Delete<User>().WithKey(User.Fields.UserId, User.Keys.Pk("user123")).DeleteAsync();
await table.Update<User>().WithKey(User.Fields.UserId, User.Keys.Pk("user123")).Set($"SET {User.Fields.Name} = {{0}}", "Jane Doe").UpdateAsync();
```

**No Breaking Changes:** If you're upgrading from a previous version, your existing single-entity table code continues to work without modifications.

## Transaction Operations

Transaction and batch operations are always available at the table level:

```csharp fixture=getting-started
using Oproto.FluentDynamoDb;

var usersTable = new UsersTable(client, "users");
var ordersTable = new OrdersTable(client, "orders");

// Transaction across multiple tables using DynamoDbTransactions
await DynamoDbTransactions.Write
    .Add(usersTable.Users.Put(user))
    .Add(ordersTable.Orders.Put(order))
    .ExecuteAsync();

// Batch write operations
await DynamoDbBatch.Write
    .Add(usersTable.Users.Put(user1))
    .Add(usersTable.Users.Put(user2))
    .Add(usersTable.Users.Delete("user3"))
    .ExecuteAsync();

// Batch get operations
var batchGetResponse = await DynamoDbBatch.Get
    .Add(usersTable.Users.Get("user1"))
    .Add(usersTable.Users.Get("user2"))
    .Add(usersTable.Users.Get("user3"))
    .ExecuteAsync();
```

## Complete Example: Blog Application

Here's a complete example showing multiple single-entity tables in a blog application:

```csharp
using Oproto.FluentDynamoDb.Attributes;

// Users table
[DynamoDbTable("blog_users")]
public partial class BlogUser
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("username")]
    public string Username { get; set; } = string.Empty;
    
    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;
    
    [GsiPartitionKey("EmailIndex")]
    [DynamoDbAttribute("email_lower")]
    public string EmailLower { get; set; } = string.Empty;
}

// Posts table
[DynamoDbTable("blog_posts")]
public partial class BlogPost
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PostId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("title")]
    public string Title { get; set; } = string.Empty;
    
    [DynamoDbAttribute("content")]
    public string Content { get; set; } = string.Empty;
    
    // Partition key of the AuthorIndex GSI
    [GsiPartitionKey("AuthorIndex")]
    [DynamoDbAttribute("authorId")]
    public string AuthorId { get; set; } = string.Empty;

    [GsiSortKey("AuthorIndex")]
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Comments table
[DynamoDbTable("blog_comments")]
public partial class BlogComment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PostId { get; set; } = string.Empty;
    
    [SortKey]
    [DynamoDbAttribute("sk")]
    public string CommentId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("content")]
    public string Content { get; set; } = string.Empty;
    
    [DynamoDbAttribute("authorId")]
    public string AuthorId { get; set; } = string.Empty;
    
    [DynamoDbAttribute("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
```

**Usage:**
```csharp fixture=getting-started
using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb.Requests.Extensions;

var client = new AmazonDynamoDBClient();
var usersTable = new BlogUsersTable(client, "blog_users");
var postsTable = new BlogPostsTable(client, "blog_posts");
var commentsTable = new BlogCommentsTable(client, "blog_comments");

// Create a user
var blogUser = new BlogUser
{
    UserId = "user123",
    Username = "johndoe",
    Email = "john@example.com",
    EmailLower = "john@example.com"
};

await usersTable.BlogUsers.PutAsync(blogUser);

// Create a post
var post = new BlogPost
{
    PostId = "post456",
    Title = "My First Post",
    Content = "Hello, world!",
    AuthorId = "user123"
};

await postsTable.BlogPosts.PutAsync(post);

// Add a comment
var comment = new BlogComment
{
    PostId = "post456",
    CommentId = "comment789",
    Content = "Great post!",
    AuthorId = "user123"
};

await commentsTable.BlogComments.PutAsync(comment);

// Query posts by author using the generated AuthorIndex property
var authorPosts = await postsTable.AuthorIndex
    .Query<BlogPost>(x => x.AuthorId == "user123")
    .ToListAsync();

// Query comments for a post
var postComments = await commentsTable.BlogComments
    .Query(x => x.PostId == "post456")
    .ToListAsync();

// Find user by email using the generated EmailIndex property
var userByEmail = await usersTable.EmailIndex
    .Query<BlogUser>(x => x.EmailLower == "john@example.com")
    .ToListAsync();
```

## When to Use Single-Entity Tables

**Use single-entity tables when:**

- ✅ Each entity has distinct access patterns
- ✅ Entities don't need to be queried together
- ✅ You're building a microservices architecture (each service owns its tables)
- ✅ You're migrating from a relational database
- ✅ Your application is simple and doesn't need single-table design
- ✅ You want the simplest possible setup

**Consider multi-entity tables when:**

- ❌ Multiple entities share access patterns
- ❌ You need to query related entities together efficiently
- ❌ You're implementing single-table design patterns
- ❌ You need to minimize table count for cost optimization
- ❌ Entities have hierarchical relationships

See [Multi-Entity Tables](../advanced-topics/MultiEntityTables.md) for the alternative pattern.

## Migration from Previous Versions

If you're upgrading from a previous version of Oproto.FluentDynamoDb, your single-entity table code continues to work without changes:

```csharp fixture=getting-started
// This code works in both old and new versions
var table = new UsersTable(client, "users");

await table.Get<User>()
    .WithKey(User.Fields.UserId, User.Keys.Pk("user123"))
    .GetItemAsync();

await table.Put(user)
    .PutAsync();
```

**No breaking changes** for single-entity tables. The new table generation system is fully backward compatible.

## Summary

Single-entity tables are the simplest and most common pattern:

1. **One entity per table** - Each `[DynamoDbTable]` attribute creates one table class
2. **No IsDefault required** - The single entity is automatically the default
3. **Direct table operations** - Call operations directly on the table instance
4. **Backward compatible** - Existing code continues to work
5. **Transaction support** - Transaction and batch operations available at table level

For more complex scenarios with multiple entities sharing a table, see [Multi-Entity Tables](../advanced-topics/MultiEntityTables.md).

## Next Steps

- **[Basic Operations](../core-features/BasicOperations.md)** - Learn CRUD operations in detail
- **[Querying Data](../core-features/QueryingData.md)** - Advanced query patterns
- **[Global Secondary Indexes](../advanced-topics/GlobalSecondaryIndexes.md)** - GSI patterns and best practices
- **[Multi-Entity Tables](../advanced-topics/MultiEntityTables.md)** - When you need multiple entities per table

---

[Previous: First Entity](FirstEntity.md) | [Next: Basic Operations](../core-features/BasicOperations.md)

**See Also:**
- [Quick Start](QuickStart.md)
- [Entity Definition](../core-features/EntityDefinition.md)
- [Transactions](../core-features/Transactions.md)
- [Attribute Reference](../reference/AttributeReference.md)
