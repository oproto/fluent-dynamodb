# DYNDB129: Prefix is not supported on a char or TimeSpan key
## Code & Severity
| Field | Value |
|-------|-------|
| Code | `DYNDB129` |
| Severity | Error |
## Message
`Key property '{0}' of type '{1}' cannot have a Prefix`
## Description
A key with a `Prefix` is written as the string `prefix#value`. The mapper reads a `char` property back from a single character and a `TimeSpan` property back from a tick count in an `N` attribute, so an item with a prefixed key could not be read back. A `TimeSpan` key is also stored as a number so that it sorts in time order. The `Prefix` setting of `[PartitionKey]` and `[SortKey]` is therefore rejected on `char`, `char?`, `TimeSpan` and `TimeSpan?` properties. The generator does not generate code for the entity until the setting is removed.
## Example
The following code triggers this diagnostic:
```csharp skip
[DynamoDbTable("Slots")]
public partial class Slot
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey(Prefix = "DUR")]
    [DynamoDbAttribute("sk")]
    public TimeSpan Duration { get; set; }
}
```
## Fix
Use the `TimeSpan` as the key without a prefix. It is stored as a number and sorts in time order, including negative values:
```csharp
[DynamoDbTable("Slots")]
public partial class Slot
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    public TimeSpan Duration { get; set; }
}
```
Alternatively build a string sort key from the value with `[Computed]` and `[Extracted]`. The `TimeSpan` component of that key is its tick count in decimal digits. The key is a string, so it sorts as text: `DUR#9` sorts after `DUR#10`, and negative values do not sort in time order. Use a bare `TimeSpan` key when the order matters.
```csharp
[DynamoDbTable("Slots")]
public partial class Slot
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [SortKey]
    [DynamoDbAttribute("sk")]
    [Computed("DUR#{Duration}")]
    public string Sk { get; set; } = string.Empty;
    [Extracted("Sk", 0)]
    public TimeSpan Duration { get; set; }
}
```
