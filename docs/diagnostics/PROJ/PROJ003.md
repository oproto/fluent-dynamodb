# PROJ003: Invalid projection source entity

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `PROJ003` |
| Severity | Error |

## Message

`Source entity type '{0}' for projection '{1}' does not exist or is not a DynamoDB entity`

## Description

The first argument of `[DynamoDbProjection]` names the source entity and must be a `typeof(...)` expression. This diagnostic is emitted when the generator cannot read a type from that argument, for example `[DynamoDbProjection(null)]`. The first placeholder is then the text `Unknown`, because no type name is available.

A `typeof(...)` that names a type which does not exist, or a class that is not a DynamoDB entity, is reported with [FDDB060](../FDDB/FDDB060.md) instead, and a missing type is also a compiler error (CS0246). While PROJ003 is reported the generator emits no code for the projection.

## Example

The following code triggers this diagnostic:

```csharp skip
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}

// PROJ003: the argument is not a typeof(...) expression
[DynamoDbProjection(null)]
public partial class OrderSummary
{
    public string Status { get; set; } = string.Empty;
}
```

## Fix

The corrected version:

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}

[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public string Status { get; set; } = string.Empty;
}
```
