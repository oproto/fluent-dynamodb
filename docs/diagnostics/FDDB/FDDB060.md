# FDDB060: Projection source entity not found

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `FDDB060` |
| Severity | Error |

## Message

`Projection '{0}' references source entity '{1}' which could not be found or is not a valid DynamoDB entity. Ensure the source entity exists and is marked with [DynamoDbTable] attribute.`

## Description

A projection takes its table, keys and attribute names from the source entity named in `[DynamoDbProjection(typeof(...))]`. This error is emitted when that type is not one of the entities the generator found in the same compilation. The second placeholder is the name of the type as the compiler resolves it, with its namespace.

Two cases cause it: the type does not exist (the compiler also reports CS0246), or the type is an ordinary class without `[DynamoDbTable]` or `[DynamoDbEntity]`. The entity must be declared in the same project as the projection. The generator emits no code for the projection.

A source entity that has an error of its own, such as [DYNDB001](../DYNDB/DYNDB001.md) for a missing partition key, is [DYNDB160](../DYNDB/DYNDB160.md) and not this error.

## Example

The following code triggers this diagnostic:

```csharp skip
// Order is an ordinary class: no [DynamoDbTable]
public class Order
{
    public string OrderId { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
}

// FDDB060: Order is not a DynamoDB entity
[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public string Status { get; set; } = string.Empty;
}
```

## Fix

The corrected version:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("orderId")]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}

[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public string OrderId { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
}
```
