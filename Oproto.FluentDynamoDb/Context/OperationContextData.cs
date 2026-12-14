using Amazon.DynamoDBv2.Model;
using Amazon.Runtime;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Hydration;
using Oproto.FluentDynamoDb.Mapping;

namespace Oproto.FluentDynamoDb.Context;

/// <summary>
/// Contains metadata and response details from a DynamoDB operation.
/// This class is populated automatically by Primary API methods and accessible via DynamoDbOperationContext.Current.
/// </summary>
public class OperationContextData
{
    // === Operation Metadata ===
    
    /// <summary>
    /// The type of operation that was executed (Query, GetItem, UpdateItem, etc.).
    /// </summary>
    public string? OperationType { get; set; }

    /// <summary>
    /// The table name the operation was executed against.
    /// </summary>
    public string? TableName { get; set; }

    /// <summary>
    /// The index name if the operation used an index.
    /// </summary>
    public string? IndexName { get; set; }

    // === Capacity & Performance ===
    
    /// <summary>
    /// Consumed capacity information from the operation.
    /// Available when ReturnConsumedCapacity is configured on the request.
    /// </summary>
    public ConsumedCapacity? ConsumedCapacity { get; set; }

    /// <summary>
    /// Number of items returned by the operation (for Query/Scan).
    /// </summary>
    public int? ItemCount { get; set; }

    /// <summary>
    /// Number of items evaluated before applying filter expression (for Query/Scan).
    /// </summary>
    public int? ScannedCount { get; set; }

    /// <summary>
    /// Item collection metrics (for operations that modify indexed attributes).
    /// Available when ReturnItemCollectionMetrics is configured on the request.
    /// </summary>
    public ItemCollectionMetrics? ItemCollectionMetrics { get; set; }

    // === Pagination ===
    
    /// <summary>
    /// The last evaluated key for pagination (for Query/Scan).
    /// Null if there are no more pages.
    /// </summary>
    public Dictionary<string, AttributeValue>? LastEvaluatedKey { get; set; }

    // === Raw Response Data ===
    
    /// <summary>
    /// Raw items from Query/Scan operations before deserialization.
    /// This is a reference to the response object's Items collection.
    /// </summary>
    public List<Dictionary<string, AttributeValue>>? RawItems { get; set; }

    /// <summary>
    /// Raw item from GetItem operation before deserialization.
    /// This is a reference to the response object's Item dictionary.
    /// </summary>
    public Dictionary<string, AttributeValue>? RawItem { get; set; }

    // === Pre/Post Operation Values ===
    
    /// <summary>
    /// Attribute values before the operation (from ReturnValues = ALL_OLD or UPDATED_OLD).
    /// Available for UpdateItem, DeleteItem, and PutItem operations when ReturnValues is configured.
    /// </summary>
    public Dictionary<string, AttributeValue>? PreOperationValues { get; set; }

    /// <summary>
    /// Attribute values after the operation (from ReturnValues = ALL_NEW or UPDATED_NEW).
    /// Available for UpdateItem and PutItem operations when ReturnValues is configured.
    /// </summary>
    public Dictionary<string, AttributeValue>? PostOperationValues { get; set; }

    // === Encryption Context (Migrated) ===
    
    /// <summary>
    /// Encryption context identifier (e.g., tenant ID, customer ID).
    /// This replaces the standalone EncryptionContext.Current property.
    /// </summary>
    public string? EncryptionContextId { get; set; }

    // === Response Metadata ===
    
    /// <summary>
    /// AWS response metadata (request ID, etc.).
    /// </summary>
    public ResponseMetadata? ResponseMetadata { get; set; }

    /// <summary>
    /// True while a terminal that installed this object in <see cref="DynamoDbOperationContext.Current"/> has not
    /// finished. <see cref="DynamoDbOperationContext.Current"/> does not return such an object: it returns
    /// <see cref="Before"/>, so a caller sees the last completed operation until this one completes.
    /// </summary>
    internal bool IsInFlight { get; private set; }

