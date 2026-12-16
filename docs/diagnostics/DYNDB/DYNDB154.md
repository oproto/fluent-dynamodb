# DYNDB154: Format drops the zone of a Local value
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `DYNDB154` |
| Severity | Warning (reported in `Declared` and `Strict` mode) |
## Message
`{0} '{1}' of '{2}' declares DateTimeKind.Local and the pattern '{3}' {4}`
`{0}` is `Property` (a `Format`) or `Key component` (a placeholder specifier), `{3}` is the pattern and `{4}` is `writes no zone` or `converts the value to UTC and writes no zone` (the standard format `U`).
## Description
A `Local` clock without a zone can be read by no other client, because the offset of the machine that wrote it is not in the text. The pattern writes the clock only (`yyyy-MM-dd`, `s`, `yyyy-MM-ddTHH:mm:ss`, a literal such as `'T'`), or converts the value to UTC and drops the zone (`U`).
Nothing false is claimed, so this is a warning in both `Declared` and `Strict`, and it can be suppressed where a local wall clock is intended. A false claim is the separate warning [DYNDB152](DYNDB152.md).
The warning applies to a property or key component that declares `Local` and has a `Format` or a placeholder specifier. It does not apply to an `[Encrypted]` property (the build does not check its `Format`, although the `Format` is applied), a `[TimeToLive]` property or a collection (the build does not classify the `Format` of a `List<DateTime>` or `Dictionary<string, DateTime>`, although it is applied to every element or value). A `Utc` declaration with a pattern that drops the zone is not reported: the stored text is "the UTC clock" by convention, and the guide recommends `Utc` with `yyyy-MM-dd`.
## Example
The following code triggers this diagnostic:
```csharp skip
[DynamoDbTable("Shifts", DateTimeEnforcement = DateTimeEnforcement.Declared)]
public partial class Shift
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ShiftId { get; set; } = string.Empty;
    [DynamoDbAttribute("starts_at", DateTimeKind = DateTimeKind.Local, Format = "yyyy-MM-ddTHH:mm:ss")]
    public DateTime StartsAt { get; set; }
}
```
## Fix
Keep the offset with `o` or `K`, or store UTC:
```csharp
[DynamoDbTable("Shifts", DateTimeEnforcement = DateTimeEnforcement.Declared)]
public partial class Shift
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ShiftId { get; set; } = string.Empty;
    [DynamoDbAttribute("starts_at", DateTimeKind = DateTimeKind.Local, Format = "yyyy-MM-ddTHH:mm:ssK")]
    public DateTime StartsAt { get; set; }
    [DynamoDbAttribute("ends_at", DateTimeKind = DateTimeKind.Utc, Format = "yyyy-MM-ddTHH:mm:ss")]
    public DateTime EndsAt { get; set; }
}
```
If the local wall clock without a zone is intended, suppress the warning on that property with `#pragma warning disable DYNDB154`.
## See Also
- [DateTime Kind Guide](../../core-features/datetime-kind-guide.md)
- [Format Strings Guide](../../core-features/format-strings-guide.md#zone-behavior-of-datetime-patterns)
- [DYNDB152: Format writes a zone that the value does not have](DYNDB152.md)
