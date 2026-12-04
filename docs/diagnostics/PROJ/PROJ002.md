# PROJ002: Projection property type mismatch

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `PROJ002` |
| Severity | Error |

## Message

`Property '{0}' type '{1}' on projection '{2}' does not match source entity type '{3}'`

## Description

A projection property must have the same type as the source entity property it is mapped to. The generator compares the displayed type names after it removes a trailing `?` and writes common `System.*` names as their C# aliases (`System.Int32` as `int`). Two spellings of the same framework type are therefore equal, while `long` for an `int` property, `string` for a `decimal` property and `IList<string>` for a `List<string>` property are all reported. The diagnostic is emitted at the projection class.

The comparison ignores a trailing `?`, so nullability may differ between the projection and the source. A projection can declare `int?` for an `int` property, or `string` for a `string?` property, without this diagnostic. A property that was already reported with [PROJ007](PROJ007.md) is not compared.

## Example

The following code triggers this diagnostic:

```csharp skip
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("totalAmount")]
    public decimal TotalAmount { get; set; }
}

[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    // PROJ002: type 'string' does not match source type 'decimal'
    public string TotalAmount { get; set; } = string.Empty;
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

    [DynamoDbAttribute("totalAmount")]
    public decimal TotalAmount { get; set; }
}

[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public decimal TotalAmount { get; set; }
}
```
