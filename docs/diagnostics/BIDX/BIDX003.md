# BIDX003: Blind index source must be [Encrypted]
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `BIDX003` |
| Severity | Error |
## Message
`Source '{1}' of the blind index '{0}' must be [Encrypted] in this version`
## Description
In this version a blind index is declared for an `[Encrypted]` property, to make it searchable when the search is added in a later release: the encrypted value cannot be compared in DynamoDB, and a hash can. An index of a plain string has no secrecy benefit, because the plain value is stored next to the hash. That is a different feature and it is not offered. Marking the source `[Encrypted]` is the fix. To find items by a plain attribute, query or filter it directly.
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
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }
    [BlindIndex(Source = nameof(Ssn))]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}
```
## Fix
Mark the source property with `[Encrypted]`:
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
