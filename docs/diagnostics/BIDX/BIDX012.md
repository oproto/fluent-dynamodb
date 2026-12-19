# BIDX012: Truncated blind index on a table that tenants share
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `BIDX012` |
| Severity | Warning |
## Message
`The blind index '{0}' is truncated, so on a table that tenants share it cannot tell the items of two tenants apart`
## Description
A blind index with `Bits` below 256 keeps a prefix of the hash, so two different values can share a stored text, and so can the same value of two tenants. The check that follows a search compares the decrypted value with the searched value and does not know the tenant. On a table that tenants share, a search that can reach the items of several tenants (a GSI keyed on the index attribute alone, or a scan) can therefore reach an item of another tenant whose truncated text collides. That item is decrypted under the tenant of the search: an encryptor that binds the ciphertext to the tenant, such as `AwsEncryptionSdkFieldEncryptor`, throws, so the whole search fails with `DynamoDbMappingException`; an encryptor that does not bind it decrypts the item, and the item is returned when its value equals the searched value.
The warning is reported for every valid `[BlindIndex]` with `Bits` below 256, because the generator does not know whether the table is shared. Keep `Bits = 256`, which does not truncate. When a shorter index is needed, put the tenant in the partition key of the index so that a search reaches the items of one tenant only, and suppress the warning on that property. See [Searching a blind index in .NET](../../reference/BlindIndexSpecification.md#searching-a-blind-index-in-net).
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
    [BlindIndex(Source = nameof(Ssn), Bits = 64)]
    [GsiPartitionKey("ssn-index")]
    [DynamoDbAttribute("ssn_idx")]
    public string? SsnIndex { get; set; }
}
```
## Fix
Leave `Bits` at its default of 256:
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
