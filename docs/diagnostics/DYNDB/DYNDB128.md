# DYNDB128: Format is not supported for char and TimeSpan
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `DYNDB128` |
| Severity | Error |
## Message
`Property '{0}' of type '{1}' does not support a Format string`
## Description
A `char` property is stored as a one-character string (`S`) and a `TimeSpan` property is stored as its tick count (`N`). Neither has a configurable text format, so the `Format` setting of `[DynamoDbAttribute]` is rejected on `char`, `char?`, `TimeSpan` and `TimeSpan?` properties. The generator does not generate code for the entity until the setting is removed.
## Example
The following code triggers this diagnostic:
```csharp skip
[DynamoDbTable("Jobs")]
public partial class Job
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("duration", Format = "c")]
    public TimeSpan Duration { get; set; }
}
```
## Fix
Remove the `Format` setting. The value is stored as a number of ticks and read back exactly:
```csharp
[DynamoDbTable("Jobs")]
public partial class Job
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("duration")]
    public TimeSpan Duration { get; set; }
}
```
If you need a readable text form, store a `string` property and convert in your own code.
