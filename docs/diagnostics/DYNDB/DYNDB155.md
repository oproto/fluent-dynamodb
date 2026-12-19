# DYNDB155: DateTimeKind has no effect on this type
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `DYNDB155` |
| Severity | Warning (reported in `Declared` and `Strict` mode) |
## Message
`DateTimeKind on property '{0}' of '{1}' has no effect because its type {2} is not a DateTime or a collection of DateTime`
## Description
`DateTimeKind` describes the `Kind` of a `DateTime`. A `DateTimeOffset` carries its own offset, `DateOnly` and `TimeOnly` have no `Kind`, and every other type has none either, so the argument is ignored on them and on a list or dictionary of them. The author may believe that it does something.
The argument has been accepted without a message in every shipped version, so the warning is reported only where `DateTimeEnforcement` is `Declared` or `Strict`: an existing build with the default `Lenient` gets no new message. It is reported on the argument, for a mapped property and for an `[Extracted]` key component of a type other than `DateTime`. A nullable `[Extracted]` component is the error [DYNDB132](DYNDB132.md) and gets no other message. A collection of `DateTime` that the mapper rejects (`HashSet<DateTime>`, `DateTime[]`, a nullable element, a map whose key is not a string) is reported by its own error.
`DateTimeEnforcement` on the same property is the error [DYNDB157](DYNDB157.md), in every mode.
## Example
The following code triggers this diagnostic:
```csharp skip
[DynamoDbTable("Events", DateTimeEnforcement = DateTimeEnforcement.Declared)]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string EventId { get; set; } = string.Empty;
    [DynamoDbAttribute("starts_at", DateTimeKind = DateTimeKind.Utc)]
    public DateTimeOffset StartsAt { get; set; }
}
```
## Fix
Remove the argument. A `DateTimeOffset` carries its own offset:
```csharp
[DynamoDbTable("Events", DateTimeEnforcement = DateTimeEnforcement.Declared)]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string EventId { get; set; } = string.Empty;
    [DynamoDbAttribute("starts_at")]
    public DateTimeOffset StartsAt { get; set; }
}
```
If the value is a `DateTime`, change the type of the property.
## See Also
- [DateTime Kind Guide](../../core-features/datetime-kind-guide.md)
- [DYNDB157: DateTimeEnforcement has no effect on this property](DYNDB157.md)
- [DYNDB148: DateTime has no declared DateTimeKind](DYNDB148.md)
