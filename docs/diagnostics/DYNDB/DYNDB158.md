# DYNDB158: Nested type has a weaker DateTimeEnforcement than its parent
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `DYNDB158` |
| Severity | Warning (reported only in `Strict` mode) |
## Message
`Property '{0}' of '{1}' is Strict but its nested type '{2}' has DateTimeEnforcement.{3} and contains DateTime values; set DateTimeEnforcement on '{2}'`
`{0}` is the `[DynamoDbMap]` property, `{1}` is the entity, `{2}` is the nested type and `{3}` is the weakest mode among the `DateTime` properties of the nested type, `Lenient` or `Declared`.
## Description
A nested `[DynamoDbEntity]` type can be shared by several entities, so it resolves its own `DateTimeEnforcement` (its own argument, and the argument of a property over it) and a `Strict` parent does not reach into it. The `DateTime` values of the nested type are written under the rules of the nested type and are not checked, although the parent says `Strict`.
The warning is reported on the property of a `Strict` entity (or a `Strict` nested type) that holds the nested type, also when the property is a `List<T>` or a `Dictionary<string, T>` of it, and when the weaker `DateTime` is in a type below the nested type. It is not reported when the nested type has no `DateTime`, a `DateTimeOffset`, `DateOnly` or `TimeOnly` only, or when every `DateTime` of it is `Strict`. A typed dynamic-field map (`SetMap<T>`) is chosen at run time and cannot be reported: `T` runs its own mapper.
See [DateTime Kind Guide](../../core-features/datetime-kind-guide.md#strict).
## Example
The following code triggers this diagnostic:
```csharp skip
[DynamoDbEntity]
public partial class Address
{
    [DynamoDbAttribute("verified_at", DateTimeKind = DateTimeKind.Utc)]
    public DateTime VerifiedAt { get; set; }
}

[DynamoDbTable("Customers", DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    [DynamoDbMap]
    [DynamoDbAttribute("address")]
    public Address ShippingAddress { get; set; } = new();
}
```
## Fix
Give the nested type its own mode:
```csharp
[DynamoDbEntity(DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class Address
{
    [DynamoDbAttribute("verified_at", DateTimeKind = DateTimeKind.Utc)]
    public DateTime VerifiedAt { get; set; }
}

[DynamoDbTable("Customers", DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;
    [DynamoDbMap]
    [DynamoDbAttribute("address")]
    public Address ShippingAddress { get; set; } = new();
}
```
To keep the nested type unchecked on purpose, suppress the warning where the property is declared with `#pragma warning disable DYNDB158`.
## See Also
- [DateTime Kind Guide](../../core-features/datetime-kind-guide.md#strict)
- [DYNDB149: DateTime has no declared DateTimeKind](DYNDB149.md)
