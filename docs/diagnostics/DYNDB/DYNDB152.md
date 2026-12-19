# DYNDB152: Format writes a zone that the value does not have
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `DYNDB152` |
| Severity | Warning (reported only in `Declared` mode; `Strict` reports the error [DYNDB153](DYNDB153.md)) |
## Message
`{0} '{1}' of '{2}' declares DateTimeKind.{3} and the pattern '{4}' {5}`
`{0}` is `Property` (a `Format`) or `Key component` (a placeholder specifier), `{1}` is the member, `{2}` is the entity, `{3}` is `Local` or `Unspecified` and `{4}` is the pattern. `{5}` is one of:
- `writes a literal Z or GMT without converting the value` (the standard formats `u`, `r` and `R`)
- `writes the zone word 'X' without converting the value` (a custom pattern with a literal whole word `Z`, `GMT` or `UTC`, in any case; `X` is the word as written)
- `writes the offset of this machine for an Unspecified value` (`z`, `zz` or `zzz`)
- `converts an Unspecified value by the time zone of this machine` (`U`)
## Description
A `Format` of a property, or a format specifier of a key placeholder, can write a zone designator that the value does not have:
| Pattern | What the text carries | `Utc` | `Local` | `Unspecified` |
|---------|-----------------------|-------|---------|---------------|
| `o`, `K` | the zone of the value | true | true | no zone written |
| `z`, `zz`, `zzz` | an offset | true | true | **false**: the offset of the machine |
| `u`, `r`, `R`, a literal `Z`, `GMT` or `UTC` | a literal zone label, with no conversion | true | **false**: a local clock labelled `Z` | **false** |
| `U` | the clock converted to UTC, no zone | true | zone lost ([DYNDB154](DYNDB154.md)) | **false**: moved by the machine zone |
| `s`, `yyyy-MM-dd` and the other patterns without a zone | the clock | by convention | zone lost ([DYNDB154](DYNDB154.md)) | true |
"True" assumes that the value has the declared kind: a property writer converts first, and a key component is never converted. The .NET read does not show the problem, because it takes a clock without a zone as the declared kind again, but a reader that trusts the `Z` is wrong by the offset of the machine that wrote it.
The classifier reads the pattern the way .NET does and then applies one rule to the literal text: a literal counts as a zone claim only when a **whole word** of it is `Z`, `GMT` or `UTC`, in any case, compared ordinally and independent of the culture. A word is a run of letters, so `'fizz'`, `'Butcher'`, `'Pizza'` and `'Zulu'` are not claims, `'utc'` and `'UTC+1'` are, and `'Zone Z'` is (its second word is `Z`). A bare word is read by .NET as specifier letters: bare `fizz` is a fraction digit, a literal `i` and a real offset (`zz`). The ways out for a word that is a claim by accident are to rename it, to take the label out of the pattern and append it in code, or to declare `Utc` where the claim is true.
**What is not detected.** A literal that spells another zone name, such as `'CET'`, `'PST'` or `'ZZ'`, is not a zone claim for the classifier, and a `Local` or `Unspecified` property with such a pattern is accepted. The classifier is a guard rail and not a proof.
The warning does not apply to an `[Encrypted]` property (the build does not check its `Format`, although the `Format` is applied), to a `[TimeToLive]` property, or to a collection. The `Format` of a `List<DateTime>` or `Dictionary<string, DateTime>` is applied to every element or value, but the build does not classify its pattern, so such a collection is not reported. A property with no declared kind is [DYNDB148](DYNDB148.md) and its pattern is not classified. A text that .NET rejects (a single character that is not a standard format, an unterminated quote) is not classified.
It is reported only where the mode is `Declared`. A key specifier is reported on the `[Computed]` attribute, once for each key that uses the component.
## Example
The following code triggers this diagnostic:
```csharp skip
[DynamoDbTable("Events", DateTimeEnforcement = DateTimeEnforcement.Declared)]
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
[DynamoDbTable("Events", DateTimeEnforcement = DateTimeEnforcement.Declared)]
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
Data that was already written with a false `Z` is in the table, and a false `Z` looks like a true one, so no scan finds it. The pattern in the code is what shows it. See [Adopting Declared](../../core-features/datetime-kind-guide.md#adopting-declared).
## See Also
- [DateTime Kind Guide](../../core-features/datetime-kind-guide.md)
- [Format Strings Guide](../../core-features/format-strings-guide.md#zone-behavior-of-datetime-patterns)
- [DYNDB154: Format drops the zone of a Local value](DYNDB154.md)
- [DYNDB150: Key component kind cannot be carried by the key text](DYNDB150.md)
