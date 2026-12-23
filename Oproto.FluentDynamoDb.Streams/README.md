# Oproto.FluentDynamoDb.Streams

DynamoDB Streams processing support for [Oproto.FluentDynamoDb](https://www.nuget.org/packages/Oproto.FluentDynamoDb), enabling fluent event handling in AWS Lambda functions.

## Installation

```bash
dotnet add package Oproto.FluentDynamoDb.Streams
```

The package targets .NET 8 and .NET 10. It depends on `Oproto.FluentDynamoDb` of the same version and on `Amazon.Lambda.DynamoDBEvents`. An entity that a stream handler reads needs `[GenerateStreamConversion]` (see [Stream Conversion](https://github.com/oproto/fluent-dynamodb/blob/main/docs/advanced-topics/StreamConversion.md)).

## Overview

This package provides a fluent API for processing DynamoDB stream events in AWS Lambda functions. It uses the stream mapper that the Oproto.FluentDynamoDb source generator writes for an entity with `[GenerateStreamConversion]`, so entities are read without reflection.

## Usage

```csharp
using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Streams.Extensions;

[DynamoDbTable("orders")]
[GenerateStreamConversion]
public partial class Order
{
    [PartitionKey(Prefix = "ORDER")]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}

public class StreamHandler
{
    public async Task HandleAsync(DynamoDBEvent dynamoEvent)
    {
        foreach (var record in dynamoEvent.Records)
        {
            await record.Process<Order>()
                .OnInsert((_, order) =>
                {
                    Console.WriteLine($"New order: {order.OrderId}");
                    return Task.CompletedTask;
                })
                .OnUpdate((oldOrder, newOrder) =>
                {
                    Console.WriteLine($"Order updated: {newOrder.OrderId}");
                    return Task.CompletedTask;
                })
                .OnDelete((oldOrder, _) =>
                {
                    Console.WriteLine($"Order deleted: {oldOrder.OrderId}");
                    return Task.CompletedTask;
                })
                .ProcessAsync();
        }
    }
}
```

`OnInsert`, `OnUpdate` and `OnDelete` handle the stream record events `INSERT`, `MODIFY` and `REMOVE`. A processor that has no handler for the event of a record runs nothing for that record.

## Features

- **Type-Safe Deserialization**: Automatic entity mapping using source-generated code
- **Filtering**: `Where(x => ...)` on the entity and `WhereKey(...)` on the keys of the record, before the handlers run
- **Discriminator Routing**: Route events to handlers based on entity type in single-table designs
- **Trim and AOT analyzers**: The package builds with the trim and AOT analyzers enabled and reports no trim or AOT warnings
- **Fluent API**: Chain handlers for clean, readable code

## Single-Table Design Support

```csharp
using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb.Streams.Extensions;

public class MultiEntityStreamHandler
{
    public async Task HandleAsync(DynamoDBEvent dynamoEvent)
    {
        foreach (var record in dynamoEvent.Records)
        {
            // Route each record to the handlers of its entity type, by the value of the discriminator attribute
            await record.Process()
                .WithDiscriminator("entity_type")
                .For<Order>("ORDER")
                    .OnInsert((_, order) => Task.CompletedTask)
                .For<Customer>("CUSTOMER")
                    .OnUpdate((oldCustomer, newCustomer) => Task.CompletedTask)
                .ProcessAsync();
        }
    }
}
```

The generated `table.OnStream(record)` of a multi-entity table registers each entity with its discriminator pattern, so `For<T>()` needs no value there.

## Encrypted Properties

An entity with `[Encrypted]` properties and `[GenerateStreamConversion]` is read through its asynchronous mapper methods. Give the pipeline the encryptor of the table with `WithFieldEncryptor`:

```csharp
await record.Process<Customer>()
    .WithFieldEncryptor(fieldEncryptor)
    .OnInsert(async (_, customer) => await Handle(customer))
    .ProcessAsync();

await record.Process()
    .WithDiscriminator("entity_type")
    .WithFieldEncryptor(fieldEncryptor)   // default for every For<T>(); a registration can call its own
    .For<Customer>("CUSTOMER").OnInsert(async (_, customer) => await Handle(customer))
    .ProcessAsync();
```

Without an encryptor, processing such an entity throws a `StreamDeserializationException` whose message says to call `WithFieldEncryptor(IFieldEncryptor)`.

## Nested Entities and JSON Blobs

An entity with a nested `[DynamoDbMap]` entity, a list of nested entities, a `Dictionary<string, T>`, a `[JsonBlob]` or a `GeoLocation` and `[GenerateStreamConversion]` has mapper methods that take the `FluentDynamoDbOptions` of the table (the JSON serializer of a `[JsonBlob]`). Give the pipeline the options with `WithOptions`:

```csharp
await record.Process<Shop>()
    .WithOptions(options)
    .OnInsert(async (_, shop) => await Handle(shop))
    .ProcessAsync();
await record.Process()
    .WithDiscriminator("entity_type")
    .WithOptions(options)   // default for every For<T>(); a registration can call its own
    .For<Shop>("SHOP").OnInsert(async (_, shop) => await Handle(shop))
    .ProcessAsync();
```

Without options, an image that holds the `[JsonBlob]` attribute fails with a `StreamDeserializationException`; the `InvalidOperationException` in its exception chain asks for a JSON serializer. An entity without such properties is read as before.

## Links

- 📚 **Documentation**: [fluentdynamodb.dev](https://fluentdynamodb.dev/)
- 🐙 **GitHub**: [github.com/oproto/fluent-dynamodb](https://github.com/oproto/fluent-dynamodb)
- 📦 **NuGet**: [Oproto.FluentDynamoDb.Streams](https://www.nuget.org/packages/Oproto.FluentDynamoDb.Streams)

## License

MIT License - see [LICENSE](https://github.com/oproto/fluent-dynamodb/blob/main/LICENSE) for details.