    /// <summary>
    /// The context that was current when a terminal installed this object. Released by <see cref="Complete"/>.
    /// </summary>
    internal OperationContextData? Before { get; private set; }

    /// <summary>
    /// Creates the object that a terminal installs synchronously in the caller's async flow and fills when the
    /// operation completes (see <see cref="DynamoDbOperationContext.BeginOperation"/>).
    /// </summary>
    internal static OperationContextData CreateInFlight(OperationContextData? before) => new()
    {
        IsInFlight = true,
        Before = before,
    };

    /// <summary>
    /// Fills this object from the finished operation and makes it the visible
    /// <see cref="DynamoDbOperationContext.Current"/> of the flow that installed it.
    /// </summary>
    internal void Complete(OperationContextData result)
    {
        CopyFrom(result);
        Before = null;
        // Last: the object becomes visible only once every property is set.
        IsInFlight = false;
    }

    /// <summary>
    /// Completes this object with the result of a terminal whose last fallible step (mapping, hydration, the
    /// blind index re-check) has succeeded, and raises the diagnostic event once.
    /// </summary>
    internal void Publish(OperationContextData result)
    {
        Complete(result);
        DynamoDbOperationContextDiagnostics.RaiseContextAssigned(this);
    }

    /// <summary>
    /// Returns a shallow copy: every property of the copy refers to the same value as this instance.
    /// <see cref="DynamoDbOperationContext"/> uses it to change one property without writing into an object
    /// that other async flows may hold.
    /// </summary>
    internal OperationContextData Copy()
    {
        var copy = new OperationContextData();
        copy.CopyFrom(this);
        return copy;
    }

    /// <summary>
    /// Assigns every public property from <paramref name="source"/>. Add every new property here.
    /// </summary>
    private void CopyFrom(OperationContextData source)
    {
        OperationType = source.OperationType;
        TableName = source.TableName;
        IndexName = source.IndexName;
        ConsumedCapacity = source.ConsumedCapacity;
        ItemCount = source.ItemCount;
        ScannedCount = source.ScannedCount;
        ItemCollectionMetrics = source.ItemCollectionMetrics;
        LastEvaluatedKey = source.LastEvaluatedKey;
        RawItems = source.RawItems;
        RawItem = source.RawItem;
        PreOperationValues = source.PreOperationValues;
        PostOperationValues = source.PostOperationValues;
        EncryptionContextId = source.EncryptionContextId;
        ResponseMetadata = source.ResponseMetadata;
    }

    // === Deserialization Helpers ===
    
