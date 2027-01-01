---
title: "Transactions"
category: "core-features"
order: 6
keywords: ["transactions", "ACID", "atomic", "transact write", "transact get", "condition check", "rollback"]
related: ["BasicOperations.md", "BatchOperations.md", "ExpressionFormatting.md", "../reference/ErrorHandling.md"]
---

[Documentation](../README.md) > [Core Features](README.md) > Transactions

# Transactions

[Previous: Batch Operations](BatchOperations.md)

---

DynamoDB transactions provide ACID (Atomicity, Consistency, Isolation, Durability) guarantees for multiple operations across one or more tables. All operations in a transaction succeed together or fail together, ensuring data consistency.

## Overview

DynamoDB supports two types of transactions:

**TransactWriteItems:**
- Put, Update, Delete, and ConditionCheck operations
- Up to 100 unique items or 4MB of data
- All operations succeed or all fail atomically
- Supports conditional expressions

**TransactGetItems:**
- Get operations with snapshot isolation
- Up to 100 unique items or 4MB of data
- All reads occur at the same point in time
- Provides consistent view across items

## Example Entities

The examples on this page use the entities below. Each entity has its own table, so the source generator creates `UsersTable`, `OrdersTable`, `OrderItemsTable`, `AccountsTable`, `InventoryTable`, `PaymentsTable`, `AuditTable`, `TransactionsTable` and `EmailLookupTable`. The variables `userTable`, `orderTable`, `orderItemTable`, `accountTable`, `inventoryTable`, `paymentTable`, `auditTable`, `transactionTable` and `emailIndexTable` hold instances of these tables. Update lambdas use the generated update models (`UserUpdateModel`, `AccountUpdateModel`, ...).

```csharp fixture=batch-transactions
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "active";

    [DynamoDbAttribute("age")]
    public int Age { get; set; }

    [DynamoDbAttribute("version")]
    public int Version { get; set; }

    [DynamoDbAttribute("updatedAt")]
    public DateTime? UpdatedAt { get; set; }
}

[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "pending";
}

[DynamoDbTable("order-items")]
public partial class OrderItem
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string ProductId { get; set; } = string.Empty;

    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
}

[DynamoDbTable("accounts")]
public partial class Account
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;

    [DynamoDbAttribute("balance")]
    public decimal Balance { get; set; }

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "active";

    [DynamoDbAttribute("version")]
    public int Version { get; set; }

    [DynamoDbAttribute("updatedAt")]
    public DateTime? UpdatedAt { get; set; }
}

[DynamoDbTable("inventory")]
public partial class Inventory
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ProductId { get; set; } = string.Empty;

    [DynamoDbAttribute("quantity")]
    public int Quantity { get; set; }
}

[DynamoDbTable("payments")]
public partial class Payment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PaymentId { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }
}

[DynamoDbTable("audit")]
public partial class AuditEntry
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AuditId { get; set; } = Guid.NewGuid().ToString();

    [DynamoDbAttribute("action")]
    public string Action { get; set; } = string.Empty;

    [DynamoDbAttribute("userId")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("timestamp")]
    public DateTime Timestamp { get; set; }
}

[DynamoDbTable("transactions")]
public partial class TransactionRecord
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string TransactionId { get; set; } = string.Empty;

    [DynamoDbAttribute("fromAccount")]
    public string FromAccount { get; set; } = string.Empty;

    [DynamoDbAttribute("toAccount")]
    public string ToAccount { get; set; } = string.Empty;

    [DynamoDbAttribute("amount")]
    public decimal Amount { get; set; }

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("timestamp")]
    public DateTime Timestamp { get; set; }
}

[DynamoDbTable("email-lookup")]
public partial class EmailIndex
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Email { get; set; } = string.Empty;

    [DynamoDbAttribute("userId")]
    public string UserId { get; set; } = string.Empty;
}
```

## Quick Start

The new transaction API uses static entry points and reuses existing request builders:

```csharp fixture=batch-transactions
// Write transaction
await DynamoDbTransactions.Write
    .Add(userTable.Put(user))
    .Add(orderTable.Update(customerId, orderId).Set(x => new OrderUpdateModel { Status = "confirmed" }))
    .Add(inventoryTable.Delete(productId))
    .ExecuteAsync();

// Read transaction with deserialization
var (loadedUser, loadedOrder) = await DynamoDbTransactions.Get
    .Add(userTable.Get(userId))
    .Add(orderTable.Get(customerId, orderId))
    .ExecuteAndMapAsync<User, Order>();
```


## Write Transactions

Write transactions allow you to perform multiple write operations atomically using the `DynamoDbTransactions.Write` entry point.

### Basic Transaction

```csharp fixture=batch-transactions
// Create user and audit log atomically
await DynamoDbTransactions.Write
    .Add(userTable.Put(user).Where("attribute_not_exists(pk)"))
    .Add(auditTable.Put(auditEntry))
    .ExecuteAsync();
```

### Put Operations

Put operations create new items or replace existing items:

```csharp fixture=batch-transactions
var newUser = new User
{
    UserId = "user123",
    Name = "John Doe",
    Email = "john@example.com"
};

await DynamoDbTransactions.Write
    .Add(userTable.Put(newUser).Where("attribute_not_exists(pk)"))
    .ExecuteAsync();
```

