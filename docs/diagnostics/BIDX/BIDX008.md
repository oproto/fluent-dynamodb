# BIDX008: [BlindIndex] is supported on table entities only
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `BIDX008` |
| Severity | Error |
## Message
`[BlindIndex] on '{0}' is supported on table entities only, and '{1}' is not one`
## Description
A blind index is an attribute of the item of a table entity. A nested `[DynamoDbEntity]` type, a projection, or a type that has no DynamoDB attribute has no item of its own, so the attribute has no meaning there. The check is made by an analyzer, so it covers every type, also one that the source generator does not process. Declare the index on the `[DynamoDbTable]` entity that holds the source property.
A valid declaration is written by the generated mapper on a put, a batch put, a transaction put and an update (`Set`) of the source, and an equality search by the source or the index property uses it. See [Attribute Reference](../../reference/AttributeReference.md#blindindex).
## Example
The following code triggers this diagnostic:
```csharp skip
[DynamoDbEntity]
public partial class Contact
{
    [DynamoDbAttribute("email")]
    public string? Email { get; set; }
    [BlindIndex(Source = nameof(Email))]
    [DynamoDbAttribute("email_idx")]
    public string? EmailIndex { get; set; }
}
```
## Fix
Declare the source and the index on the table entity:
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
