# DYNDB147: Entity with [Encrypted] or [BlobStorage] properties is read synchronously

## Code & Severity

| Field | Value |
|-------|-------|
| Code | `DYNDB147` |
| Severity | Warning |

## Message

`{0} has [Encrypted] or [BlobStorage] properties and cannot be read with {1}.{2}<{0}>; use {1}.{3}<{0}> instead`

## Description

A property with `[Encrypted]` or `[BlobStorage]` can only be read asynchronously: the value is decrypted with the `IFieldEncryptor` of the table options, and the blob is loaded with the blob storage provider. The synchronous methods that map an item you already hold cannot do that. For such an entity they throw a `DynamoDbMappingException` (`CompoundEntityResult` throws a `NotSupportedException`) whose message names the async twin.

This analyzer reports the call at build time, on the method name, so the failure does not wait for the code path to run. The analyzer is part of the source generator package and needs no setup. It reports a call of one of these methods:

| Type | Sync method | Async twin |
|------|-------------|------------|
| `BatchGetResponse`, `TransactionGetResponse` | `GetItem<T>`, `GetItems<T>`, `GetItemsRange<T>` | `GetItemAsync<T>`, `GetItemsAsync<T>`, `GetItemsRangeAsync<T>` |
| `BatchPartiQLResponse` | `GetItem<T>`, `GetItems<T>` | `GetItemAsync<T>`, `GetItemsAsync<T>` |
| `CompoundEntityResult` | `GetEntities<T>`, `GetFirstEntity<T>` | `GetEntitiesAsync<T>`, `GetFirstEntityAsync<T>` |
| `OperationContextData` | `DeserializeRawItem<T>`, `DeserializeRawItems<T>`, `DeserializePreOperationValue<T>`, `DeserializePostOperationValue<T>` | `DeserializeRawItemAsync<T>`, `DeserializeRawItemsAsync<T>`, `DeserializePreOperationValueAsync<T>`, `DeserializePostOperationValueAsync<T>` |

The entity is the type argument of the call. It is reported when it follows the rule that decides which entities get an async hydrator registered by the generated table class:

- The type argument is a `[DynamoDbTable]` class.
- A property declared on that class has `[Encrypted]` or `[BlobStorage]`. A property inherited from a base class, or a property of a nested `[DynamoDbMap]` type, does not count. When the class is a partial class in your project, the property must be in the declaration that carries `[DynamoDbTable]`.

An entity without such a property, a projection, and a class that is only a nested type (`[DynamoDbEntity]`) are not reported. Calls of the async twins are not reported.

The analyzer cannot see the entity when the type argument of the call is a type parameter, for example in a generic helper `T? Read<T>(BatchGetResponse r) where T : class, IDynamoDbEntity => r.GetItem<T>(0)`. Such a call is not reported, and the run-time exception remains the check for it.

The severity is Warning because a call that is reported by mistake must not break a build that upgrades the package. Raise it in `.editorconfig` to fail the build on this call.

## Example

The following code triggers this diagnostic:

```csharp skip
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;

    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string SocialSecurityNumber { get; set; } = string.Empty;
}

var response = await DynamoDbBatch.Get
    .Add(userTable.Get("user123"))
    .ExecuteAsync();
var user = response.GetItem<User>(0); // DYNDB147
```

## Fix

Call the async twin that the message names:

```csharp fixture=batch-transactions
[DynamoDbTable("users")]
public partial class User
{
    [PartitionKey]
    [DynamoDbAttribute("pk")]
    public string UserId { get; set; } = string.Empty;
    [Encrypted]
    [DynamoDbAttribute("ssn")]
    public string SocialSecurityNumber { get; set; } = string.Empty;
}
var response = await DynamoDbBatch.Get
    .Add(userTable.Get("user123"))
    .ExecuteAsync();
var user = await response.GetItemAsync<User>(0);
```

To fail the build on this call, raise the severity in `.editorconfig`:

```ini
dotnet_diagnostic.DYNDB147.severity = error
```

A test that checks the run-time exception of the sync method can suppress the diagnostic with `#pragma warning disable DYNDB147` around the call.

## See Also

- [Encryption Guide](../../core-features/encryption-guide.md#reading-encrypted-entities-through-batch-get-transaction-get-and-partiql)
- [Batch Operations](../../core-features/BatchOperations.md#reading-encrypted-and-blob-entities)
- [PartiQL](../../advanced-topics/PartiQL.md)
