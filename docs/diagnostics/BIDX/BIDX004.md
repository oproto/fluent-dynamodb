# BIDX004: [BlindIndex] cannot be combined with this attribute
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `BIDX004` |
| Severity | Error |
## Message
`[BlindIndex] cannot be combined with {1} on '{0}'`
## Description
The blind index property holds the hex text of a hash of its source, not a value of its own. It cannot also be `[Encrypted]`, be a `[PartitionKey]` or `[SortKey]`, be `[Computed]` or `[Extracted]`, be a `[BlobStorage]`, `[JsonBlob]`, `[DynamoDbMap]` or `[TimeToLive]` property, be a spatial property or a `[RelatedEntity]` property, or name itself as its `Source`. `{1}` in the message is the attribute or the form that conflicts. A GSI key (`[GsiPartitionKey]`, `[GsiSortKey]`) and `[Sensitive]` are allowed: a GSI on the index property makes an equality search by it a key condition of a query.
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
    [Encrypted]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}
```
## Fix
Remove the other attribute from the index property. If the value must be encrypted, encrypt the source property, which is where `[Encrypted]` belongs:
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
