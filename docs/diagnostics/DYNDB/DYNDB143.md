# DYNDB143: Conflicting ProjectedProperties on an index

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB143` |
| Severity | Warning |

## Message

`Index '{0}' on entity '{1}' lists different ProjectedProperties on [GsiPartitionKey] ({2}) and [GsiSortKey] ({3}); the [GsiPartitionKey] list is used`

## Description

The projected properties belong to the index, not to one of its key attributes. A Global Secondary Index has a `[GsiPartitionKey]` property and can have a `[GsiSortKey]` property, and both attributes accept `ProjectedProperties`.

When both set the list, the `[GsiPartitionKey]` list is used and the `[GsiSortKey]` list is ignored. This is the rule for `Name` and `ProjectionType` as well. When only the `[GsiSortKey]` sets the list, it is used. This warning is reported when both lists are set and name different properties. The order of the names does not matter, and equal lists do not report it.

A Local Secondary Index has only an `[LsiSortKey]`, so it cannot conflict.

## Example

The following code triggers this diagnostic:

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

    // DYNDB143: this list differs from the one on [GsiPartitionKey] and is ignored
    [GsiSortKey("status-index", ProjectedProperties = new[] { nameof(CustomerName) })]
    [DynamoDbAttribute("created")]
    public string Created { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }

    [DynamoDbAttribute("customer_name")]
    public string CustomerName { get; set; } = string.Empty;
}
```

## Fix

Set the list on one of the two attributes. The corrected version keeps it on `[GsiPartitionKey]`:

```csharp
[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [GsiPartitionKey("status-index",
        ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.Include,
        ProjectedProperties = new[] { nameof(Total), nameof(CustomerName) })]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;

    [GsiSortKey("status-index")]
    [DynamoDbAttribute("created")]
    public string Created { get; set; } = string.Empty;

    [DynamoDbAttribute("total")]
    public decimal Total { get; set; }

    [DynamoDbAttribute("customer_name")]
    public string CustomerName { get; set; } = string.Empty;
}
```

## See Also

- [Global Secondary Indexes](../../advanced-topics/GlobalSecondaryIndexes.md)
- [FDDB070](../FDDB/FDDB070.md): Include projection without properties