**With String Formatting:**
```csharp fixture=batch-transactions
await DynamoDbTransactions.Write
    .Add(userTable.Put(user).Where("version = {0}", currentVersion))
    .ExecuteAsync();
```

**With Lambda Expressions:**
```csharp fixture=batch-transactions
await DynamoDbTransactions.Write
    .Add(userTable.Put(user).Where(x => x.Version == currentVersion))
    .ExecuteAsync();
```


### Update Operations

Update operations modify existing items using the fluent update builder:

```csharp fixture=batch-transactions
// String formatting
await DynamoDbTransactions.Write
    .Add(userTable.Update(userId)
        .Set("SET #name = {0}, updatedAt = {1:o}", "Jane Doe", DateTime.UtcNow)
        .WithAttribute("#name", "name"))
    .ExecuteAsync();

// Lambda expressions (type-safe)
await DynamoDbTransactions.Write
    .Add(userTable.Update(userId).Set(x => new UserUpdateModel
    {
        Name = "Jane Doe",
        UpdatedAt = DateTime.UtcNow
    }))
    .ExecuteAsync();

// Source-generated methods (no generic parameters)
await DynamoDbTransactions.Write
    .Add(orderTable.Update("customer123", "order456")
        .Set(x => new OrderUpdateModel { Status = "shipped" }))
    .ExecuteAsync();
```

**With Conditions:**
```csharp fixture=batch-transactions
// Conditional update with string formatting
await DynamoDbTransactions.Write
    .Add(accountTable.Update(accountId)
        .Set("SET balance = balance - {0:F2}, updatedAt = {1:o}", 
             100.00m, DateTime.UtcNow)
        .Where("balance >= {0:F2}", 100.00m))
    .ExecuteAsync();

// Conditional update with lambda expressions
await DynamoDbTransactions.Write
    .Add(accountTable.Update(accountId)
        .Set(x => new AccountUpdateModel
        {
            Balance = x.Balance - 100.00m,
            UpdatedAt = DateTime.UtcNow
        })
        .Where(x => x.Balance >= 100.00m))
    .ExecuteAsync();
```


### Delete Operations

Delete operations remove items:

```csharp fixture=batch-transactions
// Simple delete
await DynamoDbTransactions.Write
    .Add(userTable.Delete(userId))
    .ExecuteAsync();

// Delete with composite key (source-generated)
await DynamoDbTransactions.Write
    .Add(orderTable.Delete("customer123", "order456"))
    .ExecuteAsync();

// Conditional delete with string formatting
await DynamoDbTransactions.Write
    .Add(userTable.Delete(userId).Where("status = {0}", "inactive"))
    .ExecuteAsync();

// Conditional delete with lambda expressions
await DynamoDbTransactions.Write
    .Add(userTable.Delete(userId).Where(x => x.Status == "inactive"))
    .ExecuteAsync();
```

### Condition Check Operations

Condition checks verify conditions without modifying data:

```csharp fixture=batch-transactions
var requiredQuantity = 5;

// Check inventory before confirming order
await DynamoDbTransactions.Write
    .Add(inventoryTable.ConditionCheck(productId)
        .Where("quantity >= {0}", requiredQuantity))
    .Add(orderTable.Update(customerId, orderId)
        .Set("SET #status = {0}", "confirmed")
        .WithAttribute("#status", "status"))
    .ExecuteAsync();

// With lambda expressions
await DynamoDbTransactions.Write
    .Add(inventoryTable.ConditionCheck(productId)
        .Where(x => x.Quantity >= requiredQuantity))
    .Add(orderTable.Update(customerId, orderId).Set(x => new OrderUpdateModel { Status = "confirmed" }))
    .ExecuteAsync();

// Source-generated ConditionCheck with composite keys
await DynamoDbTransactions.Write
    .Add(orderTable.ConditionCheck("customer123", "order456")
        .Where(x => x.Status == "pending"))
    .Add(paymentTable.Put(payment))
    .ExecuteAsync();
```

**Use Case:** Verify inventory before confirming an order. If inventory is insufficient, the entire transaction fails.


## Complete Transaction Examples

### Money Transfer

```csharp fixture=batch-transactions
public async Task TransferMoney(
    string fromAccountId,
    string toAccountId,
    decimal amount)
{
    try
    {
        await DynamoDbTransactions.Write
            // Debit from account
            .Add(accountTable.Update(fromAccountId)
                .Set(x => new AccountUpdateModel
                {
                    Balance = x.Balance - amount,
                    UpdatedAt = DateTime.UtcNow
                })
                .Where(x => x.Balance >= amount))
            
            // Credit to account
            .Add(accountTable.Update(toAccountId)
                .Set(x => new AccountUpdateModel
                {
                    Balance = x.Balance + amount,
                    UpdatedAt = DateTime.UtcNow
                }))
            
            // Create transaction record
            .Add(transactionTable.Put(new TransactionRecord
            {
                TransactionId = Guid.NewGuid().ToString(),
                FromAccount = fromAccountId,
                ToAccount = toAccountId,
                Amount = amount,
                Status = "completed",
                Timestamp = DateTime.UtcNow
            }))
            
            .ExecuteAsync();
        
        Console.WriteLine("Transfer successful");
    }
    catch (TransactionCanceledException ex)
    {
        Console.WriteLine($"Transfer failed: {ex.Message}");
        foreach (var reason in ex.CancellationReasons)
        {
            Console.WriteLine($"Reason: {reason.Code} - {reason.Message}");
        }
    }
}
```


