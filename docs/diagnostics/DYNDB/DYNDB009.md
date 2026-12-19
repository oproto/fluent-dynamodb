# DYNDB009: Unsupported property type

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB009` |
| Severity | Error |

## Message

`Property '{0}' has type '{1}' which is not supported for DynamoDB mapping`

## Description

Only certain .NET types can be automatically mapped to DynamoDB attribute values. The source generator supports primitive types (including `char`), DateTime, DateOnly, TimeOnly, TimeSpan, collections (List, HashSet, Dictionary), and types marked with [DynamoDbEntity]. Types that cannot be serialized to a DynamoDB AttributeValue are rejected.

A property with a `[DynamoDbAttribute]` name that has an unsupported type stops generation for the entity: the generator reports this error and writes no code for it, instead of code that does not compile. The types that are reported this way include arrays other than `byte[]` (use `List<T>`; a `byte[]` is a Binary attribute), `Uri`, `object` and a class that is not marked `[DynamoDbEntity]`. A property without a `[DynamoDbAttribute]` is not read or written by the mapper, so its type is not checked and this error is not reported for it. A `char` is stored as a one-character string and a `TimeSpan` as its tick count in a number, see [`char` and `TimeSpan` Properties](../../core-features/EntityDefinition.md#char-and-timespan-properties).

## Example

The following code triggers this diagnostic:

```csharp
[DynamoDbTable("Events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("callback")]
    public Action<string> Callback { get; set; } = _ => { };
}
```

## Fix

The corrected version:

```csharp
[DynamoDbTable("Events")]
public partial class Event
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("callbackUrl")]
    public string CallbackUrl { get; set; } = string.Empty;
}
```
