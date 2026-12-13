# BIDX009: Blind index without a GSI
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `BIDX009` |
| Severity | Info |
## Message
`'{0}' is not the key of a GSI, so a search by it can only be a filter that reads every item the key condition or the scan covers`
## Description
A blind index that is not the key of a GSI can only be searched with a filter, once the search is added in a later release: DynamoDB reads every item that the key condition or the scan covers and applies the filter afterwards, so the read cost is that of the whole range. This is information, not a problem, when the key condition already narrows the search to a few items. A GSI on the property is the declaration that makes a search by a query possible.
A valid declaration is written by the generated mapper on a put, a batch put, a transaction put and an update (`Set`) of the source, and an equality search by the source or the index property uses it. See [Attribute Reference](../../reference/AttributeReference.md#blindindex).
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
Declare a GSI on the index property:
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
