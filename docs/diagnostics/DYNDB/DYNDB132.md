# DYNDB132: A key part cannot be null

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB132` |
| Severity | Error |

## Message

`Key part '{0}' of type '{1}' in the key '{2}' cannot be null`

## Description

A key is built from its parts, and an item cannot be addressed by a part that is missing. The generated `Keys` builders and the typed `Get`, `Update` and `Delete` overloads take each part as a parameter. A nullable part in the places below generated code that did not compile (`int??` parameters, `string.IsNullOrWhiteSpace(int?)`, `.Value` on a non-nullable parameter), so the build failed with errors in generated files. The generator now reports this diagnostic on the property and does not generate code for the entity until the part is not nullable.

The diagnostic is reported for:

- a `[PartitionKey]` or `[SortKey]` property of a nullable value type (`int?`, `long?`, `decimal?`, `double?`, `float?`, `bool?`, `Guid?`, `DateTime?`, `DateTimeOffset?`, `DateOnly?`, `TimeOnly?`, `char?`, `TimeSpan?` and an enum that can be null). The message names the key property as both the part and the key.
- a nullable value type component of a `[Computed]` key, in a partition key, a sort key or an index key (`[GsiPartitionKey]`, `[GsiSortKey]`, `[LsiSortKey]`), with `Separator`, with a `Format` or with a format specifier. The message names the component property and the computed key.
- a `string?` component of a `[Computed]` partition key or sort key.

These shapes compiled before and are not reported: a `string?` partition key or sort key (with or without a `Prefix`), a `string?` component of a computed index key, a nullable value type as a bare index key, and a nullable property that is not part of any key. A nullable value type key with a `Prefix` is reported as [DYNDB129](DYNDB129.md) only.

## Example

The following code triggers this diagnostic:

```csharp skip
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("CUSTOMER#{CustomerId}")]
    public string Pk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public int? CustomerId { get; set; }
}
```

## Fix

Declare the part with the non-nullable type:

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    [Computed("CUSTOMER#{CustomerId}")]
    public string Pk { get; set; } = string.Empty;

    [Extracted("Pk", 0)]
    public int CustomerId { get; set; }
}
```

When the item can have no value for the part, store a default value such as `0` or `Guid.Empty`, or leave the part out of the key. The same applies to a bare key:

```csharp
[DynamoDbTable("Scores")]
public partial class Score
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public int Points { get; set; }
}
```

## See Also

- [DYNDB129](DYNDB129.md): Prefix is only supported on a string key
- [DYNDB130](DYNDB130.md): Format specifier is not supported on a TimeSpan key component
