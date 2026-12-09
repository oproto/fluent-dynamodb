# DYNDB160: Projection source entity has errors
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `DYNDB160` |
| Severity | Error |
## Message
`Projection '{0}' is not generated because its source entity '{1}' has errors`
## Description
A projection takes its table, keys, attribute names and conversions from the source entity named in `[DynamoDbProjection(typeof(...))]`. When the source entity has an error, such as [DYNDB001](DYNDB001.md), [DYNDB136](DYNDB136.md) or [DYNDB139](DYNDB139.md), no code is generated for it, so no code is generated for the projection either. The build reports the error of the source entity and this error, and no error in a generated file.
A projection of a type that is not an entity of the project, or that does not exist, is still [FDDB060](../FDDB/FDDB060.md).
## Example
The following code triggers this diagnostic for `OrderSummary`, together with [DYNDB136](DYNDB136.md) for `Order`:
```csharp skip
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("status")]
    public string Status { get; init; } = string.Empty;
}
[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public string Pk { get; set; } = string.Empty;
}
```
## Fix
Fix the error that is reported for the source entity. This error then goes away:
```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("status")]
    public string Status { get; set; } = string.Empty;
}
[DynamoDbProjection(typeof(Order))]
public partial class OrderSummary
{
    public string Pk { get; set; } = string.Empty;
}
```
## See Also
- [DYNDB139](DYNDB139.md): Entity uses an entity that has errors
- [DYNDB161](DYNDB161.md): Index projection has errors
- [FDDB060](../FDDB/FDDB060.md): Projection source entity not found
