# DYNDB153: Format writes a zone that the value does not have
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `DYNDB153` |
| Severity | Error (reported only in `Strict` mode) |
## Message
`{0} '{1}' of '{2}' declares DateTimeKind.{3} and the pattern '{4}' {5}`
The text is the one of [DYNDB152](DYNDB152.md), the warning that `Declared` reports for the same finding. `{0}` is `Property` (a `Format`) or `Key component` (a placeholder specifier), `{1}` is the member, `{2}` is the entity, `{3}` is `Local` or `Unspecified`, `{4}` is the pattern, and `{5}` says what the pattern writes: a literal `Z` or `GMT` without converting the value, a zone word without converting the value, the offset of this machine for an `Unspecified` value, or a conversion of an `Unspecified` value by the time zone of this machine.
## Description
A `Format` of a property, or a format specifier of a key placeholder, can write a zone designator that the value does not have. The text is then wrong for every other client, and the .NET read does not show it. A `Strict` entity does not build with such a pattern. The table of patterns, the classifier rule (a literal counts as a zone claim only when a whole word of it is `Z`, `GMT` or `UTC`, in any case) and the zone names that are not detected are described on [DYNDB152](DYNDB152.md).
A pattern that writes no zone for a `Local` property ([DYNDB154](DYNDB154.md)) stays a warning, because it claims nothing false and a local wall clock can be intended.
The error does not apply to an `[Encrypted]` property (the build does not check its `Format`, although the `Format` is applied), to a `[TimeToLive]` property, or to a collection. The `Format` of a `List<DateTime>` or `Dictionary<string, DateTime>` is applied to every element or value, but the build does not classify its pattern, so a `Strict` collection with a pattern such as `u` or a literal `Z` builds. Use `Utc` for such a collection, or a pattern that writes no false zone. A property with no declared kind is [DYNDB149](DYNDB149.md) and its pattern is not classified. An error cannot be silenced with `#pragma`: set the property to `Declared` or `Lenient`, or change the pattern.
## Example
The following code triggers this diagnostic:
```csharp skip
[DynamoDbTable("Events", DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string EventId { get; set; } = string.Empty;
    [DynamoDbAttribute("starts_at", DateTimeKind = DateTimeKind.Local, Format = "u")]
    public DateTime StartsAt { get; set; }
}
```
## Fix
Use a pattern that tells the truth about the declared kind, or declare the kind that the pattern claims:
```csharp
[DynamoDbTable("Events", DateTimeEnforcement = DateTimeEnforcement.Strict)]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string EventId { get; set; } = string.Empty;
    // o keeps the offset of a Local value
    [DynamoDbAttribute("starts_at", DateTimeKind = DateTimeKind.Local, Format = "o")]
    public DateTime StartsAt { get; set; }
    // u says Z, which is true for a Utc value
    [DynamoDbAttribute("ends_at", DateTimeKind = DateTimeKind.Utc, Format = "u")]
    public DateTime EndsAt { get; set; }
}
```
## See Also
- [DateTime Kind Guide](../../core-features/datetime-kind-guide.md#strict)
- [Format Strings Guide](../../core-features/format-strings-guide.md#zone-behavior-of-datetime-patterns)
- [DYNDB152: Format writes a zone that the value does not have](DYNDB152.md)
- [DYNDB154: Format drops the zone of a Local value](DYNDB154.md)
