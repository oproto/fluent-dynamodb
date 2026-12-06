# DYNDB131: Property is not read by the generated stream mapper

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB131` |
| Severity | Warning |

## Message

`Property '{0}' of entity '{1}' (type '{2}') is not read by the generated stream mapper: {3}`

## Description

The stream mapper of an entity with `[GenerateStreamConversion]` reads a DynamoDB Streams image without the table options, a blob provider or the SDK mappers of nested types. A property whose conversion needs one of them is not read: it keeps the value that the entity constructor gives it, and the generated `FromDynamoDbStream` has a comment that names the property. The generator still generates the entity, the entity mapper and the stream mapper.

The reason in the message is one of:

| Reason | Property |
|--------|----------|
| `[JsonBlob]` needs the JSON serializer of the table options | `[JsonBlob]` |
| `[BlobStorage]` needs a blob provider | `BlobData<T>` with `[BlobStorage]` |
| A `GeoLocation` is stored by the geospatial mapper | `GeoLocation` |
| Only a `Dictionary<string, string>` map is read | `[DynamoDbMap]` nested entity, `Dictionary<string, T>` of another `T` |
| A list of nested entities is converted with the SDK attribute value | `List<T>` with `[DynamoDbMap]` |
| The list or set element type has no stream conversion | `List<Color>`, `List<int?>`, `HashSet<Guid>` |
| A collection of this type has no stream conversion | `string[]`, `IReadOnlyDictionary<,>` |
| A format string on a property of this type has no stream conversion | `bool` or `byte[]` with `Format` |
| A format string on an enum is written as formatted text that has no stream conversion | an enum with `Format = "D"`, `"X"` or another format |
| `[Encrypted]` is read for a string, number, bool, date and time, `TimeSpan`, `char`, `Guid`, `Ulid` and enum property only | `[Encrypted]` `byte[]` or collection |
| `[TimeToLive]` is read for a `DateTime` or `DateTimeOffset` property only | `[TimeToLive]` on another type |
| The dynamic fields are captured from the SDK attribute values | `[EnableDynamicFields]` (reported on the entity as `DynamicFields`) |

The stream mapper reads every other type. See [Stream Conversion](../../advanced-topics/StreamConversion.md) for the table.

## Example

The following code triggers this diagnostic for `Settings`:

```csharp
[DynamoDbTable("Accounts")]
[GenerateStreamConversion]
public partial class Account
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;

    [DynamoDbAttribute("settings")]
    [DynamoDbMap]
    public Settings Settings { get; set; } = new();
}

[DynamoDbEntity]
public partial class Settings
{
    [DynamoDbAttribute("theme")]
    public string Theme { get; set; } = string.Empty;
}
```

## Fix

Pick one of:

- Read the property from the image yourself after `FromDynamoDbStream`:

  ```csharp skip
  var account = Account.FromDynamoDbStream(image);
  if (image.TryGetValue("settings", out var settings) && settings.M != null)
  {
      account!.Settings = new Settings { Theme = settings.M["theme"].S };
  }
  ```

- Change the property to a type that the stream mapper reads, for example a flat set of attributes on the entity.
- Remove `[GenerateStreamConversion]` if you do not use the stream mapper.

To silence the warning for one property, suppress `DYNDB131` where you have decided that the property is not needed in stream handlers.
