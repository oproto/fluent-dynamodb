using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Hydration;
using Oproto.FluentDynamoDb.Mapping;

namespace Oproto.FluentDynamoDb.Requests.Extensions;

/// <summary>
/// Entity ExecuteAsync extensions that provide strongly-typed entity mapping.
/// These extensions work with entities that implement IDynamoDbEntity interface.
/// </summary>
public static class EntityExecuteAsyncExtensions
{
    /// <summary>
    /// Returns the function that groups the items of a composite Query or Scan result by the stored partition key:
    /// the attribute type and the stored value (S, N or B), so two items belong to one group exactly when
    /// DynamoDB sees one partition. The canonical text of <c>GetPartitionKey(item)</c> is not used: it can be the
    /// same for two stored keys (a DateTime with seven fraction digits is written with three).
    /// An entity without a partition key attribute in its metadata falls back to <c>GetPartitionKey(item)</c>.
    /// </summary>
    private static Func<Dictionary<string, AttributeValue>, string> PartitionKeyIdentity<T>()
        where T : class, IDynamoDbEntity
    {
        var attributeName = T.GetEntityMetadata().PartitionKeyAttributeName;
        if (string.IsNullOrEmpty(attributeName))
        {
            return T.GetPartitionKey;
        }
        return item =>
        {
            if (!item.TryGetValue(attributeName, out var value))
            {
                return string.Empty;
            }
            if (value.S != null)
            {
                return "S:" + value.S;
            }
            if (value.N != null)
            {
                return "N:" + value.N;
            }
            if (value.B != null)
            {
                return "B:" + Convert.ToBase64String(value.B.ToArray());
            }
            return string.Empty;
        };
    }
    /// <summary>
    /// Executes a GetItem operation and returns a strongly-typed entity (Primary API).
    /// This method populates DynamoDbOperationContext.Current with operation metadata.
    /// </summary>
    /// <typeparam name="T">The entity type that implements IDynamoDbEntity.</typeparam>
    /// <param name="builder">The GetItemRequestBuilder instance.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>The mapped entity or null if not found.</returns>
    /// <exception cref="DynamoDbMappingException">Thrown when entity mapping fails.</exception>
    public static Task<T?> GetItemAsync<T>(
        this GetItemRequestBuilder<T> builder,
        CancellationToken cancellationToken = default)
        where T : class, IDynamoDbEntity
    {
        // Not async on purpose: the holder has to be installed in the caller's async flow to be readable after the await.
        return GetItemCoreAsync(builder, DynamoDbOperationContext.BeginOperation(), cancellationToken);
    }

