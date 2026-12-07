# DYNDB133: [Encrypted] is not supported on this property type

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB133` |
| Severity | Error |

## Message

`Property '{0}' with type '{1}' is marked [Encrypted] but is {2}; only a single value can be encrypted`

`{2}` is one of `a collection`, `a map`, `a nested entity`, `a GeoLocation` or `a JSON blob`.

## Description

`[Encrypted]` encrypts one value per property: the text of the value (see [The Text of an Encrypted Value](../../core-features/encryption-guide.md#the-text-of-an-encrypted-value)) or, for a `byte[]`, its raw bytes. A collection, a map, a nested entity, a `GeoLocation` and a JSON blob have no single text. The generated reader for these entities did not compile (`CS0117` for `Parse`, `CS1525`), so no application that had such a property could run, and no data was stored or lost. The generated writer would have used `ToString()` (the type name for a collection), but the entity could not compile. The generator now reports this diagnostic on the property and does not generate code for the entity.

The diagnostic is reported for an `[Encrypted]` property that is:

- an array other than `byte[]`, or any type that implements `IEnumerable` except `string`: `List<T>`, `HashSet<T>`, `string[]`, `List<byte[]>`, `List<Address>` (a collection)
- a `Dictionary<string, T>` or another dictionary (a map)
- a type marked `[DynamoDbEntity]` or `[DynamoDbTable]`, or a property marked `[DynamoDbMap]` (a nested entity)
- a `GeoLocation`
- marked `[JsonBlob]`

These shapes are supported and not reported: `string`, the number types, `bool`, `Guid`, `char`, `TimeSpan`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, an enum and a nullable of each, and `byte[]`.

A property without a `[DynamoDbAttribute]` is not read or written by the mapper and is not reported.

## Example

The following code triggers this diagnostic:

```csharp skip
[DynamoDbTable("Patients")]
public partial class Patient
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PatientId { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("allergies")]
    public List<string> Allergies { get; set; } = new();
}
```

## Fix

Encrypt one property per value:

```csharp
[DynamoDbTable("Patients")]
public partial class Patient
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PatientId { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("primary_allergy")]
    public string? PrimaryAllergy { get; set; }
}
```

To protect a whole collection or object, serialize it to one string (for example JSON) in your own code and keep that string in an `[Encrypted]` `string` property, or put the data in a `byte[]` property marked `[Encrypted]`.

## See Also

- [Encryption Guide](../../core-features/encryption-guide.md)
- [DYNDB132](DYNDB132.md): A key part cannot be null