    /// <summary>
    /// Deserializes the RawItem to a strongly-typed entity.
    /// Returns null if RawItem is null or doesn't match the entity type.
    /// </summary>
    /// <typeparam name="T">The entity type to deserialize to. Must implement IDynamoDbEntity.</typeparam>
    /// <returns>The deserialized entity, or null if RawItem is null or doesn't match.</returns>
    /// <exception cref="DynamoDbMappingException">Thrown if deserialization fails.</exception>
    [SynchronousEntityRead]
    public T? DeserializeRawItem<T>() where T : class, IDynamoDbEntity
    {
        try
        {
            if (RawItem == null || !T.MatchesEntity(RawItem))
                return null;
            EntityReadMapper.ThrowIfRequiresAsync<T>(null, nameof(OperationContextData), nameof(DeserializeRawItem), nameof(DeserializeRawItemAsync));
            return T.FromDynamoDb<T>(RawItem);
        }
        catch (Exception ex)
        {
            throw new DynamoDbMappingException(
                $"Failed to deserialize raw item to {typeof(T).Name}. Error: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Deserializes the RawItems collection to strongly-typed entities.
    /// Filters out items that don't match the entity type.
    /// </summary>
    /// <typeparam name="T">The entity type to deserialize to. Must implement IDynamoDbEntity.</typeparam>
    /// <returns>A list of deserialized entities. Returns empty list if RawItems is null.</returns>
    /// <exception cref="DynamoDbMappingException">Thrown if deserialization fails for any item.</exception>
    [SynchronousEntityRead]
    public List<T> DeserializeRawItems<T>() where T : class, IDynamoDbEntity
    {
        try
        {
            if (RawItems == null)
                return new List<T>();
            var matching = RawItems.Where(T.MatchesEntity).ToList();
            if (matching.Count > 0)
            {
                EntityReadMapper.ThrowIfRequiresAsync<T>(null, nameof(OperationContextData), nameof(DeserializeRawItems), nameof(DeserializeRawItemsAsync));
            }
            return matching
                .Select(item => T.FromDynamoDb<T>(item))
                .ToList();
        }
        catch (Exception ex)
        {
            throw new DynamoDbMappingException(
                $"Failed to deserialize raw items to {typeof(T).Name}. Error: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Deserializes the PreOperationValues to a strongly-typed entity.
    /// Returns null if PreOperationValues is null or doesn't match the entity type.
    /// </summary>
    /// <typeparam name="T">The entity type to deserialize to. Must implement IDynamoDbEntity.</typeparam>
    /// <returns>The deserialized entity, or null if PreOperationValues is null or doesn't match.</returns>
    /// <exception cref="DynamoDbMappingException">Thrown if deserialization fails.</exception>
    [SynchronousEntityRead]
    public T? DeserializePreOperationValue<T>() where T : class, IDynamoDbEntity
    {
        try
        {
            if (PreOperationValues == null || !T.MatchesEntity(PreOperationValues))
                return null;
            EntityReadMapper.ThrowIfRequiresAsync<T>(null, nameof(OperationContextData), nameof(DeserializePreOperationValue), nameof(DeserializePreOperationValueAsync));
            return T.FromDynamoDb<T>(PreOperationValues);
        }
        catch (Exception ex)
        {
            throw new DynamoDbMappingException(
                $"Failed to deserialize pre-operation values to {typeof(T).Name}. Error: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Deserializes the PostOperationValues to a strongly-typed entity.
    /// Returns null if PostOperationValues is null or doesn't match the entity type.
    /// </summary>
    /// <typeparam name="T">The entity type to deserialize to. Must implement IDynamoDbEntity.</typeparam>
    /// <returns>The deserialized entity, or null if PostOperationValues is null or doesn't match.</returns>
    /// <exception cref="DynamoDbMappingException">Thrown if deserialization fails.</exception>
    [SynchronousEntityRead]
    public T? DeserializePostOperationValue<T>() where T : class, IDynamoDbEntity
    {
        try
        {
            if (PostOperationValues == null || !T.MatchesEntity(PostOperationValues))
                return null;
            EntityReadMapper.ThrowIfRequiresAsync<T>(null, nameof(OperationContextData), nameof(DeserializePostOperationValue), nameof(DeserializePostOperationValueAsync));
            return T.FromDynamoDb<T>(PostOperationValues);
        }
        catch (Exception ex)
        {
            throw new DynamoDbMappingException(
                $"Failed to deserialize post-operation values to {typeof(T).Name}. Error: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Deserializes the RawItem to a strongly-typed entity. Use this method for an entity with
    /// <c>[Encrypted]</c> or <c>[BlobStorage]</c> properties: it reads the item with the async hydrator, which
    /// decrypts the properties with the <see cref="FluentDynamoDbOptions.FieldEncryptor"/> and loads the blobs
    /// with the <see cref="FluentDynamoDbOptions.BlobStorageProvider"/> of <paramref name="options"/>. For other
    /// entities it returns what <see cref="DeserializeRawItem{T}"/> returns.
    /// </summary>
    /// <typeparam name="T">The entity type to deserialize to. Must implement IDynamoDbEntity.</typeparam>
    /// <param name="options">The options that carry the field encryptor and the blob storage provider, usually those of the table.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>The deserialized entity, or null if RawItem is null or doesn't match.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is null.</exception>
    /// <exception cref="DynamoDbMappingException">Thrown if deserialization fails.</exception>
    public async Task<T?> DeserializeRawItemAsync<T>(FluentDynamoDbOptions options, CancellationToken cancellationToken = default)
        where T : class, IDynamoDbEntity
    {
        ArgumentNullException.ThrowIfNull(options);
        try
        {
            if (RawItem == null || !T.MatchesEntity(RawItem))
                return null;
            return await EntityReadMapper.MapAsync<T>(RawItem, options, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new DynamoDbMappingException(
                $"Failed to deserialize raw item to {typeof(T).Name}. Error: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Deserializes the RawItems collection to strongly-typed entities. Use this method for an entity with
    /// <c>[Encrypted]</c> or <c>[BlobStorage]</c> properties (see <see cref="DeserializeRawItemAsync{T}"/>).
    /// Filters out items that don't match the entity type.
    /// </summary>
    /// <typeparam name="T">The entity type to deserialize to. Must implement IDynamoDbEntity.</typeparam>
    /// <param name="options">The options that carry the field encryptor and the blob storage provider, usually those of the table.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>A list of deserialized entities. Returns empty list if RawItems is null.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is null.</exception>
    /// <exception cref="DynamoDbMappingException">Thrown if deserialization fails for any item.</exception>
    public async Task<List<T>> DeserializeRawItemsAsync<T>(FluentDynamoDbOptions options, CancellationToken cancellationToken = default)
        where T : class, IDynamoDbEntity
    {
        ArgumentNullException.ThrowIfNull(options);
        try
        {
            var entities = new List<T>();
            if (RawItems == null)
                return entities;
            foreach (var item in RawItems.Where(T.MatchesEntity))
            {
                entities.Add(await EntityReadMapper.MapAsync<T>(item, options, cancellationToken).ConfigureAwait(false));
            }
            return entities;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new DynamoDbMappingException(
                $"Failed to deserialize raw items to {typeof(T).Name}. Error: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Deserializes the PreOperationValues to a strongly-typed entity. Use this method for an entity with
    /// <c>[Encrypted]</c> or <c>[BlobStorage]</c> properties (see <see cref="DeserializeRawItemAsync{T}"/>).
    /// </summary>
    /// <typeparam name="T">The entity type to deserialize to. Must implement IDynamoDbEntity.</typeparam>
    /// <param name="options">The options that carry the field encryptor and the blob storage provider, usually those of the table.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>The deserialized entity, or null if PreOperationValues is null or doesn't match.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is null.</exception>
    /// <exception cref="DynamoDbMappingException">Thrown if deserialization fails.</exception>
    public async Task<T?> DeserializePreOperationValueAsync<T>(FluentDynamoDbOptions options, CancellationToken cancellationToken = default)
        where T : class, IDynamoDbEntity
    {
        ArgumentNullException.ThrowIfNull(options);
        try
        {
            if (PreOperationValues == null || !T.MatchesEntity(PreOperationValues))
                return null;
            return await EntityReadMapper.MapAsync<T>(PreOperationValues, options, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new DynamoDbMappingException(
                $"Failed to deserialize pre-operation values to {typeof(T).Name}. Error: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Deserializes the PostOperationValues to a strongly-typed entity. Use this method for an entity with
    /// <c>[Encrypted]</c> or <c>[BlobStorage]</c> properties (see <see cref="DeserializeRawItemAsync{T}"/>).
    /// </summary>
    /// <typeparam name="T">The entity type to deserialize to. Must implement IDynamoDbEntity.</typeparam>
    /// <param name="options">The options that carry the field encryptor and the blob storage provider, usually those of the table.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>The deserialized entity, or null if PostOperationValues is null or doesn't match.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is null.</exception>
    /// <exception cref="DynamoDbMappingException">Thrown if deserialization fails.</exception>
    public async Task<T?> DeserializePostOperationValueAsync<T>(FluentDynamoDbOptions options, CancellationToken cancellationToken = default)
        where T : class, IDynamoDbEntity
    {
        ArgumentNullException.ThrowIfNull(options);
        try
        {
            if (PostOperationValues == null || !T.MatchesEntity(PostOperationValues))
                return null;
            return await EntityReadMapper.MapAsync<T>(PostOperationValues, options, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new DynamoDbMappingException(
                $"Failed to deserialize post-operation values to {typeof(T).Name}. Error: {ex.Message}", ex);
        }
    }
}
