using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Context;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Mapping;

namespace Oproto.FluentDynamoDb.Requests.Extensions;

/// <summary>
/// Extension methods for projection types implementing IReadOnlyEntity.
/// These extensions enable projections to work seamlessly with QueryRequestBuilder
/// using the standard ToListAsync() method.
/// </summary>
public static class ProjectionExtensions
{
    /// <summary>
    /// Executes a Query operation and returns results as projection instances.
    /// This overload works with projection types that implement IReadOnlyEntity and IProjectionModel.
    /// Requests the attributes named by the projection (aliased) unless a projection was set manually.
    /// Each item is mapped through <see cref="IReadOnlyEntity.FromDynamoDbAsync{TSelf}"/> with the table's
    /// <see cref="FluentDynamoDbOptions"/>, so encrypted and blob storage properties are read.
    /// </summary>
    /// <typeparam name="T">The projection type implementing IReadOnlyEntity and IProjectionModel.</typeparam>
    /// <param name="builder">The QueryRequestBuilder instance.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A list of projection instances.</returns>
    /// <exception cref="DynamoDbMappingException">Thrown when entity mapping fails.</exception>
    /// <example>
    /// <code>
    /// // Query using a projection type - works with standard ToListAsync()
    /// var projections = await table.gsi1.Query&lt;OrderProjection&gt;()
    ///     .Where(x => x.Status == "pending")
    ///     .ToListAsync();
    /// </code>
    /// </example>
    public static Task<List<T>> ToListAsync<T>(
        this QueryRequestBuilder<T> builder,
        CancellationToken cancellationToken = default)
        where T : class, IReadOnlyEntity, IProjectionModel<T>
    {
        return ExecuteAsync<T, T>(builder, itemFilter: null, "ToListAsync() of a projection", cancellationToken);
    }

    /// <summary>
    /// Executes query and returns results as specified projection type.
    /// Requests the attributes in TResult's ProjectedAttributeNames (aliased) unless a projection was set manually.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The projection model type implementing IProjectionModel.</typeparam>
    /// <param name="builder">The QueryRequestBuilder instance.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A list of items of type TResult.</returns>
    /// <exception cref="DynamoDbMappingException">Thrown when entity mapping fails.</exception>
    public static Task<List<TResult>> ToListAsync<TEntity, TResult>(
        this QueryRequestBuilder<TEntity> builder,
        CancellationToken cancellationToken = default)
        where TEntity : class, IReadOnlyEntity
        where TResult : class, IProjectionModel<TResult>
    {
        return ExecuteAsync<TEntity, TResult>(builder, itemFilter: null, "ToListAsync() of a projection", cancellationToken);
    }

    /// <summary>
    /// Executes query and returns results as specified discriminated projection type.
    /// Requests the projection's attributes (aliased) unless a projection was set manually, and filters by discriminator value.
    /// </summary>
    /// <typeparam name="TEntity">The entity type being queried.</typeparam>
    /// <typeparam name="TResult">The discriminated projection model type.</typeparam>
    /// <param name="builder">The QueryRequestBuilder instance.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>A list of items of type TResult that match the discriminator.</returns>
    /// <exception cref="DynamoDbMappingException">Thrown when entity mapping fails.</exception>
    public static Task<List<TResult>> ToDiscriminatedListAsync<TEntity, TResult>(
        this QueryRequestBuilder<TEntity> builder,
        CancellationToken cancellationToken = default)
        where TEntity : class, IReadOnlyEntity
        where TResult : class, IDiscriminatedProjection<TResult>
    {
        var discriminatorProperty = TResult.DiscriminatorProperty;
        var expectedValue = TResult.DiscriminatorValue;
        // Skip items that don't match the discriminator
        Func<Dictionary<string, AttributeValue>, bool>? itemFilter = null;
        if (!string.IsNullOrEmpty(discriminatorProperty) && !string.IsNullOrEmpty(expectedValue))
        {
            itemFilter = item => item.TryGetValue(discriminatorProperty, out var discriminatorAttr) &&
                                 discriminatorAttr.S == expectedValue;
        }
        return ExecuteAsync<TEntity, TResult>(builder, itemFilter, "ToDiscriminatedListAsync()", cancellationToken);
    }

    /// <summary>
    /// The one executor behind all projection Query terminals: sets the default projection, runs the query,
    /// records the response metadata and the operation context, and maps each item sequentially, in response
    /// order, through <see cref="IReadOnlyEntity.FromDynamoDbAsync{TSelf}"/> with the builder's options.
    /// </summary>
    /// <remarks>
    /// A blind index search is answered when the projection lists the source property of every searched index (specification
    /// 5.7). The terminal hashes the search texts of this call, sends one request, maps each item and keeps it only when the
    /// re-check of its source text passes. Otherwise it throws before anything is sent.
    /// </remarks>
    private static Task<List<TResult>> ExecuteAsync<TEntity, TResult>(
        QueryRequestBuilder<TEntity> builder,
        Func<Dictionary<string, AttributeValue>, bool>? itemFilter,
        string terminal,
        CancellationToken cancellationToken)
        where TEntity : class, IReadOnlyEntity
        where TResult : class, IProjectionModel<TResult>
    {
        // Not async on purpose: the holder has to be installed in the caller's async flow to be readable after the await.
        // The public terminals return this task without awaiting it, for the same reason.
        return ExecuteCoreAsync<TEntity, TResult>(builder, itemFilter, terminal, DynamoDbOperationContext.BeginOperation(), cancellationToken);
    }