### Order Processing

```csharp fixture=batch-transactions
public async Task ProcessOrder(Order order, List<OrderItem> items)
{
    var transaction = DynamoDbTransactions.Write;
    
    // Create order
    transaction.Add(orderTable.Put(order)
        .Where(x => x.OrderId.AttributeNotExists()));
    
    // Check and update inventory for each item
    foreach (var item in items)
    {
        // Check inventory availability
        transaction.Add(inventoryTable.ConditionCheck(item.ProductId)
            .Where(x => x.Quantity >= item.Quantity));
        
        // Decrement inventory
        transaction.Add(inventoryTable.Update(item.ProductId)
            .Set(x => new InventoryUpdateModel { Quantity = x.Quantity - item.Quantity }));
        
        // Create order item record
        transaction.Add(orderItemTable.Put(item));
    }
    
    try
    {
        await transaction.ExecuteAsync();
        Console.WriteLine("Order processed successfully");
    }
    catch (TransactionCanceledException ex)
    {
        Console.WriteLine("Order processing failed - insufficient inventory or order already exists");
    }
}
```

### User Registration with Unique Email

```csharp fixture=batch-transactions
public async Task RegisterUser(User user)
{
    try
    {
        await DynamoDbTransactions.Write
            // Create user record
            .Add(userTable.Put(user)
                .Where(x => x.UserId.AttributeNotExists()))
            
            // Create email index entry (ensures email uniqueness)
            .Add(emailIndexTable.Put(new EmailIndex
            {
                Email = user.Email,
                UserId = user.UserId
            }).Where(x => x.Email.AttributeNotExists()))
            
            // Create audit log
            .Add(auditTable.Put(new AuditEntry
            {
                Action = "USER_REGISTERED",
                UserId = user.UserId,
                Timestamp = DateTime.UtcNow
            }))
            
            .ExecuteAsync();
        
        Console.WriteLine("User registered successfully");
    }
    catch (TransactionCanceledException ex)
    {
        Console.WriteLine("Registration failed - user ID or email already exists");
    }
}
```


## Read Transactions

Read transactions provide snapshot isolation, ensuring all reads occur at the same point in time.

### Basic Read Transaction

```csharp fixture=batch-transactions
// Execute and get response wrapper
var response = await DynamoDbTransactions.Get
    .Add(userTable.Get(userId))
    .Add(accountTable.Get(accountId))
    .ExecuteAsync();

// Deserialize items by index
var user = response.GetItem<User>(0);
var account = response.GetItem<Account>(1);
```

### ExecuteAndMapAsync - Tuple Destructuring

For convenience with small numbers of items, use `ExecuteAndMapAsync` to get a tuple:

```csharp fixture=batch-transactions
// 2 items
var (user, order) = await DynamoDbTransactions.Get
    .Add(userTable.Get(userId))
    .Add(orderTable.Get(customerId, orderId))
    .ExecuteAndMapAsync<User, Order>();

// 3 items
var (owner, account, latestOrder) = await DynamoDbTransactions.Get
    .Add(userTable.Get(userId))
    .Add(accountTable.Get(accountId))
    .Add(orderTable.Get(customerId, orderId))
    .ExecuteAndMapAsync<User, Account, Order>();
```

Up to 8 items are supported. The overloads follow the same pattern (pseudo-code, not compiled):

```csharp skip
var (item1, item2, item3, item4, item5, item6, item7, item8) = 
    await DynamoDbTransactions.Get
        .Add(table1.Get(key1))
        .Add(table2.Get(key2))
        // ... up to 8 items
        .ExecuteAndMapAsync<T1, T2, T3, T4, T5, T6, T7, T8>();
```


### Response Deserialization Methods

The `TransactionGetResponse` provides multiple ways to deserialize items:

```csharp fixture=batch-transactions
var response = await DynamoDbTransactions.Get
    .Add(userTable.Get("user1"))
    .Add(userTable.Get("user2"))
    .Add(userTable.Get("user3"))
    .Add(orderTable.Get("customer123", "order1"))
    .ExecuteAsync();

// Get single item by index
var user1 = response.GetItem<User>(0);

// Get multiple items of same type by indices
var users = response.GetItems<User>(0, 1, 2);

// Get contiguous range of items
var allUsers = response.GetItemsRange<User>(0, 2); // indices 0, 1, 2

// Get item from different table
var order = response.GetItem<Order>(3);

// Check total count
Console.WriteLine($"Retrieved {response.Count} items");

// Access raw AWS SDK response if needed
var rawResponse = response.RawResponse;
```

### Read Transaction with Projection

```csharp fixture=batch-transactions
// With projection expressions: "name" and "status" are DynamoDB reserved words, so they are written as aliases
var response = await DynamoDbTransactions.Get
    .Add(userTable.Get(userId).WithProjection("#name, email").WithAttribute("#name", "name"))
    .Add(accountTable.Get(accountId).WithProjection("balance, #status").WithAttribute("#status", "status"))
    .ExecuteAsync();

var user = response.GetItem<User>(0);
var account = response.GetItem<Account>(1);
```

