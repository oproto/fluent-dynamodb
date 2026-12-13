# BIDX002: Blind index source is not a mapped string property
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `BIDX002` |
| Severity | Error |
## Message
`[BlindIndex] Source '{1}' on '{0}' is not a mapped string property of '{2}'`
## Description
`Source` names the C# property of the same entity that the index is derived from. The property must exist in the entity, must be a `string` (or `string?`) and must have `[DynamoDbAttribute]`, so that it is mapped. The name is the C# property name that `nameof` gives, not the DynamoDB attribute name: `Source = "ssn"` names an attribute, and there is no property of that name.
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
    [BlindIndex(Source = "ssn")]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}
```
## Fix
Use `nameof` with the property name:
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
