# DYNDB134: Map or list element type is not supported

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB134` |
| Severity | Error |

## Message

`Property '{0}' has type '{1}' and {2}`

`{2}` is one of:

- `the key of a map must be a string`
- `the value of a map must be a string, a number, a bool, a date or time, a Guid, an enum, a byte array or an AttributeValue`
- `a list element must be a string, a number, a bool, a date or time, a Guid, an enum or a byte array`
- `a nullable element or value is not supported`

## Description

A `Dictionary` property is stored as a DynamoDB map and a `List<T>` property as a list. The generated mapper converts a map whose key is a `string` and whose value is a `string`, `object`, `AttributeValue`, number, `bool`, `char`, `Guid`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, enum or `byte[]`, and a list whose element is one of those types. A `Dictionary<int, string>`, a `Dictionary<string, Address>`, a `Dictionary<string, List<string>>`, a `List<Dictionary<string, string>>`, a `List<List<string>>`, a `List<Uri>` and a nullable element or value (`List<int?>`, `Dictionary<string, int?>`) have no conversion. The generated code for them did not compile (`CS0117`, `CS1503`, `CS0029`). The generator now reports this diagnostic on the property and does not generate code for the entity.

A `List<T>` of nested entities marked `[DynamoDbMap]` is not reported. A nested entity without `[DynamoDbMap]` is [DYNDB135](DYNDB135.md). A property marked `[JsonBlob]`, `[BlobStorage]`, `[TimeToLive]` or `[Encrypted]` is checked by its own rules, and a property without a `[DynamoDbAttribute]` is not read or written by the mapper.

## Example

The following code triggers this diagnostic:

```csharp skip
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("quantities")]
    public List<int?> Quantities { get; set; } = new();

    [DynamoDbAttribute("codes")]
    public Dictionary<int, string> Codes { get; set; } = new();
}
```

## Fix

Use a supported key, value or element type:

```csharp
[DynamoDbTable("Orders")]
public partial class Order
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string OrderId { get; set; } = string.Empty;

    [DynamoDbAttribute("quantities")]
    public List<int> Quantities { get; set; } = new();

    [DynamoDbAttribute("codes")]
    public Dictionary<string, string> Codes { get; set; } = new();
}
```

For a structured value, declare a nested type marked `[DynamoDbEntity]` and mark the property `[DynamoDbMap]`. To store any shape without a mapping, mark the property `[JsonBlob]`.

## See Also

- [Advanced Types](../../advanced-topics/AdvancedTypes.md#maps)
- [DYNDB135](DYNDB135.md): Nested entity property requires [DynamoDbMap]
- [DYNDB009](DYNDB009.md): Unsupported property type
