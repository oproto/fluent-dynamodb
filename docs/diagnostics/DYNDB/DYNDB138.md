# DYNDB138: Format is not supported on this enum

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB138` |
| Severity | Error |

## Message

`Property '{0}' has Format '{1}', which cannot be read back for an enum; use G, F or D`

## Description

An enum with `[DynamoDbAttribute(Format = "...")]` is stored as the formatted text. The formats `G` (the member name), `F` (the name, or the flag names) and `D` (the number) are read back with `Enum.Parse`. The format `X` (hexadecimal) and any other format cannot be reversed, and a hexadecimal text that has only digits would read as a different value. Before this diagnostic the generated read assigned the string to the enum property and did not compile (`CS0029`). The generator now reports this diagnostic on the property and does not generate code for the entity.

`Format` on a `List<enum>` is not applied, so it is not reported.

## Example

The following code triggers this diagnostic:

```csharp skip
public enum Status { Pending = 1, Active = 2 }

[DynamoDbTable("Accounts")]
public partial class Account
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;

    [DynamoDbAttribute("status", Format = "X")]
    public Status Status { get; set; }
}
```

## Fix

Use `D` (the number), `G` (the name) or `F`, or remove the `Format`:

```csharp
public enum Status { Pending = 1, Active = 2 }

[DynamoDbTable("Accounts")]
public partial class Account
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string AccountId { get; set; } = string.Empty;

    [DynamoDbAttribute("status", Format = "D")]
    public Status Status { get; set; }
}
```

## See Also

- [Entity Definition: Enum Format](../../core-features/EntityDefinition.md#enum-format)
