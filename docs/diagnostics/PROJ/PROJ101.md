# PROJ101: Projection includes all properties

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `PROJ101` |
| Severity | Warning |

## Message

`Projection '{0}' includes all properties from source entity '{1}'. Consider using the full entity type instead for better performance.`

## Description

A projection exists to request fewer attributes than the entity. This warning is emitted when the projection declares at least as many properties as the source entity has, which means it requests every attribute and has the same shape as the entity. The generator compares the number of mapped projection properties with the number of properties of the entity, key properties included.

Using the entity type directly is simpler. A projection does not lower the read capacity that a query consumes, because DynamoDB bills by the size of the items it reads, and the projection only changes which attributes are returned (see [Projection expressions](https://docs.aws.amazon.com/amazondynamodb/latest/developerguide/Expressions.ProjectionExpressions.html)). The saving is in the data sent over the network and in the work to map it.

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

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}

// PROJ101: three properties, and Order has three
[DynamoDbProjection(typeof(Order))]
public partial class OrderProjection
{
    public string Pk { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public decimal Total { get; set; }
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

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}

// Query Order itself, or keep only the properties the caller needs
[DynamoDbProjection(typeof(Order))]
public partial class OrderStatusProjection
{
    public string Status { get; set; } = string.Empty;
}
```
