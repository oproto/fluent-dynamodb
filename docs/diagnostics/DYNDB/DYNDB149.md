# DYNDB149: DateTime has no declared DateTimeKind
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `DYNDB149` |
| Severity | Error (reported only in `Strict` mode) |
## Message
`{0} '{1}' of '{2}' is a DateTime without a declared DateTimeKind; add DateTimeKind = DateTimeKind.Utc, Local or Unspecified to {3}`
`{0}` is `Property` or `Key component`, `{1}` is the member name, `{2}` is the entity and `{3}` is `its [DynamoDbAttribute]` or `its [Extracted]`. The text is the one of [DYNDB148](DYNDB148.md), the warning that `Declared` reports for the same finding.
## Description
A `Strict` property or key component checks at run time that the `Kind` of every `DateTime` it writes is the `DateTimeKind` it declares. Without a declaration there is nothing to check against, so the entity does not build. See [DateTime Kind Guide](../../core-features/datetime-kind-guide.md#strict).
It is reported once, where the declaration would be written (on the property, or on the `[Extracted]` attribute):
- on a mapped `DateTime`, `DateTime?` or `[Encrypted]` property, a bare key or index key property, and a mapped source property of a `[Computed]` key. A mapped property that is the source of several keys gets one error;
- on a mapped `List<DateTime>`, `IList<DateTime>`, `ICollection<DateTime>`, `IEnumerable<DateTime>`, `IReadOnlyList<DateTime>`, `IReadOnlyCollection<DateTime>` or `Dictionary<string, DateTime>`. The declared kind applies to every element or value;
- on the `[Extracted]` attribute of a non-nullable `DateTime` key component, which has no `[DynamoDbAttribute]` to carry the declaration. A nullable `[Extracted]` component is the error [DYNDB132](DYNDB132.md) and gets no other message. For a key component the declared kind is an assertion and converts nothing, so declaring it does not change a key that is stored; switching the component to `Strict` is what changes which values the key builders accept (see [Adopting Strict](../../core-features/datetime-kind-guide.md#adopting-strict)).

A `[TimeToLive]` property needs no declaration: `Strict` rejects `Unspecified` for it and accepts `Utc` and `Local`. A `DateTimeOffset`, `DateOnly` and `TimeOnly` property is not reported: they have no `Kind` to declare.
**Adding `DateTimeKind` to a property that already stores data changes how a `Local` or `Unspecified` value is written from then on.** Decide the kind from what the code passes, not from what is stored. See [Adopting Declared](../../core-features/datetime-kind-guide.md#adopting-declared).
An error cannot be silenced with `#pragma`. Set `DateTimeEnforcement = DateTimeEnforcement.Declared` on the entity or on the property to get the warning [DYNDB148](DYNDB148.md) instead, or `Lenient` to turn the check off.
## Example
The following code triggers this diagnostic:
```csharp skip
[DynamoDbTable("Appointments", DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class Appointment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AppointmentId { get; set; } = string.Empty;
    [DynamoDbAttribute("starts_at")]
    public DateTime StartsAt { get; set; }
}
```
## Fix
Declare the kind that the code passes:
```csharp
[DynamoDbTable("Appointments", DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class Appointment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AppointmentId { get; set; } = string.Empty;
    [DynamoDbAttribute("starts_at", DateTimeKind = DateTimeKind.Utc)]
    public DateTime StartsAt { get; set; }
}
```
A key component declares its kind on `[Extracted]`:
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
## See Also
- [DateTime Kind Guide](../../core-features/datetime-kind-guide.md#strict)
- [DYNDB148: DateTime has no declared DateTimeKind](DYNDB148.md)
- [DYNDB151: Key component kind cannot be carried by the key text](DYNDB151.md)
- [DYNDB153: Format writes a zone that the value does not have](DYNDB153.md)
- [DYNDB158: Nested type has a weaker DateTimeEnforcement than its parent](DYNDB158.md)
