# DYNDB148: DateTime has no declared DateTimeKind
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `DYNDB148` |
| Severity | Warning (reported only in `Declared` mode; `Strict` reports the error [DYNDB149](DYNDB149.md)) |
## Message
`{0} '{1}' of '{2}' is a DateTime without a declared DateTimeKind; add DateTimeKind = DateTimeKind.Utc, Local or Unspecified to {3}`
`{0}` is `Property` or `Key component`, `{1}` is the member name, `{2}` is the entity and `{3}` is `its [DynamoDbAttribute]` or `its [Extracted]`.
## Description
A `DateTime` carries a `Kind` (`Utc`, `Local` or `Unspecified`), and the same clock time with another `Kind` is another instant. The library converts a value on write only when the property declares a `DateTimeKind`, and `ToUniversalTime()` treats an `Unspecified` value as local time. A property or key component that declares its kind says which one the code means.
The warning is reported only where `DateTimeEnforcement` is `Declared`: on a property that writes it, on the entity or nested map type that sets it as its default, and not on an entity that leaves the default `Lenient`. See [DateTime Kind Guide](../../core-features/datetime-kind-guide.md#enforcement-modes-datetimeenforcement).
It is reported once, where the declaration would be written:
- on a mapped `DateTime`, `DateTime?` or `[Encrypted]` property, a bare key or index key property, and a mapped source property of a `[Computed]` key. A mapped property that is the source of several keys gets one warning;
- on a mapped `List<DateTime>`, `IList<DateTime>`, `ICollection<DateTime>`, `IEnumerable<DateTime>`, `IReadOnlyList<DateTime>`, `IReadOnlyCollection<DateTime>` or `Dictionary<string, DateTime>`. The declared kind applies to every element or value;
- on the `[Extracted]` attribute of a non-nullable `DateTime` key component. A nullable `[Extracted]` component is the error [DYNDB132](DYNDB132.md) and gets no other message.
A `[TimeToLive]` property is not reported, because its write ignores the declared kind. A `DateTimeOffset`, `DateOnly` and `TimeOnly` property is not reported either: they have no `Kind` to declare.
**Adding `DateTimeKind` to a property that already stores data changes how a `Local` or `Unspecified` value is written from then on.** Decide the kind from what the code passes, not from what is stored. See [Adopting Declared](../../core-features/datetime-kind-guide.md#adopting-declared).
## Example
The following code triggers this diagnostic:
```csharp skip
[DynamoDbTable("Appointments", DateTimeEnforcement = DateTimeEnforcement.Declared)]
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
[DynamoDbTable("Appointments", DateTimeEnforcement = DateTimeEnforcement.Declared)]
public partial class Appointment
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AppointmentId { get; set; } = string.Empty;
    [DynamoDbAttribute("starts_at", DateTimeKind = DateTimeKind.Utc)]
    public DateTime StartsAt { get; set; }
}
```
To silence the warning for one property, write `DateTimeEnforcement = DateTimeEnforcement.Lenient` on it, or use `#pragma warning disable DYNDB148`.
## See Also
- [DateTime Kind Guide](../../core-features/datetime-kind-guide.md)
- [DYNDB150: Key component kind cannot be carried by the key text](DYNDB150.md)
- [DYNDB155: DateTimeKind has no effect on this type](DYNDB155.md)
- [DYNDB157: DateTimeEnforcement has no effect on this property](DYNDB157.md)
