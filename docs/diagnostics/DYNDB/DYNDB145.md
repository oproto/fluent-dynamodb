# DYNDB145: Format is not supported on this type
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `DYNDB145` |
| Severity | Error |
## Message
`Property '{0}' of type '{1}' has Format '{2}', but a {3} has no format string; remove the Format`
## Description
The `Format` setting of `[DynamoDbAttribute]` formats a number, a `DateTime`, a `DateTimeOffset`, a `DateOnly`, a `TimeOnly` or an enum as text, and the mapper reads the text back. A `string` (and `string?`) is stored as it is, so it has no format that the mapper applies and reads back, and the setting is rejected on it. The generated write cast the value to `IFormattable` (`CS0030`), so an entity with the setting did not compile. The generator now reports this diagnostic on the property and does not generate code for the entity.
`char` and `TimeSpan` have the same rule under [DYNDB128](DYNDB128.md), and an enum format that cannot be read back is [DYNDB138](DYNDB138.md).
A `Format` on a property that has `[Encrypted]` is not applied and is not reported, and a `Format` on a `List<string>` is not applied to its elements. A constant `string` key (`public string Sk => "PROFILE";`) is written as the constant, so a `Format` on it is reported too.
## Example
The following code triggers this diagnostic:
```csharp skip
[DynamoDbTable("Accounts")]
public partial class Account
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;
    [DynamoDbAttribute("code", Format = "X")]
    public string Code { get; set; } = string.Empty;
}
```
## Fix
Remove the `Format` setting. The `string` is stored as it is:
```csharp
[DynamoDbTable("Accounts")]
public partial class Account
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;
    [DynamoDbAttribute("code")]
    public string Code { get; set; } = string.Empty;
}
```
If you need a formatted text, convert in your own code before you assign the property.
## See Also
- [DYNDB128: Format is not supported for char and TimeSpan](DYNDB128.md)
- [DYNDB138: Format is not supported on this enum](DYNDB138.md)
- [Format Strings Guide](../../core-features/format-strings-guide.md)
