# DYNDB142: Unknown property in ProjectedProperties

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB142` |
| Severity | Error |

## Message

`Index '{0}' on entity '{1}' lists '{2}' in ProjectedProperties, but '{1}' has no property with that name that is stored in DynamoDB`

## Description

`ProjectedProperties` on `[GsiPartitionKey]`, `[GsiSortKey]` and `[LsiSortKey]` lists the C# names of the entity properties that an `Include` index projects. Each name must be a property of the entity that has a `[DynamoDbAttribute]`.

The generator reports this diagnostic for a name that is misspelled, that names a property of another type, or that names a property which is not stored in DynamoDB (a `[RelatedEntity]` property, or a property filled by `[Extracted]`). It checks every list, including a `[GsiSortKey]` list that the `[GsiPartitionKey]` list overrides. The generator does not generate code for the entity until the name is fixed.

Use `nameof(Property)` so that a rename of the property updates the list.

## Example

The following code triggers this diagnostic:

```csharp skip
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // DYNDB142: 'Totl' is not a property of Order
    [GsiPartitionKey("status-index",
        ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.Include,
        ProjectedProperties = new[] { "Totl" })]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }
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
