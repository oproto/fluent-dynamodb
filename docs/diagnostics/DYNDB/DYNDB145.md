# DYNDB145: Format is not supported on this type
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `DYNDB145` |
| Severity | Error |
## Message
`Property '{0}' of type '{1}' has Format '{2}', but a {3} has no format string; remove the Format`
## Description
The `Format` setting of `[DynamoDbAttribute]` formats a number, a `DateTime`, a `DateTimeOffset`, a `DateOnly`, a `TimeOnly` or an enum as text, and the mapper reads the text back. A `string`, a `Guid`, a `Ulid`, a `bool` and a `byte[]` (and the nullable forms) are stored as they are: text, text, text, `BOOL` and Binary. They have no format that the mapper applies and reads back, so the setting is rejected on them. The generated write cast the value to `IFormattable` (`CS0030`) and the generated read assigned the text to the property (`CS0029`), so an entity with the setting did not compile. The generator now reports this diagnostic on the property and does not generate code for the entity.
`char` and `TimeSpan` have the same rule under [DYNDB128](DYNDB128.md), and an enum format that cannot be read back is [DYNDB138](DYNDB138.md).
A `Format` on a property that has `[Encrypted]` is not reported. It is applied before the value is encrypted for a type that a property that is not encrypted applies it to, and ignored for a `string`, `Guid`, `bool` or `byte[]` ([A `Format` on an Encrypted Property](../../core-features/encryption-guide.md#a-format-on-an-encrypted-property)). A `Format` on a `List<T>` is not applied to its elements. A constant `string` key (`public string Sk => "PROFILE";`) is written as the constant, so a `Format` on it is reported too.
## Example
The following code triggers this diagnostic:
```csharp skip
[DynamoDbTable("Accounts")]
public partial class Account
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;
    [DynamoDbAttribute("token", Format = "N")]
    public Guid Token { get; set; }
}
```
## Fix
Remove the `Format` setting. A `Guid` is stored as its standard text (`D`, with hyphens) and read back exactly:
```csharp
[DynamoDbTable("Accounts")]
public partial class Account
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;
    [DynamoDbAttribute("token")]
    public Guid Token { get; set; }
}
```
If you need another text form of a `Guid`, store a `string` property and convert in your own code.
## See Also
- [DYNDB128: Format is not supported for char and TimeSpan](DYNDB128.md)
- [DYNDB138: Format is not supported on this enum](DYNDB138.md)
- [Format Strings Guide](../../core-features/format-strings-guide.md)
