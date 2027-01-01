---
title: "Error Handling"
category: "reference"
order: 3
keywords: ["errors", "exceptions", "retry", "conditional check", "throughput", "validation", "FluentResults"]
related: ["Troubleshooting.md", "FormatSpecifiers.md"]
---

[Documentation](../README.md) > [Reference](README.md) > Error Handling

# Error Handling

---

This guide covers common DynamoDB exceptions, how to handle them, and strategies for building resilient applications with Oproto.FluentDynamoDb.

## Overview

DynamoDB operations can fail for various reasons: conditional checks, throughput limits, validation errors, or resource issues. Understanding these exceptions and handling them appropriately is essential for building robust applications.

## Common DynamoDB Exceptions

### ConditionalCheckFailedException

**When It Occurs:**
- A condition expression evaluates to false
- An item already exists when using `attribute_not_exists()`
- An item doesn't exist when checking for its presence
- Optimistic locking fails due to concurrent modifications

**Exception Type:** `Amazon.DynamoDBv2.Model.ConditionalCheckFailedException`, as the `InnerException` of an `Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException`. `PutAsync()`, `UpdateAsync()` and `DeleteAsync()` wrap every failure of the DynamoDB call (cancellation aside), so the catch clause filters on the inner exception: `catch (DynamoDbMappingException ex) when (ex.InnerException is ConditionalCheckFailedException)`. `DynamoDbTransactions.Write` throws its `TransactionCanceledException` unwrapped. See [A Failed Condition](../core-features/BasicOperations.md#a-failed-condition). The `...AsyncResult` methods return an `OptimisticLockingError`. Issue [#472](https://github.com/oproto/fluent-dynamodb/issues/472) tracks a design in which a failed condition is not a mapping exception.

**Example Scenarios:**

```csharp fixture=quick-reference
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests.Extensions;

var currentVersion = 1;

// Scenario 1: Preventing duplicate items
try
{
    await usersTable.Put(user)
        .Where(x => x.UserId.AttributeNotExists())
        .PutAsync();

    Console.WriteLine("User created successfully");
}
catch (DynamoDbMappingException ex) when (ex.InnerException is ConditionalCheckFailedException)
{
    Console.WriteLine("User already exists");
    // Handle duplicate - maybe return existing user or throw custom exception
}

// Scenario 2: Optimistic locking
try
{
    await usersTable.Update("user123")
        .Set(x => new UserUpdateModel { Name = "New Name", Version = x.Version + 1 })
        .Where(x => x.Version == currentVersion)
        .UpdateAsync();
}
catch (DynamoDbMappingException ex) when (ex.InnerException is ConditionalCheckFailedException)
{
    throw new InvalidOperationException(
        "User was modified by another process. Please refresh and try again.");
}

// Scenario 3: Conditional delete
try
{
    await usersTable.Delete("user123")
        .Where(x => x.Status == "inactive")
        .DeleteAsync();
}
catch (DynamoDbMappingException ex) when (ex.InnerException is ConditionalCheckFailedException)
{
    throw new InvalidOperationException(
        "Cannot delete user - status is not inactive");
}
```

**Handling Strategy:**
- Catch and convert to domain-specific exceptions
- Provide clear error messages to users
- Implement retry logic for optimistic locking scenarios
- Log the failure for monitoring


### ProvisionedThroughputExceededException

**When It Occurs:**
- Request rate exceeds provisioned read or write capacity
- Too many requests in a short time period
- Hot partition receiving disproportionate traffic

**Exception Type:** `Amazon.DynamoDBv2.Model.ProvisionedThroughputExceededException`

**Example Scenarios:**

```csharp fixture=quick-reference
// Basic handling with retry
try
{
    await usersTable.Put(user).PutAsync();
}
catch (ProvisionedThroughputExceededException)
{
    // Implement exponential backoff
    await Task.Delay(TimeSpan.FromMilliseconds(100));
    await usersTable.Put(user).PutAsync(); // Retry
}

// Exponential backoff with multiple retries
async Task<T> ExecuteWithRetry<T>(
    Func<Task<T>> operation,
    int maxRetries = 3,
    int baseDelayMs = 100)
{
    for (int i = 0; i < maxRetries; i++)
    {
        try
        {
            return await operation();
        }
        catch (ProvisionedThroughputExceededException) when (i < maxRetries - 1)
        {
            // Exponential backoff: 100ms, 200ms, 400ms
            var delay = baseDelayMs * Math.Pow(2, i);
            await Task.Delay(TimeSpan.FromMilliseconds(delay));
        }
    }

    // Final attempt without catching
    return await operation();
}

// Usage
var found = await ExecuteWithRetry(async () =>
    await usersTable.Get("user123").GetItemAsync());
```

**Handling Strategy:**
- Implement exponential backoff with jitter
- Use batch operations to reduce request count
- Monitor CloudWatch metrics to identify hot partitions
- Consider switching to on-demand billing mode
- Cache frequently accessed data

### ResourceNotFoundException

**When It Occurs:**
- The specified table doesn't exist
- The specified index doesn't exist
- Table is being created or deleted

**Exception Type:** `Amazon.DynamoDBv2.Model.ResourceNotFoundException`

**Example Scenarios:**

```csharp fixture=quick-reference
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Requests.Extensions;

try
{
    await usersTable.Get("user123").GetItemAsync();
}
catch (ResourceNotFoundException ex)
{
    Console.WriteLine($"Table '{ex.Message}' does not exist");
    // Handle missing table - maybe create it or fail gracefully
}

// Checking if table exists before operations
async Task<bool> TableExistsAsync(IAmazonDynamoDB dynamoDbClient, string tableName)
{
    try
    {
        await dynamoDbClient.DescribeTableAsync(tableName);
        return true;
    }
    catch (ResourceNotFoundException)
    {
        return false;
    }
}
```

**Handling Strategy:**
- Verify table exists during application startup
- Implement table creation logic if needed
- Provide clear error messages
- Consider using infrastructure-as-code to manage tables


### TransactionCanceledException

**When It Occurs:**
- A condition check in a transaction fails
- A conflict occurs between concurrent transactions
- Transaction validation fails

**Exception Type:** `Amazon.DynamoDBv2.Model.TransactionCanceledException`

**Example Scenarios:**

```csharp fixture=quick-reference
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Requests.Extensions;

try
{
    await DynamoDbTransactions.Write
        .Add(usersTable.Put(new User { UserId = "user123", Name = "John" })
            .Where(x => x.UserId.AttributeNotExists()))
        .Add(usersTable.Update("user456")
            .Set(x => new UserUpdateModel { Balance = x.Balance - 100m })
            .Where(x => x.Balance >= 100m))
        .ExecuteAsync();
}
catch (TransactionCanceledException ex)
{
    // Check which condition failed
    foreach (var reason in ex.CancellationReasons)
    {
        if (reason.Code == "ConditionalCheckFailed")
        {
            Console.WriteLine($"Condition failed: {reason.Message}");
        }
    }

    throw new InvalidOperationException(
        "Transaction failed - either user exists or insufficient balance");
}

// Handling specific transaction failures
async Task TransferFundsAsync(string fromAccount, string toAccount, decimal amount)
{
    try
    {
        await DynamoDbTransactions.Write
            .Add(usersTable.Update(fromAccount)
                .Set(x => new UserUpdateModel { Balance = x.Balance - amount })
                .Where(x => x.Balance >= amount))
            .Add(usersTable.Update(toAccount)
                .Set(x => new UserUpdateModel { Balance = x.Balance + amount }))
            .ExecuteAsync();
    }
    catch (TransactionCanceledException ex)
    {
        var insufficientFunds = ex.CancellationReasons
            .Any(r => r.Code == "ConditionalCheckFailed");

        if (insufficientFunds)
        {
            throw new InvalidOperationException("Insufficient funds for transfer");
        }

        throw;
    }
}
```

**Handling Strategy:**
- Examine `CancellationReasons` to identify which condition failed
- Provide specific error messages based on the failure reason
- Implement retry logic for transient conflicts
- Log transaction failures for debugging

### ValidationException

**When It Occurs:**
- Invalid expression syntax
- Invalid attribute names or values
- Malformed request parameters
- Exceeding DynamoDB limits (item size, expression length, etc.)

**Exception Type:** `Amazon.DynamoDBv2.Model.ValidationException`

**Example Scenarios:**

```csharp fixture=quick-reference
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;

try
{
    // Invalid expression syntax
    await usersTable.Query(x => x.UserId == "user123")
        .WithFilter("score == {0}", 10) // Wrong: == instead of =
        .ToListAsync();
}
catch (AmazonDynamoDBException ex) when (ex.ErrorCode == "ValidationException")
{
    Console.WriteLine($"Invalid expression: {ex.Message}");
    // Log and fix the expression
}

// Handling item size limits
var documentsTable = new DocumentsTable(client, "documents");

try
{
    var largeItem = new Document { DocumentId = "doc-1", Content = new string('x', 500_000) }; // > 400KB
    await documentsTable.Put(largeItem).PutAsync();
}
catch (AmazonDynamoDBException ex) when (ex.ErrorCode == "ValidationException" && ex.Message.Contains("Item size"))
{
    throw new InvalidOperationException(
        "Document exceeds DynamoDB's 400KB item size limit. Consider storing large content in S3.");
}

[DynamoDbTable("documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string DocumentId { get; set; } = string.Empty;

    [DynamoDbAttribute("content")]
    public string Content { get; set; } = string.Empty;
}
```

**Handling Strategy:**
- Validate expressions before sending to DynamoDB
- Check item sizes before put operations
- Validate attribute names against reserved words
- Use the library's expression formatting to avoid syntax errors


### ItemCollectionSizeLimitExceededException

**When It Occurs:**
- A collection of items with the same partition key exceeds 10GB
- Occurs during write operations that would exceed the limit

**Exception Type:** `Amazon.DynamoDBv2.Model.ItemCollectionSizeLimitExceededException`

**Example Scenarios:**

```csharp fixture=quick-reference
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Requests.Extensions;

var orderItem = new OrderLine { CustomerId = customerId, LineId = "line-1" };

try
{
    await ordersTable.OrderLines.Put(orderItem).PutAsync();
}
catch (ItemCollectionSizeLimitExceededException)
{
    throw new InvalidOperationException(
        "Cannot add more items - partition key collection exceeds 10GB limit. " +
        "Consider using a different partition key strategy.");
}
```

**Handling Strategy:**
- Design partition keys to distribute data evenly
- Monitor item collection sizes
- Implement data archival strategies
- Consider splitting large collections across multiple partition keys

## Retry Strategies

### Exponential Backoff

Implement exponential backoff for transient errors:

```csharp fixture=quick-reference
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Usage
var retryPolicy = new RetryPolicy(maxRetries: 5, baseDelayMs: 100);
var found = await retryPolicy.ExecuteAsync(async () =>
    await usersTable.Get("user123").GetItemAsync());

public class RetryPolicy
{
    private readonly int _maxRetries;
    private readonly int _baseDelayMs;
    private readonly Random _random = new();

    public RetryPolicy(int maxRetries = 3, int baseDelayMs = 100)
    {
        _maxRetries = maxRetries;
        _baseDelayMs = baseDelayMs;
    }

    public async Task<T> ExecuteAsync<T>(Func<Task<T>> operation)
    {
        Exception? lastException = null;

        for (int attempt = 0; attempt < _maxRetries; attempt++)
        {
            try
            {
                return await operation();
            }
            catch (ProvisionedThroughputExceededException ex)
            {
                lastException = ex;
                if (attempt < _maxRetries - 1)
                {
                    await DelayWithJitter(attempt);
                }
            }
            catch (TransactionCanceledException ex) 
                when (ex.Message.Contains("Transaction conflict"))
            {
                lastException = ex;
                if (attempt < _maxRetries - 1)
                {
                    await DelayWithJitter(attempt);
                }
            }
        }

        throw lastException!;
    }

    private async Task DelayWithJitter(int attempt)
    {
        // Exponential backoff with jitter
        var exponentialDelay = _baseDelayMs * Math.Pow(2, attempt);
        var jitter = _random.Next(0, (int)(exponentialDelay * 0.1));
        await Task.Delay(TimeSpan.FromMilliseconds(exponentialDelay + jitter));
    }
}
```

### Circuit Breaker Pattern

Implement a circuit breaker to prevent cascading failures:

```csharp
public class CircuitBreaker
{
    private int _failureCount;
    private DateTime _lastFailureTime;
    private readonly int _failureThreshold;
    private readonly TimeSpan _timeout;
    private CircuitState _state = CircuitState.Closed;

    public CircuitBreaker(int failureThreshold = 5, TimeSpan? timeout = null)
    {
        _failureThreshold = failureThreshold;
        _timeout = timeout ?? TimeSpan.FromMinutes(1);
    }

    public async Task<T> ExecuteAsync<T>(Func<Task<T>> operation)
    {
        if (_state == CircuitState.Open)
        {
            if (DateTime.UtcNow - _lastFailureTime > _timeout)
            {
                _state = CircuitState.HalfOpen;
            }
            else
            {
                throw new InvalidOperationException("Circuit breaker is open");
            }
        }

        try
        {
            var result = await operation();
            
            if (_state == CircuitState.HalfOpen)
            {
                _state = CircuitState.Closed;
                _failureCount = 0;
            }
            
            return result;
        }
        catch (Exception)
        {
            _failureCount++;
            _lastFailureTime = DateTime.UtcNow;

            if (_failureCount >= _failureThreshold)
            {
                _state = CircuitState.Open;
            }

            throw;
        }
    }

    private enum CircuitState
    {
        Closed,
        Open,
        HalfOpen
    }
}
```


## Validation Errors

### DynamoDbMappingException

**When It Occurs:**
- Entity mapping fails during serialization or deserialization
- Type conversion errors
- Missing required attributes

**Exception Type:** `Oproto.FluentDynamoDb.Mapping.DynamoDbMappingException`

**Example Scenarios:**

```csharp fixture=quick-reference
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests.Extensions;

try
{
    var user = await usersTable.Get("user123").GetItemAsync();
}
catch (DynamoDbMappingException ex)
{
    Console.WriteLine($"Mapping failed: {ex.Message}");
    // Log the error and handle gracefully
}

// Custom error handling for mapping
async Task<User?> GetUserSafeAsync(string id)
{
    try
    {
        return await usersTable.Get(id).GetItemAsync();
    }
    catch (DynamoDbMappingException ex)
    {
        // Log the mapping error
        Console.WriteLine($"Failed to map user {id}: {ex.Message}");

        // Return null or throw domain exception
        return null;
    }
}
```

**Handling Strategy:**
- Validate entity definitions match DynamoDB schema
- Use nullable types for optional properties
- Implement custom error handlers for mapping failures
- Log mapping errors for debugging

## FluentResults Integration (Optional)

For applications using the FluentResults pattern, the library provides optional integration:

```csharp fixture=quick-reference
using FluentResults;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.FluentResults;
using Oproto.FluentDynamoDb.Requests.Extensions;

// The *AsyncResult methods return a Result instead of throwing
var result = await usersTable.Put(user)
    .Where(x => x.UserId.AttributeNotExists())
    .PutAsyncResult();

if (result.IsSuccess)
{
    Console.WriteLine($"User created: {user.UserId}");
}
else
{
    Console.WriteLine($"Error: {result.Errors.First().Message}");
}

// Chaining operations with FluentResults: stop at the first failed Result
async Task<Result> ProcessOrderAsync(OrderLine line)
{
    var saved = await ordersTable.OrderLines.Put(line).PutAsyncResult();
    if (saved.IsFailed)
    {
        return saved;
    }

    return await ordersTable.Orders
        .Update(Order.Keys.Pk(line.CustomerId), Order.Keys.Sk("order-1"))
        .Set(x => new OrderUpdateModel { Status = "confirmed" })
        .UpdateAsyncResult();
}
```

**Installation:**
```bash
dotnet add package Oproto.FluentDynamoDb.FluentResults
```

**See Also:**
- [FluentResults Documentation](https://github.com/altmann/FluentResults)
- [FluentResults Integration README](../../Oproto.FluentDynamoDb.FluentResults/README.md)


## Best Practices

### 1. Catch Specific Exceptions

Always catch specific exceptions rather than generic `Exception`:

```csharp fixture=quick-reference
using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests.Extensions;

// ✅ Good - specific exception handling
try
{
    await usersTable.Put(user).PutAsync();
}
catch (DynamoDbMappingException ex) when (ex.InnerException is ConditionalCheckFailedException)
{
    // Handle duplicate
}
catch (ProvisionedThroughputExceededException)
{
    // Handle throttling
}
catch (AmazonDynamoDBException ex) when (ex.ErrorCode == "ValidationException")
{
    // Handle validation errors
    Console.WriteLine($"Validation error: {ex.Message}");
}

// ❌ Bad - catching all exceptions
try
{
    await usersTable.Put(user).PutAsync();
}
catch (Exception ex)
{
    // Too broad - can't handle different scenarios appropriately
}
```

### 2. Provide Meaningful Error Messages

Convert DynamoDB exceptions to domain-specific errors:

```csharp fixture=quick-reference
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Expressions;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests.Extensions;

async Task CreateUserAsync(User newUser)
{
    try
    {
        await usersTable.Put(newUser)
            .Where(x => x.UserId.AttributeNotExists())
            .PutAsync();
    }
    catch (DynamoDbMappingException ex) when (ex.InnerException is ConditionalCheckFailedException)
    {
        throw new UserAlreadyExistsException(newUser.UserId);
    }
}

public class UserAlreadyExistsException : Exception
{
    public UserAlreadyExistsException(string userId)
        : base($"User with ID '{userId}' already exists")
    {
    }
}
```

### 3. Log Errors Appropriately

Log errors with context for debugging:

```csharp fixture=quick-reference
using Amazon.DynamoDBv2.Model;
using Microsoft.Extensions.Logging;
using Oproto.FluentDynamoDb.Requests.Extensions;

public class UserRepository
{
    private readonly ILogger<UserRepository> _logger;
    private readonly UsersTable _table;

    public UserRepository(ILogger<UserRepository> logger, UsersTable table)
    {
        _logger = logger;
        _table = table;
    }

    public async Task<User?> GetUserAsync(string userId)
    {
        try
        {
            return await _table.Get(userId).GetItemAsync();
        }
        catch (ResourceNotFoundException ex)
        {
            _logger.LogError(ex, "Table not found when getting user {UserId}", userId);
            throw;
        }
        catch (ProvisionedThroughputExceededException ex)
        {
            _logger.LogWarning(ex, "Throughput exceeded when getting user {UserId}", userId);
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error getting user {UserId}", userId);
            throw;
        }
    }
}
```

### 4. Implement Idempotency

Make operations idempotent where possible:

```csharp fixture=quick-reference
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Requests.Extensions;

// Idempotent put with timestamp
async Task SaveUserAsync(User toSave)
{
    toSave.UpdatedAt = DateTime.UtcNow;

    await usersTable.Put(toSave).PutAsync();

    // Safe to retry - will just update the timestamp
}

// Idempotent update with condition
async Task IncrementCounterAsync(string id)
{
    var requestId = Guid.NewGuid().ToString();

    try
    {
        await usersTable.Update(id)
            .Set("SET #counter = #counter + {0}, lastRequestId = {1}", 1, requestId)
            .WithAttribute("#counter", "count")
            .Where("attribute_not_exists(lastRequestId) OR lastRequestId <> {0}", requestId)
            .UpdateAsync();
    }
    catch (DynamoDbMappingException ex) when (ex.InnerException is ConditionalCheckFailedException)
    {
        // Already processed this request
    }
}
```

### 5. Monitor and Alert

Set up monitoring for error rates:

```csharp fixture=quick-reference
using System.Diagnostics;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Requests.Extensions;

public interface IMetrics
{
    void RecordSuccess(string operation, long elapsedMilliseconds);
    void RecordError(string operation, string reason);
}

public class MetricsTrackingRepository
{
    private readonly IMetrics _metrics;
    private readonly UsersTable _table;

    public MetricsTrackingRepository(IMetrics metrics, UsersTable table)
    {
        _metrics = metrics;
        _table = table;
    }

    public async Task<User?> GetUserAsync(string userId)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var found = await _table.Get(userId).GetItemAsync();
            _metrics.RecordSuccess("GetUser", stopwatch.ElapsedMilliseconds);
            return found;
        }
        catch (ProvisionedThroughputExceededException)
        {
            _metrics.RecordError("GetUser", "Throttled");
            throw;
        }
        catch (Exception)
        {
            _metrics.RecordError("GetUser", "Error");
            throw;
        }
    }
}
```

## See Also

- [Basic Operations](../core-features/BasicOperations.md)
- [Transactions](../core-features/Transactions.md)
- [Troubleshooting Guide](Troubleshooting.md)
- [AWS DynamoDB Error Handling](https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/Programming.Errors.html)

