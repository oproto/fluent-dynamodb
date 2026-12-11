# BIDX005: Blind index setting is out of range
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `BIDX005` |
| Severity | Error |
## Message
`{1} {2} on '{0}' is out of range: {3}`
## Description
`Bits` is the truncation length and must be 8 to 256. 256, the default, is no truncation. `KeyVersion` selects the key and must be 1 to 2147483647. `Provider` names a registered hasher: when it is set it must not be empty or white space and must have at most 64 characters, and `null` (the default) selects the default hasher. These are the limits of the algorithm, so a value outside them could never be hashed. `{1}` is the setting and `{2}` its value, or for `Provider` a description of the problem, so that the message never repeats the name.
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
    [BlindIndex(Source = nameof(Ssn), Bits = 300)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}
```
## Fix
Use a value in range:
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
    [BlindIndex(Source = nameof(Ssn), Bits = 64)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}
```
## See Also
- [Attribute Reference: BlindIndex](../../reference/AttributeReference.md#blindindex)
- [Blind Index Specification](../../reference/BlindIndexSpecification.md)
