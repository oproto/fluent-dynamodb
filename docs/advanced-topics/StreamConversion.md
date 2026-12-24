---
title: "Stream Conversion"
category: "advanced-topics"
order: 9
keywords: ["streams", "GenerateStreamConversion", "FromDynamoDbStream", "lambda", "DynamoDBEvent", "encrypted", "discriminator", "nested", "JsonBlob", "options", "DYNDB131"]
related: ["Discriminators.md", "FieldLevelSecurity.md", "../diagnostics/DYNDB/DYNDB131.md", "../core-features/EntityDefinition.md"]
---

[Documentation](../README.md) > [Advanced Topics](README.md) > Stream Conversion

# Stream Conversion

---

`[GenerateStreamConversion]` makes the source generator write methods that turn the image of a DynamoDB Streams record (the `Dictionary<string, DynamoDBEvent.AttributeValue>` of `Amazon.Lambda.DynamoDBEvents`) into your entity. The stream mapper reads each property from the same attribute member, in the same text form, as the entity mapper writes it. A value that `table.Users.Put(user)` stored is the value that `FromDynamoDbStream` reads back.

## Basic Usage

The attribute needs a reference to `Amazon.Lambda.DynamoDBEvents` (3.1.1 or later). The `Oproto.FluentDynamoDb.Streams` package adds the `Process<T>()` pipeline.

```csharp
using Oproto.FluentDynamoDb.Attributes;

[DynamoDbTable("Users")]
[GenerateStreamConversion]
public partial class User
{
    [PartitionKey(Prefix = "USER")]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [DynamoDbAttribute("created")]
    public DateTime Created { get; set; }

    [DynamoDbAttribute("tags")]
    public List<string> Tags { get; set; } = new();
}
```

The generator adds two static methods to the entity:

| Method | Returns |
|--------|---------|
| `FromDynamoDbStream(Dictionary<string, DynamoDBEvent.AttributeValue>? item)` | The entity, or `null` for a `null` image |
| `FromStreamImage(DynamoDBEvent.StreamRecord streamRecord, bool useNewImage)` | The entity of the new or the old image |

```csharp skip
// In a Lambda handler
public async Task Handler(DynamoDBEvent dynamoEvent)
{
    foreach (var record in dynamoEvent.Records)
    {
        // Direct use
        var oldUser = User.FromStreamImage(record.Dynamodb, useNewImage: false);
        var newUser = User.FromStreamImage(record.Dynamodb, useNewImage: true);

        // Pipeline of the Streams package
        await record.Process<User>()
            .OnInsert(async (_, user) => await Welcome(user))
            .ProcessAsync();
    }
}
```

## Supported Property Types

Each row names the member of the attribute value that the stream mapper reads. A nullable form (`int?`) is read like the plain type. An attribute that is missing from the image, or that holds `NULL`, leaves the property at the value that the entity constructor gives it.

