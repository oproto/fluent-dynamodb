# DYNDB156: DateTimeEnforcement value is not a mode
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `DYNDB156` |
| Severity | Error |
## Message
`DateTimeEnforcement on {0} is not Lenient, Declared or Strict`
`{0}` names the declaration that carries the argument: `property 'Created' of 'Order'`, `entity 'Order'` or `key component 'Day' of 'Slot'`. The message does not repeat the value. The error is reported on the argument.
## Description
The `DateTimeEnforcement` argument of `[DynamoDbAttribute]`, `[DynamoDbTable]`, `[DynamoDbEntity]` and `[Extracted]` takes one of the members `Lenient`, `Declared` and `Strict` of `Oproto.FluentDynamoDb.Attributes.DateTimeEnforcement`. A number that is not one of them, such as `(DateTimeEnforcement)99`, compiles in C# and would silently mean `Lenient`, the opposite of what the author wrote. The generator reports it in every mode, even when the argument would be `Lenient`.
The generator reads the argument as a constant through the compiler's semantic model, so `DateTimeEnforcement.Strict`, a `using static` member, a `const` field and a cast of a constant such as `(DateTimeEnforcement)2` are all valid. An argument that is not a constant is reported by [DYNDB159](DYNDB159.md).
The setting never changes the generated code or the run-time behavior in this version. `Declared` adds build warnings ([DYNDB148](DYNDB148.md), [DYNDB150](DYNDB150.md), [DYNDB152](DYNDB152.md), [DYNDB154](DYNDB154.md), [DYNDB155](DYNDB155.md)); an invalid value is still this error.
## Example
The following code triggers this diagnostic:
```csharp skip
[DynamoDbTable("Events", DateTimeEnforcement = (DateTimeEnforcement)99)]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
}
```
## Fix
Use one of the three members:
```csharp
[DynamoDbTable("Events", DateTimeEnforcement = DateTimeEnforcement.Declared)]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;
}
```
## See Also
- [DYNDB157: DateTimeEnforcement has no effect on this property](DYNDB157.md)
- [DYNDB159: Attribute argument cannot be read as a constant](DYNDB159.md)
- [DateTime Kind Guide](../../core-features/datetime-kind-guide.md)