### Read Transaction with Source-Generated Methods

```csharp fixture=batch-transactions
// Using source-generated Get methods (no generic parameters)
var (user, order) = await DynamoDbTransactions.Get
    .Add(userTable.Get("user123"))
    .Add(orderTable.Get("customer123", "order456"))
    .ExecuteAndMapAsync<User, Order>();
```


### Handling Null Items

Items that don't exist return null:

```csharp fixture=batch-transactions
var response = await DynamoDbTransactions.Get
    .Add(userTable.Get("user123"))
    .Add(userTable.Get("nonexistent"))
    .ExecuteAsync();

var user1 = response.GetItem<User>(0); // Returns User object
var user2 = response.GetItem<User>(1); // Returns null

if (user2 == null)
{
    Console.WriteLine("User not found");
}
```

### Read Transaction Across Multiple Tables

```csharp fixture=batch-transactions
public class UserSnapshot
{
    public User? User { get; set; }
    public Account? Account { get; set; }
    public Order? RecentOrder { get; set; }
}

public async Task<UserSnapshot> GetUserSnapshot(string userId, string accountId)
{
    var (user, account, recentOrder) = await DynamoDbTransactions.Get
        .Add(userTable.Get(userId))
        .Add(accountTable.Get(accountId))
        .Add(orderTable.Get(userId, "ORDER#LATEST"))
        .ExecuteAndMapAsync<User, Account, Order>();
    
    // All items are read at the same point in time
    return new UserSnapshot
    {
        User = user,
        Account = account,
        RecentOrder = recentOrder
    };
}
```

**Use Case:** Get a consistent snapshot of user data, account balance, and recent orders at the exact same moment.


## Client Configuration

The transaction builders automatically infer the DynamoDB client from the first request builder, or you can explicitly specify it.

### Automatic Client Inference

```csharp fixture=batch-transactions
// Client is automatically extracted from userTable
await DynamoDbTransactions.Write
    .Add(userTable.Put(user))
    .Add(orderTable.Update(customerId, orderId).Set(x => new OrderUpdateModel { Status = "confirmed" }))
    .ExecuteAsync();
```

**How it works:**
1. The client is extracted from the first builder added (`userTable.Put(user)`)
2. Subsequent builders are verified to use the same client instance
3. If builders use different clients, an `InvalidOperationException` is thrown

### Explicit Client with WithClient()

```csharp fixture=batch-transactions
using Amazon;
using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb;

var scopedClient = new AmazonDynamoDBClient(RegionEndpoint.USEast1); // e.g., created from STS credentials

await DynamoDbTransactions.Write
    .WithClient(scopedClient)
    .Add(userTable.Put(user))
    .Add(orderTable.Update(customerId, orderId).Set(x => new OrderUpdateModel { Status = "confirmed" }))
    .ExecuteAsync();
```

### Client as ExecuteAsync Parameter

```csharp fixture=batch-transactions
var otherClient = new AmazonDynamoDBClient();

await DynamoDbTransactions.Write
    .Add(userTable.Put(user))
    .Add(orderTable.Update(customerId, orderId).Set(x => new OrderUpdateModel { Status = "confirmed" }))
    .ExecuteAsync(otherClient); // Highest precedence
```

### Client Precedence

The client is determined in this order (highest to lowest precedence):

1. **ExecuteAsync parameter** - `ExecuteAsync(client)`
2. **Explicit WithClient()** - `.WithClient(client)`
3. **Inferred from first builder** - Extracted automatically


### Use Cases for Explicit Client

**STS Credentials (Scoped IAM):**
```csharp
using Amazon.DynamoDBv2;
using Amazon.SecurityToken;
using Amazon.SecurityToken.Model;
using Oproto.FluentDynamoDb;

// Assume role for cross-account access
var stsClient = new AmazonSecurityTokenServiceClient();
var assumeRoleResponse = await stsClient.AssumeRoleAsync(new AssumeRoleRequest
{
    RoleArn = "arn:aws:iam::123456789012:role/CrossAccountRole",
    RoleSessionName = "transaction-session"
});

var credentials = assumeRoleResponse.Credentials;
var scopedClient = new AmazonDynamoDBClient(
    credentials.AccessKeyId,
    credentials.SecretAccessKey,
    credentials.SessionToken
);

await DynamoDbTransactions.Write
    .WithClient(scopedClient)
    .Add(userTable.Put(user))
    .ExecuteAsync();
```

**Multi-Region Setup:**
```csharp fixture=batch-transactions
using Amazon;
using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb;

var usEastClient = new AmazonDynamoDBClient(RegionEndpoint.USEast1);
var euWestClient = new AmazonDynamoDBClient(RegionEndpoint.EUWest1);
var usTable = new UsersTable(usEastClient, "users");
var euTable = new UsersTable(euWestClient, "users");

// Transaction in US East region
await DynamoDbTransactions.Write
    .WithClient(usEastClient)
    .Add(usTable.Put(user))
    .ExecuteAsync();

// Transaction in EU West region
await DynamoDbTransactions.Write
    .WithClient(euWestClient)
    .Add(euTable.Put(user))
    .ExecuteAsync();
```


## Transaction Limits and Validation

### Size Limits

- **Maximum items:** 100 unique items per transaction
- **Maximum data:** 4MB total across all items
- **Item size:** Each item can be up to 400KB