    private static async Task<List<TResult>> ExecuteCoreAsync<TEntity, TResult>(
        QueryRequestBuilder<TEntity> builder,
        Func<Dictionary<string, AttributeValue>, bool>? itemFilter,
        string terminal,
        OperationContextData context,
        CancellationToken cancellationToken)
        where TEntity : class, IReadOnlyEntity
        where TResult : class, IProjectionModel<TResult>
    {
        // A search that the projection cannot answer is rejected before anything is sent, and never returns unchecked candidates
        BlindIndexSearch.RejectProjection<TEntity, TResult>(builder, terminal);
        try
        {
            // The builder aliases these names when it builds the request, unless a manual projection was set.
            builder.WithDefaultProjection(TResult.ProjectedAttributeNames);
            // Hash the search texts of this call (request-local); none without a blind index search
            var resolved = await BlindIndexSearch.ResolveAsync(builder.GetAttributeValueHelper(), builder.GetOptions(), cancellationToken).ConfigureAwait(false);
            var scope = BlindIndexSearch.CreateScope<TEntity>(resolved);
            resolved?.RecordSentTags(scope);
            // Execute the query
            var (request, response) = await builder.ExecuteAsync(resolved, scope, cancellationToken).ConfigureAwait(false);
            var items = response.Items ?? new List<Dictionary<string, AttributeValue>>();
            // The ambient encryption context id lives inside the current context data. Capture it before that
            // data is completed, so the id of this call is the one recorded.
            var encryptionContextId = DynamoDbOperationContext.EncryptionContextId;
            // Populate response metadata
            builder.Response = new QueryOperationResponse
            {
                LastEvaluatedKey = response.LastEvaluatedKey?.Count > 0 ? response.LastEvaluatedKey : null,
                ScannedCount = response.ScannedCount,
                ResultCount = response.Count,
                ConsumedCapacity = response.ConsumedCapacity,
                ResponseMetadata = response.ResponseMetadata
            };
            var options = builder.GetOptions();
            if (resolved == null)
            {
                // Populate operation context
                // Staged for the mappers of this call (this flow only); the caller's holder is completed after the mapping.
                var staged = DynamoDbOperationContext.Stage(new OperationContextData
                {
                    OperationType = "Query",
                    TableName = request.TableName,
                    IndexName = request.IndexName,
                    ConsumedCapacity = response.ConsumedCapacity,
                    ItemCount = response.Count,
                    ScannedCount = response.ScannedCount,
                    LastEvaluatedKey = response.LastEvaluatedKey,
                    RawItems = items,
                    ResponseMetadata = response.ResponseMetadata,
                    EncryptionContextId = encryptionContextId
                });
                // Map sequentially in response order. Projections don't need MatchesEntity filtering.
                var results = new List<TResult>(items.Count);
                foreach (var item in items)
                {
                    if (itemFilter != null && !itemFilter(item))
                    {
                        continue;
                    }
                    results.Add(await TResult.FromDynamoDbAsync<TResult>(item, options, cancellationToken).ConfigureAwait(false));
                }
                context.Publish(staged);
                return results;
            }

            // A blind index search: map each item, drop the ones whose source text is not the search text, and record the
            // survivors only, so that DeserializeRawItems never returns a false positive. The ambient id of this call is
            // still in place while the items are mapped, because the context is completed after the loop.
            var kept = new List<TResult>(items.Count);
            var survivors = new List<Dictionary<string, AttributeValue>>(items.Count);
            var considered = 0;
            foreach (var item in items)
            {
                if (itemFilter != null && !itemFilter(item))
                {
                    continue;
                }
                considered++;
                var mapped = await TResult.FromDynamoDbAsync<TResult>(item, options, cancellationToken).ConfigureAwait(false);
                if (!resolved.Matches(mapped))
                {
                    continue;
                }
                kept.Add(mapped);
                survivors.Add(item);
            }
            context.Publish(new OperationContextData
            {
                OperationType = "Query",
                TableName = request.TableName,
                IndexName = request.IndexName,
                ConsumedCapacity = response.ConsumedCapacity,
                ItemCount = response.Count,
                ScannedCount = response.ScannedCount,
                LastEvaluatedKey = response.LastEvaluatedKey,
                RawItems = survivors,
                ResponseMetadata = response.ResponseMetadata,
                EncryptionContextId = encryptionContextId
            });
            BlindIndexSearch.LogDropped(options.Logger, resolved, considered, considered - kept.Count);
            return kept;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new DynamoDbMappingException(
                $"Failed to execute Query operation and map to {typeof(TResult).Name}. Error: {ex.Message}", ex);
        }
        finally
        {
            // A builder reused for an entity terminal must not carry this result type's projection.
            builder.WithDefaultProjection(null);
        }
    }
}
