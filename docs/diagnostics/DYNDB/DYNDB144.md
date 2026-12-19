# DYNDB144: ProjectedProperties is ignored

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB144` |
| Severity | Warning |

## Message

`Index '{0}' on entity '{1}' sets ProjectedProperties, but its ProjectionType is {2}; the list is ignored`

## Description

`ProjectedProperties` is used only when the index has `ProjectionType = ProjectionType.Include`. An index with `ProjectionType.All` (the default) projects every attribute, and an index with `ProjectionType.KeysOnly` projects only the keys, so a list of non-key properties has no effect on either. The generator drops the list and the index metadata does not carry it.

The generator reports this when the projection type of the index (the `[GsiPartitionKey]` value, else the `[GsiSortKey]` or `[LsiSortKey]` value) is not `Include`.

## Example

The following code triggers this diagnostic:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // DYNDB144: the projection type is All, so the list has no effect
    [GsiPartitionKey("status-index", ProjectedProperties = new[] { nameof(Total) })]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
}
```

## Fix

Set `ProjectionType = ProjectionType.Include` if the index projects only the listed properties, or remove `ProjectedProperties` if it projects all attributes:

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

## See Also

- [Global Secondary Indexes](../../advanced-topics/GlobalSecondaryIndexes.md)
- [FDDB070](../FDDB/FDDB070.md): Include projection without properties
