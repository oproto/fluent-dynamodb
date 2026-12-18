# BIDX010: Index does not project the blind index source
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `BIDX010` |
| Severity | Error |
## Message
`The index '{1}' does not project '{2}', so a search by '{0}' could not be re-checked`
## Description
A search by a blind index is re-checked after the items are read: the source value is decrypted and compared with the searched text, which drops the items of a truncated or stale hash. The re-check needs the source, so the index that serves the search must project it. `ProjectionType.KeysOnly` never projects it, and `ProjectionType.Include` does only when the source is in `ProjectedProperties`. It is an error at every `Bits` value, also for the default 256. The rule applies to a GSI and to an LSI that has the index property as its key. When the terminal of a search runs, the same rule is checked for any index that the query names (`UsingIndex` or a typed index accessor), and a search through an index that does not project the source throws `InvalidOperationException` before any request.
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
    [GsiPartitionKey("ssn-index", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}
```
## Fix
Project everything (the default), or list the source in `ProjectedProperties`:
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
    [GsiPartitionKey("ssn-index", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.Include,
        ProjectedProperties = new[] { nameof(Ssn) })]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}
```
## See Also
- [Attribute Reference: BlindIndex](../../reference/AttributeReference.md#blindindex)
- [Blind Index Specification](../../reference/BlindIndexSpecification.md)
