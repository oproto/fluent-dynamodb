# DYNDB141: [RelatedEntity] type is not an entity

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB141` |
| Severity | Error |

## Message

`Property '{0}' is a [RelatedEntity] of type '{1}', which is not an entity; mark the type with [DynamoDbTable]`

## Description

The generated mapper fills a `[RelatedEntity]` property by calling `FromDynamoDb` on the related type. The related type is the explicit `EntityType`, else the type of the property (the element type for a collection, the type without `?` for a single value). Only a type marked `[DynamoDbTable]` or `[DynamoDbEntity]` has a generated `FromDynamoDb`, so for any other type, such as a plain class or `string`, the generated code did not compile (`CS0117`). The generator now reports this diagnostic on the property and does not generate code for the entity.

The check applies to a `[RelatedEntity]` with a sort key pattern (`[RelatedEntity("CHILD")]`, `[RelatedEntity("LINE#*")]`), with or without `EntityType`. A bare `[RelatedEntity]` whose type is not an entity of the table is [FDDB130](../FDDB/FDDB130.md).

## Example

The following code triggers this diagnostic:

```csharp skip
public class Summary
{
    public string Text { get; set; } = string.Empty;
}

[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [RelatedEntity("SUMMARY")]
    public Summary? Summary { get; set; }
}
```

## Fix

Mark the related type with `[DynamoDbTable]` for the table of the parent entity, and give it the same partition key:

```csharp
[DynamoDbTable("Orders")]
public partial class Summary
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [SortKey(Prefix = "SUMMARY")]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;

    [DynamoDbAttribute("text")]
    public string Text { get; set; } = string.Empty;
}
```

If the property is not a related item, remove `[RelatedEntity]` and store the value in an attribute (`[DynamoDbMap]` for a nested object, `[JsonBlob]` for JSON).

## See Also

- [Composite Entities](../../advanced-topics/CompositeEntities.md)
- [FDDB130](../FDDB/FDDB130.md): Bare RelatedEntity unresolved entity type
- [DYNDB139](DYNDB139.md): Entity uses an entity that has errors
