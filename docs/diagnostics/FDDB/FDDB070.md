# FDDB070: Include projection without properties

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `FDDB070` |
| Severity | Warning |

## Message

`Index '{0}' on entity '{1}' has ProjectionType = Include but no ProjectedProperties are defined. The index will project only the key attributes.`

## Description

This warning is emitted for an index whose `[GsiPartitionKey]`, `[GsiSortKey]` or `[LsiSortKey]` sets `ProjectionType = ProjectionType.Include`. The message asks for the non-key attributes of the index to be listed in `ProjectedProperties`.

The index attributes have no setting that lists them, so the generator never finds any and reports every `Include` index. Adding properties cannot clear the warning ([#300](https://github.com/oproto/fluent-dynamodb/issues/300)). `ProjectionType` is metadata that describes the index as it exists in DynamoDB. It does not change what a query requests, because the result type decides that. `CreateTableAsync` builds an `INCLUDE` projection from it without any non-key attributes.

To clear the warning, declare the index with `ProjectionType.All` (the default) or `ProjectionType.KeysOnly`, and read a subset of the attributes with a projection type instead. See [Projection Models](../../core-features/ProjectionModels.md).

## Example

The following code triggers this diagnostic:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // FDDB070: there is no way to list the projected attributes
    [GsiPartitionKey("status-index",
        ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.Include)]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}
```

## Fix

The corrected version leaves the projection type at its default and reads the attributes that a caller needs with a projection type:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [GsiPartitionKey("status-index")]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}

[DynamoDbProjection(typeof(Order))]
public partial class OrderTotal
{
    public string Status { get; set; } = string.Empty;
    public decimal Total { get; set; }
}
```
