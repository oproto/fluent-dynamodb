# BIDX007: Ambiguous blind indexes
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `BIDX007` |
| Severity | Error |
## Message
`Blind indexes '{0}' and '{1}' {2}`
## Description
A source can have more than one blind index only when each one uses a different `KeyVersion`, which is how a key is rotated: a second index with the next key version is declared next to the first one. Two indexes of one source with the same `KeyVersion` are an error whatever their `Provider`, because the indexes could not be told apart. With two indexes of one source, a search by the source property (`x.Ssn == value`) throws `UnsupportedExpressionException`, and the caller names one index by searching its property (`x.SsnIndex == value`). Two blind index properties must also have different attribute names, because the attribute name is an input of the hash. `{2}` in the message says which of the two rules is broken.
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
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
    [BlindIndex(Source = nameof(Ssn))]
    [GsiPartitionKey("ssn-index-2")]
    [DynamoDbAttribute("ssn_idx2")]
    public string? SsnIndex2 { get; set; }
}
```
## Fix
Give the second index its own key version:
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
    [BlindIndex(Source = nameof(Ssn), KeyVersion = 2)]
    [GsiPartitionKey("ssn-index-2")]
    [DynamoDbAttribute("ssn_idx2")]
    public string? SsnIndex2 { get; set; }
}
```
## See Also
- [Attribute Reference: BlindIndex](../../reference/AttributeReference.md#blindindex)
- [Blind Index Specification](../../reference/BlindIndexSpecification.md)
