# Oproto.FluentDynamoDb

A fluent API for Amazon DynamoDB on .NET with source generation, lambda and format-string expressions, and support for Native AOT publishing.

## Installation

```bash
dotnet add package Oproto.FluentDynamoDb
```

The package includes the attributes, the analyzer and the source generator. No other package is needed for entities, queries and updates. The packages target .NET 8 and .NET 10. Optional packages add Streams processing, FluentResults, Geospatial, KMS encryption, S3 blob storage, `Microsoft.Extensions.Logging` and JSON serializers (see the [repository README](https://github.com/oproto/fluent-dynamodb#installation) for the list).

## Overview

Oproto.FluentDynamoDb provides a type-safe, intuitive interface for DynamoDB operations. The library eliminates boilerplate through source generation while providing an expression-based syntax for all DynamoDB operations.

Key benefits:
- **Source Generation**: Field constants, key builders, update models and mapping code are generated at compile time
- **Expression Formatting**: String.Format-style syntax eliminates manual parameter naming
- **Lambda Expressions**: Type-safe queries, filters, conditions and updates written as C# lambdas
- **Native AOT**: The generated mappers use no reflection, and the AOT test application of the repository publishes as Native AOT and passes. Known exceptions are the `[BlobStorage]` helper, `DynamoDbMappingException.ToString()` and the Newtonsoft.Json package (they use reflection), and a lambda update shows the trim warning IL2026 at the call site
- **Transaction Support**: Fluent interface for DynamoDB transactions

## Usage

### Define an Entity

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("username")]
    public string Username { get; set; } = string.Empty;

    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = "active";
}
```

The source generator adds `User.Fields`, `User.Keys` (`User.Keys.Pk("user123")` returns `"USER#user123"`), the mapper, the update model `UserUpdateModel` and the table class `UsersTable`.

### Basic Operations

```csharp
using Amazon.DynamoDBv2;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Requests.Extensions;

var client = new AmazonDynamoDBClient();
var table = new UsersTable(client, "users");

// Create (the key prefix is applied automatically: stored as "USER#user123")
var user = new User { UserId = "user123", Username = "john_doe", Email = "john@example.com" };
await table.Users.PutAsync(user);

// Read
var retrievedUser = await table.Users.GetAsync("user123");

// Query with lambda expressions. A query condition is sent as written, so build the key with Keys.Pk()
var activeUsers = await table.Users.Query(x => x.UserId == User.Keys.Pk("user123"))
    .WithFilter(x => x.Status == "active")
    .ToListAsync();

// Update
await table.Users.Update("user123")
    .Set(x => new UserUpdateModel { Status = "inactive" })
    .UpdateAsync();

// Delete
await table.Users.DeleteAsync("user123");
```

## Features

- 🔧 **Source Generation** - Mappers, key builders and update models generated at compile time
- 📝 **Expression Formatting** - Concise queries with format string syntax
- 🎯 **Lambda Expressions** - Type-safe lambda expression support
- 🔗 **Composite Entities** - Multi-item entities and related data patterns
- ⚡ **Batch Operations** - Efficient batch get/write operations
- 🌊 **Stream Processing** - Fluent pattern matching for DynamoDB Streams
- 🔒 **Field-Level Security** - Logging redaction and optional KMS encryption

## Links

- 📚 **Documentation**: [fluentdynamodb.dev](https://fluentdynamodb.dev/) and the [guides in the repository](https://github.com/oproto/fluent-dynamodb/tree/main/docs)
- 🐙 **GitHub**: [github.com/oproto/fluent-dynamodb](https://github.com/oproto/fluent-dynamodb)
- 📦 **NuGet**: [Oproto.FluentDynamoDb](https://www.nuget.org/packages/Oproto.FluentDynamoDb)

## License

MIT License - see [LICENSE](https://github.com/oproto/fluent-dynamodb/blob/main/LICENSE) for details.
