# PROJ004: Projection must be partial

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `PROJ004` |
| Severity | Error |

## Message

`Projection class '{0}' must be declared as 'partial' to support source generation`

## Description

The generator adds the mapping code to the projection class in a second file: the `IProjectionModel<T>` and `IReadOnlyEntity` implementation with `ProjectedAttributeNames` and `FromDynamoDb`. That needs the `partial` modifier on the class declaration. This diagnostic is emitted for a class marked with `[DynamoDbProjection]` that is not partial.

The generator emits no code for the class, so it does not implement `IReadOnlyEntity` and cannot be used as a query result type. A projection declared as a `record` is reported with [PROJ007](PROJ007.md) instead, because only classes are supported.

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

// PROJ004: class must be declared as 'partial'
[DynamoDbProjection(typeof(Order))]
public class OrderSummary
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
