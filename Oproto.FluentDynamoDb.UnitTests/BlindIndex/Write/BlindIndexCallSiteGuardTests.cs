using System.Text.RegularExpressions;
using AwesomeAssertions;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex.Write;

/// <summary>
/// The call-site guard of the specification (5.5): every place in the library projects, and in the generator that emits
/// code into the consumer's assembly, and in the example projects (<c>examples</c>), that sends a write to DynamoDB, serializes
/// an entity, or assembles an item or a request is classified. A new site fails this test until someone decides how it treats a blind index. A classified site that moved
/// or disappeared fails too, so the table cannot go stale.
///
/// Classes: <c>W0</c> the index is computed by the generated ToDynamoDbAsync (W1 to W4, W13); <c>BYPASS</c> the library neither
/// adds nor changes the index and a test pins it (W9, W21 to W24); <c>OUT</c> no entity metadata, the exception passes
/// through unchanged (W11, W12, W25); <c>W5</c> the update path: the lambda update that keeps the index of its source (W5, W7) and the rejected forms (W26); <c>NA</c> writes no index data (delete, plumbing, declarations, nested types); <c>READ</c> is not a write.
/// </summary>
[Trait("Category", "BlindIndex")]
public class BlindIndexCallSiteGuardTests
{
    private static readonly string[] Projects =
    {
        "Oproto.FluentDynamoDb", "Oproto.FluentDynamoDb.FluentResults", "Oproto.FluentDynamoDb.Streams",
        "Oproto.FluentDynamoDb.Geospatial", "Oproto.FluentDynamoDb.Encryption.Kms", "Oproto.FluentDynamoDb.BlobStorage.S3",
        "Oproto.FluentDynamoDb.Logging.Extensions", "Oproto.FluentDynamoDb.SystemTextJson", "Oproto.FluentDynamoDb.NewtonsoftJson",
        "Oproto.FluentDynamoDb.SourceGenerator",
        // BI4-008: the example projects are scanned too. A user copies an example, so a direct write there must be a decision.
        // None of them declares a [BlindIndex] entity, and each hit is a call of the AWS SDK (or a raw request) that does not go
        // through the entity mapper; see the OUT entries of the table.
        "examples",
    };

