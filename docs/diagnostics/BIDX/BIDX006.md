# BIDX006: [BlindIndex] needs a Source
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `BIDX006` |
| Severity | Error |
## Message
`A [BlindIndex] needs a Source in this version: '{0}' has none that can be read as a constant`
## Description
In this version a blind index is derived from an `[Encrypted]` property of the same entity, which `Source` names. A `[BlindIndex]` without `Source`, with `Source = null`, or with a `Source` that is not a compile-time constant (a `static readonly` field, a method call) is not supported. This is the only diagnostic for such an argument: `DYNDB159` is not reported for `[BlindIndex]`.

**Reserved:** `Source` is optional in the attribute and in the metadata on purpose. A later release can add an index whose value the caller assigns, and it will remove this diagnostic. Nothing else changes for an index that has a `Source`.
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
    [BlindIndex()]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}
```
## Fix
Name the source property:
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
