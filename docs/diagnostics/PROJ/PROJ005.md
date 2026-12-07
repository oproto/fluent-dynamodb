# PROJ005: UseProjection references invalid type

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `PROJ005` |
| Severity | Error |

## Message

`UseProjection attribute on GSI '{0}' references non-existent or invalid projection type '{1}'`

## Description

`[UseProjection(typeof(T))]` on the partition key property of a Global Secondary Index makes `T` the result type of the non-generic `Query()` methods of the typed index class. Those methods require a class that implements `IReadOnlyEntity`.

The generator reports this diagnostic, on the attribute, when `T`:

- does not exist (a misspelled or missing type; the compiler also reports `CS0246` for it),
- is not a class (a struct, an interface or an enum), or
- is a class that is not a projection model: it has none of `[DynamoDbProjection]`, `[DynamoDbTable]` and `[DynamoDbEntity]` and does not implement `IReadOnlyEntity`.

The generator does not generate code for the entity until the type is fixed.

## Example

The following code triggers this diagnostic:

```csharp skip
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // PROJ005: 'InvalidProjection' does not exist
    [GsiPartitionKey("status-index")]
    [UseProjection(typeof(InvalidProjection))]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}
```

## Fix

Reference a projection model, a class marked `[DynamoDbProjection]`:

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [GsiPartitionKey("status-index")]
    [UseProjection(typeof(OrderSummary))]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}

[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public string Pk { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
}
```

## See Also

- [Projection Models](../../core-features/ProjectionModels.md)
- [FDDB072](../FDDB/FDDB072.md): KeysOnly with UseProjection
