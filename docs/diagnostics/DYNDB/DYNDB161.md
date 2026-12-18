# DYNDB161: Index projection has errors
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `DYNDB161` |
| Severity | Error |
## Message
`Index '{0}' of entity '{1}' is generated without its projection because '{2}' has errors`
## Description
The query methods of an index that has `[UseProjection(typeof(T))]` return `T`, and `T` gets its generated code from the generator. When `T` has an error, such as [PROJ001](../PROJ/PROJ001.md), [PROJ002](../PROJ/PROJ002.md) or [DYNDB160](DYNDB160.md), no code is generated for it, and the table class could not use it. The generator then generates the index with its default result type and reports this error on the `[UseProjection]` attribute, so that the table class has no errors of its own.
Fix the error that is reported for the projection. The `[UseProjection]` is applied again once the projection has no error.
## Example
The following code triggers this diagnostic for `StateIndex`, together with [PROJ001](../PROJ/PROJ001.md) for `OrderSummary`:
```csharp skip
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [GsiPartitionKey("state-index")]
    [UseProjection(typeof(OrderSummary))]
    [DynamoDbAttribute("state")]
    public string State { get; set; } = string.Empty;
}
[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public string Missing { get; set; } = string.Empty;
}
```
`Order` has no property named `Missing`.
## Fix
Give the projection only properties that the source entity has:
```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [GsiPartitionKey("state-index")]
    [UseProjection(typeof(OrderSummary))]
    [DynamoDbAttribute("state")]
    public string State { get; set; } = string.Empty;
}
[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public string Pk { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
}
```
## See Also
- [PROJ001](../PROJ/PROJ001.md): Projection property not found
- [DYNDB160](DYNDB160.md): Projection source entity has errors