    private static async Task<T?> GetItemCoreAsync<T>(
        GetItemRequestBuilder<T> builder,
        OperationContextData context,
        CancellationToken cancellationToken)
        where T : class, IDynamoDbEntity
    {
        try
        {
            // Call AWS SDK directly instead of builder's ExecuteAsync
            var request = builder.ToGetItemRequest();
            var response = await builder.GetDynamoDbClient().GetItemAsync(request, cancellationToken).ConfigureAwait(false);

            // Populate builder.Response with response metadata for direct access
            builder.Response = new GetItemOperationResponse
            {
                ConsumedCapacity = response.ConsumedCapacity,
                ResponseMetadata = response.ResponseMetadata
            };

            // Populate context with GetItemResponse metadata
            var staged = DynamoDbOperationContext.Stage(new OperationContextData
            {
                OperationType = "GetItem",
                EncryptionContextId = DynamoDbOperationContext.EncryptionContextId,
                TableName = request.TableName,
                ConsumedCapacity = response.ConsumedCapacity,
                RawItem = response.Item,
                ResponseMetadata = response.ResponseMetadata
            });

            // Return POCO (nullable)
            if (response.Item == null || !T.MatchesEntity(response.Item))
            {
                context.Publish(staged);
                return null;
            }

            // Check if a hydrator is registered for async deserialization (encrypted/blob entities)
            var options = builder.GetOptions();
            var hydrator = options.HydratorRegistry?.GetHydrator<T>();
            T entity;
            if (hydrator != null)
            {
                var blobProvider = options.BlobStorageProvider;
                entity = await hydrator.HydrateAsync(response.Item, blobProvider, options, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                entity = T.FromDynamoDb<T>(response.Item, options);
            }

            // The caller's holder is completed only after the mapping has succeeded
            context.Publish(staged);
            return entity;
        }
        catch (Exception ex) when (!(ex is OperationCanceledException))
        {
            throw new DynamoDbMappingException(
                $"Failed to execute GetItem operation and map to {typeof(T).Name}. Error: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Executes a Query operation and maps each DynamoDB item to a separate entity instance (1:1 mapping).
    /// Each DynamoDB item becomes a separate T instance in the returned list.
    /// Use this method when you want to work with individual items as separate entities.
    /// This method populates DynamoDbOperationContext.Current with operation metadata.
    /// It also populates builder.Response with response metadata for direct access.
    /// </summary>
    /// <typeparam name="T">The entity type that implements IDynamoDbEntity.</typeparam>
    /// <param name="builder">The QueryRequestBuilder instance.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>A list of mapped entities, one per DynamoDB item.</returns>
    /// <exception cref="DynamoDbMappingException">Thrown when entity mapping fails.</exception>
    public static Task<List<T>> ToListAsync<T>(
        this QueryRequestBuilder<T> builder,
        CancellationToken cancellationToken = default)
        where T : class, IDynamoDbEntity
    {
        // Not async on purpose: the holder has to be installed in the caller's async flow to be readable after the await.
        return ToListCoreAsync(builder, DynamoDbOperationContext.BeginOperation(), cancellationToken);
    }

    private static async Task<List<T>> ToListCoreAsync<T>(
        QueryRequestBuilder<T> builder,
        OperationContextData context,
        CancellationToken cancellationToken)
        where T : class, IDynamoDbEntity
    {
        // A blind index search that cannot be checked against the decrypted items is rejected before anything is sent
        BlindIndexSearch.RejectQuery(builder, "ToListAsync()", listOfEntities: true);
        try
        {
            // Hash the search texts of this call (request-local), then call the AWS SDK directly instead of ExecuteAsync()
            var resolved = await BlindIndexSearch.ResolveAsync(builder.GetAttributeValueHelper(), builder.GetOptions(), cancellationToken).ConfigureAwait(false);
            var blindIndexScope = BlindIndexSearch.CreateScope<T>(resolved);
            resolved?.RecordSentTags(blindIndexScope);
            var request = resolved == null ? builder.ToQueryRequest() : builder.ToQueryRequest(resolved);
            QueryResponse response;
            try
            {
                response = await BlindIndexSearch.SendQueryAsync(builder, request, blindIndexScope, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                if (resolved != null)
                {
                    builder.ReleaseResolvedRequest();
                }
            }
            var items = response.Items ?? new List<Dictionary<string, AttributeValue>>();

            // Populate builder.Response with response metadata for direct access
            builder.Response = new QueryOperationResponse
            {
                LastEvaluatedKey = response.LastEvaluatedKey?.Count > 0 ? response.LastEvaluatedKey : null,
                ScannedCount = response.ScannedCount,
                ResultCount = response.Count,
                ConsumedCapacity = response.ConsumedCapacity,
                ResponseMetadata = response.ResponseMetadata
            };

            var options = builder.GetOptions();
            if (resolved != null)
            {
                return await ReadSearchResultAsync<T>(
                    context, items, resolved, options, "Query", request.TableName, request.IndexName, response.ConsumedCapacity, response.Count,
                    response.ScannedCount, response.LastEvaluatedKey, response.ResponseMetadata, cancellationToken).ConfigureAwait(false);
            }

            // Populate context with QueryResponse metadata
            var staged = DynamoDbOperationContext.Stage(new OperationContextData
            {
                OperationType = "Query",
                EncryptionContextId = DynamoDbOperationContext.EncryptionContextId,
                TableName = request.TableName,
                IndexName = request.IndexName,
                ConsumedCapacity = response.ConsumedCapacity,
                ItemCount = response.Count,
                ScannedCount = response.ScannedCount,
                LastEvaluatedKey = response.LastEvaluatedKey,
                RawItems = items,
                ResponseMetadata = response.ResponseMetadata
            });

            // Each DynamoDB item becomes a separate T instance (1:1 mapping)
            var matchingItems = items.Where(T.MatchesEntity).ToList();
            
            // Check if a hydrator is registered for async deserialization (encrypted/blob entities)
            var hydrator = options.HydratorRegistry?.GetHydrator<T>();
            if (hydrator != null)
            {
                var blobProvider = options.BlobStorageProvider;
                var results = new List<T>(matchingItems.Count);
                foreach (var item in matchingItems)
                {
                    results.Add(await hydrator.HydrateAsync(item, blobProvider, options, cancellationToken).ConfigureAwait(false));
                }
                context.Publish(staged);
                return results;
            }
            
            var entityItems = matchingItems
                .Select(item => T.FromDynamoDb<T>(item, options))
                .ToList();

            context.Publish(staged);
            return entityItems;
        }
        catch (Exception ex) when (!(ex is OperationCanceledException))
        {
            throw new DynamoDbMappingException(
                $"Failed to execute Query operation and map to {typeof(T).Name}. Error: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Hydrates the items of a blind index search, drops every item whose decrypted source is not the search text (the re-check of
    /// the specification, 5.7), and records the operation context with the surviving raw items only. The counts and the
    /// continuation key stay DynamoDB's.
    /// </summary>
    private static async Task<List<T>> ReadSearchResultAsync<T>(
        OperationContextData context,
        List<Dictionary<string, AttributeValue>> items,
        ResolvedBlindIndexSearch resolved,
        FluentDynamoDbOptions options,
        string operationType,
        string? tableName,
        string? indexName,
        ConsumedCapacity? consumedCapacity,
        int? itemCount,
        int? scannedCount,
        Dictionary<string, AttributeValue>? lastEvaluatedKey,
        Amazon.Runtime.ResponseMetadata? responseMetadata,
        CancellationToken cancellationToken)
        where T : class, IDynamoDbEntity
    {
        // The ambient id of this call decrypts the items and is carried into the context that this terminal records
        var encryptionContextId = DynamoDbOperationContext.EncryptionContextId;
        var matchingItems = items.Where(T.MatchesEntity).ToList();
        var hydrator = options.HydratorRegistry?.GetHydrator<T>();
        var results = new List<T>(matchingItems.Count);
        var survivors = new List<Dictionary<string, AttributeValue>>(matchingItems.Count);
        foreach (var item in matchingItems)
        {
            var entity = hydrator != null
                ? await hydrator.HydrateAsync(item, options.BlobStorageProvider, options, cancellationToken).ConfigureAwait(false)
                : T.FromDynamoDb<T>(item, options);
            if (!resolved.Matches(entity))
            {
                continue;
            }
            results.Add(entity);
            survivors.Add(item);
        }

        context.Publish(new OperationContextData
        {
            OperationType = operationType,
            EncryptionContextId = encryptionContextId,
            TableName = tableName,
            IndexName = indexName,
            ConsumedCapacity = consumedCapacity,
            ItemCount = itemCount,
            ScannedCount = scannedCount,
            LastEvaluatedKey = lastEvaluatedKey,
            RawItems = survivors,
            ResponseMetadata = responseMetadata
        });
        BlindIndexSearch.LogDropped(options.Logger, resolved, matchingItems.Count, matchingItems.Count - results.Count);
        return results;
    }

    /// <summary>
    /// Executes a Query operation and combines multiple DynamoDB items into composite entities (N:1 mapping).
    /// Multiple DynamoDB items with the same partition key are combined into single T instances.
    /// Primary entity is identified by sort key patterns, related entities populate properties using [RelatedEntity] attributes.
    /// Use this method when you want to work with composite entities that span multiple DynamoDB items.
    /// This method populates DynamoDbOperationContext.Current with operation metadata.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>Pagination Limitation:</strong> This method executes a single DynamoDB Query operation and does not
    /// handle pagination. All items for each composite entity must be returned in a single response (up to 1MB).
    /// If your composite entities span more items than can fit in a single response, consider:
    /// </para>
    /// <list type="bullet">
    /// <item><description>Using manual pagination with <see cref="QueryRequestBuilder{T}.WithExclusiveStartKey"/> and checking <c>builder.Response.LastEvaluatedKey</c></description></item>
    /// <item><description>Designing smaller composite entities with fewer related items</description></item>
    /// <item><description>Using <see cref="ToListAsync{T}(QueryRequestBuilder{T}, CancellationToken)"/> for individual item retrieval with manual assembly</description></item>
    /// </list>
    /// <para>
    /// Each page of results is processed independently - composite entities are assembled only from items
    /// within the same response page.
    /// </para>
    /// </remarks>
    /// <typeparam name="T">The entity type that implements IDynamoDbEntity.</typeparam>
    /// <param name="builder">The QueryRequestBuilder instance.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>A list of composite entities, where each entity may be constructed from multiple DynamoDB items.</returns>
    /// <exception cref="DynamoDbMappingException">Thrown when entity mapping fails.</exception>
    public static Task<List<T>> ToCompositeEntityListAsync<T>(
        this QueryRequestBuilder<T> builder,
        CancellationToken cancellationToken = default)
        where T : class, IDynamoDbEntity
    {
        // Not async on purpose: the holder has to be installed in the caller's async flow to be readable after the await.
        return ToCompositeEntityListCoreAsync(builder, DynamoDbOperationContext.BeginOperation(), cancellationToken);
    }

    private static async Task<List<T>> ToCompositeEntityListCoreAsync<T>(
        QueryRequestBuilder<T> builder,
        OperationContextData context,
        CancellationToken cancellationToken)
        where T : class, IDynamoDbEntity
    {
        BlindIndexSearch.RejectQuery(builder, "ToCompositeEntityListAsync", listOfEntities: false);
        try
        {
            // Call AWS SDK directly instead of ExecuteAsync()
            var request = builder.ToQueryRequest();
            var response = await BlindIndexSearch.SendQueryAsync(builder, request, BlindIndexErrorScope.Create<T>(), cancellationToken).ConfigureAwait(false);
            var items = response.Items ?? new List<Dictionary<string, AttributeValue>>();

            // Populate context with QueryResponse metadata
            var staged = DynamoDbOperationContext.Stage(new OperationContextData
            {
                OperationType = "Query",
                EncryptionContextId = DynamoDbOperationContext.EncryptionContextId,
                TableName = request.TableName,
                IndexName = request.IndexName,
                ConsumedCapacity = response.ConsumedCapacity,
                ItemCount = response.Count,
                ScannedCount = response.ScannedCount,
                LastEvaluatedKey = response.LastEvaluatedKey,
                RawItems = items,
                ResponseMetadata = response.ResponseMetadata
            });

            // Filter items that match the entity type
            var matchingItems = items.Where(T.MatchesEntity).ToList();

            // Group items by partition key for multi-item entities
            var options = builder.GetOptions();
            
            // Check if a hydrator is registered for async deserialization (encrypted/blob entities)
            var hydrator = options.HydratorRegistry?.GetHydrator<T>();
            if (hydrator != null)
            {
                var blobProvider = options.BlobStorageProvider;
                var groups = matchingItems.GroupBy(PartitionKeyIdentity<T>()).ToList();
                var results = new List<T>(groups.Count);
                foreach (var group in groups)
                {
                    var groupItems = group.ToList();
                    results.Add(groupItems.Count == 1
                        ? await hydrator.HydrateAsync(groupItems[0], blobProvider, options, cancellationToken).ConfigureAwait(false)
                        : await hydrator.HydrateAsync(groupItems, blobProvider, options, cancellationToken).ConfigureAwait(false));
                }
                context.Publish(staged);
                return results;
            }
            
            var entityItems = matchingItems
                .GroupBy(PartitionKeyIdentity<T>())
                .Select(group => group.Count() == 1
                    ? T.FromDynamoDb<T>(group.First(), options)
                    : T.FromDynamoDb<T>(group.ToList(), options))
                .ToList();

            context.Publish(staged);
            return entityItems;
        }
        catch (Exception ex) when (!(ex is OperationCanceledException))
        {
            throw new DynamoDbMappingException(
                $"Failed to execute Query operation and map to {typeof(T).Name}. Error: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Executes a Query operation and returns a single composite entity (N:1 mapping).
    /// Multiple DynamoDB items with the same partition key are combined into a single T instance.
    /// Primary entity is identified by sort key patterns, related entities populate properties using [RelatedEntity] attributes.
    /// Use this method when you expect to get a single composite entity from the query.
    /// This method populates DynamoDbOperationContext.Current with operation metadata.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <strong>Pagination Limitation:</strong> This method executes a single DynamoDB Query operation and does not
    /// handle pagination. All items for the composite entity must be returned in a single response (up to 1MB).
    /// If your composite entity spans more items than can fit in a single response, the related entity collections
    /// will be incomplete.
    /// </para>
    /// <para>
    /// For composite entities that may exceed the 1MB response limit, consider:
    /// </para>
    /// <list type="bullet">
    /// <item><description>Using manual pagination with <see cref="QueryRequestBuilder{T}.WithExclusiveStartKey"/> and checking <c>builder.Response.LastEvaluatedKey</c></description></item>
    /// <item><description>Designing smaller composite entities with fewer related items</description></item>
    /// <item><description>Using <see cref="ToListAsync{T}(QueryRequestBuilder{T}, CancellationToken)"/> for individual item retrieval with manual assembly</description></item>
    /// </list>
    /// </remarks>
    /// <typeparam name="T">The entity type that implements IDynamoDbEntity.</typeparam>
    /// <param name="builder">The QueryRequestBuilder instance.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>A single composite entity constructed from multiple DynamoDB items, or null if no matching items found.</returns>
    /// <exception cref="DynamoDbMappingException">Thrown when entity mapping fails.</exception>
    public static Task<T?> ToCompositeEntityAsync<T>(
        this QueryRequestBuilder<T> builder,
        CancellationToken cancellationToken = default)
        where T : class, IDynamoDbEntity
    {
        // Not async on purpose: the holder has to be installed in the caller's async flow to be readable after the await.
        return ToCompositeEntityCoreAsync(builder, DynamoDbOperationContext.BeginOperation(), cancellationToken);
    }

    private static async Task<T?> ToCompositeEntityCoreAsync<T>(
        QueryRequestBuilder<T> builder,
        OperationContextData context,
        CancellationToken cancellationToken)
        where T : class, IDynamoDbEntity
    {
        BlindIndexSearch.RejectQuery(builder, "ToCompositeEntityAsync", listOfEntities: false);
        try
        {
            // Call AWS SDK directly instead of ExecuteAsync()
            var request = builder.ToQueryRequest();
            var response = await BlindIndexSearch.SendQueryAsync(builder, request, BlindIndexErrorScope.Create<T>(), cancellationToken).ConfigureAwait(false);
            var items = response.Items ?? new List<Dictionary<string, AttributeValue>>();

            // Populate context with QueryResponse metadata
            var staged = DynamoDbOperationContext.Stage(new OperationContextData
            {
                OperationType = "Query",
                EncryptionContextId = DynamoDbOperationContext.EncryptionContextId,
                TableName = request.TableName,
                IndexName = request.IndexName,
                ConsumedCapacity = response.ConsumedCapacity,
                ItemCount = response.Count,
                ScannedCount = response.ScannedCount,
                LastEvaluatedKey = response.LastEvaluatedKey,
                RawItems = items,
                ResponseMetadata = response.ResponseMetadata
            });

            // For composite entities, pass all items to FromDynamoDb
            // The multi-item FromDynamoDb method handles identifying the primary entity
            // and related entities based on sort key patterns
            // We don't filter by MatchesEntity here because related entities (e.g., InvoiceLine)
            // won't match the primary entity type (e.g., Invoice)
            if (items.Count == 0)
            {
                context.Publish(staged);
                return null;
            }

            var options = builder.GetOptions();

            // Always use async composite assembly path — this ensures both encrypted and
            // non-encrypted parent entities go through the same full composite assembly logic
            // (primary entity identification, related entity pattern matching, collection population)
            var composite = await T.FromDynamoDbAsync<T>(items, options?.BlobStorageProvider, options?.FieldEncryptor, options, cancellationToken).ConfigureAwait(false);
            context.Publish(staged);
            return composite;
        }
        catch (Exception ex) when (!(ex is OperationCanceledException))
        {
            throw new DynamoDbMappingException(
                $"Failed to execute Query operation and map to {typeof(T).Name}. Error: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Configures the PutItem operation to use a strongly-typed entity.
    /// The entity is automatically converted to DynamoDB AttributeValue format.
    /// For entities with encrypted or blob storage properties, serialization is deferred
    /// to async execution time via the builder's hydrator-aware WithItem instance method.
    /// </summary>
    /// <typeparam name="T">The entity type that implements IDynamoDbEntity.</typeparam>
    /// <param name="builder">The PutItemRequestBuilder instance.</param>
    /// <param name="item">The entity instance to put.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <exception cref="DynamoDbMappingException">Thrown when entity conversion fails.</exception>
    public static PutItemRequestBuilder<T> WithItem<T>(
        this PutItemRequestBuilder<T> builder,
        T item)
        where T : class, IDynamoDbEntity
    {
        // Delegate to the builder's instance method which handles:
        // - Hydrator-based deferred serialization for encrypted/blob entities
        // - NotSupportedException fallback for entities without registered hydrators
        // - Direct synchronous serialization for standard entities
        return builder.WithItem(item);
    }

    /// <summary>
    /// Executes a Scan operation and maps each DynamoDB item to a separate entity instance (1:1 mapping).
    /// Each DynamoDB item becomes a separate T instance in the returned list.
    /// Warning: Scan operations can be expensive on large tables. Use Query operations when possible.
    /// This method populates DynamoDbOperationContext.Current with operation metadata.
    /// It also populates builder.Response with response metadata for direct access.
    /// </summary>
    /// <typeparam name="T">The entity type that implements IDynamoDbEntity.</typeparam>
    /// <param name="builder">The ScanRequestBuilder instance.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>A list of mapped entities, one per DynamoDB item.</returns>
    /// <exception cref="DynamoDbMappingException">Thrown when entity mapping fails.</exception>
    public static Task<List<T>> ToListAsync<T>(
        this ScanRequestBuilder<T> builder,
        CancellationToken cancellationToken = default)
        where T : class, IDynamoDbEntity
    {
        // Not async on purpose: the holder has to be installed in the caller's async flow to be readable after the await.
        return ToListCoreAsync(builder, DynamoDbOperationContext.BeginOperation(), cancellationToken);
    }

    private static async Task<List<T>> ToListCoreAsync<T>(
        ScanRequestBuilder<T> builder,
        OperationContextData context,
        CancellationToken cancellationToken)
        where T : class, IDynamoDbEntity
    {
        // A blind index search that cannot be checked against the decrypted items is rejected before anything is sent
        BlindIndexSearch.RejectScan(builder, "ToListAsync()", listOfEntities: true);
        try
        {
            // Hash the search texts of this call (request-local), then call the AWS SDK directly instead of ExecuteAsync()
            var resolved = await BlindIndexSearch.ResolveAsync(builder.GetAttributeValueHelper(), builder.GetOptions(), cancellationToken).ConfigureAwait(false);
            var blindIndexScope = BlindIndexSearch.CreateScope<T>(resolved);
            resolved?.RecordSentTags(blindIndexScope);
            var request = resolved == null ? builder.ToScanRequest() : builder.ToScanRequest(resolved);
            ScanResponse response;
            try
            {
                response = await BlindIndexSearch.SendScanAsync(builder, request, blindIndexScope, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                if (resolved != null)
                {
                    builder.ReleaseResolvedRequest();
                }
            }
            var items = response.Items ?? new List<Dictionary<string, AttributeValue>>();

            // Populate builder.Response with response metadata for direct access
            builder.Response = new ScanOperationResponse
            {
                LastEvaluatedKey = response.LastEvaluatedKey?.Count > 0 ? response.LastEvaluatedKey : null,
                ScannedCount = response.ScannedCount,
                ResultCount = response.Count,
                ConsumedCapacity = response.ConsumedCapacity,
                ResponseMetadata = response.ResponseMetadata
            };

            var options = builder.GetOptions();
            if (resolved != null)
            {
                return await ReadSearchResultAsync<T>(
                    context, items, resolved, options, "Scan", request.TableName, request.IndexName, response.ConsumedCapacity, response.Count,
                    response.ScannedCount, response.LastEvaluatedKey, response.ResponseMetadata, cancellationToken).ConfigureAwait(false);
            }

            // Populate context with ScanResponse metadata
            var staged = DynamoDbOperationContext.Stage(new OperationContextData
            {
                OperationType = "Scan",
                EncryptionContextId = DynamoDbOperationContext.EncryptionContextId,
                TableName = request.TableName,
                IndexName = request.IndexName,
                ConsumedCapacity = response.ConsumedCapacity,
                ItemCount = response.Count,
                ScannedCount = response.ScannedCount,
                LastEvaluatedKey = response.LastEvaluatedKey,
                RawItems = items,
                ResponseMetadata = response.ResponseMetadata
            });

            // Each DynamoDB item becomes a separate T instance (1:1 mapping)
            var matchingItems = items.Where(T.MatchesEntity).ToList();
            
            // Check if a hydrator is registered for async deserialization (encrypted/blob entities)
            var hydrator = options.HydratorRegistry?.GetHydrator<T>();
            if (hydrator != null)
            {
                var blobProvider = options.BlobStorageProvider;
                var results = new List<T>(matchingItems.Count);
                foreach (var item in matchingItems)
                {
                    results.Add(await hydrator.HydrateAsync(item, blobProvider, options, cancellationToken).ConfigureAwait(false));
                }
                context.Publish(staged);
                return results;
            }
            
            var entityItems = matchingItems
                .Select(item => T.FromDynamoDb<T>(item, options))
                .ToList();

            context.Publish(staged);
            return entityItems;
        }
        catch (Exception ex) when (!(ex is OperationCanceledException))
        {
            throw new DynamoDbMappingException(
                $"Failed to execute Scan operation and map to {typeof(T).Name}. Error: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Executes a Scan operation and combines multiple DynamoDB items into composite entities (N:1 mapping).
    /// Multiple DynamoDB items with the same partition key are combined into single T instances.
    /// Warning: Scan operations can be expensive on large tables. Use Query operations when possible.
    /// This method populates DynamoDbOperationContext.Current with operation metadata.
    /// </summary>
    /// <typeparam name="T">The entity type that implements IDynamoDbEntity.</typeparam>
    /// <param name="builder">The ScanRequestBuilder instance.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>A list of composite entities, where each entity may be constructed from multiple DynamoDB items.</returns>
    /// <exception cref="DynamoDbMappingException">Thrown when entity mapping fails.</exception>
    public static Task<List<T>> ToCompositeEntityListAsync<T>(
        this ScanRequestBuilder<T> builder,
        CancellationToken cancellationToken = default)
        where T : class, IDynamoDbEntity
    {
        // Not async on purpose: the holder has to be installed in the caller's async flow to be readable after the await.
        return ToCompositeEntityListCoreAsync(builder, DynamoDbOperationContext.BeginOperation(), cancellationToken);
    }

    private static async Task<List<T>> ToCompositeEntityListCoreAsync<T>(
        ScanRequestBuilder<T> builder,
        OperationContextData context,
        CancellationToken cancellationToken)
        where T : class, IDynamoDbEntity
    {
        BlindIndexSearch.RejectScan(builder, "ToCompositeEntityListAsync", listOfEntities: false);
        try
        {
            // Call AWS SDK directly instead of ExecuteAsync()
            var request = builder.ToScanRequest();
            var response = await BlindIndexSearch.SendScanAsync(builder, request, BlindIndexErrorScope.Create<T>(), cancellationToken).ConfigureAwait(false);
            var items = response.Items ?? new List<Dictionary<string, AttributeValue>>();

            // Populate context with ScanResponse metadata
            var staged = DynamoDbOperationContext.Stage(new OperationContextData
            {
                OperationType = "Scan",
                EncryptionContextId = DynamoDbOperationContext.EncryptionContextId,
                TableName = request.TableName,
                IndexName = request.IndexName,
                ConsumedCapacity = response.ConsumedCapacity,
                ItemCount = response.Count,
                ScannedCount = response.ScannedCount,
                LastEvaluatedKey = response.LastEvaluatedKey,
                RawItems = items,
                ResponseMetadata = response.ResponseMetadata
            });

            // Filter items that match the entity type
            var matchingItems = items.Where(T.MatchesEntity).ToList();

            // Group items by partition key for multi-item entities
            var options = builder.GetOptions();
            
            // Check if a hydrator is registered for async deserialization (encrypted/blob entities)
            var hydrator = options.HydratorRegistry?.GetHydrator<T>();
            if (hydrator != null)
            {
                var blobProvider = options.BlobStorageProvider;
                var groups = matchingItems.GroupBy(PartitionKeyIdentity<T>()).ToList();
                var results = new List<T>(groups.Count);
                foreach (var group in groups)
                {
                    var groupItems = group.ToList();
                    results.Add(groupItems.Count == 1
                        ? await hydrator.HydrateAsync(groupItems[0], blobProvider, options, cancellationToken).ConfigureAwait(false)
                        : await hydrator.HydrateAsync(groupItems, blobProvider, options, cancellationToken).ConfigureAwait(false));
                }
                context.Publish(staged);
                return results;
            }
            
            var entityItems = matchingItems
                .GroupBy(PartitionKeyIdentity<T>())
                .Select(group => group.Count() == 1
                    ? T.FromDynamoDb<T>(group.First(), options)
                    : T.FromDynamoDb<T>(group.ToList(), options))
                .ToList();

            context.Publish(staged);
            return entityItems;
        }
        catch (Exception ex) when (!(ex is OperationCanceledException))
        {
            throw new DynamoDbMappingException(
                $"Failed to execute Scan operation and map to {typeof(T).Name}. Error: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Executes a PutItem operation and stores the entity in DynamoDB (Primary API).
    /// This method populates DynamoDbOperationContext.Current with operation metadata including PreOperationValues.
    /// PutItem creates a new item or completely replaces an existing item with the same primary key.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="builder">The PutItemRequestBuilder instance.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="DynamoDbMappingException">Thrown when the operation fails.</exception>
    public static Task PutAsync<T>(
        this PutItemRequestBuilder<T> builder,
        CancellationToken cancellationToken = default)
        where T : class, IDynamoDbEntity
    {
        // Not async on purpose: the holder has to be installed in the caller's async flow to be readable after the await.
        return PutCoreAsync(builder, DynamoDbOperationContext.BeginOperation(), cancellationToken);
    }

    private static async Task PutCoreAsync<T>(
        PutItemRequestBuilder<T> builder,
        OperationContextData context,
        CancellationToken cancellationToken)
        where T : class, IDynamoDbEntity
    {
        try
        {
            // Resolve deferred async serialization for encrypted entities before building the request
            if (builder.HasDeferredEntity)
            {
                var options = builder.GetOptions();
                var hydrator = options.HydratorRegistry?.GetHydrator<T>();
                if (hydrator != null)
                {
                    var entity = builder.GetDeferredEntity()!;
                    var blobProvider = options.BlobStorageProvider;
                    var item = await hydrator.SerializeAsync(entity, blobProvider, options, cancellationToken: cancellationToken).ConfigureAwait(false);
                    builder.SetResolvedItem(item);
                }
            }

            // Call AWS SDK directly instead of builder's ExecuteAsync
            var request = builder.ToPutItemRequest();
            // An entity with a blind index records the stored texts it sends and handles a failure of the SDK call (5.11)
            var blindIndexScope = BlindIndexErrorScope.Create<T>();
            blindIndexScope?.RecordSentTags(request.Item);
            PutItemResponse response;
            try
            {
                response = await builder.GetDynamoDbClient().PutItemAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception sdkFailure) when (blindIndexScope != null)
            {
                // Every failure, a cancellation too, is logged without the exception object and its message (as the builders do)
                blindIndexScope.LogFailure(builder.GetOptions().Logger, "PutItem", request.TableName, sdkFailure);
                // A cancellation is rethrown as it is
                var replacement = sdkFailure is OperationCanceledException ? null : blindIndexScope.Process(sdkFailure, "PutItem");
                if (replacement != null)
                {
                    throw replacement;
                }
                throw;
            }

            // Populate builder.Response with response metadata for direct access
            builder.Response = new PutItemOperationResponse
            {
                ConsumedCapacity = response.ConsumedCapacity,
                ResponseMetadata = response.ResponseMetadata,
                ItemCollectionMetrics = response.ItemCollectionMetrics
            };

            // Populate context with PutItemResponse metadata
            context.Publish(new OperationContextData
            {
                OperationType = "PutItem",
                EncryptionContextId = DynamoDbOperationContext.EncryptionContextId,
                TableName = request.TableName,
                ConsumedCapacity = response.ConsumedCapacity,
                ItemCollectionMetrics = response.ItemCollectionMetrics,
                PreOperationValues = response.Attributes, // If ReturnValues was set to ALL_OLD
                ResponseMetadata = response.ResponseMetadata
            });
        }
        catch (Exception ex) when (!(ex is OperationCanceledException))
        {
            throw new DynamoDbMappingException(
                $"Failed to execute PutItem operation. Error: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Executes an UpdateItem operation and modifies the entity in DynamoDB (Primary API).
    /// This method populates DynamoDbOperationContext.Current with operation metadata including Pre/PostOperationValues.
    /// It also populates builder.Response with response metadata for direct access.
    /// UpdateItem modifies existing items or creates them if they don't exist (upsert behavior).
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="builder">The UpdateItemRequestBuilder instance.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="DynamoDbMappingException">Thrown when the operation fails.</exception>
    public static Task UpdateAsync<T>(
        this UpdateItemRequestBuilder<T> builder,
        CancellationToken cancellationToken = default)
        where T : class, IDynamoDbEntity
    {
        // Not async on purpose: the holder has to be installed in the caller's async flow to be readable after the await.
        return UpdateCoreAsync(builder, DynamoDbOperationContext.BeginOperation(), cancellationToken);
    }

    private static async Task UpdateCoreAsync<T>(
        UpdateItemRequestBuilder<T> builder,
        OperationContextData context,
        CancellationToken cancellationToken)
        where T : class, IDynamoDbEntity
    {
        try
        {
            // Use ToDynamoDbResponseAsync which handles encryption and execution
            var response = await builder.ToDynamoDbResponseAsync(cancellationToken).ConfigureAwait(false);
            
            // Get the request after encryption to check ReturnValues setting
            var request = builder.ToUpdateItemRequest();

            // Populate builder.Response with response metadata for direct access
            builder.Response = new UpdateItemOperationResponse
            {
                ConsumedCapacity = response.ConsumedCapacity,
                ResponseMetadata = response.ResponseMetadata,
                ItemCollectionMetrics = response.ItemCollectionMetrics
            };

            // Populate context with UpdateItemResponse metadata
            // Note: Attributes contains either pre-operation values (ALL_OLD/UPDATED_OLD) or post-operation values (ALL_NEW/UPDATED_NEW)
            // depending on the ReturnValues setting
            var isPreOperation = request.ReturnValues == ReturnValue.ALL_OLD || request.ReturnValues == ReturnValue.UPDATED_OLD;
            var isPostOperation = request.ReturnValues == ReturnValue.ALL_NEW || request.ReturnValues == ReturnValue.UPDATED_NEW;

            context.Publish(new OperationContextData
            {
                OperationType = "UpdateItem",
                EncryptionContextId = DynamoDbOperationContext.EncryptionContextId,
                TableName = request.TableName,
                ConsumedCapacity = response.ConsumedCapacity,
                ItemCollectionMetrics = response.ItemCollectionMetrics,
                PreOperationValues = isPreOperation ? response.Attributes : null,
                PostOperationValues = isPostOperation ? response.Attributes : null,
                ResponseMetadata = response.ResponseMetadata
            });
        }
        catch (Exception ex) when (!(ex is OperationCanceledException) && !(ex is InvalidOperationException))
        {
            throw new DynamoDbMappingException(
                $"Failed to execute UpdateItem operation. Error: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Executes a DeleteItem operation and removes the entity from DynamoDB (Primary API).
    /// This method populates DynamoDbOperationContext.Current with operation metadata including PreOperationValues.
    /// It also populates builder.Response with response metadata for direct access.
    /// </summary>
    /// <typeparam name="T">The entity type.</typeparam>
    /// <param name="builder">The DeleteItemRequestBuilder instance.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>A task representing the asynchronous operation.</returns>
    /// <exception cref="DynamoDbMappingException">Thrown when the operation fails.</exception>
    public static Task DeleteAsync<T>(
        this DeleteItemRequestBuilder<T> builder,
        CancellationToken cancellationToken = default)
        where T : class, IDynamoDbEntity
    {
        // Not async on purpose: the holder has to be installed in the caller's async flow to be readable after the await.
        return DeleteCoreAsync(builder, DynamoDbOperationContext.BeginOperation(), cancellationToken);
    }

    private static async Task DeleteCoreAsync<T>(
        DeleteItemRequestBuilder<T> builder,
        OperationContextData context,
        CancellationToken cancellationToken)
        where T : class, IDynamoDbEntity
    {
        try
        {
            // Call AWS SDK directly instead of builder's ExecuteAsync
            var request = builder.ToDeleteItemRequest();
            var blindIndexScope = BlindIndexErrorScope.Create<T>();
            DeleteItemResponse response;
            try
            {
                response = await builder.GetDynamoDbClient().DeleteItemAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception sdkFailure) when (blindIndexScope != null)
            {
                // Every failure, a cancellation too, is logged without the exception object and its message (as the builders do)
                blindIndexScope.LogFailure(builder.GetOptions().Logger, "DeleteItem", request.TableName, sdkFailure);
                // A cancellation is rethrown as it is
                var replacement = sdkFailure is OperationCanceledException ? null : blindIndexScope.Process(sdkFailure, "DeleteItem");
                if (replacement != null)
                {
                    throw replacement;
                }
                throw;
            }

            // Populate builder.Response with response metadata for direct access
            builder.Response = new DeleteItemOperationResponse
            {
                ConsumedCapacity = response.ConsumedCapacity,
                ResponseMetadata = response.ResponseMetadata,
                ItemCollectionMetrics = response.ItemCollectionMetrics
            };

            // Populate context with DeleteItemResponse metadata
            context.Publish(new OperationContextData
            {
                OperationType = "DeleteItem",
                EncryptionContextId = DynamoDbOperationContext.EncryptionContextId,
                TableName = request.TableName,
                ConsumedCapacity = response.ConsumedCapacity,
                ItemCollectionMetrics = response.ItemCollectionMetrics,
                PreOperationValues = response.Attributes, // If ReturnValues was set to ALL_OLD
                ResponseMetadata = response.ResponseMetadata
            });
        }
        catch (Exception ex) when (!(ex is OperationCanceledException))
        {
            throw new DynamoDbMappingException(
                $"Failed to execute DeleteItem operation. Error: {ex.Message}", ex);
        }
    }

}
