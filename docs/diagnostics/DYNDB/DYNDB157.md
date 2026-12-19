# DYNDB157: DateTimeEnforcement has no effect on this property
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `DYNDB157` |
| Severity | Error |
## Message
`DateTimeEnforcement on {0} has no effect because its type is {1} and not {2}`
`{0}` is `property 'Name' of 'Entity'` or `key component 'Name' of 'Entity'`, `{1}` is the type of the property and `{2}` is `a DateTime or a collection of DateTime` (a property) or `a DateTime` (a key component). The error is reported on the argument.
## Description
`DateTimeEnforcement` concerns the `Kind` of a `DateTime`. On a property of another type the argument would be ignored, and the author could believe that the value is checked, so the generator reports it in every mode and for every value, `Lenient` included.
A property that is mapped with `[DynamoDbAttribute]` can carry the argument when its type is:
- `DateTime` or `DateTime?`
- `List<DateTime>`, `IList<DateTime>`, `ICollection<DateTime>`, `IEnumerable<DateTime>`, `IReadOnlyList<DateTime>` or `IReadOnlyCollection<DateTime>`
- `Dictionary<string, DateTime>`
A key component declared with `[Extracted]` can carry the argument when its type is `DateTime`. A nullable `[Extracted]` component is the error [DYNDB132](DYNDB132.md) and gets no other diagnostic of this feature.
`DateTimeOffset` has an offset and `DateOnly` and `TimeOnly` have no `Kind`, so the argument is not valid on them or on a collection of them. A collection of `DateTime` that the mapper does not support (`HashSet<DateTime>`, `DateTime[]`, a nullable element, a map whose key is not a string) is reported by its own error ([DYNDB106](DYNDB106.md), [DYNDB009](DYNDB009.md), [DYNDB134](DYNDB134.md)) and not by this one.
The `DateTimeEnforcement` setting of a table or of a nested entity is not a placement: it is the default of the `DateTime` properties of that type, and a type with no `DateTime` property can carry it.
## Example
The following code triggers this diagnostic:
```csharp skip
[DynamoDbTable("Events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
    [DynamoDbAttribute("starts", DateTimeEnforcement = DateTimeEnforcement.Strict)]
    public DateTimeOffset StartsAt { get; set; }
}
```
## Fix
Remove the argument from the property. A `DateTimeOffset` carries its own offset, so it needs no setting:
```csharp
[DynamoDbTable("Events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
    [DynamoDbAttribute("starts")]
    public DateTimeOffset StartsAt { get; set; }
}
```
If the value is a `DateTime`, change the type of the property or keep the argument on a `DateTime` property.
## See Also
- [DYNDB156: DateTimeEnforcement value is not a mode](DYNDB156.md)
- [DYNDB132: A key part cannot be null](DYNDB132.md)
- [DateTime Kind Guide](../../core-features/datetime-kind-guide.md)
