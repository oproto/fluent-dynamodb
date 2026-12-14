# DYNDB150: Key component kind cannot be carried by the key text
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `DYNDB150` |
| Severity | Warning (reported only in `Declared` mode; `Strict` reports the error [DYNDB151](DYNDB151.md)) |
## Message
`Key component '{0}' of '{1}' declares DateTimeKind.{2} but its key text ends in a literal Z; declare DateTimeKind.Utc or add a format specifier to the placeholder`
`{0}` is the component, `{1}` is the entity and `{2}` is `Local` or `Unspecified`.
## Description
The key text of a `DateTime` component without a format specifier is the clock of the value as `yyyy-MM-ddTHH:mm:ss.fffZ`: three fraction digits, a literal `Z` and no conversion. A component that declares `Local` or `Unspecified` therefore stores a clock that claims to be UTC, and a reader in another language takes the `Z` for the truth.
The warning applies to a component of a `[Computed]` key, written as an `[Extracted]` property or as a mapped property with `[DynamoDbAttribute(DateTimeKind = ...)]`, when the placeholder has no format specifier: the `Separator` form, or a `Format` placeholder such as `{0}` or `{Day}`. It is reported once for each key that uses the component, on the `[Computed]` attribute of that key, because each key has its own fix. It is reported only for a component whose mode is `Declared`: in `Strict` the same finding is the error [DYNDB151](DYNDB151.md).
A component with no declared kind is [DYNDB148](DYNDB148.md). A placeholder with a specifier is classified by [DYNDB152](DYNDB152.md) and [DYNDB154](DYNDB154.md). The declared kind of a key component is an assertion and never converts the value, so declaring `Utc` does not change the text of a key that is already stored.
## Example
The following code triggers this diagnostic:
```csharp skip
[DynamoDbTable("Slots")]
public partial class Slot
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("Day", "Marker", Separator = "#")]
    public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0, DateTimeKind = DateTimeKind.Local, DateTimeEnforcement = DateTimeEnforcement.Declared)]
    public DateTime Day { get; set; }
    [Extracted("Pk", 1)]
    public string Marker { get; set; } = string.Empty;
}
```
## Fix
Declare `Utc` and pass UTC values:
```csharp
[DynamoDbTable("Slots")]
public partial class Slot
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("Day", "Marker", Separator = "#")]
    public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0, DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.Declared)]
    public DateTime Day { get; set; }
    [Extracted("Pk", 1)]
    public string Marker { get; set; } = string.Empty;
}
```
Or give the placeholder a format specifier that says what the text means, for example `{Day:yyyy-MM-dd}` for a date. A date in a key is better as a `DateOnly`, which has no `Kind`.
Changing the text of a key moves the items: an item written under the old text is not found by the new one. See [Adopting Declared](../../core-features/datetime-kind-guide.md#adopting-declared).
## See Also
- [DateTime Kind Guide](../../core-features/datetime-kind-guide.md)
- [DYNDB148: DateTime has no declared DateTimeKind](DYNDB148.md)
- [DYNDB151: Key component kind cannot be carried by the key text](DYNDB151.md)
- [DYNDB152: Format writes a zone that the value does not have](DYNDB152.md)
- [Stored Formats](../../reference/StoredFormats.md)