### Validation Errors

The transaction builder validates operations before execution:

```csharp fixture=batch-transactions
// Empty transaction
try
{
    await DynamoDbTransactions.Write.ExecuteAsync();
}
catch (InvalidOperationException ex)
{
    // "Transaction contains no operations. Add at least one operation using Add()."
}

// Too many operations
try
{
    var transaction = DynamoDbTransactions.Write;
    for (int i = 0; i < 101; i++)
    {
        transaction.Add(userTable.Put(new User { UserId = $"user{i}" }));
    }
    await transaction.ExecuteAsync();
}
catch (InvalidOperationException ex)
{
    // "Transaction contains 101 operations, but DynamoDB supports a maximum of 100 operations per transaction."
}
```

If no client can be determined (no explicit client and no builder to infer one from), `ExecuteAsync()` throws an `InvalidOperationException` with the message "No DynamoDB client specified. Either pass a client to ExecuteAsync(), call WithClient(), or add at least one request builder to infer the client."

### Client Mismatch Detection

```csharp fixture=batch-transactions
using Amazon;
using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb;

var client1 = new AmazonDynamoDBClient(RegionEndpoint.USEast1);
var client2 = new AmazonDynamoDBClient(RegionEndpoint.USWest2);

var table1 = new UsersTable(client1, "users");
var table2 = new OrdersTable(client2, "orders");

try
{
    await DynamoDbTransactions.Write
        .Add(table1.Put(user))
        .Add(table2.Put(order)) // Different client!
        .ExecuteAsync();
}
catch (InvalidOperationException ex)
{
    // "All request builders in a transaction must use the same DynamoDB client instance. Use WithClient() to explicitly specify a client if needed."
}
```


## Transaction-Level Configuration

Configure transaction-level settings that apply to the entire transaction:

### Return Consumed Capacity

```csharp fixture=batch-transactions
var response = await DynamoDbTransactions.Write
    .Add(userTable.Put(user))
    .Add(orderTable.Update(customerId, orderId).Set(x => new OrderUpdateModel { Status = "confirmed" }))
    .ReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL)
    .ExecuteAsync();

// Check capacity consumption
if (response.ConsumedCapacity != null)
{
    foreach (var capacity in response.ConsumedCapacity)
    {
        Console.WriteLine($"Table: {capacity.TableName}");
        Console.WriteLine($"Capacity: {capacity.CapacityUnits} units");
    }
}
```

### Client Request Token (Idempotency)

```csharp fixture=batch-transactions
var requestToken = Guid.NewGuid().ToString();

await DynamoDbTransactions.Write
    .WithClientRequestToken(requestToken)
    .Add(userTable.Put(user))
    .ExecuteAsync();

// If you retry with the same token within 10 minutes,
// DynamoDB will return the same result without re-executing
```

### Return Item Collection Metrics

```csharp fixture=batch-transactions
var response = await DynamoDbTransactions.Write
    .Add(userTable.Put(user))
    .ReturnItemCollectionMetrics()
    .ExecuteAsync();

// Check item collection metrics
if (response.ItemCollectionMetrics != null)
{
    foreach (var metric in response.ItemCollectionMetrics)
    {
        Console.WriteLine($"Table: {metric.Key}");
        foreach (var collection in metric.Value)
        {
            Console.WriteLine($"Size estimate (GB): {string.Join(" - ", collection.SizeEstimateRangeGB)}");
        }
    }
}
```


## Encryption Support

Field encryption works automatically in transactions when using lambda expressions with encrypted properties:

```csharp fixture=batch-transactions
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string SocialSecurityNumber { get; set; } = string.Empty;
}

// Register the encryptor once, when the table is created
var options = new FluentDynamoDbOptions().WithEncryption(encryptor);
var userTable = new UsersTable(client, "users", options);

// Encryption happens automatically
await DynamoDbTransactions.Write
    .Add(userTable.Update(userId)
        .Set(x => new UserUpdateModel
        {
            SocialSecurityNumber = "123-45-6789" // Encrypted before sending
        }))
    .ExecuteAsync();
```

**How it works:**
1. Lambda expressions identify properties marked with `[Encrypted]`
2. Before building the final request, the transaction builder encrypts all parameters
3. Encryption uses the configured `IFieldEncryptor` from the table

**Error handling:**
```csharp fixture=batch-transactions
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string SocialSecurityNumber { get; set; } = string.Empty;
}

// A table created without an IFieldEncryptor
var userTable = new UsersTable(client, "users");

try
{
    await DynamoDbTransactions.Write
        .Add(userTable.Update(userId)
            .Set(x => new UserUpdateModel { SocialSecurityNumber = "123-45-6789" }))
        .ExecuteAsync();
}
catch (InvalidOperationException ex)
{
    // "Transaction execution failed: Field encryption is required for properties [SocialSecurityNumber]
    // (DynamoDB attributes: [ssn]) but no IFieldEncryptor is configured. ..."
}
catch (Oproto.FluentDynamoDb.Mapping.FieldEncryptionException ex)
{
    // "Transaction execution failed due to field encryption error: Failed to encrypt property 'SocialSecurityNumber' ... (AmazonKeyManagementServiceException). The cause message is not shown because the property is [Encrypted]. ..."
}
```