    // List A: the SDK write calls. List B: the serializers. List C: the assembly of an item or a request through a builder or a
    // table. List D: the places that create, replace or mutate the item of a write request, or the item of a put, or that declare
    // a method that does (an assignment such as "request.Item = item" is a write path as much as a call of the serializer is).
    // The mutation of an item dictionary under any variable name (the "AttributeValue dictionary mutation" token below) is found by
    // name: a variable declared as Dictionary<string, AttributeValue> in the same file, or a variable whose name ends in "item"
    // in any casing (item, Item, resolvedItem). A mutation after the serialization could overwrite or remove the index text.
    // The token of a list D entry is fixed, so that the table names the kind of site.
    private static readonly (string List, Regex Pattern, string? FixedToken)[] Lists =
    {
        ("A", new Regex(@"\b(PutItemAsync|UpdateItemAsync|DeleteItemAsync|BatchWriteItemAsync|TransactWriteItemsAsync|ExecuteStatementAsync|BatchExecuteStatementAsync|ExecuteTransactionAsync)\s*\("), null),
        ("B", new Regex(@"\b(ToDynamoDb|ToDynamoDbAsync|SerializeAsync)\s*(?:<[^>(]*>)?\s*\("), null),
        ("C", new Regex(@"(new PutItemRequest\b|new PutRequest\b|new Put\b|\bTransactWriteItem\b|\.WithItem\(|\.WithRequest\()"), null),
        ("D", new Regex(@"(?<![\w}])Item\s*=(?![=>])"), "Item = (assignment or initializer)"),
        ("D", new Regex(@"(?<![\w}])Item\s*(\[|\.(Add|Remove|Clear|TryAdd)\b)"), "Item mutation (index or Add/Remove/Clear)"),
        ("D", new Regex(@"\bPutRequest\s*=(?!=)"), "PutRequest = (assignment or initializer)"),
        ("D", new Regex(@"\bSetResolvedItem\s*\("), "SetResolvedItem (declaration or call)"),
        ("D", new Regex(@"\b(public|internal|private|protected)\b[^;=(]*\bWithItem\s*(?:<[^>(]*>)?\s*\("), "WithItem (declaration)"),
        ("D", new Regex(@"\b(public|internal|private|protected)\b[^;=(]*\bWithRequest\s*(?:<[^>(]*>)?\s*\("), "WithRequest (declaration)"),
    };
    // (list, file, token) -> (count, class, why)
    private static readonly (string List, string File, string Token, int Count, string Class, string Why)[] Classified =
    {
        ("A", "Oproto.FluentDynamoDb/Requests/Extensions/EntityExecuteAsyncExtensions.cs", "PutItemAsync", 1, "W0", "typed PutAsync: W1, with the error boundary; W9 and W21 when the builder holds a raw item or request (BYPASS)"),
        ("A", "Oproto.FluentDynamoDb/Requests/PutItemRequestBuilder.cs", "PutItemAsync", 1, "W0", "ToDynamoDbResponseAsync: W2, with the error boundary"),
        ("A", "Oproto.FluentDynamoDb/Requests/UpdateItemRequestBuilder.cs", "UpdateItemAsync", 1, "W5", "typed Update: W5 (the hash step runs before this call), W8 and W22 are bypasses (the caller's expression or request is sent as written); with the error boundary"),
        ("A", "Oproto.FluentDynamoDb/Requests/BatchWriteBuilder.cs", "BatchWriteItemAsync", 1, "W0", "typed batch: W4 (a put), with the error boundary"),
        ("A", "Oproto.FluentDynamoDb/Requests/TransactionWriteBuilder.cs", "TransactWriteItemsAsync", 1, "W0", "typed transaction: W3 (a put), W7 for an update item (its values are resolved by the update builder before the request is built), with the error boundary"),
        ("A", "Oproto.FluentDynamoDb/DynamoDbBatch.cs", "BatchWriteItemAsync", 1, "BYPASS", "W23: the raw writer holds no entity"),
        ("A", "Oproto.FluentDynamoDb/DynamoDbTransactions.cs", "TransactWriteItemsAsync", 1, "BYPASS", "W24: the raw writer holds no entity"),
        ("A", "Oproto.FluentDynamoDb/Requests/DeleteItemRequestBuilder.cs", "DeleteItemAsync", 1, "NA", "W10: a delete writes no index, with the error boundary"),
        ("A", "Oproto.FluentDynamoDb/Requests/Extensions/EntityExecuteAsyncExtensions.cs", "DeleteItemAsync", 1, "NA", "W10: typed DeleteAsync, with the error boundary"),
        ("A", "Oproto.FluentDynamoDb/Requests/PartiQLRequestBuilder.cs", "ExecuteStatementAsync", 3, "OUT", "W11: raw statement text, no entity"),
        ("A", "Oproto.FluentDynamoDb/Requests/BatchPartiQLBuilder.cs", "BatchExecuteStatementAsync", 1, "OUT", "W11: raw statement text, no entity"),
        ("A", "Oproto.FluentDynamoDb/Storage/DynamicTable.cs", "DeleteItemAsync", 2, "OUT", "W12, W25: the dynamic table has no entity metadata"),
        ("A", "Oproto.FluentDynamoDb/Storage/DynamicTable.cs", "PutItemAsync", 2, "OUT", "W12, W25: the dynamic table has no entity metadata"),
        ("A", "Oproto.FluentDynamoDb/Storage/DynamicTable.cs", "UpdateItemAsync", 1, "OUT", "W25: the dynamic table has no entity metadata"),

        ("B", "Oproto.FluentDynamoDb/Hydration/IAsyncEntityHydrator.cs", "SerializeAsync", 1, "NA", "declaration of the hydrator method"),
        ("B", "Oproto.FluentDynamoDb/Requests/PutItemRequestBuilder.cs", "ToDynamoDb", 1, "W0", "sync serialization of an entity without a hydrator; an entity with a blind index has one (its source is [Encrypted]) and its sync ToDynamoDb throws NotSupportedException, so the builder defers"),
        ("B", "Oproto.FluentDynamoDb/Requests/PutItemRequestBuilder.cs", "SerializeAsync", 1, "W0", "W2: the deferred entity is serialized by the hydrator"),
        ("B", "Oproto.FluentDynamoDb/Requests/Extensions/EntityExecuteAsyncExtensions.cs", "SerializeAsync", 1, "W0", "W1: the deferred entity is serialized by the hydrator"),
        ("B", "Oproto.FluentDynamoDb/Requests/BatchWriteBuilder.cs", "SerializeAsync", 1, "W0", "W4: the deferred resolver"),
        ("B", "Oproto.FluentDynamoDb/Requests/TransactionWriteBuilder.cs", "SerializeAsync", 1, "W0", "W3: the deferred resolver"),
        ("B", "Oproto.FluentDynamoDb/Storage/DynamicTable.cs", "ToDynamoDb", 1, "OUT", "W12: DynamicEntity.ToDynamoDb"),
        ("B", "Oproto.FluentDynamoDb/Entities/DynamicEntity.cs", "ToDynamoDb", 3, "OUT", "W12: the dynamic entity has no blind index"),
        ("B", "Oproto.FluentDynamoDb/Entities/IDynamoDbEntity.cs", "ToDynamoDb", 2, "NA", "declaration of the interface method"),
        ("B", "Oproto.FluentDynamoDb/Entities/DynamicFieldCollection.cs", "ToDynamoDb", 2, "NA", "W12: SetMap writes a nested [DynamoDbEntity] as a map; a nested type cannot have a blind index (BIDX008) and the sync mapper of an entity with an [Encrypted] source throws"),
        ("B", "Oproto.FluentDynamoDb.SourceGenerator/Generators/HydratorGenerator.cs", "SerializeAsync", 1, "W0", "emitted hydrator method"),
        ("B", "Oproto.FluentDynamoDb.SourceGenerator/Generators/HydratorGenerator.cs", "ToDynamoDbAsync", 1, "W0", "the emitted hydrator calls the generated ToDynamoDbAsync"),
        ("B", "Oproto.FluentDynamoDb.SourceGenerator/Generators/MapperGenerator.cs", "ToDynamoDb", 7, "NA", "emitted sync mapper, stubs and nested [DynamoDbEntity] mappers (BIDX008: no blind index there)"),
        ("B", "Oproto.FluentDynamoDb.SourceGenerator/Generators/MapperGenerator.cs", "ToDynamoDbAsync", 1, "W0", "the emitted async mapper: the one place the index is computed"),

        ("C", "Oproto.FluentDynamoDb/Requests/PutItemRequestBuilder.cs", "new PutItemRequest", 1, "W0", "the builder's own request"),
        ("C", "Oproto.FluentDynamoDb/Requests/Extensions/EntityExecuteAsyncExtensions.cs", ".WithItem(", 1, "W0", "WithItem(entity) delegates to the builder"),
        ("C", "Oproto.FluentDynamoDb/Requests/BatchWriteBuilder.cs", "new PutRequest", 2, "W0", "W4: the put request of the batch, filled from the builder (deferred or not)"),
        ("C", "Oproto.FluentDynamoDb/Requests/TransactionWriteBuilder.cs", "TransactWriteItem", 6, "W0", "W3: the items of the transaction"),
        ("C", "Oproto.FluentDynamoDb/Requests/TransactionWriteBuilder.cs", "new Put", 2, "W0", "W3: the put of the transaction, filled from the builder (deferred or not)"),
        ("C", "Oproto.FluentDynamoDb/Storage/DynamicTable.cs", "new PutItemRequest", 1, "OUT", "W12: the dynamic table"),
        ("C", "Oproto.FluentDynamoDb/Storage/DynamicTable.cs", ".WithRequest(", 2, "OUT", "W12, W25: the dynamic table"),
        ("C", "Oproto.FluentDynamoDb/Storage/GenericTable.cs", ".WithItem(", 1, "W0", "Put<T>(entity) delegates to the builder"),
        ("C", "Oproto.FluentDynamoDb/Storage/GenericTable.cs", ".WithRequest(", 6, "BYPASS", "W21, W22: the prebuilt request forms; the caller's request is sent unchanged"),
        ("C", "Oproto.FluentDynamoDb.SourceGenerator/Generators/TableGenerator.cs", ".WithItem(", 8, "W0", "the generated table's Put overloads: an entity (W0) or a raw dictionary (W9 BYPASS)"),
        ("C", "Oproto.FluentDynamoDb.SourceGenerator/Generators/TableGenerator.cs", ".WithRequest(", 6, "BYPASS", "W21, W22: the generated table's prebuilt request forms"),
        ("D", "Oproto.FluentDynamoDb/Storage/DynamicTable.cs", "Item = (assignment or initializer)", 1, "OUT", "W12: the dynamic table puts a DynamicEntity item; it has no entity metadata and no blind index"),
        ("D", "Oproto.FluentDynamoDb/Requests/TransactionWriteBuilder.cs", "SetResolvedItem (declaration or call)", 1, "W0", "W3: the deferred resolver hands the serialized entity to the put builder"),
        ("D", "Oproto.FluentDynamoDb/Requests/TransactionWriteBuilder.cs", "Item = (assignment or initializer)", 2, "W0", "W3: the item of the transact put, from the builder or from the deferred resolver"),
        ("D", "Oproto.FluentDynamoDb/Requests/QueryRequestBuilder.cs", "WithRequest (declaration)", 1, "READ", "a prebuilt query request: not a write"),
        ("D", "Oproto.FluentDynamoDb/Requests/ScanRequestBuilder.cs", "WithRequest (declaration)", 1, "READ", "a prebuilt scan request: not a write"),
        ("D", "Oproto.FluentDynamoDb/Requests/GetItemRequestBuilder.cs", "WithRequest (declaration)", 1, "READ", "a prebuilt get request: not a write"),
        ("D", "Oproto.FluentDynamoDb/Requests/DeleteItemRequestBuilder.cs", "WithRequest (declaration)", 1, "NA", "W10: a prebuilt delete request carries a key and writes no index"),
        ("D", "Oproto.FluentDynamoDb/Requests/UpdateItemRequestBuilder.cs", "WithRequest (declaration)", 1, "BYPASS", "W22: a prebuilt update request is sent unchanged, with the error boundary (a chained Set(lambda) adds the W5 behavior for its own expression)"),
        ("D", "Oproto.FluentDynamoDb/Requests/UpdateItemRequestBuilder.cs", MutationToken, 3, "W5", "the expression values of the request (:p0, ...), not an item: the encrypt step and the blind index hash step replace a parameter value in the request's own copy"),
        ("D", "Oproto.FluentDynamoDb/Requests/PutItemRequestBuilder.cs", "SetResolvedItem (declaration or call)", 2, "W0", "W1 to W4: the declaration, and the deferred serialization of the entity inside the builder"),
        ("D", "Oproto.FluentDynamoDb/Requests/PutItemRequestBuilder.cs", "Item = (assignment or initializer)", 4, "W0", "SetResolvedItem (W0), WithItem(entity) with a sync mapper (W0), WithItem(Dictionary) (BYPASS, W9), WithItem(item, mapper) (BYPASS, W9)"),
        ("D", "Oproto.FluentDynamoDb/Requests/PutItemRequestBuilder.cs", "WithRequest (declaration)", 1, "BYPASS", "W21: the prebuilt put request is sent unchanged, with the error boundary"),
        ("D", "Oproto.FluentDynamoDb/Requests/PutItemRequestBuilder.cs", "WithItem (declaration)", 3, "W0", "WithItem(entity) is W0, WithItem(Dictionary) and WithItem(item, mapper) are BYPASS (W9)"),
        ("D", "Oproto.FluentDynamoDb/Requests/BatchWriteBuilder.cs", "PutRequest = (assignment or initializer)", 2, "W0", "W4: the put request of the batch, filled from the builder (deferred or not)"),
        ("D", "Oproto.FluentDynamoDb/Requests/BatchWriteBuilder.cs", "SetResolvedItem (declaration or call)", 1, "W0", "W4: the deferred resolver hands the serialized entity to the put builder"),
        ("D", "Oproto.FluentDynamoDb/Requests/BatchWriteBuilder.cs", "Item = (assignment or initializer)", 2, "W0", "W4: the item of the batch put, from the builder or from the deferred resolver"),
        ("D", "Oproto.FluentDynamoDb/Requests/Extensions/EntityExecuteAsyncExtensions.cs", "WithItem (declaration)", 1, "W0", "WithItem(entity) of the typed put delegates to the builder (W1)"),
        ("D", "Oproto.FluentDynamoDb/Requests/Extensions/EntityExecuteAsyncExtensions.cs", "SetResolvedItem (declaration or call)", 1, "W0", "W1: the typed PutAsync hands the serialized entity to the put builder"),
        ("D", "Oproto.FluentDynamoDb.Geospatial/SpatialQueryExtensions.cs", "Item = (assignment or initializer)", 2, "READ", "an anonymous type that pairs a query result item with its distance: not a write"),
        ("D", "Oproto.FluentDynamoDb/Providers/BlobStorage/BlobStorageHelper.cs", MutationToken, 1, "NA", "UpdateItemWithReferenceKeys: after the serialization (put, batch put, transaction put) it sets the reference key of each [BlobStorage] attribute; a blind index property cannot be a blob (BIDX), so it never touches an index attribute"),
        ("D", "Oproto.FluentDynamoDb/Storage/DynamicTable.cs", MutationToken, 4, "OUT", "W12: the key of a dynamic table request (partition and sort key), no entity metadata and no blind index"),
        ("D", "Oproto.FluentDynamoDb/Requests/BlindIndexErrorBoundary.cs", MutationToken, 1, "NA", "the boundary removes the declared index attributes from the item of an SDK exception in place; it never writes an index"),
        ("D", "Oproto.FluentDynamoDb/Requests/BlindIndexSearch.cs", MutationToken, 1, "READ", "a search by a blind index: a copy of the expression values of a Query or Scan request in which each placeholder gets the stored text of the terminal call; not an item and not a write"),
        ("D", "Oproto.FluentDynamoDb/Requests/AttributeValueInternal.cs", MutationToken, 18, "NA", "the expression attribute values of a request (:p0, ...), not an item"),
        ("D", "Oproto.FluentDynamoDb/Expressions/UpdateExpressionTranslator.cs", MutationToken, 1, "W5", "the map of a nested update value (a map attribute, not the item)"),
        ("D", "Oproto.FluentDynamoDb/Logging/SensitiveDataRedactor.cs", MutationToken, 3, "NA", "a redacted copy of an item for the log; never sent"),
        ("D", "Oproto.FluentDynamoDb/Entities/DynamicFieldCollection.cs", MutationToken, 21, "W0", "the dynamic fields of an entity: the generated ToDynamoDbAsync adds them after the mapped properties and skips every mapped attribute name, the index attribute included, so a dynamic field named like the index is ignored (BlindIndexWritePathMatrixTests.W1_Put_OfADynamicFieldNamedLikeTheIndexAttribute_KeepsTheLibraryValue)"),
        ("D", "Oproto.FluentDynamoDb/Utility/AttributeValueConverter.cs", MutationToken, 1, "NA", "converts a string dictionary to a map value; not an item"),
        ("D", "Oproto.FluentDynamoDb.Geospatial/SpatialQueryExtensions.cs", MutationToken, 1, "READ", "builds a result of a spatial query: not a write"),
        ("D", "Oproto.FluentDynamoDb.SourceGenerator/Generators/BlindIndexEmitter.cs", MutationToken, 1, "W0", "the emitted code that writes the index attribute: the one place the index is put into the item"),
        ("D", "Oproto.FluentDynamoDb.SourceGenerator/Generators/MapperGenerator.cs", MutationToken, 37, "W0", "the emitted mappers: each property writes its own attribute, the blind index code after the property loop writes the index attribute, and the dynamic fields skip mapped names"),
        ("D", "Oproto.FluentDynamoDb.SourceGenerator/Generators/StreamMapperGenerator.cs", MutationToken, 1, "READ", "the stream mapper builds an AttributeValue image from the SDK type: a read"),
        // BI4-008: the example projects (OUT: raw SDK or request code, or an example entity without [BlindIndex])
        ("A", "examples/DynamicTableDemo/Program.cs", "UpdateItemAsync", 2, "OUT", "the dynamic table has no entity metadata and no blind index (W12, W25); the hits are the example methods named like the SDK call"),
        ("A", "examples/DynamicTableDemo/Program.cs", "DeleteItemAsync", 2, "OUT", "the dynamic table has no entity metadata and no blind index (W12, W25); the hits are the example methods named like the SDK call"),
        ("C", "examples/EncryptionDemo/Program.cs", ".WithItem(", 2, "OUT", "the example serializes an entity of the example (none declares [BlindIndex], see TheExamples_DeclareNoBlindIndex); an entity that declares one is written by the generated ToDynamoDbAsync like any other"),
        ("A", "examples/TransactionDemo/TransactionComparison.cs", "TransactWriteItemsAsync", 1, "OUT", "the example calls the AWS SDK with a request it builds itself and does not use the entity mapper, so no blind index can be involved; a user who copies it and adds a [BlindIndex] entity must write the index text (BlindIndexAlgorithm.ComputeStoredValueAsync) or use the Put builder"),
        ("C", "examples/TransactionDemo/TransactionComparison.cs", "TransactWriteItem", 3, "OUT", "the example calls the AWS SDK with a request it builds itself and does not use the entity mapper, so no blind index can be involved; a user who copies it and adds a [BlindIndex] entity must write the index text (BlindIndexAlgorithm.ComputeStoredValueAsync) or use the Put builder"),
        ("C", "examples/TransactionDemo/TransactionComparison.cs", "new Put", 2, "OUT", "the example calls the AWS SDK with a request it builds itself and does not use the entity mapper, so no blind index can be involved; a user who copies it and adds a [BlindIndex] entity must write the index text (BlindIndexAlgorithm.ComputeStoredValueAsync) or use the Put builder"),
        ("D", "examples/TransactionDemo/TransactionComparison.cs", "Item = (assignment or initializer)", 2, "OUT", "the example calls the AWS SDK with a request it builds itself and does not use the entity mapper, so no blind index can be involved; a user who copies it and adds a [BlindIndex] entity must write the index text (BlindIndexAlgorithm.ComputeStoredValueAsync) or use the Put builder"),
        ("A", "examples/OperationSamples/Samples/TransactionWriteSamples.cs", "TransactWriteItemsAsync", 1, "OUT", "the example calls the AWS SDK with a request it builds itself and does not use the entity mapper, so no blind index can be involved; a user who copies it and adds a [BlindIndex] entity must write the index text (BlindIndexAlgorithm.ComputeStoredValueAsync) or use the Put builder"),
        ("C", "examples/OperationSamples/Samples/TransactionWriteSamples.cs", "TransactWriteItem", 4, "OUT", "the example calls the AWS SDK with a request it builds itself and does not use the entity mapper, so no blind index can be involved; a user who copies it and adds a [BlindIndex] entity must write the index text (BlindIndexAlgorithm.ComputeStoredValueAsync) or use the Put builder"),
        ("C", "examples/OperationSamples/Samples/TransactionWriteSamples.cs", "new Put", 1, "OUT", "the example calls the AWS SDK with a request it builds itself and does not use the entity mapper, so no blind index can be involved; a user who copies it and adds a [BlindIndex] entity must write the index text (BlindIndexAlgorithm.ComputeStoredValueAsync) or use the Put builder"),
        ("D", "examples/OperationSamples/Samples/TransactionWriteSamples.cs", "Item = (assignment or initializer)", 1, "OUT", "the example calls the AWS SDK with a request it builds itself and does not use the entity mapper, so no blind index can be involved; a user who copies it and adds a [BlindIndex] entity must write the index text (BlindIndexAlgorithm.ComputeStoredValueAsync) or use the Put builder"),
        ("C", "examples/OperationSamples/Samples/TransactionWriteSamples.cs", ".WithItem(", 2, "OUT", "the example serializes an entity of the example (none declares [BlindIndex], see TheExamples_DeclareNoBlindIndex); an entity that declares one is written by the generated ToDynamoDbAsync like any other"),
        ("A", "examples/OperationSamples/Samples/DeleteSamples.cs", "DeleteItemAsync", 1, "OUT", "a raw DeleteItemRequest: a delete writes no index"),
        ("A", "examples/OperationSamples/Samples/BatchWriteSamples.cs", "BatchWriteItemAsync", 1, "OUT", "the example calls the AWS SDK with a request it builds itself and does not use the entity mapper, so no blind index can be involved; a user who copies it and adds a [BlindIndex] entity must write the index text (BlindIndexAlgorithm.ComputeStoredValueAsync) or use the Put builder"),
        ("C", "examples/OperationSamples/Samples/BatchWriteSamples.cs", "new PutRequest", 3, "OUT", "the example calls the AWS SDK with a request it builds itself and does not use the entity mapper, so no blind index can be involved; a user who copies it and adds a [BlindIndex] entity must write the index text (BlindIndexAlgorithm.ComputeStoredValueAsync) or use the Put builder"),
        ("D", "examples/OperationSamples/Samples/BatchWriteSamples.cs", "PutRequest = (assignment or initializer)", 3, "OUT", "the example calls the AWS SDK with a request it builds itself and does not use the entity mapper, so no blind index can be involved; a user who copies it and adds a [BlindIndex] entity must write the index text (BlindIndexAlgorithm.ComputeStoredValueAsync) or use the Put builder"),
        ("D", "examples/OperationSamples/Samples/BatchWriteSamples.cs", "Item = (assignment or initializer)", 3, "OUT", "the example calls the AWS SDK with a request it builds itself and does not use the entity mapper, so no blind index can be involved; a user who copies it and adds a [BlindIndex] entity must write the index text (BlindIndexAlgorithm.ComputeStoredValueAsync) or use the Put builder"),
        ("C", "examples/OperationSamples/Samples/BatchWriteSamples.cs", ".WithItem(", 6, "OUT", "the example serializes an entity of the example (none declares [BlindIndex], see TheExamples_DeclareNoBlindIndex); an entity that declares one is written by the generated ToDynamoDbAsync like any other"),
        ("D", "examples/OperationSamples/Samples/GetSamples.cs", "Item mutation (index or Add/Remove/Clear)", 7, "READ", "reads of response.Item after a GetItem: not a write"),
        ("A", "examples/OperationSamples/Samples/UpdateSamples.cs", "UpdateItemAsync", 1, "OUT", "a raw UpdateItemRequest that the example builds and sends unchanged (W22); a raw request is a bypass (W22), and no example declares [BlindIndex]"),
        ("A", "examples/OperationSamples/Samples/PutSamples.cs", "PutItemAsync", 1, "OUT", "the example calls the AWS SDK with a request it builds itself and does not use the entity mapper, so no blind index can be involved; a user who copies it and adds a [BlindIndex] entity must write the index text (BlindIndexAlgorithm.ComputeStoredValueAsync) or use the Put builder"),
        ("C", "examples/OperationSamples/Samples/PutSamples.cs", "new PutItemRequest", 1, "OUT", "the example calls the AWS SDK with a request it builds itself and does not use the entity mapper, so no blind index can be involved; a user who copies it and adds a [BlindIndex] entity must write the index text (BlindIndexAlgorithm.ComputeStoredValueAsync) or use the Put builder"),
        ("D", "examples/OperationSamples/Samples/PutSamples.cs", "Item = (assignment or initializer)", 1, "OUT", "the example calls the AWS SDK with a request it builds itself and does not use the entity mapper, so no blind index can be involved; a user who copies it and adds a [BlindIndex] entity must write the index text (BlindIndexAlgorithm.ComputeStoredValueAsync) or use the Put builder"),
        ("C", "examples/OperationSamples/Samples/PutSamples.cs", ".WithItem(", 2, "OUT", "the example serializes an entity of the example (none declares [BlindIndex], see TheExamples_DeclareNoBlindIndex); an entity that declares one is written by the generated ToDynamoDbAsync like any other"),
        ("C", "examples/Examples.Tests/TransactionDemo/TransactionAtomicityPropertyTests.cs", ".WithItem(", 2, "OUT", "the example serializes an entity of the example (none declares [BlindIndex], see TheExamples_DeclareNoBlindIndex); an entity that declares one is written by the generated ToDynamoDbAsync like any other"),
        ("B", "examples/Examples.Tests/JsonBlobDemo/JsonBlobRoundTripTests.cs", "ToDynamoDb", 3, "OUT", "the example serializes an entity of the example (none declares [BlindIndex], see TheExamples_DeclareNoBlindIndex); an entity that declares one is written by the generated ToDynamoDbAsync like any other"),
    };

