# FDDB072: KeysOnly with UseProjection

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `FDDB072` |
| Severity | Warning |

## Message

`Index '{0}' on entity '{1}' has both ProjectionType = KeysOnly and [UseProjection] attribute. The non-generic Query() of the index returns the [UseProjection] type. The auto-generated Keys Only projection record is still generated and can be queried with Query<T>().`

## Description

This warning is emitted when an index sets `ProjectionType = ProjectionType.KeysOnly` and the same index has a `[UseProjection]` attribute. Both choose the result type of the index: `KeysOnly` asks for the generated `{IndexName}KeysProjection` record, and `[UseProjection]` names a projection type of your own.

`[UseProjection]` wins for the non-generic `Query()` methods of the typed index class: they return your projection type. The generated `{IndexName}KeysProjection` record is still emitted in the table class, and `Query<{IndexName}KeysProjection>()` still works. Only the default result type changes. `ProjectionType` also describes the index that `CreateTableAsync` creates, so removing `KeysOnly` changes that index to project all attributes.

Keep one of the two. Remove `[UseProjection]` to use the generated record, or remove `ProjectionType = KeysOnly` to use your own projection type.

## Example

The following code triggers this diagnostic:

```csharp
[DynamoDbProjection(typeof(Order))]
public partial class OrderKeys
{
    public string Pk { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
}

[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    // FDDB072: KeysOnly and UseProjection on the same index
    [GsiPartitionKey("status-index",
        ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
    [UseProjection(typeof(OrderKeys))]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}
```

## Fix

The corrected version:

```csharp
[DynamoDbProjection(typeof(Order))]
public partial class OrderKeys
{
    public string Pk { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
}

[DynamoDbTable("orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [GsiPartitionKey("status-index")]
    [UseProjection(typeof(OrderKeys))]
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}
```
