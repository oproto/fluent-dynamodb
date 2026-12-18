# PROJ001: Projection property not found

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `PROJ001` |
| Severity | Error |

## Message

`Property '{0}' on projection '{1}' does not exist on source entity '{2}'`

## Description

A projection property is mapped to the property of the source entity that has the same C# name. The match is case-sensitive and uses the C# property name, not the DynamoDB attribute name. This diagnostic is emitted for a property of the projection class that has no property of that name on the entity named in `[DynamoDbProjection(typeof(...))]`. A typo, a different capitalization, or a property that was renamed on the entity causes it.

Every instance property of the projection class is checked, including properties declared in another partial declaration and properties inherited from a base class. Static properties and indexers are skipped. A calculated property such as `public string Label => "x";` is reported too, because it has no source property.

The projection does not need its own `[DynamoDbAttribute]`. The attribute name comes from the source property, so renaming the projection property to match the entity property is the fix. While the error is present the generator emits no code for the projection.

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

[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    // PROJ001: Order has no property named 'OrderStatus'
    public string OrderStatus { get; set; } = string.Empty;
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