    private static readonly HashSet<string> Allowed = new() { "W0", "BYPASS", "OUT", "W5", "NA", "READ" };

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "Oproto.FluentDynamoDb.sln")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }

    private const string MutationToken = "AttributeValue dictionary mutation (name[...] = / Add / Remove / Clear / TryAdd)";
    private static readonly Regex DeclaredDictionary = new(@"Dictionary<string,\s*AttributeValue>\??\s+(\w+)\b", RegexOptions.Compiled);
    private static readonly Regex AssignedDictionary = new(@"\b(\w+)\s*=\s*new Dictionary<string,\s*AttributeValue>", RegexOptions.Compiled);
    private static readonly Regex IndexerAssignment = new(@"(?<![\w])(?:\w+\.)*(\w+)\s*\[[^\]]*\]\s*=(?![=>])", RegexOptions.Compiled);
    private static readonly Regex MutatingCall = new(@"(?<![\w])(?:\w+\.)*(\w+)\.(Add|Remove|Clear|TryAdd)\s*\(", RegexOptions.Compiled);
    private static readonly Regex ItemName = new(@"[iI]tem$", RegexOptions.Compiled);
    private static void ScanText(string relative, IEnumerable<string> lines, Dictionary<(string, string, string), int> found)
    {
        var all = lines.Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)).ToList();
        // the variables of the file that hold a Dictionary<string, AttributeValue>: a field, a parameter, a local
        var dictionaries = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in all)
        {
            foreach (Match m in DeclaredDictionary.Matches(line))
            {
                dictionaries.Add(m.Groups[1].Value);
            }
            foreach (Match m in AssignedDictionary.Matches(line))
            {
                dictionaries.Add(m.Groups[1].Value);
            }
        }
        bool IsItemDictionary(string name) => dictionaries.Contains(name) || ItemName.IsMatch(name);
        void Count(string list, string token)
        {
            var key = (list, relative, token);
            found[key] = found.GetValueOrDefault(key) + 1;
        }
        foreach (var line in all)
        {
            foreach (var (list, pattern, fixedToken) in Lists)
            {
                foreach (Match match in pattern.Matches(line))
                {
                    Count(list, fixedToken ?? match.Groups[1].Value);
                }
            }
            foreach (Match m in IndexerAssignment.Matches(line))
            {
                if (IsItemDictionary(m.Groups[1].Value))
                {
                    Count("D", MutationToken);
                }
            }
            foreach (Match m in MutatingCall.Matches(line))
            {
                if (IsItemDictionary(m.Groups[1].Value))
                {
                    Count("D", MutationToken);
                }
            }
        }
    }
    private static Dictionary<(string List, string File, string Token), int> Scan() => Scan(RepositoryRoot(), Projects);
    private static Dictionary<(string List, string File, string Token), int> Scan(string root, IEnumerable<string> projects)
    {
        var found = new Dictionary<(string, string, string), int>();
        foreach (var project in projects)
        {
            // a missing root throws: the guard cannot silently stop scanning a project
            var projectDirectory = Path.Combine(root, project);
            foreach (var file in Directory.EnumerateFiles(projectDirectory, "*.cs", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (relative.Contains("/obj/") || relative.Contains("/bin/"))
                {
                    continue;
                }
                ScanText(relative, File.ReadLines(file), found);
            }
        }
        return found;
    }
    private static List<string> Unclassified(Dictionary<(string List, string File, string Token), int> found)
    {
        var expected = Classified.ToDictionary(c => (c.List, c.File, c.Token), c => c.Count);
        return found
            .Where(f => !expected.TryGetValue(f.Key, out var count) || count != f.Value)
            .Select(f => $"{f.Key.List} {f.Key.File} '{f.Key.Token}' x{f.Value} (classified: {(expected.TryGetValue(f.Key, out var c) ? c.ToString() : "none")})")
            .ToList();
    }

    [Fact]
    public void EverySiteThatWritesOrSerializesAnItem_IsClassified_AndTheTableHasNoStaleEntry()
    {
        var found = Scan();
        var expected = Classified.ToDictionary(c => (c.List, c.File, c.Token), c => c.Count);
        var unclassified = Unclassified(found);
        var stale = expected
            .Where(e => !found.TryGetValue(e.Key, out var count) || count != e.Value)
            .Select(e => $"{e.Key.List} {e.Key.File} '{e.Key.Token}' x{e.Value}")
            .ToList();

        string.Join("\n", unclassified).Should().BeEmpty("a new or changed site must be classified here, and given a test, before it ships (specification 5.5)");
        string.Join("\n", stale).Should().BeEmpty("the classified site moved or was removed: update the table");
    }

    [Fact]
    public void AMutationOfAnItemDictionary_InAnUnclassifiedFile_FailsTheGuardUntilItIsClassified()
    {
        // BI4-006: the item of a write mutated after the serialization, under a variable name that is not "Item"
        var lines = new[]
        {
            "    private static void Patch(Dictionary<string, AttributeValue> serialized)",
            "    {",
            "        serialized[\"ssn_idx\"] = new AttributeValue { S = \"x\" };",
            "    }",
        };
        var found = new Dictionary<(string, string, string), int>();
        ScanText("Oproto.FluentDynamoDb/Requests/APostSerializationPatch.cs", lines, found);

        found.Should().ContainKey(("D", "Oproto.FluentDynamoDb/Requests/APostSerializationPatch.cs", MutationToken));
        var unclassified = Unclassified(found.ToDictionary(k => (k.Key.Item1, k.Key.Item2, k.Key.Item3), k => k.Value));
        unclassified.Should().ContainSingle("the guard fails for a site that nobody classified").Which.Should().Contain("classified: none");
    }

    [Fact]
    public void TheGuard_ScansTheExampleProjects()
    {
        // BI4-008: the examples are a scanned root, and the scan really finds their direct SDK writes
        Projects.Should().Contain("examples");
        Scan().Keys.Should().Contain(k => k.List == "A" && k.File.StartsWith("examples/", StringComparison.Ordinal) && k.Token == "TransactWriteItemsAsync");
        Classified.Should().Contain(c => c.File == "examples/OperationSamples/Samples/PutSamples.cs" && c.Token == "PutItemAsync");
    }
    [Fact]
    public void ANewDirectSdkWriteInAnExample_FailsTheGuardUntilItIsClassified()
    {
        // BI4-008 negative: a synthetic example with an unclassified SDK write, an item assignment and a mutation
        var root = Path.Combine(Path.GetTempPath(), "bi-guard-" + Guid.NewGuid().ToString("N"));
        try
        {
            var directory = Path.Combine(root, "examples", "NewDemo");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "Program.cs"), string.Join("\n", new[]
            {
                "var item = new Dictionary<string, AttributeValue>();",
                "item[\"ssn_idx\"] = new AttributeValue { S = \"x\" };",
                "await client.PutItemAsync(new PutItemRequest { TableName = \"t\", Item = item });",
            }));
            var found = Scan(root, new[] { "examples" });
            found.Keys.Should().Contain(k => k.List == "A" && k.Token == "PutItemAsync");
            var unclassified = Unclassified(found);
            unclassified.Should().NotBeEmpty("a write in an example that nobody classified fails the guard");
            unclassified.Should().OnlyContain(u => u.Contains("examples/NewDemo/Program.cs") && u.Contains("classified: none"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
    [Fact]
    public void TheGuard_FailsWhenAScannedRootIsMissing()
    {
        var act = () => Scan(Path.Combine(Path.GetTempPath(), "bi-guard-missing-" + Guid.NewGuid().ToString("N")), new[] { "examples" });
        act.Should().Throw<DirectoryNotFoundException>("a renamed or removed root must not make the guard pass without scanning");
    }
    [Fact]
    public void TheExamples_DeclareNoBlindIndex()
    {
        // The classification of the example entity writers (OUT, "no [BlindIndex] entity") holds only while that is true.
        var root = RepositoryRoot();
        var files = Directory.EnumerateFiles(Path.Combine(root, "examples"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .ToList();
        files.Should().NotBeEmpty();
        var users = files.Where(f => File.ReadLines(f).Any(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal) && l.Contains("BlindIndex", StringComparison.Ordinal)))
            .Select(f => Path.GetRelativePath(root, f)).ToList();
        string.Join("\n", users).Should().BeEmpty("an example that declares [BlindIndex] must have its write paths classified as W0, not OUT");
    }
    [Fact]
    public void EveryClassificationIsOneOfTheKnownClasses_AndExplained()
    {
        Classified.Should().OnlyContain(c => Allowed.Contains(c.Class));
        Classified.Should().OnlyContain(c => c.Why.Length > 10);
        Classified.Select(c => (c.List, c.File, c.Token)).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void ThePathsThatWriteTheIndex_AreTheOnlyW0Sites_OfTheGeneratedMapper()
    {
        // the generated ToDynamoDbAsync is the single place that computes an index
        Classified.Where(c => c.List == "B" && c.Class == "W0" && c.File.EndsWith("MapperGenerator.cs", StringComparison.Ordinal))
            .Should().ContainSingle(c => c.Token == "ToDynamoDbAsync");
    }

    // The negative fixtures: a new writer of a request item must fail the guard until someone classifies it.
    [Theory]
    [InlineData("        request.Item = item;", "Item = (assignment or initializer)")]
    [InlineData("        var request = new PutItemRequest { TableName = t, Item = item };", "Item = (assignment or initializer)")]
    [InlineData("        request.Item[\"ssn_idx\"] = value;", "Item mutation (index or Add/Remove/Clear)")]
    [InlineData("        request.Item.Remove(\"ssn_idx\");", "Item mutation (index or Add/Remove/Clear)")]
    [InlineData("        item[\"ssn_idx\"] = new AttributeValue { S = value };", MutationToken)]
    [InlineData("        resolvedItem[\"ssn_idx\"] = value;", MutationToken)]
    [InlineData("        item.Remove(\"ssn_idx\");", MutationToken)]
    [InlineData("        Item.TryAdd(\"ssn_idx\", value);", MutationToken)]
    [InlineData("        new WriteRequest { PutRequest = new PutRequest { Item = item } };", "PutRequest = (assignment or initializer)")]
    [InlineData("    public void SetResolvedItem(Dictionary<string, AttributeValue> item)", "SetResolvedItem (declaration or call)")]
    [InlineData("    public MyBuilder<T> WithItem(Dictionary<string, AttributeValue> item)", "WithItem (declaration)")]
    [InlineData("    internal MyBuilder<T> WithRequest(PutItemRequest request)", "WithRequest (declaration)")]
    [InlineData("        await client.PutItemAsync(request, ct);", "PutItemAsync")]
    [InlineData("        var item = TEntity.ToDynamoDb(entity, options);", "ToDynamoDb")]
    public void ANewEntityWriter_InAnUnclassifiedFile_IsFoundByTheScannerAndIsNotClassified(string line, string token)
    {
        var found = new Dictionary<(string, string, string), int>();
        ScanText("Oproto.FluentDynamoDb/Requests/ANewEntityWriter.cs", new[] { line }, found);
        found.Keys.Should().Contain(k => k.Item3 == token, "the scanner must recognize this kind of site");
        var classified = Classified.Select(c => (c.List, c.File, c.Token)).ToHashSet();
        found.Keys.Should().OnlyContain(k => !classified.Contains(k), "an unlisted file has no classification, so the guard fails until one is added");
    }
    [Theory]
    [InlineData("        if (a.Item == b) { }")]
    [InlineData("        Func<int, int> f = Item => Item;")]
    public void TheScanner_DoesNotTreatAComparisonOrALambdaAsAnAssignment(string line)
    {
        var found = new Dictionary<(string, string, string), int>();
        ScanText("X.cs", new[] { line }, found);
        found.Keys.Should().NotContain(k => k.Item3 == "Item = (assignment or initializer)");
    }
}