### Reading Encrypted and Blob Entities

An entity with `[Encrypted]` or `[BlobStorage]` properties is read with the async methods of the response. They decrypt with the table's `IFieldEncryptor` and load blobs with the table's blob storage provider. Each item is read with the options of the table whose `Get` requested it, so one call can mix tables that have different encryptors or blob providers. `ExecuteAndMapAsync` already uses them, so it needs no change.

```csharp fixture=batch-transactions
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string SocialSecurityNumber { get; set; } = string.Empty;
}
// ExecuteAndMapAsync decrypts the entity
var (first, second) = await DynamoDbTransactions.Get
    .Add(userTable.Get("user123"))
    .Add(userTable.Get("user456"))
    .ExecuteAndMapAsync<User, User>();
// Or read from the response by index
var response = await DynamoDbTransactions.Get
    .Add(userTable.Get("user123"))
    .Add(userTable.Get("user456"))
    .ExecuteAsync();
var decrypted = await response.GetItemAsync<User>(0);
var range = await response.GetItemsRangeAsync<User>(0, 1);
```

| Sync method | Async twin |
|-------------|------------|
| `GetItem<T>(index)` | `GetItemAsync<T>(index, cancellationToken)` |
| `GetItems<T>(params int[] indices)` | `GetItemsAsync<T>(indices, cancellationToken)` |
| `GetItemsRange<T>(start, end)` | `GetItemsRangeAsync<T>(start, end, cancellationToken)` |

The sync methods still serve entities without encrypted or blob properties. Called for an entity that needs the async twin, a sync method throws `DynamoDbMappingException` and its message names the twin to call. The ambient `DynamoDbOperationContext.EncryptionContextId` is read when the async method runs, so set it in the flow that calls `GetItemAsync`. The analyzer `DYNDB147` reports a call of a sync method with such an entity at build time and names the twin: see [DYNDB147](../diagnostics/DYNDB/DYNDB147.md).

## Error Handling

### TransactionCanceledException

