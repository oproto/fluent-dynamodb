# DYNDB129: Prefix is only supported on a string key

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB129` |
| Severity | Error |

## Message

`Key property '{0}' of type '{1}' cannot have a Prefix because only a string key can`

## Description

A key with a `Prefix` is written as the string `prefix#value`. The mapper reads a typed key property back from its typed attribute form (`int.Parse` of an `N` attribute, a `bool` from a `BOOL` attribute, a `Guid`, `DateTime` or enum from a string that holds only the value, a `TimeSpan` from a tick count, a `char` from one character), so an item with a prefixed typed key could not be read back: `FromDynamoDb` and every typed `GetItemAsync` threw `DynamoDbMappingException`, and a `bool` key read back as `false`. `CreateTableAsync` also declared the key as `N` for a number type while the item stored an `S`, so the `Put` failed.

The `Prefix` setting of `[PartitionKey]` and `[SortKey]` is therefore rejected on every property that is not a `string`: `int`, `long`, `decimal`, `double`, `float`, `bool`, `Guid`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, enums, `char`, `TimeSpan`, their nullable forms and any other type. The generator does not generate code for the entity until the setting is removed. The setting stays valid on `string` and `string?` properties. Index key attributes (`[GsiPartitionKey]`, `[GsiSortKey]`, `[LsiSortKey]`) have no `Prefix` setting.

## Example

The following code triggers this diagnostic:

```csharp skip
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey(Prefix = "CUSTOMER")]
    [DynamoDbAttribute("pk")]
    public int CustomerId { get; set; }

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}
```

## Fix

Use the typed property as the key without a prefix. An `int` is stored as a number, a `TimeSpan` as a number that sorts in time order, and the generated accessors take the native type:

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public int CustomerId { get; set; }

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}
```

Alternatively build a string key from the value with `[Computed]` and `[Extracted]`, and put the prefix in the format. The key is a string, so it sorts as text:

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

    [SortKey]
    [DynamoDbAttribute("sk")]
    public string Sk { get; set; } = string.Empty;
}
```

`Order.Keys.Pk(42)` returns `CUSTOMER#42`, and `Order.Keys.ExtractPkComponents(...)` returns the `int`.

An item that was written with a prefixed typed key under an older version cannot be read as that entity. Read its raw attributes, write the item under the new key and delete the old item.

## See Also

- [DYNDB128](DYNDB128.md): Format is not supported for char and TimeSpan
- [DYNDB130](DYNDB130.md): Format specifier is not supported on a TimeSpan key component
