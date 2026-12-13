# BIDX005: Blind index setting is not valid
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `BIDX005` |
| Severity | Error |
## Message
`{1} on '{0}' is not valid: {2}`
## Description
`Bits` is the truncation length and must be 8 to 256. 256, the default, is no truncation. `KeyVersion` selects the key and must be 1 to 2147483647. `Provider` names a registered hasher: when it is set it must not be empty or white space and must have at most 64 characters, and `null` (the default) selects the default hasher. `Normalization` must be a member of `BlindIndexNormalization`. Each of the four arguments must be a compile-time constant (a literal, a `const`, `nameof` or a `using static` member all work). These are the limits of the algorithm, so a value outside them could never be hashed. An argument that cannot be read as a constant, or an enum value that `BlindIndexNormalization` does not define (`(BlindIndexNormalization)99`), is reported here and not as `DYNDB159`. `{1}` is the setting and `{2}` the fix. The message never repeats the value, so a provider name is not copied into the build output.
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
    [BlindIndex(Source = nameof(Ssn), Bits = 300)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}
```
## Fix
Use a constant in range:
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
