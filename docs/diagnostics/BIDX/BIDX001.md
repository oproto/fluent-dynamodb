# BIDX001: Blind index property must be a string with [DynamoDbAttribute]
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `BIDX001` |
| Severity | Error |
## Message
`Property '{0}' with [BlindIndex] must be a string and have [DynamoDbAttribute]`
## Description
A blind index is meant to be stored as lowercase hex text in its own attribute (the generated mapper writes it), so the property that holds it must be a `string` (or `string?`) and must be mapped with `[DynamoDbAttribute]`. The attribute name is the label of the index and is part of what is hashed. A property without `[DynamoDbAttribute]` is not mapped, so the index could never be stored.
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
    public int? SsnIndex { get; set; }
}
```
## Fix
Declare the index property as `string?` and map it with `[DynamoDbAttribute]`:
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
