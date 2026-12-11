# BIDX009: Blind index without a GSI
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `BIDX009` |
| Severity | Info |
## Message
`No GSI on '{0}': a search is a filter that reads every item the key condition or the scan covers`
## Description
A blind index that is not the key of a GSI can only be used as a filter: DynamoDB reads every item that the key condition or the scan covers and applies the filter afterwards, so the read cost is that of the whole range. This is information, not a problem, when the key condition already narrows the search to a few items. Add `[GsiPartitionKey]` to the property to be able to search it with a query.
The attribute is accepted and validated in this version, and it has no effect at run time yet: the generator emits no code for it. See [Attribute Reference](../../reference/AttributeReference.md#blindindex).
## Example
The following code triggers this diagnostic:
```csharp skip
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
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}
```
## Fix
Add a GSI on the index property to search it with a query:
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
```
## See Also
- [Attribute Reference: BlindIndex](../../reference/AttributeReference.md#blindindex)
- [Blind Index Specification](../../reference/BlindIndexSpecification.md)
