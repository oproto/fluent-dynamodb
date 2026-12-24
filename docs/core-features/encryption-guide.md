# Encryption Guide

## Overview

Oproto.FluentDynamoDb supports field-level encryption for sensitive data using the `[Encrypted]` attribute. Encryption works on Put, Get, Query and in update expressions. An encrypted attribute cannot be compared in a key condition, a filter or a condition expression: see [Encrypted Properties in Expressions](#encrypted-properties-in-expressions). To search an encrypted `string` property by equality, add a blind index: see [Searchable Encryption](searchable-encryption.md).

## Setting Up IFieldEncryptor

### Interface Definition

```csharp
public interface IFieldEncryptor
{
    Task<byte[]> EncryptAsync(
        byte[] plaintext, 
        string fieldName, 
        FieldEncryptionContext context, 
        CancellationToken cancellationToken = default);
    
    Task<byte[]> DecryptAsync(
        byte[] ciphertext, 
        string fieldName, 
        FieldEncryptionContext context, 
        CancellationToken cancellationToken = default);
}
```

### Implementation Options

#### Option 1: AWS KMS Encryption (Recommended for Production)

```csharp
using Amazon.KeyManagementService;
using Amazon.KeyManagementService.Model;
using Oproto.FluentDynamoDb.Providers.Encryption;

public class KmsFieldEncryptor : IFieldEncryptor
{
    private readonly IAmazonKeyManagementService _kmsClient;
    private readonly string _keyId;

    public KmsFieldEncryptor(IAmazonKeyManagementService kmsClient, string keyId)
    {
        _kmsClient = kmsClient;
        _keyId = keyId;
    }

    public async Task<byte[]> EncryptAsync(
        byte[] plaintext, 
        string fieldName, 
        FieldEncryptionContext context, 
        CancellationToken cancellationToken = default)
    {
        var request = new EncryptRequest
        {
            KeyId = _keyId,
            Plaintext = new MemoryStream(plaintext),
            EncryptionContext = new Dictionary<string, string>
            {
                ["field"] = fieldName,
                ["context"] = context.ContextId ?? "default"
            }
        };

        var response = await _kmsClient.EncryptAsync(request, cancellationToken);
        return response.CiphertextBlob.ToArray();
    }

    public async Task<byte[]> DecryptAsync(
        byte[] ciphertext, 
        string fieldName, 
        FieldEncryptionContext context, 
        CancellationToken cancellationToken = default)
    {
        var request = new DecryptRequest
        {
            CiphertextBlob = new MemoryStream(ciphertext),
            EncryptionContext = new Dictionary<string, string>
            {
                ["field"] = fieldName,
                ["context"] = context.ContextId ?? "default"
            }
        };

        var response = await _kmsClient.DecryptAsync(request, cancellationToken);
        return response.Plaintext.ToArray();
    }
}
```

#### Option 2: AWS Encryption SDK (Recommended for Advanced Scenarios)

The `Oproto.FluentDynamoDb.Encryption.Kms` package provides a ready-to-use implementation. It takes a key resolver (which picks the KMS key for each field) and `AwsEncryptionSdkOptions`:

```csharp
using Oproto.FluentDynamoDb.Encryption.Kms;

var keyId = "arn:aws:kms:us-east-1:123456789012:key/12345678-1234-1234-1234-123456789012";

var encryptor = new AwsEncryptionSdkFieldEncryptor(
    new DefaultKmsKeyResolver(keyId),
    new AwsEncryptionSdkOptions
    {
        DefaultKeyId = keyId,
        EnableCaching = true
    });
```

#### Option 3: Simple AES Encryption (Development/Testing Only)

```csharp
using System.Security.Cryptography;
using Oproto.FluentDynamoDb.Providers.Encryption;

public class AesFieldEncryptor : IFieldEncryptor
{
    private readonly byte[] _key;
    private readonly byte[] _iv;

    public AesFieldEncryptor(byte[] key, byte[] iv)
    {
        _key = key;
        _iv = iv;
    }

    public async Task<byte[]> EncryptAsync(
        byte[] plaintext, 
        string fieldName, 
        FieldEncryptionContext context, 
        CancellationToken cancellationToken = default)
    {
        using var aes = Aes.Create();
        aes.Key = _key;
        aes.IV = _iv;

        using var encryptor = aes.CreateEncryptor();
        return await Task.FromResult(
            encryptor.TransformFinalBlock(plaintext, 0, plaintext.Length));
    }

    public async Task<byte[]> DecryptAsync(
        byte[] ciphertext, 
        string fieldName, 
        FieldEncryptionContext context, 
        CancellationToken cancellationToken = default)
    {
        using var aes = Aes.Create();
        aes.Key = _key;
        aes.IV = _iv;

        using var decryptor = aes.CreateDecryptor();
        return await Task.FromResult(
            decryptor.TransformFinalBlock(ciphertext, 0, ciphertext.Length));
    }
}
```

### Configuring the Encryptor

```csharp fixture=encryption-guide
// Create the encryptor
var encryptor = new KmsFieldEncryptor(kmsClient, kmsKeyId);

// Configure it on FluentDynamoDbOptions
var options = new FluentDynamoDbOptions()
    .WithEncryption(encryptor);

// Optional: the encryption context id of the current async flow.
// DynamoDbOperationContext is a static class; this value reaches your encryptor as FieldEncryptionContext.ContextId
DynamoDbOperationContext.EncryptionContextId = "my-app-v1";

// Pass to table instance
var table = new UsersTable(client, "users", options);
```

The ambient id reaches the encryptor on a put, an update, an entity read (`Get`, `Query`, `Scan` and the composite entity terminals) and when a query returns a [projection](#encrypted-properties-in-projections). Batch get, transaction get, PartiQL and `OperationContextData.Deserialize*Async` carry it as well, when you read through their [async methods](#reading-encrypted-entities-through-batch-get-transaction-get-and-partiql).

**Thread Safety:** `DynamoDbOperationContext.EncryptionContextId` flows through an `AsyncLocal`, which:
- Flows through async/await calls and into child tasks (`Task.Run`), which start with the id of the flow that created them
- Is isolated per async flow: setting the id in a child task or an awaited async method replaces the value for that flow only, so the parent and sibling flows keep their own ids (the setter stores a copy, it does not write into a shared object)
- Is not visible to the caller when it is set inside an awaited async method, so set it in the request-level code that starts the work
- Does not protect an `OperationContextData` object that you modify yourself: do not change properties of `DynamoDbOperationContext.Current`

## Marking Properties for Encryption

### Basic Usage

```csharp
using Oproto.FluentDynamoDb.Attributes;

public class User
{
    [PartitionKey]
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; }

    [DynamoDbAttribute("email")]
    public string Email { get; set; }

    // Mark sensitive fields with [Encrypted]
    [DynamoDbAttribute("ssn")]
    [Encrypted]
    public string SocialSecurityNumber { get; set; }

    [DynamoDbAttribute("credit_card")]
    [Encrypted]
    public string CreditCardNumber { get; set; }
}
```

### Which Properties Can Be Encrypted

An `[Encrypted]` property holds a single value: a `string`, a number, `bool`, `Guid`, `char`, `TimeSpan`, a date or time type, an enum, a nullable of these, or a `byte[]`. A collection, a dictionary, a nested entity (`[DynamoDbMap]`), a `GeoLocation` and a `[JsonBlob]` property have no single value to encrypt, and the generator reports [DYNDB133](../diagnostics/DYNDB/DYNDB133.md) for them. To protect such data, serialize it to one string (for example JSON) and keep that string in an `[Encrypted]` `string` property.

An `[Encrypted]` member of a nested type is not supported either. A `[DynamoDbEntity]` type that has an `[Encrypted]` member and is used as a `[DynamoDbMap]` property (or as the element of a `List<T>` of maps) can not be written or read by the entity: the generated mapper of the nested type has only the async form, and the parent entity calls the sync form, so `Put` and `GetItemAsync` of the entity fail with a `DynamoDbMappingException` that names the property. An update that assigns a value to such a member through a nested path throws `UnsupportedExpressionException` (see [Updates Through a Nested Map](#updates-through-a-nested-map)). Declare the encrypted value as an `[Encrypted]` property of the entity itself.

An enum is encrypted as its name, so renaming an enum member makes an older stored value unreadable.

### Combining with Other Attributes

```csharp
public class HealthRecord
{
    [PartitionKey]
    [DynamoDbAttribute("record_id")]
    public string RecordId { get; set; }

    // Encrypted and sensitive (redacted in logs)
    [DynamoDbAttribute("diagnosis")]
    [Encrypted]
    [Sensitive]
    public string Diagnosis { get; set; }

    // Encrypted with a format string: the text of the Format is encrypted ("2024-12-28"), as it would be stored without encryption
    [DynamoDbAttribute("test_date", Format = "yyyy-MM-dd")]
    [Encrypted]
    public DateTime TestDate { get; set; }
}
```

## The Text of an Encrypted Value

The generated mapper encrypts one string per property: the text of the value, encoded as UTF-8. The text does not depend on the current culture of the machine, and it is the same in a Put and in an update expression (one exception, for an `[Encrypted]` `DateTime` that declares both a `DateTimeKind` and a `Format`: see [A `Format` on an Encrypted Property](#a-format-on-an-encrypted-property)). A property without a `Format` is encrypted as the invariant text of the table below. A property that declares a `Format` is encrypted as the text of that `Format`, the text that a property that is not encrypted stores in its `S` attribute ([A `Format` on an Encrypted Property](#a-format-on-an-encrypted-property)).

| Property type (no `Format`) | Plaintext that is encrypted | Example |
|---------------|-----------------------------|---------|
| `string` | The string itself | `123-45-6789` |
| `int`, `long`, `short`, `byte`, `sbyte`, `ushort`, `uint`, `ulong`, `decimal` | `ToString(CultureInfo.InvariantCulture)` | `-5`, `1234567.891` |
| `double`, `float` | `ToString(CultureInfo.InvariantCulture)`, the shortest text that reads back to the same value | `0.1`, `1.7976931348623157E+308` |
| `DateTime`, `DateTimeOffset` | `ToString("O", CultureInfo.InvariantCulture)`, which keeps the ticks and the kind or offset | `2024-12-28T14:30:45.1234567Z` |
| `DateOnly` | `ToString("O", CultureInfo.InvariantCulture)` | `2024-12-28` |
| `TimeOnly` | `ToString("O", CultureInfo.InvariantCulture)`, which keeps the seconds | `14:30:45.1234560` |
| `bool`, `Guid`, `char` | `ToString()` | `True` |
| An enum | The name of the member | `Active` |
| `byte[]` | The bytes themselves, see [Encrypted `byte[]`](#encrypted-byte) | |
| `TimeSpan` | The tick count in invariant digits | `-2592000000000` |

For a property without a `Format` the reader accepts only that text. It parses a number with the invariant culture and without a group separator, so a text such as `3,5` fails with a `FormatException` and never reads as 35. It parses a date or time with `ParseExact(text, "O", CultureInfo.InvariantCulture, ...)`, so a text such as `01/02/2024 10:00:00` fails and never reads as another date. The failure surfaces as a `DynamoDbMappingException` whose inner exception is a `FormatException` that names the property and the expected type, for example `The decrypted value of 'BirthDate' is not a valid DateOnly in the expected invariant text form.` The text is parsed with `TryParse` and `TryParseExact`, so no exception holds the decrypted text: not the message, not `ToString()`, not `Data` and not an inner exception. A logger that writes the exception chain does not write the value. The cause of a failed decrypt is not shown either: when `IFieldEncryptor.DecryptAsync` throws, the inner exception is a `FormatException` such as `Decryption of 'BirthDate' failed (AmazonKeyManagementServiceException). The cause message is not shown because the property is [Encrypted].`, with no inner exception and no `Data`, because the exception of an encryptor can hold the decrypted text. If you need the underlying AWS error, have the encryptor log it. A cancelled decrypt is an `OperationCanceledException` with the same token and the message `Decryption of 'BirthDate' was cancelled. The cause message is not shown because the property is [Encrypted].`, so `catch (OperationCanceledException)` still matches. A property setter that throws while the mapper assigns the decrypted value (the exception can hold the value it was given) is replaced by a `FormatException` that names the property and the type. The write side follows the same rule: when `IFieldEncryptor.EncryptAsync` throws, the failure is a `FieldEncryptionException` such as `Encryption of 'BirthDate' failed (AmazonKeyManagementServiceException). The cause message is not shown because the property is [Encrypted].`, with no inner exception and no `Data` (a cancellation stays an `OperationCanceledException`).

### A `Format` on an Encrypted Property
A `Format` on an `[Encrypted]` property is applied before the value is encrypted, exactly as on a property that is not encrypted, in a `Put` (also in a batch or a transaction) and in `Update(...).Set(...)` (a value, a constant, a computed value, `IfNotExists`). Anyone who holds the key, another service or a client in another language, then reads the text that you chose (`2024-12-28`, not an internal form), and a `Put` and an update write the same text. One exception: for a `DateTime` that declares both a `DateTimeKind` and a `Format`, a `Put` converts the value to the declared kind before it applies the `Format`, and an update applies the `Format` to the value as it is, so the two write different text when the `Kind` of the value differs from the declared kind. Pass a value that has the declared kind.
The `Format` is applied to the types for which a property that is not encrypted stores the text of its `Format`. A `Put` applies the declared `DateTimeKind` of a `DateTime` first, as it does on a plain property. An update expression does not convert the value of an `[Encrypted]` `DateTime`: it applies the `Format` to the value as it is (a plain property is converted first). Pass a value that has the declared kind.
| Type | With a `Format` | Example (`Format`, value) | Plaintext |
|------|-----------------|---------------------------|-----------|
| `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly` | `ToString(format, CultureInfo.InvariantCulture)` | `yyyy-MM-dd`, 2024-12-28 14:30 | `2024-12-28` |
| `int`, `long`, `short`, `byte`, `sbyte`, `ushort`, `uint`, `ulong`, `decimal`, `double`, `float` | `ToString(format, CultureInfo.InvariantCulture)` | `D5`, 42; `N2`, 1234567.891 | `00042`; `1,234,567.89` |
| An enum with the format `D`, `G` or `F` | `ToString(format)` | `D`, `Active` | `1` |
| `string`, `Guid`, `bool`, `byte[]`, an enum with another format | The `Format` is ignored: the text of the table above | `N`, a `Guid` | `6f9619ff-8b86-d011-b42d-00c04fc964ff` |
A `Format` on a `char` or a `TimeSpan` property is error [DYNDB128](../diagnostics/DYNDB/DYNDB128.md) whether or not the property is encrypted. A nullable property follows its type.
The reader parses the decrypted text of such a property in two steps:
1. It parses the text as the text of the `Format`, with the rules of a property that is not encrypted: an exact parse of a date or time format with the invariant culture and the declared `DateTimeKind`, and for a number a parse that must also format back to the same text with the same `Format`, so `1234,5` never reads as 12345 and `1.0` never reads under `D5`.
2. If that fails, it parses the invariant text that a `Put` of an earlier 1.2 build wrote (the table above). This is the fallback that keeps those items readable. The `Put` of 1.1.1 wrote culture-dependent text for a date, a time and a number: that text reads only when it happens to match the declared `Format` or the invariant form, and otherwise follows [group 1 of Data Migration](../reference/DataMigration.md#1-encrypted-values-written-under-the-old-text-rules). A property without a `Format` has no second step.
A text that matches neither form fails with the `FormatException` described above, and neither text is in the exception. Both parses are exact, so a text is never guessed into another value. Four consequences to know:
- A `Format` that loses information loses it here as well: `F2` stores `12345.68` for `12345.6789`, `yyyy-MM-dd` stores no time of day, `E3` keeps four digits. The read returns what the text holds.
- Hexadecimal cannot be read back, on a plain property or an encrypted one. `X` writes `FF` for 255, and a text with a letter fails to read. A hexadecimal text of digits only (`1000` for 4096) reads as the decimal number 1000. Use no `X` on a property that you read.
- For a date or time with the round-trip format `o` the second step is the whole read: `ParseExact(text, "O", ...)`, with no culture guessing.
- A `Format` with the shape of the old text and other field order, such as `yyyy-dd-MM`, reads an old ISO text (`2024-12-04`) under the `Format` (the 12th of April). Rewrite such items before you deploy ([Data Migration](../reference/DataMigration.md#encrypted-values-with-a-format)).
The source of a blind index must be an `[Encrypted]` `string`, and a `string` ignores a `Format`, so the hashed text, the text of the re-check of a search and the search value do not change.
### Encrypted `byte[]`

A `byte[]` property is encrypted as its own bytes: the encryptor receives a copy of the array, and the decrypted bytes are the property value. There is no text step, so bytes that are not valid UTF-8 round-trip unchanged. The stored attribute is the ciphertext in a Binary (B) attribute, the same as for every other encrypted property. A `null` array is not written, and an empty array is encrypted as zero bytes.

```csharp
[DynamoDbTable("signed-documents")]
public partial class SignedDocument
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string Id { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("signature_bytes")]
    public byte[]? Signature { get; set; }
}

// An update expression assigns the bytes and encrypts them as Put does
var documentId = "doc-1";
byte[] newSignature = { 0xFF, 0xFE, 0x00, 0x80 };
await table.SignedDocuments.Update(documentId)
    .Set(x => new SignedDocumentUpdateModel { Signature = newSignature })
    .UpdateAsync();
```

An update expression that assigns a `byte[]` to an `[Encrypted]` `byte[]` property encrypts the raw bytes and sends the ciphertext as a Binary (B) attribute, the same value a `Put` stores. An empty array is encrypted as zero bytes, and `null` sets the attribute to DynamoDB `NULL` without calling the encryptor. The same holds for an update in a transaction. Other collections are rejected (see [Encrypted Properties in Expressions](#encrypted-properties-in-expressions)).

The stream mapper of `[GenerateStreamConversion]` reads the property too: `FromStreamImageAsync` and `FromDynamoDbStreamAsync` decrypt it to the original bytes (see [Stream Conversion](../advanced-topics/StreamConversion.md#encrypted-properties)).

### Items Written by an Older Version

Before this change the text was `ToString()` of the value in the current culture of the writer. An older item reads again when its old text is the same as the text above, and fails when it is not. There is no fallback to the old culture text. The table is for a property without a `Format`: a property that declares a `Format` also reads an old text that matches its `Format` ([A `Format` on an Encrypted Property](#a-format-on-an-encrypted-property)).

| Type | Old text under en-US and the invariant culture | Old text under de-DE, fr-FR and other comma cultures |
|------|-----------------------------------------------|------------------------------------------------------|
| `string`, `bool`, `Guid` | Same, reads | Same, reads |
| `int`, `long`, `short`, `byte`, `sbyte`, `ushort`, `uint`, `ulong` | Same, reads | Same, reads, except a negative value written under a culture whose negative sign is not `-` (sv-SE writes U+2212): **fails** |
| `decimal`, `double`, `float` | Same, reads | `3,5` instead of `3.5`: **fails** |
| `DateTime`, `DateTimeOffset`, `TimeOnly` written by a **Put** | `12/28/2024 2:30:45 PM` is not `"O"`: **fails in every culture** | **Fails** |
| `DateOnly` written by a **Put** | `12/28/1990` is not `"O"`: **fails** | `28.12.1990` is not `"O"`: **fails**, unless the short date of the culture is `yyyy-MM-dd` (sv-SE, en-CA, lt-LT, fr-CA): `1990-12-28` is the `"O"` text and **reads** |
| `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly` written by an **update expression** | Same, reads (an update already wrote the `"O"` text, or the text of the `Format` when the property declares one) | Same, reads |

An encrypted `DateTime`, `DateTimeOffset`, `DateOnly` or `TimeOnly` that an older version wrote with a Put is the biggest impact. A `DateTime`, `DateTimeOffset` or `TimeOnly` fails whatever the culture of the writer, because the short text of no culture is the `"O"` text. A `DateOnly` fails too, except one written under a culture whose short date is `yyyy-MM-dd`: the list of those cultures depends on the ICU data of the machine that wrote the item. The old `TimeOnly` text of a Put was `HH:mm`, so its seconds were never stored.

To migrate such an item, read it with the older version of the library under the culture that wrote it and write it again with this version. A one-time job that works on the stored attribute is also possible: read the binary attribute, decrypt it with your `IFieldEncryptor`, parse the old text with the culture that wrote it, encrypt the invariant text from the table above, and write the attribute back. Skip a value that already reads, such as a `DateOnly` that holds `1990-12-28`. A number that is stored unencrypted in an `N` attribute is not affected, because DynamoDB accepts only the invariant form there.

## Encrypted Properties in Projections

A [projection model](ProjectionModels.md) can include a property whose source entity property is `[Encrypted]`. The attribute stays on the entity property. An attribute written on the projection property is ignored and reported as [PROJ008](../diagnostics/PROJ/PROJ008.md).

```csharp
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("user_id")]
    public string UserId { get; set; } = string.Empty;

    [DynamoDbAttribute("email")]
    public string Email { get; set; } = string.Empty;

    [DynamoDbAttribute("ssn")]
    [Encrypted]
    public string SocialSecurityNumber { get; set; } = string.Empty;
}

// The projection repeats no attribute: [Encrypted] stays on the entity property
[DynamoDbProjection(typeof(User))]
public partial class UserContact
{
    public string UserId { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string SocialSecurityNumber { get; set; } = string.Empty;   // Decrypted by the projection's mapper
}
```

The query terminals that take a projection type call the async mapper, which decrypts with the encryptor of the table options. Set the ambient `DynamoDbOperationContext.EncryptionContextId` before the query when your encryptor is bound to a context (for example one KMS key per tenant):

```csharp fixture=encryption-guide
var options = new FluentDynamoDbOptions()
    .WithEncryption(new KmsFieldEncryptor(kmsClient, kmsKeyId));
var usersTable = new UsersTable(client, "users", options);

// Context-bound encryptors read this id when the query runs
DynamoDbOperationContext.EncryptionContextId = "tenant-1";

var contacts = await usersTable.Users.Query(x => x.UserId == userId)
    .ToListAsync<User, UserContact>();
```

- **Field name**: `IFieldEncryptor.DecryptAsync` receives the source property name (`SocialSecurityNumber`). `FieldEncryptionContext.EntityId` is `null` on a read, so a projection without the partition key still decrypts.
- **Context id**: `FieldEncryptionContext.ContextId` is the ambient `DynamoDbOperationContext.EncryptionContextId` of the calling flow. Without the ambient id, a context-bound encryptor receives `null` and fails.
- **Entity reads**: `Query(...).ToListAsync()`, `Get(...).GetItemAsync()`, `Scan(...).ToListAsync()` and the composite entity terminals deliver the same ambient id to the encryptor as the projection terminals do, so one `DynamoDbOperationContext.EncryptionContextId` works for both.
- **Sync mapper**: `FromDynamoDb()` of a projection with an encrypted property throws `NotSupportedException`. Use a query terminal, or `FromDynamoDbAsync()` with the table options.
- **No encryptor configured**: the query throws a `DynamoDbMappingException` whose inner `InvalidOperationException` says the property is marked with `[Encrypted]` and no `IFieldEncryptor` is configured. The property is never left `null` silently.
- **Decrypt failure**: a `DynamoDbMappingException` whose message starts with `Failed to execute Query operation and map to` and the projection name. Its innermost exception is a `FormatException` that names the property and the type of the exception that the encryptor threw. The message and the data of the encryptor's exception are not kept.
- **Cost**: the mapper decrypts one field after the other, row by row. A list of 1,000 rows with 3 encrypted properties makes 3,000 `DecryptAsync` calls. A projection without encrypted or blob properties never calls the encryptor, and the table needs no encryptor for it. For list views, leave the encrypted properties out of the projection.

See [Projection Models](ProjectionModels.md#encrypted-blob-and-json-blob-properties) for the same rules with blob properties, and [Field-Level Security](../advanced-topics/FieldLevelSecurity.md#encrypted-and-sensitive-properties-in-projections) for log redaction.

## Encrypted Properties in Expressions

An `[Encrypted]` attribute is stored as ciphertext in a binary (`B`) attribute. The ciphertext of a value changes with every write, because the shipped `AwsEncryptionSdkFieldEncryptor` is not deterministic, and ciphertext does not keep the order or the text of the value. DynamoDB cannot compare it with a value that you supply, and the supplied value would travel to DynamoDB as plaintext. A key condition, a filter or a condition expression written as a lambda therefore throws `UnsupportedExpressionException` when it uses an `[Encrypted]` property for anything except an existence check or a comparison with `null` on the property itself. The exception is thrown while the expression is built, before a request is sent, and the values the lambda captured before the rejection are removed from the builder, so a builder that is reused after catching the exception does not send them. The message names the property and does not contain the value.

```csharp
[DynamoDbTable("patients")]
public partial class Patient
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string PatientId { get; set; } = string.Empty;

    [DynamoDbAttribute("name")]
    public string Name { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }
}

var patientId = "patient-1";
var ssn = "123-45-6789";
try
{
    table.Patients.Query(x => x.PatientId == patientId).WithFilter(x => x.Ssn == ssn);
}
catch (UnsupportedExpressionException ex)
{
    // "Property 'Ssn' is marked [Encrypted] and cannot be compared in a key, filter or condition expression. ..."
    Console.WriteLine(ex.Message);
}

// Existence checks send no value and keep working
var withSsn = await table.Patients.Query(x => x.PatientId == patientId)
    .WithFilter(x => x.Ssn.AttributeExists())
    .ToListAsync();
```

### What is rejected

| Expression on an `[Encrypted]` property | Result |
|---|---|
| `==`, `!=`, `<`, `<=`, `>`, `>=` with a value, in either order | `UnsupportedExpressionException` |
| `Between`, `StartsWith`, `Contains`, `CompareTo`, `string.CompareOrdinal`, with any argument, including `null` and another property | `UnsupportedExpressionException` |
| Another property on the other side (`x.Ssn == x.Name`), or the encrypted property as the argument (`x.Name.StartsWith(x.Ssn)`) | `UnsupportedExpressionException`: it would compare ciphertext with another stored value |
| A member or an element of an encrypted property (`x.Ssn.Length`, `x.Tags[0]`), including inside `AttributeExists()`, `AttributeNotExists()` or a comparison with `null` (`x.Ssn.Length.AttributeNotExists()`) | `UnsupportedExpressionException`: the attribute is one block of ciphertext, so DynamoDB has no member to look at and the check would give the same answer for every item |
| `Size()` | `UnsupportedExpressionException`: DynamoDB would see the size of the ciphertext, not of the value |
| A bare `bool` property (`x => x.IsVip`, `x => !x.IsVip`, `x.IsVip == true`) | `UnsupportedExpressionException` |
| `AttributeExists()`, `AttributeNotExists()` on the encrypted property itself (`x.Ssn`, `x.Profile.TaxId`) | Works. No value is sent. |
| `== null`, `!= null` on the encrypted property itself | Builds. It carries no data, so it is not rejected. |
| A clause that a [conditional filter pattern](LinqExpressions.md#conditional-filter-patterns-orand-with-local-conditions) skips (`string.IsNullOrEmpty(ssn) || x.Ssn == ssn` with an empty `ssn`) | Builds without the clause and does not throw, because nothing is compared. With a value it throws. |
| A member of a nested map that has `[Encrypted]` (`x.Profile.TaxId == "..."`) | `UnsupportedExpressionException`, and the message names `Profile.TaxId` |

The rule applies wherever a lambda is translated: `Query(keyCondition)` and `Where()` key conditions, `WithFilter()` on Query and Scan, `Where()` conditions on Put, Update, Delete and `ConditionCheck`, and the same builders inside a transaction. It applies to an entity, to a `[DynamoDbProjection]` type and to a generated KeysOnly record, because a projection takes the `[Encrypted]` flag of its source property. An `[Encrypted]` partition or sort key cannot be queried by value either.

The update `Set()` of an encrypted property is not affected: the value is still encrypted before the request is sent (see [How Encryption Works in Update Expressions](#how-encryption-works-in-update-expressions)). An update expression throws `UnsupportedExpressionException` when it gives an `[Encrypted]` property a collection (`Set()` of a list or set, `Add`, `Delete`, `ListAppend`, `ListPrepend`), and for `Append`, `Prepend`, `AppendRange`, `PrependRange` and `SetAt`. Only a single value is encrypted (a string, a number, a `bool` or a `byte[]`), so the elements would reach DynamoDB as plaintext, and DynamoDB cannot append to or index into ciphertext. Keep sensitive values in `[Encrypted]` string properties, or in one encrypted string such as serialized JSON. Arithmetic and `Add` on an encrypted number build, but DynamoDB rejects it at run time because the stored value is ciphertext.

### Updates Through a Nested Map

An update assigns an `[Encrypted]` property of the entity as a value and encrypts it before the request is sent. It does not encrypt a member of a nested map, so the lambda that assigns a value to an `[Encrypted]` member of a nested map is rejected before anything is captured:

| Update lambda | Result |
|---|---|
| `Set(x => new CustomerUpdateModel { Profile = new ProfileUpdateModel { TaxId = taxId } })`, with `[Encrypted]` on `TaxId` | `UnsupportedExpressionException`, and the message names `Profile.TaxId`. The message, `Data` and the log hold no part of the value, and the item is not changed. |
| The same through a second level (`Profile = new ProfileUpdateModel { Tax = new TaxUpdateModel { Id = taxId } }`) | `UnsupportedExpressionException`, and the message names `Profile.Tax.Id` |
| A list of maps (`Lines = new List<Line> { ... }`, `Lines.Append(...)`, `Prepend`, `AppendRange`, `PrependRange`, `ListAppend`, `Lines.SetAt(...)`), also inside a nested map, or a nested entity as a value of a `Dictionary<string, object>` | `UnsupportedExpressionException` that names the element type, for every element type (an update has no conversion for a nested entity). Nothing is converted, captured or logged, so a `ToString()` override that returns an `[Encrypted]` member is never called. Write such items with `Put`. |
| `= null`, `= x.Profile.TaxId.Remove()`, `x.Profile.TaxId.NoUpdate()` | Work. No value is sent. |
| A sibling member without `[Encrypted]` (`Profile = new ProfileUpdateModel { City = "Oslo" }`) | Works as before. |
| `Set("SET profile.tax_id = {0}", value)` and `WithValue()` | Not checked, as for every format string and manual value. The value is stored as you pass it. |

A `Put` of an entity with such a nested map fails (see above), so the update rule matches it. Items that 1.1.1 stored with the clear text can be found and rewritten with the job in [Data Migration](../reference/DataMigration.md#5-an-encrypted-member-of-a-nested-map-that-an-update-assigned).

### Format strings and manual values are not checked

`Where("ssn = {0}", value)`, `WithFilter("#s = :s")` and `WithValue(":s", value)` bind a value to a placeholder. The library does not know which attribute a placeholder is compared with, so it cannot tell that the attribute is encrypted. These calls are not rejected and send the value as you pass it. Do not pass the plaintext of an encrypted attribute there: it is sent to DynamoDB and never matches.

### Finding items by an encrypted value

A `[BlindIndex]` property makes an `[Encrypted]` string property searchable by equality. The [Searchable Encryption](searchable-encryption.md) guide shows how to declare it, register a hasher, search, backfill existing items and rotate the key; the rest of this section summarizes it. It is written on a put and kept on an update of its source (see [Writing a blind index in .NET](../reference/BlindIndexSpecification.md#writing-a-blind-index-in-net)), and `x.Ssn == value` or `x.SsnIndex == value` in a GSI key condition, a query filter or a scan filter searches it with `ToListAsync()` of the entity: the library checks every returned item against its decrypted value (see [Searching a blind index in .NET](../reference/BlindIndexSpecification.md#searching-a-blind-index-in-net)). The projection terminals answer it when the projection lists the source property. A projection without it, `Count()`, a manual `WithProjection`, the raw `ToDynamoDbResponseAsync()` and the composite terminals throw before any request, because they cannot check the returned items; the specification lists every terminal in one table. Without a blind index:

- **Compare after the read.** Query by the key, read the items (the encrypted properties are decrypted), and compare in your code. This suits a result set that the key condition already keeps small.
- **Store a lookup attribute.** Keep a second attribute that is not encrypted and holds a keyed hash of the value, compute it in your code on every write, and query that attribute, as a GSI key or in a filter. Use an HMAC with a secret key that is not stored in the table: a plain hash of a value with few possibilities, such as a social security number, can be reversed by trying every value. The lookup attribute allows equality only, and everyone who can read the table sees which items hold the same value.

```csharp
using System.Security.Cryptography;
using System.Text;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Requests.Extensions;

[DynamoDbTable("customers")]
public partial class Customer
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string CustomerId { get; set; } = string.Empty;

    [Encrypted]
    [Sensitive]
    [DynamoDbAttribute("ssn")]
    public string? Ssn { get; set; }

    // Not encrypted: HMAC-SHA256 of the SSN, computed by the application
    [GsiPartitionKey("ssn-lookup-index", Name = "SsnLookupIndex")]
    [DynamoDbAttribute("ssn_lookup")]
    public string? SsnLookup { get; set; }
}

static string SsnLookup(string ssn, byte[] hmacKey) =>
    Convert.ToHexString(HMACSHA256.HashData(hmacKey, Encoding.UTF8.GetBytes(ssn)));

// Write: the encrypted attribute and its lookup attribute together
var ssn = "123-45-6789";
var hmacKey = new byte[32]; // load the real key from your secret store
var customer = new Customer { CustomerId = "c-1", Ssn = ssn, SsnLookup = SsnLookup(ssn, hmacKey) };
await table.Customers.PutAsync(customer);

// Read: query the index by the lookup value. The plaintext SSN is never sent.
var lookup = SsnLookup(ssn, hmacKey);
var matches = await table.SsnLookupIndex.Query<Customer>(x => x.SsnLookup == lookup).ToListAsync();
```

## Reading Encrypted Entities Through Batch Get, Transaction Get and PartiQL

`Get`, `Query` and `Scan` decrypt an entity as part of the read. Batch get, transaction get, PartiQL and the operation context map items that you already hold, and an entity with `[Encrypted]` (or `[BlobStorage]`) properties needs an async mapper for that. Each of these has an async twin that decrypts with the table's `IFieldEncryptor`, with the ambient `DynamoDbOperationContext.EncryptionContextId` set in the flow that calls it:

| Reader | Sync method (plain entities) | Async twin (encrypted and blob entities) |
|--------|------------------------------|------------------------------------------|
| `BatchGetResponse`, `TransactionGetResponse` | `GetItem<T>(index)`, `GetItems<T>(...)`, `GetItemsRange<T>(start, end)` | `GetItemAsync<T>`, `GetItemsAsync<T>`, `GetItemsRangeAsync<T>` |
| `BatchPartiQLResponse` | `GetItem<T>(index)`, `GetItems<T>(index)` | `GetItemAsync<T>`, `GetItemsAsync<T>` |
| `CompoundEntityResult` | `GetEntities<T>()`, `GetFirstEntity<T>()` | `GetEntitiesAsync<T>`, `GetFirstEntityAsync<T>` |
| `OperationContextData` | `DeserializeRawItem<T>()`, `DeserializeRawItems<T>()`, `DeserializePreOperationValue<T>()`, `DeserializePostOperationValue<T>()` | `DeserializeRawItemAsync<T>(options)`, `DeserializeRawItemsAsync<T>(options)`, `DeserializePreOperationValueAsync<T>(options)`, `DeserializePostOperationValueAsync<T>(options)` |

`ExecuteAndMapAsync` (batch get, transaction get and batch PartiQL) and `ExecutePartiQL<T>().ToListAsync()` use the async path already. The operation context holds no options, so the async twins take the `FluentDynamoDbOptions` that carry the encryptor and the blob provider, usually `table.GetOptions()`. The sync method of such an entity throws a mapping exception whose message names the twin. A batch get, transaction get or batch PartiQL that mixes tables reads each item with the encryptor and blob provider of the table that requested it. `DynamoDbOperationContext.Current` is readable by the code that awaits the builder terminal; [Operation Context](BasicOperations.md#operation-context) lists the cases where it is not (an async method between your code and the terminal, parallel calls started from one flow).

```csharp
var response = await DynamoDbBatch.Get
    .Add(table.Customers.Get("c-1"))
    .Add(table.Customers.Get("c-2"))
    .ExecuteAsync();
var first = await response.GetItemAsync<Customer>(0);
// The raw item of the last operation, mapped with the options of the table.
// Current is readable after the await of a terminal or of a generated convenience method, see the Operation Context section of BasicOperations
await table.Customers.Get("c-1").GetItemAsync();
var mapped = await DynamoDbOperationContext.Current!.DeserializeRawItemAsync<Customer>(table.GetOptions()!);
```

The compiler tells you when you pick the sync method. The analyzer that ships with the source generator reports `DYNDB147` (a warning) on a call of one of the sync methods in the table above when the entity type argument is a `[DynamoDbTable]` class with an `[Encrypted]` or `[BlobStorage]` property. The message names the entity, the sync method and the async twin to call. The analyzer reads the type argument at the call. A call inside a generic method, where the type argument is a type parameter, is not analyzed and throws when it runs. To fail the build on this call, raise the severity in `.editorconfig`:

```ini
dotnet_diagnostic.DYNDB147.severity = error
```

See [DYNDB147](../diagnostics/DYNDB/DYNDB147.md).

## Stream Records

The `Process<T>()` pipeline of `Oproto.FluentDynamoDb.Streams` reads an entity with `[Encrypted]` properties through the generated `FromStreamImageAsync` and `FromDynamoDbStreamAsync` when you give it the encryptor with `WithFieldEncryptor(IFieldEncryptor)` (on the processor, on the discriminator builder, or on one `For<T>()` registration). Without an encryptor, the first record fails with a `StreamDeserializationException` that asks for `WithFieldEncryptor`. See [Stream Conversion](../advanced-topics/StreamConversion.md#the-process-pipeline).

## How Encryption Works in Update Expressions

### Architecture Overview

Encryption in update expressions uses a **deferred encryption** approach:

1. **Expression Translation**: The `UpdateExpressionTranslator` analyzes the expression and identifies encrypted properties
2. **Parameter Metadata Tracking**: Parameters requiring encryption are marked in `ExpressionContext.ParameterMetadata`
3. **Deferred Encryption**: The actual encryption is deferred to the request builder (e.g., `UpdateItemRequestBuilder`)
4. **Async Encryption**: The request builder calls `IFieldEncryptor.EncryptAsync` before sending the request to DynamoDB
5. **Value Replacement**: Encrypted values (base64-encoded) replace plaintext values in `ExpressionAttributeValues`

### Example Flow

```csharp fixture=encryption-guide
// 1. Define update expression with encrypted property
await table.Users.Update(userId)
    .Set(x => new UserUpdateModel 
    { 
        SocialSecurityNumber = newSsn  // Marked for encryption
    })
    .UpdateAsync();

// 2. Translator marks parameter for encryption
// ExpressionContext.ParameterMetadata contains:
// {
//     ParameterName = ":p0",
//     RequiresEncryption = true,
//     PropertyName = "SocialSecurityNumber",
//     AttributeName = "ssn"
// }

// 3. Request builder encrypts before sending
// var ciphertext = await _fieldEncryptor.EncryptAsync(plaintext, "SocialSecurityNumber", context);
// request.ExpressionAttributeValues[":p0"] = new AttributeValue { S = Convert.ToBase64String(ciphertext) };

// 4. DynamoDB receives encrypted value
```

### Supported Operations

Encryption works when an update expression assigns a single string, number, boolean or `byte[]` value. A collection is rejected (see [Encrypted Properties in Expressions](#encrypted-properties-in-expressions)):

```csharp fixture=encryption-guide
// Simple SET
await table.Users.Update(userId)
    .Set(x => new UserUpdateModel { SocialSecurityNumber = "new value" })
    .UpdateAsync();

// Conditional update
await table.Users.Update(userId)
    .Set(x => new UserUpdateModel { SocialSecurityNumber = "new value" })
    .Where(x => x.UserId.AttributeExists())
    .UpdateAsync();

// Multiple encrypted fields
await table.Users.Update(userId)
    .Set(x => new UserUpdateModel 
    { 
        SocialSecurityNumber = "value1",
        CreditCardNumber = "value2"
    })
    .UpdateAsync();

// Transaction updates using static entry point
await DynamoDbTransactions.Write
    .Add(table.Users.Update(userId)
        .Set(x => new UserUpdateModel { SocialSecurityNumber = "new value" }))
    .ExecuteAsync();
```

## Performance Considerations

### Encryption Overhead

Encryption adds latency to DynamoDB operations:

| Encryption Method | Typical Latency | Notes |
|-------------------|-----------------|-------|
| AWS KMS (no cache) | 10-50ms per field | Network call to KMS |
| AWS KMS (with cache) | 1-5ms per field | Cache hit avoids KMS call |
| AWS Encryption SDK | 1-5ms per field | Keyring caching only (no data key caching) |
| Local AES | <1ms per field | No network calls |

### Best Practices for Performance

#### 1. Enable KMS Caching

```csharp fixture=encryption-guide
var encryptor = new AwsEncryptionSdkFieldEncryptor(
    new DefaultKmsKeyResolver(kmsKeyId),
    new AwsEncryptionSdkOptions
    {
        DefaultKeyId = kmsKeyId,
        EnableCaching = true            // Cache keyrings between calls
    });
```

`EnableCaching` caches keyrings to avoid recreating them for every field. The AWS Encryption SDK for .NET does not provide data key caching, so there is no cache capacity or maximum age option. For data key caching, use the AWS KMS Hierarchical keyring.

#### 2. Minimize Encrypted Fields

Only encrypt truly sensitive data:

```csharp
public class User
{
    public string UserId { get; set; }        // Not encrypted
    public string Email { get; set; }         // Not encrypted
    
    [Encrypted]
    public string SocialSecurityNumber { get; set; }  // Encrypted - truly sensitive
    
    [Encrypted]
    public string CreditCardNumber { get; set; }      // Encrypted - truly sensitive
}
```

A list query that returns a [projection](#encrypted-properties-in-projections) without the encrypted properties decrypts nothing.

#### 3. Batch Operations

Encryption overhead is per-field, so batching operations doesn't reduce encryption cost:

```csharp fixture=encryption-guide
// Each encrypted field is encrypted separately
await table.Users.Update(userId)
    .Set(x => new UserUpdateModel 
    { 
        SocialSecurityNumber = "value1",  // 1 encryption call
        CreditCardNumber = "value2",      // 1 encryption call
        PassportNumber = "value3"         // 1 encryption call
    })
    .UpdateAsync();
```

#### 4. Use Envelope Encryption

For large encrypted values, consider envelope encryption (encrypting data with a data key, then encrypting the data key with KMS):

```csharp fixture=encryption-guide
// AWS Encryption SDK handles this automatically
var options = new AwsEncryptionSdkOptions { DefaultKeyId = kmsKeyId };
var encryptor = new AwsEncryptionSdkFieldEncryptor(new DefaultKmsKeyResolver(kmsKeyId), options);
```

### Benchmarks

```
Operation                          | Without Encryption | With KMS (cached) | Overhead
-----------------------------------|--------------------|--------------------|----------
PutItem (1 encrypted field)        | 15ms               | 18ms               | 20%
UpdateItem (1 encrypted field)     | 12ms               | 15ms               | 25%
UpdateItem (3 encrypted fields)    | 12ms               | 21ms               | 75%
TransactWriteItems (2 updates)     | 25ms               | 31ms               | 24%
```

## Security Best Practices

### 1. Use AWS KMS for Production

```csharp fixture=encryption-guide
// ✅ Recommended for production
var encryptor = new KmsFieldEncryptor(kmsClient, kmsKeyId);

// ❌ Not recommended for production (no key rotation, no audit trail)
var localEncryptor = new AesFieldEncryptor(key, iv);
```

### 2. Enable KMS Key Rotation

```bash
# Enable automatic key rotation in AWS KMS
aws kms enable-key-rotation --key-id $KEY_ID
```

### 3. Use Encryption Context

Encryption context provides additional authenticated data (AAD):

```csharp
using Amazon.KeyManagementService;
using Amazon.KeyManagementService.Model;
using Oproto.FluentDynamoDb.Providers.Encryption;

private readonly IAmazonKeyManagementService _kmsClient;
private readonly string _keyId;

public async Task<byte[]> EncryptAsync(
    byte[] plaintext, 
    string fieldName, 
    FieldEncryptionContext context, 
    CancellationToken cancellationToken = default)
{
    var request = new EncryptRequest
    {
        KeyId = _keyId,
        Plaintext = new MemoryStream(plaintext),
        EncryptionContext = new Dictionary<string, string>
        {
            ["field"] = fieldName,                    // Field name
            ["context"] = context.ContextId ?? "",    // Runtime context id (for example the tenant)
            ["app"] = "my-app",                       // Application identifier
            ["version"] = "v1"                        // Schema version
        }
    };
    
    var response = await _kmsClient.EncryptAsync(request, cancellationToken);
    return response.CiphertextBlob.ToArray();
}
```

### 4. Implement Key Access Policies

```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Sid": "Allow application to use KMS key",
      "Effect": "Allow",
      "Principal": {
        "AWS": "arn:aws:iam::123456789012:role/MyAppRole"
      },
      "Action": [
        "kms:Encrypt",
        "kms:Decrypt",
        "kms:GenerateDataKey"
      ],
      "Resource": "*",
      "Condition": {
        "StringEquals": {
          "kms:EncryptionContext:app": "my-app"
        }
      }
    }
  ]
}
```

### 5. Monitor Encryption Operations

```csharp
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Oproto.FluentDynamoDb.Providers.Encryption;

public class MonitoredFieldEncryptor : IFieldEncryptor
{
    private readonly IFieldEncryptor _inner;
    private readonly ILogger _logger;

    public MonitoredFieldEncryptor(IFieldEncryptor inner, ILogger logger)
    {
        _inner = inner;
        _logger = logger;
    }

    public async Task<byte[]> EncryptAsync(
        byte[] plaintext, 
        string fieldName, 
        FieldEncryptionContext context, 
        CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var result = await _inner.EncryptAsync(plaintext, fieldName, context, cancellationToken);
            _logger.LogInformation(
                "Encrypted field {FieldName} in {ElapsedMs}ms", 
                fieldName, 
                sw.ElapsedMilliseconds);
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to encrypt field {FieldName}", fieldName);
            throw;
        }
    }
    
    public async Task<byte[]> DecryptAsync(
        byte[] ciphertext, 
        string fieldName, 
        FieldEncryptionContext context, 
        CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var result = await _inner.DecryptAsync(ciphertext, fieldName, context, cancellationToken);
            _logger.LogInformation(
                "Decrypted field {FieldName} in {ElapsedMs}ms", 
                fieldName, 
                sw.ElapsedMilliseconds);
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to decrypt field {FieldName}", fieldName);
            throw;
        }
    }
}
```

## Troubleshooting Encryption Errors

### Error: "Property SocialSecurityNumber is marked with [Encrypted] but no IFieldEncryptor is configured"

**Cause**: Property marked with `[Encrypted]` but no encryptor configured. A put, get or query (of the entity or of a projection) throws a `DynamoDbMappingException` and the `InvalidOperationException` with this message is its inner exception. An update expression throws an `InvalidOperationException` that starts with "Field encryption is required for properties".

**Solution**: Configure an `IFieldEncryptor` with `FluentDynamoDbOptions.WithEncryption()`
```csharp fixture=encryption-guide
var options = new FluentDynamoDbOptions()
    .WithEncryption(new KmsFieldEncryptor(kmsClient, kmsKeyId));

var table = new UsersTable(client, "users", options);
```

### Error: "KMS key not found" or "Access denied"

**Cause**: Invalid KMS key ID or insufficient IAM permissions

**Solution**: 
1. Verify KMS key ID is correct
2. Check IAM role has `kms:Encrypt` and `kms:Decrypt` permissions
3. Verify encryption context matches key policy conditions

```bash
# Test KMS access
aws kms encrypt \
  --key-id $KEY_ID \
  --plaintext "test" \
  --encryption-context field=test,context=my-app-v1
```

### Error: "Failed to convert DynamoDB attribute 'SocialSecurityNumber' to String" with a context mismatch inside

**Cause**: The encryptor threw while decrypting, for example because it is bound to a context id and `DynamoDbOperationContext.EncryptionContextId` was not set when the query ran. The innermost exception is a `FormatException` that names the property and the type of the encryptor's exception (`Decryption of 'SocialSecurityNumber' failed (...)`). Its message is not shown, so look in the log of the encryptor for the cause.

**Solution**: Set `DynamoDbOperationContext.EncryptionContextId` in the calling flow before the query. A builder method `WithEncryptionContext(...)` no longer exists; it never reached the decrypt call.

### Error: "Failed to decrypt: Invalid ciphertext"

**Cause**: Data was encrypted with a different key or corrupted. The exception chain of a read shows only the type of the encryptor's exception, so the text "Invalid ciphertext" is in the log of the encryptor, not in the exception.

**Solution**:
1. Verify you're using the same KMS key for encryption and decryption
2. Check if encryption context matches
3. Verify data hasn't been corrupted in DynamoDB

### Error: "Encryption timeout"

**Cause**: KMS service latency or network issues

**Solution**:
1. Enable KMS caching to reduce KMS calls
2. Increase timeout in AWS SDK configuration
3. Check network connectivity to KMS endpoints

```csharp
using Amazon.KeyManagementService;

var kmsClient = new AmazonKeyManagementServiceClient(new AmazonKeyManagementServiceConfig
{
    Timeout = TimeSpan.FromSeconds(30),
    MaxErrorRetry = 3
});
```

## Migration from Unencrypted Data

### Scenario: Adding Encryption to Existing Fields

If you have existing unencrypted data:

**Step 1: Add [Encrypted] attribute**
```csharp
public class User
{
    [DynamoDbAttribute("ssn")]
    [Encrypted]  // Add this
    public string SocialSecurityNumber { get; set; }
}
```

**Step 2: Migrate existing data**
```csharp fixture=encryption-guide
// Scan all items and re-encrypt
var users = await table.Users.Scan().ToListAsync();
foreach (var user in users)
{
    // Update will encrypt the value
    await table.Users.Update(user.UserId)
        .Set(x => new UserUpdateModel 
        { 
            SocialSecurityNumber = user.SocialSecurityNumber
        })
        .UpdateAsync();
}
```

**Step 3: Handle mixed data during transition**
```csharp
public class User
{
    [DynamoDbAttribute("ssn")]
    [Encrypted]
    public string SocialSecurityNumber { get; set; }
    
    // Temporary flag to track migration
    [DynamoDbAttribute("ssn_encrypted")]
    public bool SsnEncrypted { get; set; }
}
```

```csharp fixture=encryption-guide
// Custom read logic during migration
public async Task<User> GetUserAsync(string userId)
{
    var user = await table.Users.Get(userId).GetItemAsync();
    
    // If not encrypted yet, encrypt and update
    if (!user.SsnEncrypted)
    {
        await table.Users.Update(userId)
            .Set(x => new UserUpdateModel 
            { 
                SocialSecurityNumber = user.SocialSecurityNumber,
                SsnEncrypted = true
            })
            .UpdateAsync();
    }
    
    return user;
}
```

## See Also

- [Oproto.FluentDynamoDb.Encryption.Kms Package](../../Oproto.FluentDynamoDb.Encryption.Kms/README.md) - Ready-to-use KMS encryption
- [AWS KMS Best Practices](https://docs.aws.amazon.com/kms/latest/developerguide/best-practices.html) - Official AWS guidance
- [AWS Encryption SDK](https://docs.aws.amazon.com/encryption-sdk/latest/developer-guide/introduction.html) - Advanced encryption features
- [Projection Models](ProjectionModels.md#encrypted-blob-and-json-blob-properties) - Encrypted and blob properties in projections
- [Sensitive Attribute Guide](../advanced-topics/FieldLevelSecurity.md#logging-redaction) - Log redaction for sensitive data