The most common exception when a transaction fails. `ExecuteAsync()` of a write or read transaction throws the AWS `TransactionCanceledException` itself, not wrapped in a `DynamoDbMappingException` (the typed `PutAsync()`, `UpdateAsync()` and `DeleteAsync()` of a single item do wrap, see [A Failed Condition](BasicOperations.md#a-failed-condition)). `ExecuteAsyncResult()` returns a `TransactionCancelledError` instead, see [FluentResults](FluentResults.md#which-error-a-failed-aws-call-returns).

```csharp fixture=batch-transactions
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb;

try
{
    await DynamoDbTransactions.Write
        .Add(accountTable.Update(accountId)
            .Set(x => new AccountUpdateModel { Balance = x.Balance - 100.00m })
            .Where(x => x.Balance >= 100.00m))
        .ExecuteAsync();
}
catch (TransactionCanceledException ex)
{
    Console.WriteLine($"Transaction failed: {ex.Message}");
    
    // Check cancellation reasons
    foreach (var reason in ex.CancellationReasons)
    {
        Console.WriteLine($"Code: {reason.Code}");
        Console.WriteLine($"Message: {reason.Message}");
        
        // Common codes:
        // - ConditionalCheckFailed: Condition expression failed
        // - ItemCollectionSizeLimitExceeded: Item collection too large
        // - TransactionConflict: Concurrent transaction conflict
        // - ProvisionedThroughputExceeded: Capacity exceeded
        // - ValidationError: Invalid request
    }
}
```

### Handling Specific Failure Reasons

```csharp fixture=batch-transactions
var amount = 100.00m;

try
{
    await DynamoDbTransactions.Write
        .Add(accountTable.Update(accountId)
            .Set(x => new AccountUpdateModel { Balance = x.Balance - amount })
            .Where(x => x.Balance >= amount))
        .ExecuteAsync();
}
catch (TransactionCanceledException ex)
{
    var hasConditionalCheckFailure = ex.CancellationReasons
        .Any(r => r.Code == "ConditionalCheckFailed");
    
    if (hasConditionalCheckFailure)
    {
        Console.WriteLine("Insufficient balance");
        // Handle insufficient balance
    }
    
    var hasConflict = ex.CancellationReasons
        .Any(r => r.Code == "TransactionConflict");
    
    if (hasConflict)
    {
        Console.WriteLine("Transaction conflict - retry with exponential backoff");
        // Implement retry logic
    }
}
```


### Retry Strategy

Implement exponential backoff for transaction conflicts:

```csharp fixture=batch-transactions
async Task<TransactWriteItemsResponse> ExecuteTransactionWithRetry(
    TransactionWriteBuilder transaction,
    int maxRetries = 3)
{
    for (int i = 0; i < maxRetries; i++)
    {
        try
        {
            return await transaction.ExecuteAsync();
        }
        catch (TransactionCanceledException ex)
        {
            var hasConflict = ex.CancellationReasons
                .Any(r => r.Code == "TransactionConflict");
            
            if (hasConflict && i < maxRetries - 1)
            {
                // Exponential backoff: 100ms, 200ms, 400ms
                var delayMs = 100 * (int)Math.Pow(2, i);
                Console.WriteLine($"Transaction conflict, retry {i + 1} after {delayMs}ms");
                await Task.Delay(delayMs);
            }
            else
            {
                throw;
            }
        }
    }
    
    throw new Exception("Transaction failed after maximum retries");
}

// Usage
var fromAccountId = "account-1";
var toAccountId = "account-2";
var amount = 100.00m;

var transaction = DynamoDbTransactions.Write
    .Add(accountTable.Update(fromAccountId)
        .Set(x => new AccountUpdateModel { Balance = x.Balance - amount })
        .Where(x => x.Balance >= amount))
    .Add(accountTable.Update(toAccountId)
        .Set(x => new AccountUpdateModel { Balance = x.Balance + amount }));

await ExecuteTransactionWithRetry(transaction);
```


## Capacity Consumption

Transactions consume 2x the capacity of standard operations:

**Write Transactions:**
- Consume 2x the write capacity of standard writes
- Each operation consumes capacity even if the transaction fails

**Read Transactions:**
- Consume 2x the read capacity of standard reads
- All reads consume capacity even if some items don't exist

```csharp fixture=batch-transactions
var response = await DynamoDbTransactions.Write
    .Add(userTable.Put(user))
    .Add(accountTable.Update(accountId).Set(x => new AccountUpdateModel { Balance = x.Balance + 100.00m }))
    .ReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL)
    .ExecuteAsync();

// Check capacity consumption
if (response.ConsumedCapacity != null)
{
    foreach (var capacity in response.ConsumedCapacity)
    {
        Console.WriteLine($"Table: {capacity.TableName}");
        Console.WriteLine($"Capacity: {capacity.CapacityUnits} units");
        Console.WriteLine($"Read: {capacity.ReadCapacityUnits} RCUs");
        Console.WriteLine($"Write: {capacity.WriteCapacityUnits} WCUs");
    }
}
```


## Best Practices

### 1. Use Transactions for ACID Requirements

```csharp fixture=batch-transactions
var fromAccount = "account-1";
var toAccount = "account-2";
var amount = 100.00m;

// ✅ Good - use transactions for atomic operations
await DynamoDbTransactions.Write
    .Add(accountTable.Update(fromAccount)
        .Set(x => new AccountUpdateModel { Balance = x.Balance - amount }))
    .Add(accountTable.Update(toAccount)
        .Set(x => new AccountUpdateModel { Balance = x.Balance + amount }))
    .ExecuteAsync();

// ❌ Avoid - separate operations can leave inconsistent state
await accountTable.Update(fromAccount).Set(x => new AccountUpdateModel { Balance = x.Balance - amount }).UpdateAsync();
await accountTable.Update(toAccount).Set(x => new AccountUpdateModel { Balance = x.Balance + amount }).UpdateAsync();
```

### 2. Use Condition Checks for Validation

```csharp fixture=batch-transactions
var requiredQuantity = 5;

// ✅ Good - verify conditions before modifying data
await DynamoDbTransactions.Write
    .Add(inventoryTable.ConditionCheck(productId)
        .Where(x => x.Quantity >= requiredQuantity))
    .Add(orderTable.Update(customerId, orderId).Set(x => new OrderUpdateModel { Status = "confirmed" }))
    .ExecuteAsync();
```

### 3. Use Lambda Expressions for Type Safety

```csharp fixture=batch-transactions
// ✅ Good - compile-time type checking
await DynamoDbTransactions.Write
    .Add(userTable.Update(userId)
        .Set(x => new UserUpdateModel { Name = "John", Age = 30 }))
    .ExecuteAsync();

// ⚠️ Acceptable - string formatting (less type-safe)
await DynamoDbTransactions.Write
    .Add(userTable.Update(userId)
        .Set("SET #name = {0}, age = {1}", "John", 30)
        .WithAttribute("#name", "name"))
    .ExecuteAsync();
```

### 4. Use Source-Generated Methods

```csharp fixture=batch-transactions
// ✅ Good - no generic parameters, cleaner code
await DynamoDbTransactions.Write
    .Add(orderTable.Update("customer123", "order456")
        .Set(x => new OrderUpdateModel { Status = "shipped" }))
    .ExecuteAsync();

// ⚠️ Acceptable - generic parameters required, and only the string-based Set() is available
await DynamoDbTransactions.Write
    .Add(orderTable.Update<Order>().WithKey("pk", "customer123").WithKey("sk", "order456")
        .Set("SET #status = {0}", "shipped")
        .WithAttribute("#status", "status"))
    .ExecuteAsync();
```


### 5. Handle TransactionCanceledException

```csharp fixture=batch-transactions
// ✅ Good - handle transaction failures
try
{
    await DynamoDbTransactions.Write
        .Add(userTable.Put(user))
        .ExecuteAsync();
}
catch (TransactionCanceledException ex)
{
    // Check reasons and handle appropriately
    foreach (var reason in ex.CancellationReasons)
    {
        Console.WriteLine($"{reason.Code}: {reason.Message}");
    }
}

// ❌ Avoid - ignoring transaction failures
await DynamoDbTransactions.Write.Add(userTable.Put(user)).ExecuteAsync();
```

### 6. Use Client Request Tokens for Idempotency

```csharp fixture=batch-transactions
// ✅ Good - prevents duplicate transactions
var requestToken = Guid.NewGuid().ToString();
await DynamoDbTransactions.Write
    .WithClientRequestToken(requestToken)
    .Add(userTable.Put(user))
    .ExecuteAsync();
```

### 7. Keep Transactions Small

```csharp fixture=batch-transactions
// ✅ Good - small, focused transaction
await DynamoDbTransactions.Write
    .Add(userTable.Put(user))
    .Add(auditTable.Put(auditEntry))
    .ExecuteAsync();

// ❌ Avoid - large transaction with many items
// (increases chance of conflicts and capacity issues)
```

### 8. Use Batch Operations for Independent Writes

```csharp fixture=batch-transactions
// ✅ Good - use batch for independent operations
await DynamoDbBatch.Write
    .Add(userTable.Put(user1))
    .Add(userTable.Put(user2))
    .ExecuteAsync();

// ❌ Avoid - using transactions when atomicity isn't needed
await DynamoDbTransactions.Write
    .Add(userTable.Put(user1))
    .Add(userTable.Put(user2))
    .ExecuteAsync();
```


## Transactions vs Batch Operations

| Feature | Transactions | Batch Operations |
|---------|-------------|------------------|
| **Atomicity** | All succeed or all fail | Partial success possible |
| **Capacity Cost** | 2x standard operations | 1x standard operations |
| **Conditional Expressions** | Supported | Not supported |
| **Max Items** | 100 items or 4MB | 25 writes / 100 reads |
| **Use Case** | ACID requirements | Independent bulk operations |

**Choose Transactions When:**
- Operations must succeed or fail together
- You need conditional expressions across items
- Data consistency is critical

**Choose Batch Operations When:**
- Operations are independent
- Partial success is acceptable
- Cost optimization is important

See [Batch Operations](BatchOperations.md) for batch operation details.


## Complete Transaction Example

```csharp fixture=batch-transactions
public class TransactionService
{
    private readonly UsersTable _userTable;
    private readonly AccountsTable _accountTable;
    private readonly TransactionsTable _transactionTable;
    
    public TransactionService(
        UsersTable userTable,
        AccountsTable accountTable,
        TransactionsTable transactionTable)
    {
        _userTable = userTable;
        _accountTable = accountTable;
        _transactionTable = transactionTable;
    }
    
    public async Task<bool> TransferFunds(
        string fromAccountId,
        string toAccountId,
        decimal amount,
        int maxRetries = 3)
    {
        var transactionId = Guid.NewGuid().ToString();
        var requestToken = Guid.NewGuid().ToString();
        
        for (int attempt = 0; attempt < maxRetries; attempt++)
        {
            try
            {
                await DynamoDbTransactions.Write
                    .WithClientRequestToken(requestToken)
                    
                    // Debit from source account
                    .Add(_accountTable.Update(fromAccountId)
                        .Set(x => new AccountUpdateModel
                        {
                            Balance = x.Balance - amount,
                            UpdatedAt = DateTime.UtcNow,
                            Version = x.Version + 1
                        })
                        .Where(x => x.Balance >= amount && x.Status == "active"))
                    
                    // Credit to destination account
                    .Add(_accountTable.Update(toAccountId)
                        .Set(x => new AccountUpdateModel
                        {
                            Balance = x.Balance + amount,
                            UpdatedAt = DateTime.UtcNow,
                            Version = x.Version + 1
                        })
                        .Where(x => x.Status == "active"))
                    
                    // Create transaction record
                    .Add(_transactionTable.Put(new TransactionRecord
                    {
                        TransactionId = transactionId,
                        FromAccount = fromAccountId,
                        ToAccount = toAccountId,
                        Amount = amount,
                        Status = "completed",
                        Timestamp = DateTime.UtcNow
                    }))
                    
                    .ReturnConsumedCapacity(ReturnConsumedCapacity.TOTAL)
                    .ExecuteAsync();
                
                Console.WriteLine($"Transfer successful: {amount:C} from {fromAccountId} to {toAccountId}");
                return true;
            }
            catch (TransactionCanceledException ex)
            {
                var hasConflict = ex.CancellationReasons
                    .Any(r => r.Code == "TransactionConflict");
                
                if (hasConflict && attempt < maxRetries - 1)
                {
                    var delayMs = 100 * (int)Math.Pow(2, attempt);
                    Console.WriteLine($"Transaction conflict, retry {attempt + 1} after {delayMs}ms");
                    await Task.Delay(delayMs);
                    continue;
                }
                
                // Log failure reasons
                foreach (var reason in ex.CancellationReasons)
                {
                    Console.WriteLine($"Failure: {reason.Code} - {reason.Message}");
                }
                
                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Transaction error: {ex.Message}");
                return false;
            }
        }
        
        Console.WriteLine("Transaction failed after maximum retries");
        return false;
    }
}
```

## Next Steps

- **[Batch Operations](BatchOperations.md)** - Compare with batch operations
- **[Expression Formatting](ExpressionFormatting.md)** - String formatting syntax
- **[LINQ Expressions](LinqExpressions.md)** - Type-safe lambda expressions
- **[Error Handling](../reference/ErrorHandling.md)** - Handle transaction errors

---

[Previous: Batch Operations](BatchOperations.md)

**See Also:**
- [Basic Operations](BasicOperations.md)
- [Querying Data](QueryingData.md)
- [Troubleshooting](../reference/Troubleshooting.md)
