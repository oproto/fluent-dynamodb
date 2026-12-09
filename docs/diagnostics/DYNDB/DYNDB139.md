# DYNDB139: Entity uses an entity that has errors

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB139` |
| Severity | Error |

## Message

`Entity '{0}' is not generated because it uses '{1}', which has errors`

## Description

The generated mapper of an entity calls the generated mapper of every nested entity (a `[DynamoDbMap]` property, or a `List<T>` of them) and of every related entity (`[RelatedEntity("CHILD#*", EntityType = typeof(Child))]`, and a bare `[RelatedEntity]` on a `List<Child>`). When one of those entities has an error, such as [DYNDB133](DYNDB133.md) to [DYNDB138](DYNDB138.md) or [DYNDB140](DYNDB140.md), no code is generated for it. The entities that use it are not generated either, so the build reports this error and the error of the used entity, and no error in a generated file.

The error repeats along the chain: an entity that uses an entity that is not generated is itself not generated. A projection of an entity that is not generated is [DYNDB160](DYNDB160.md).

## Example

The following code triggers this diagnostic for `Order`, together with [DYNDB136](DYNDB136.md) for `Address`:

```csharp skip
[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("street")]
    public string Street { get; init; } = string.Empty;
}

[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbMap]
    [DynamoDbAttribute("shipping")]
    public Address Shipping { get; set; } = new();
}
```

## Fix

Fix the error that is reported for the used entity. This error then goes away:

```csharp
[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("street")]
    public string Street { get; set; } = string.Empty;
}

[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbMap]
    [DynamoDbAttribute("shipping")]
    public Address Shipping { get; set; } = new();
}
```

## See Also

- [DYNDB135](DYNDB135.md): Nested entity property requires [DynamoDbMap]
- [DYNDB136](DYNDB136.md): Property cannot be assigned by the generated mapper
