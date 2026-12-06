# DYNDB130: Format specifier is not supported on a TimeSpan key component

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB130` |
| Severity | Error |

## Message

`Computed key property '{0}' cannot have a format specifier on its TimeSpan component '{1}'`

## Description

A `TimeSpan` component of a computed key is written as its tick count in invariant decimal digits, and `Keys.Extract*Components` and an `[Extracted]` property read a tick count back. A format specifier on the placeholder of the component, such as `{Duration:c}`, `{Duration:g}` or `{Duration:G}`, writes another text (`01:30:00.1234567`) that these reads cannot parse: they throw `FormatException`. The specifier is therefore rejected on a `TimeSpan` component. The error is reported for the computed property, and the generator still generates the other code of the entity.

## Example

The following code triggers this diagnostic:

```csharp skip
[DynamoDbTable("Slots")]
public partial class Slot
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("G#{Duration:c}#M#{Marker}")]
    public string Pk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public TimeSpan Duration { get; set; }

    [Extracted("Pk", 1)]
    public string Marker { get; set; } = string.Empty;
}
```

## Fix

Remove the specifier. The component is written as its tick count and read back exactly:

```csharp
[DynamoDbTable("Slots")]
public partial class Slot
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("G#{Duration}#M#{Marker}")]
    public string Pk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public TimeSpan Duration { get; set; }

    [Extracted("Pk", 1)]
    public string Marker { get; set; } = string.Empty;
}
```

The key is a string, so it sorts as text (`DUR#9` sorts after `DUR#10`, and negative values do not sort in time order). Use a bare `TimeSpan` key when the order matters. If you need a readable text form, store a `string` property and convert it in your own code.

## See Also

- [DYNDB128](DYNDB128.md): Format is not supported for char and TimeSpan
- [DYNDB129](DYNDB129.md): Prefix is not supported on a char or TimeSpan key