| Property type | Read from | Notes |
|---------------|-----------|-------|
| `string` | `S` | |
| `int`, `long`, `short`, `byte`, `sbyte`, `ushort`, `uint`, `ulong`, `float`, `double`, `decimal` | `N` | Parsed in the invariant culture. A text such as `3,5` fails with `FormatException` and never reads as 35. |
| `bool` | `BOOL` | |
| `byte[]` | `B` | |
| `DateTime` | `S` | ISO 8601 round-trip text. The declared `DateTimeKind` is applied, as for the entity mapper. |
| `DateTimeOffset`, `DateOnly`, `TimeOnly` | `S` | ISO 8601 round-trip text, invariant culture |
| `TimeSpan` | `N` | The tick count |
| `char` | `S` | One character |
| `Guid`, `Ulid` | `S` | |
| Enums | `S` | The name of the value (a number text such as `1` also reads). A `Format` on an enum is not read, see [Properties That Are Not Read](#properties-that-are-not-read) |
| A property with `Format = "..."` on a number, `DateTime`, `DateTimeOffset`, `DateOnly` or `TimeOnly` | `S` | Parsed with that format in the invariant culture. A text that does not match throws `DynamoDbMappingException`, and for a `[Sensitive]` property a `FormatException` that does not hold the value. |
| `[TimeToLive]` `DateTime` or `DateTimeOffset` | `N` | Unix epoch seconds |
| `List<T>` | `L` | `T` is `string`, a number, `bool`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, `char`, `Guid`, `Ulid` or `byte[]`. A `DateTime` element is read with the declared `DateTimeKind` and `Format` of the property, as the entity mapper reads it. |
| `IList<T>`, `ICollection<T>`, `IEnumerable<T>`, `IReadOnlyList<T>`, `IReadOnlyCollection<T>` | `L` | As `List<T>`. The stream mapper builds a `List<T>` for them, as the entity mapper does |
| `HashSet<string>`, `ISet<string>`, `IReadOnlySet<string>` | `SS` | As `HashSet<string>` |
| `HashSet<T>` of a number | `NS` | |
| `HashSet<byte[]>` | `BS` | |
| `Dictionary<string, string>` | `M` | A value that is not a string is skipped |
| `[DynamoDbMap]` nested entity, `List<T>` of nested entities with `[DynamoDbMap]` | `M`, `L` of `M` | Read with the code of the entity mapper, see [Nested Entities, JSON Blobs and the Options of the Table](#nested-entities-json-blobs-and-the-options-of-the-table) |
| `Dictionary<string, T>` of a number, `bool`, `char`, `Guid`, date and time type, `TimeSpan`, enum or `byte[]`, `Dictionary<string, object>`, `Dictionary<string, AttributeValue>` | `M` | As for the entity mapper |
| `[JsonBlob]` | `S` | Deserialized with the JSON serializer of the options |
| `GeoLocation` | `S`, and the latitude and longitude attributes with coordinate storage | Needs the `Oproto.FluentDynamoDb.Geospatial` package, as for the entity mapper |
| `[EnableDynamicFields]` | every attribute that no property maps | Captured into `DynamicFields`, as for the entity mapper |
| `[Computed]` key | `S` | Read as the stored string |
| `[Extracted]` properties | the computed key | Taken from the key text, as the entity mapper does |
| `[Encrypted]` string, number, `bool`, date and time types, `Guid`, `Ulid`, `TimeSpan`, `char`, enum, `byte[]` | `B` | `byte[]` is read as the decrypted bytes. See [Encrypted properties](#encrypted-properties) |


The key properties keep the stored text. A key declared with `Prefix = "USER"` reads as `USER#123`, as it does after a `Get`.

A constant key (`public string Sk => "PROFILE";`) has no setter, so the stream mapper does not assign it.

## Nested Entities, JSON Blobs and the Options of the Table

The entity mapper reads a nested `[DynamoDbMap]` entity, a list of nested entities, a dictionary of another value type than `string`, a `[JsonBlob]`, a `GeoLocation` and the dynamic fields from the SDK `AttributeValue`. The stream mapper converts the attributes that these properties need to the SDK `AttributeValue` and runs the same code on them, so a value reads the same from a stream image as from a `Get`. The conversion is generated into the entity; the `Oproto.FluentDynamoDb.Streams` package is not needed for it.

An entity with such a property (except dynamic fields) gets a second form of each mapper method that takes the `FluentDynamoDbOptions` of the table: the JSON serializer for a `[JsonBlob]`, and the logger for the nested reads. The methods without options stay and pass `null`.

```csharp
using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.SystemTextJson;

[DynamoDbEntity]
public partial class ShippingAddress
{
    [DynamoDbAttribute("street")]
    public string Street { get; set; } = string.Empty;

    [DynamoDbAttribute("floor")]
    public int Floor { get; set; }
}

public class ShopSettings
{
    public string Title { get; set; } = string.Empty;
    public int Revision { get; set; }
}

[DynamoDbTable("Shops")]
[GenerateStreamConversion]
public partial class Shop
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string ShopId { get; set; } = string.Empty;

    [DynamoDbMap]
    [DynamoDbAttribute("address")]
    public ShippingAddress Address { get; set; } = new();

    [DynamoDbAttribute("visits")]
    public Dictionary<string, int> Visits { get; set; } = new();

    [JsonBlob]
    [DynamoDbAttribute("settings")]
    public ShopSettings? Settings { get; set; }
}

public static class ShopStreamReader
{
    public static Shop? Read(DynamoDBEvent.StreamRecord streamRecord)
    {
        var options = new FluentDynamoDbOptions().WithSystemTextJson();

        // The options carry the JSON serializer of the [JsonBlob]
        return Shop.FromStreamImage(streamRecord, useNewImage: true, options);
    }
}
```

| Method | Returns |
|--------|---------|
| `FromDynamoDbStream(Dictionary<string, DynamoDBEvent.AttributeValue>? item, FluentDynamoDbOptions? options)` | The entity, or `null` for a `null` image |
| `FromStreamImage(DynamoDBEvent.StreamRecord streamRecord, bool useNewImage, FluentDynamoDbOptions? options)` | The entity of the new or the old image |
| `FromDynamoDbStreamAsync(item, IFieldEncryptor? fieldEncryptor, FluentDynamoDbOptions? options, CancellationToken cancellationToken = default)` | An entity that also has an `[Encrypted]` property |
| `FromStreamImageAsync(streamRecord, useNewImage, IFieldEncryptor? fieldEncryptor, FluentDynamoDbOptions? options, CancellationToken cancellationToken = default)` | An entity that also has an `[Encrypted]` property |

- Without options, a `[JsonBlob]` attribute in the image throws an `InvalidOperationException` that asks for a JSON serializer, as `FromDynamoDb` does. Nested entities, lists of them and dictionaries are read without options.
- An attribute that is missing from the image, or that holds `NULL`, leaves the property at the value that the entity constructor gives it, as for the entity mapper.
- A value that does not convert throws `DynamoDbMappingException`, as for the entity mapper. For a `[Sensitive]` property, and for a `[Sensitive]` member of a nested entity, the exception, the log text and the logged exception hold neither the stored value nor the message of the failed parse.
- An entity without such a property has the methods of the sections above only.

The `Process<T>()` pipeline passes the options that you give it with `WithOptions`, on the processor of `Process<T>()`, on the `DiscriminatorStreamProcessorBuilder` (the default for every `For<T>()`) or on one `For<T>()` registration (it wins over the builder). An entity without the second form of the methods is read as before and the options are not used.

```csharp skip
await record.Process<Shop>()
    .WithOptions(options)
    .OnInsert(async (_, shop) => await Handle(shop))
    .ProcessAsync();

await table.OnStream(record)
    .WithOptions(options)
    .For<Shop>().OnInsert(async (_, shop) => await Handle(shop))
    .ProcessAsync();
```

Without `WithOptions`, an image that holds the `[JsonBlob]` attribute fails with a `StreamDeserializationException`; the `InvalidOperationException` in its exception chain asks for a JSON serializer.

## Properties That Are Not Read

A property whose conversion has no stream form is not read. The generator reports each such property in the table below, except `[RelatedEntity]`, with [DYNDB131](../diagnostics/DYNDB/DYNDB131.md) (a warning). The generated code does not read it, says so in a comment, and the property keeps its default value. `[RelatedEntity]` is an explicit skip without a diagnostic: it is not a stored attribute, and a stream record is one item.

| Property | Why it is not read |
|----------|--------------------|
| `[BlobStorage]` (`BlobData<T>`) | Loads the value from a blob provider with an asynchronous read |
| `GeoLocation` in a project that does not reference the geospatial package | The decoding is not generated |
| A list or set of another element type (enums, nested types, nullable value types, sets of `Guid`) | No stream conversion |
| `string[]` and other collection types | Use `List<T>` or `HashSet<T>` |
| A `Format` on `bool` or `byte[]` | No format parse |
| A `Format` on an enum | The entity mapper writes the formatted text (`D` the number, `G` the name, `F` the name or the flag names) and reads those three back. The stream mapper reads none of them and reports the property, whatever the format. Remove the `Format`: the name of the value is stored and read |
| `[Encrypted]` collection | A collection has no single value to decrypt, and the entity mapper does not encrypt one either |
| `[RelatedEntity]` | A stream record is one item |

To read such a property, read it from the image yourself after `FromDynamoDbStream`. For a `[BlobStorage]` property, load the blob with the entity mapper (`FromDynamoDbAsync` with a blob provider) from an item that you read with a `Get`.

## Encrypted Properties

An entity with an `[Encrypted]` property gets asynchronous methods, because `IFieldEncryptor` is asynchronous. They are the stream counterpart of `FromDynamoDbAsync`:

| Method | Returns |
|--------|---------|
| `FromDynamoDbStreamAsync(Dictionary<string, DynamoDBEvent.AttributeValue>? item, IFieldEncryptor? fieldEncryptor = null, CancellationToken cancellationToken = default)` | `Task<TEntity?>` |
| `FromStreamImageAsync(DynamoDBEvent.StreamRecord streamRecord, bool useNewImage, IFieldEncryptor? fieldEncryptor = null, CancellationToken cancellationToken = default)` | `Task<TEntity?>` |

```csharp skip
var user = await User.FromDynamoDbStreamAsync(record.Dynamodb.NewImage, fieldEncryptor);
```

- The encrypted property is stored as the ciphertext in `B`. The method decrypts it with the key alias and cache time of the property, and reads the plaintext as the entity mapper does: in the invariant text form, or for a property that declares a `Format` as the text of the `Format` first and then in the invariant text form ([A `Format` on an Encrypted Property](../core-features/encryption-guide.md#a-format-on-an-encrypted-property)).
- The context id is the ambient `DynamoDbOperationContext.EncryptionContextId`, set in the same async flow before the call.
- An image that holds the encrypted attribute needs an encryptor. Without one, the method throws `InvalidOperationException`.
- A failure after the decrypt does not carry the value: a failed or cancelled decrypt throws a `FormatException` or an `OperationCanceledException` that names the property (and the type of the encryptor's exception), a text that does not parse throws a `FormatException` that names the property and the type, and a property setter that throws is replaced by a `FormatException` as well. None has an inner exception or `Data`.
- The synchronous `FromDynamoDbStream` and `FromStreamImage` of such an entity throw `NotSupportedException` that names the asynchronous method.

### The Process Pipeline

The `Process<T>()` pipeline of the Streams package prefers `FromStreamImageAsync`, then `FromDynamoDbStreamAsync`, and only then the synchronous methods. Call `WithFieldEncryptor` with the encryptor of the table: on the processor of `Process<T>()`, on the `DiscriminatorStreamProcessorBuilder` (the default for every `For<T>()`), or on one `For<T>()` registration (it wins over the builder). An entity without encrypted properties is read as before and the encryptor is not used. `WithFieldEncryptor` keeps the filters and handlers that are already registered, so the order of the calls does not matter.

```csharp
using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Streams.Extensions;

[DynamoDbTable("StreamSecrets", DiscriminatorProperty = "entity_type", DiscriminatorValue = "SECRET")]
[GenerateStreamConversion]
public partial class StreamSecret
{
    [PartitionKey] [DynamoDbAttribute("pk")] public string Pk { get; set; } = string.Empty;
    [Encrypted] [DynamoDbAttribute("secret")] public string Secret { get; set; } = string.Empty;
}

public static class SecretStreamHandler
{
    public static async Task HandleAsync(DynamoDBEvent.DynamodbStreamRecord record, IFieldEncryptor fieldEncryptor)
    {
        // One entity type
        await record.Process<StreamSecret>()
            .WithFieldEncryptor(fieldEncryptor)
            .OnInsert((_, secret) => Task.CompletedTask)
            .ProcessAsync();

        // Several entity types, routed by the discriminator
        await record.Process()
            .WithDiscriminator("entity_type")
            .WithFieldEncryptor(fieldEncryptor)
            .For<StreamSecret>("SECRET").OnInsert((_, secret) => Task.CompletedTask)
            .ProcessAsync();
    }
}
```

The context id is the ambient `DynamoDbOperationContext.EncryptionContextId`, set in the same async flow before `ProcessAsync`. Without an encryptor, the first record of such an entity fails with a `StreamDeserializationException` whose message says to call `WithFieldEncryptor(IFieldEncryptor)`, also for a record whose image has no encrypted attribute. The generated `table.OnStream(record)` returns the same builder, so `table.OnStream(record).WithFieldEncryptor(encryptor)` works too.

## Discriminators

When the entity has a discriminator (an explicit `DiscriminatorProperty` or one that is derived from a key prefix), the stream mapper checks the attribute of an item that holds it. An item that does not match throws `Oproto.FluentDynamoDb.Mapping.DiscriminatorMismatchException`, which names the entity type and the actual value. The generated `table.OnStream(record)` routes a record to the handler of its entity. See [Discriminators](Discriminators.md).

The stream mapper, the projection mapper, `table.OnStream(record).For<T>()` and the generated `MatchesEntity` of the entity match a pattern the same way:

| Pattern | Matches a value that |
|---------|----------------------|
| `ORDER` | equals `ORDER` |
| `ORDER#*` | starts with `ORDER#` |
| `*#ORDER` | ends with `#ORDER` |
| `*#ORDER#*` | contains `#ORDER#` |
| `INVOICE#*#LINE#*` (a wildcard between two parts) | starts with `INVOICE#` and has `#LINE#` after it |

With an inner wildcard the literal parts appear in the order of the pattern and do not overlap each other. `INVOICE#INV-1#LINE#2` and `INVOICE##LINE#1` match `INVOICE#*#LINE#*`, and `INVOICE#LINE#1` does not, because `#LINE#` would reuse the `#` of `INVOICE#`. A part that is also written inside the first part has text on both sides: `EMPLOYEE#*#` matches `EMPLOYEE#abc#` and does not match `EMPLOYEE##`, and `A*A` does not match `AA`. The first part is a prefix unless the pattern starts with `*`, and a pattern that ends with a literal needs a key that ends with that literal (`USER#*#PROFILE` does not match `USER#42#PROFILE#BACKUP`). Text is compared by its characters (ordinal), in every culture. The rules are the same in all four places, and [Discriminator Pattern Matching](../reference/DiscriminatorPatternMatching.md) is the specification with pattern and key examples that the tests run.

## Related Documentation

- [Discriminators](Discriminators.md)
- [Field-Level Security](FieldLevelSecurity.md)
- [DYNDB131](../diagnostics/DYNDB/DYNDB131.md)
