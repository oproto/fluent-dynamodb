# DYNDB140: [BlobStorage] cannot be combined with [Encrypted]

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB140` |
| Severity | Error |

## Message

`Property '{0}' combines [BlobStorage] and [Encrypted], which is not supported`

## Description

A `[BlobStorage]` property keeps the content in an external blob store, such as S3, and stores only a reference in the DynamoDB item. `[Encrypted]` encrypts the value that is stored in the item. Encrypting the blob content before the upload is not implemented, so the combination has no defined meaning. The generated mapper could not read the property back (`CS0117`: `BlobData<T>` has no `Parse` method) and wrote the text of the `BlobData` object instead of the reference.

The generator reports this diagnostic on the property and does not generate code for the entity. Every shape that has both attributes is reported: `BlobData<byte[]>`, `BlobData<string>`, a `[JsonBlob]` `BlobData<T>`, a named provider (`Provider = "images"`) and `LazyLoad = true`. A property without a `[DynamoDbAttribute]` is not read or written by the mapper and is not reported.

## Example

The following code triggers this diagnostic:

```csharp skip
[DynamoDbTable("Documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string DocumentId { get; set; } = string.Empty;

    [BlobStorage]
    [Encrypted]
    [DynamoDbAttribute("body")]
    public BlobData<byte[]>? Body { get; set; }
}
```

## Fix

Keep `[BlobStorage]` and let the blob provider encrypt the content, for example with S3 server-side encryption. `[Sensitive]` keeps the reference out of the logs:

```csharp
[DynamoDbTable("Documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string DocumentId { get; set; } = string.Empty;

    [BlobStorage]
    [Sensitive]
    [DynamoDbAttribute("body")]
    public BlobData<byte[]>? Body { get; set; }
}
```

To encrypt a value with `IFieldEncryptor`, use `[Encrypted]` on a property that is stored in the item. A `byte[]` property is stored as Binary and encrypted as its raw bytes:

```csharp
[DynamoDbTable("Documents")]
public partial class Document
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string DocumentId { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("body")]
    public byte[]? Body { get; set; }
}
```

## See Also

- [Field-Level Security](../../advanced-topics/FieldLevelSecurity.md)
- [Advanced Types](../../advanced-topics/AdvancedTypes.md)
- [DYNDB133](DYNDB133.md): [Encrypted] is not supported on this property type
