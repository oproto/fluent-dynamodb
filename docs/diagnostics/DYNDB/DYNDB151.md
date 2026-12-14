# DYNDB151: Key component kind cannot be carried by the key text
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `DYNDB151` |
| Severity | Error (reported only in `Strict` mode; `Declared` reports the warning [DYNDB150](DYNDB150.md)) |
## Message
`Key component '{0}' of '{1}' declares DateTimeKind.{2} but its key text ends in a literal Z; declare DateTimeKind.Utc or add a format specifier to the placeholder`
`{0}` is the component, `{1}` is the entity and `{2}` is `Local` or `Unspecified`. The text is the one of [DYNDB150](DYNDB150.md), the warning that `Declared` reports for the same finding.
## Description
The key text of a `DateTime` component without a format specifier is the clock of the value as `yyyy-MM-ddTHH:mm:ss.fffZ`: three fraction digits, a literal `Z` and no conversion. A `Strict` component that declares `Local` or `Unspecified` would store a clock that claims to be UTC, and a reader in another language takes the `Z` for the truth. `Strict` does not build it.
The error applies to a component of a `[Computed]` key, written as an `[Extracted]` property or as a mapped property with `[DynamoDbAttribute(DateTimeKind = ...)]`, when the placeholder has no format specifier: the `Separator` form, or a `Format` placeholder such as `{0}` or `{Day}`. It is reported once for each key that uses the component, on the `[Computed]` attribute of that key, because each key has its own fix. It is reported only for a component whose mode is `Strict`.
A component with no declared kind is [DYNDB149](DYNDB149.md). A placeholder with a specifier is classified by [DYNDB153](DYNDB153.md) and [DYNDB154](DYNDB154.md). The declared kind of a key component is an assertion and never converts the value, so declaring `Utc` does not change the text of a key that is already stored. What does change is which values the key builders accept: under `Strict` the caller must pass a value whose `Kind` is `Utc`.
An error cannot be silenced with `#pragma`. Set `DateTimeEnforcement = DateTimeEnforcement.Declared` on the component or the entity to get the warning [DYNDB150](DYNDB150.md) instead.
## Example
The following code triggers this diagnostic:
```csharp skip
[DynamoDbTable("Slots", DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class Slot
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("Day", "Marker", Separator = "#")]
    public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0, DateTimeKind = DateTimeKind.Local)]
    public DateTime Day { get; set; }
    [Extracted("Pk", 1)]
    public string Marker { get; set; } = string.Empty;
}
```
## Fix
Declare `Utc` and pass UTC values:
```csharp
[DynamoDbTable("Slots", DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class Slot
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("Day", "Marker", Separator = "#")]
    public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0, DateTimeKind = DateTimeKind.Utc)]
    public DateTime Day { get; set; }
    [Extracted("Pk", 1)]
    public string Marker { get; set; } = string.Empty;
}
```
Or give the placeholder a format specifier that says what the text means. A `Local` component with a specifier that writes the offset keeps its kind:
```csharp
[DynamoDbTable("Slots", DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class Slot
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("S#{Day:yyyy-MM-ddTHH:mm:ssK}")]
    public string Pk { get; set; } = string.Empty;
    [Extracted("Pk", 0, DateTimeKind = DateTimeKind.Local)]
    public DateTime Day { get; set; }
}
```
A date in a key is better as a `DateOnly`, which has no `Kind`.
**Changing the text of a key moves the items.** An item written under the old text is not found by the new one, and under `Strict` the same moment can have another key text, because the caller must pass the UTC value. See [Adopting Strict](../../core-features/datetime-kind-guide.md#adopting-strict).
## See Also
- [DateTime Kind Guide](../../core-features/datetime-kind-guide.md#strict-for-key-components)
- [DYNDB149: DateTime has no declared DateTimeKind](DYNDB149.md)
- [DYNDB150: Key component kind cannot be carried by the key text](DYNDB150.md)
- [DYNDB153: Format writes a zone that the value does not have](DYNDB153.md)
- [Stored Formats](../../reference/StoredFormats.md)
