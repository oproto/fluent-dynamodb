# BIDX011: A projection cannot contain a blind index property
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `BIDX011` |
| Severity | Error |
## Message
`Projection '{1}' cannot contain the blind index property '{0}'`
## Description
A blind index property is derived from its source and is not a value to read back (the hash is not the value), so a projection property would never hold a useful value. A projection can contain the `[Encrypted]` source property of the index, and it must contain it to be searched: `ToListAsync<TEntity, TResult>()`, `ToDiscriminatedListAsync()` and a query typed on the projection (`x.Ssn == value`) re-check the items through the source, and a projection without it is rejected before any request.
A valid declaration is written by the generated mapper on a put, a batch put, a transaction put and an update (`Set`) of the source, and an equality search by the source or the index property uses it. See [Attribute Reference](../../reference/AttributeReference.md#blindindex).
## Example
The following code triggers this diagnostic:
```csharp skip
[DynamoDbProjection(typeof(Employee))]
public partial class EmployeeView
{
    public string Pk { get; set; } = string.Empty;
    public string? SsnIndex { get; set; }
}
```
## Fix
Remove the index property from the projection:
```csharp
[DynamoDbTable("Employees")]
public partial class Employee
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn))]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}
[DynamoDbProjection(typeof(Employee))]
public partial class EmployeeView
{
    public string Pk { get; set; } = string.Empty;
    public string? Ssn { get; set; }
}
```
## See Also
- [Attribute Reference: BlindIndex](../../reference/AttributeReference.md#blindindex)
- [Blind Index Specification](../../reference/BlindIndexSpecification.md)
