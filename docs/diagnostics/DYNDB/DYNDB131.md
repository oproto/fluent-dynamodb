# DYNDB131: Property is not read by the generated stream mapper

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB131` |
| Severity | Warning |

## Message

`Property '{0}' of entity '{1}' (type '{2}') is not read by the generated stream mapper: {3}`

## Description
The stream mapper of an entity with `[GenerateStreamConversion]` reads a DynamoDB Streams image without a blob provider. A property whose conversion needs one is not read: it keeps the value that the entity constructor gives it, and the generated `FromDynamoDbStream` has a comment that names the property. The generator still generates the entity, the entity mapper and the stream mapper.
The reason in the message is one of:
| Reason | Property |
|--------|----------|
| `[BlobStorage]` loads the value from a blob provider with an asynchronous read | `BlobData<T>` with `[BlobStorage]` |
| A `GeoLocation` is read when the geospatial package is referenced | `GeoLocation` in a project without that package |
| The list or set element type has no stream conversion | `List<Color>`, `List<int?>`, `HashSet<Guid>` |
| A collection of this type has no stream conversion | `string[]`, `IReadOnlyDictionary<,>` |
| A format string on a property of this type has no stream conversion | `bool` or `byte[]` with `Format` |
| A format string on an enum is written as formatted text that has no stream conversion | an enum with `Format = "D"`, `"X"` or another format |
| `[Encrypted]` is read for a string, number, bool, date and time, `TimeSpan`, `char`, `Guid`, `Ulid`, enum and `byte[]` property only | `[Encrypted]` collection |
| `[TimeToLive]` is read for a `DateTime` or `DateTimeOffset` property only | `[TimeToLive]` on another type |
The stream mapper reads every other type, including a nested `[DynamoDbMap]` entity, a list of nested entities, a `Dictionary<string, T>`, a `[JsonBlob]`, a `GeoLocation` and the dynamic fields. See [Stream Conversion](../../advanced-topics/StreamConversion.md) for the table.
## Example
The following code triggers this diagnostic for `Attachment`:
```csharp
[DynamoDbTable("Accounts")]
[GenerateStreamConversion]
public partial class Account
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Pk { get; set; } = string.Empty;
    [DynamoDbAttribute("attachment")]
    [BlobStorage]
    public BlobData<string>? Attachment { get; set; }
}
```
## Fix
Pick one of:
- Read the property from the image yourself after `FromDynamoDbStream`:
  ```csharp skip
  var account = Account.FromDynamoDbStream(image);
  if (image.TryGetValue("attachment", out var attachment) && attachment.S != null)
  {
      var reference = attachment.S; // the blob reference; load the blob with your blob provider
  }
  ```
- Read the item with a `Get` and the entity mapper (`FromDynamoDbAsync` with a blob provider), which loads `[BlobStorage]` properties.
- Change the property to a type that the stream mapper reads, for example a flat set of attributes on the entity.
- Remove `[GenerateStreamConversion]` if you do not use the stream mapper.
To silence the warning for one property, suppress `DYNDB131` where you have decided that the property is not needed in stream handlers.
