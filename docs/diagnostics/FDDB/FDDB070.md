# FDDB070: Include projection without properties

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `FDDB070` |
| Severity | Warning |

## Message

`Index '{0}' on entity '{1}' has ProjectionType = Include but ProjectedProperties lists no non-key property. DynamoDB rejects an INCLUDE projection without non-key attributes when the table is created.`

## Description

This warning is emitted for an index whose `[GsiPartitionKey]`, `[GsiSortKey]` or `[LsiSortKey]` sets `ProjectionType = ProjectionType.Include` and does not list any non-key property in `ProjectedProperties`.

An `Include` index projects its keys and the non-key attributes that you name. `ProjectedProperties` takes the C# names of entity properties (use `nameof`). The generator maps them to DynamoDB attribute names and `CreateTableAsync` passes them as the `NonKeyAttributes` of the index projection. Without any, DynamoDB refuses to create the table.

Key properties (the keys of the table and of the index) are projected automatically. A list that holds only key properties, or a list that is empty, reports this warning too. When `[GsiPartitionKey]` and `[GsiSortKey]` of the same index both set the list, the `[GsiPartitionKey]` list is used (see [DYNDB143](../DYNDB/DYNDB143.md)).

`ProjectionType` describes the index as it exists in DynamoDB. It does not change what a query requests, because the result type decides that. See [Projection Models](../../core-features/ProjectionModels.md).

## Example

The following code triggers this diagnostic:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // FDDB070: no non-key property is listed
    [GsiPartitionKey("status-index",
        ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.Include)]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}
```

## Fix

The corrected version lists the properties that the index projects:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [GsiPartitionKey("status-index",
        ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.Include,
        ProjectedProperties = new[] { nameof(Total) })]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}
```

If the index projects every attribute, leave `ProjectionType` at its default (`All`). If a caller needs only a few attributes, keep the index at `All` and read them with a projection type.

## See Also

- [Global Secondary Indexes](../../advanced-topics/GlobalSecondaryIndexes.md)
- [DYNDB142](../DYNDB/DYNDB142.md): Unknown property in ProjectedProperties
- [DYNDB143](../DYNDB/DYNDB143.md): Conflicting ProjectedProperties on an index
- [DYNDB144](../DYNDB/DYNDB144.md): ProjectedProperties is ignored
