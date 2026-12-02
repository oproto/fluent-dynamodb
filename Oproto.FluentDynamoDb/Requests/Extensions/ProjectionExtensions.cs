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
    /// Automatically applies the projection expression if not manually set.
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
        return ExecuteAsync<T, T>(builder, itemFilter: null, cancellationToken);
    }

    /// <summary>
    /// Executes query and returns results as specified projection type.
    /// Automatically applies projection expression based on TResult's ProjectionExpression.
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
        return ExecuteAsync<TEntity, TResult>(builder, itemFilter: null, cancellationToken);
    }

    /// <summary>
    /// Executes query and returns results as specified discriminated projection type.
    /// Automatically applies projection expression and filters by discriminator value.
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
        return ExecuteAsync<TEntity, TResult>(builder, itemFilter, cancellationToken);
    }

    /// <summary>
    /// The one executor behind all projection Query terminals: applies the projection, runs the query,
    /// records the response metadata and the operation context, and maps each item sequentially, in response
    /// order, through <see cref="IReadOnlyEntity.FromDynamoDbAsync{TSelf}"/> with the builder's options.
    /// </summary>
    private static async Task<List<TResult>> ExecuteAsync<TEntity, TResult>(
        QueryRequestBuilder<TEntity> builder,
        Func<Dictionary<string, AttributeValue>, bool>? itemFilter,
        CancellationToken cancellationToken)
        where TEntity : class, IReadOnlyEntity
        where TResult : class, IProjectionModel<TResult>
    {
        try
        {
            // Apply projection expression if no manual projection was set
            builder = ApplyProjectionIfNeeded<TEntity, TResult>(builder);
            // Execute the query
            var response = await builder.ToDynamoDbResponseAsync(cancellationToken).ConfigureAwait(false);
            var items = response.Items ?? new List<Dictionary<string, AttributeValue>>();
            var request = builder.ToQueryRequest();
            // The ambient encryption context id lives inside the current context data. Capture it before that
            // data is replaced, so the mapper's decrypt still sees it.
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
            // Populate operation context
            DynamoDbOperationContext.Current = new OperationContextData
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
            };
            DynamoDbOperationContextDiagnostics.RaiseContextAssigned(DynamoDbOperationContext.Current);
            // Map sequentially in response order. Projections don't need MatchesEntity filtering.
            var options = builder.GetOptions();
            var results = new List<TResult>(items.Count);
            foreach (var item in items)
            {
                if (itemFilter != null && !itemFilter(item))
                {
                    continue;
                }
                results.Add(await TResult.FromDynamoDbAsync<TResult>(item, options, cancellationToken).ConfigureAwait(false));
            }
            return results;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new DynamoDbMappingException(
                $"Failed to execute Query operation and map to {typeof(TResult).Name}. Error: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Applies projection expression if no manual projection has been set.
    /// Used when the entity type and projection type are different.
    /// </summary>
    private static QueryRequestBuilder<TEntity> ApplyProjectionIfNeeded<TEntity, TResult>(
        QueryRequestBuilder<TEntity> builder)
        where TEntity : class, IReadOnlyEntity
        where TResult : IProjectionModel<TResult>
    {
        // Check if a manual projection was already set
        var request = builder.ToQueryRequest();
        if (!string.IsNullOrEmpty(request.ProjectionExpression))
        {
            return builder;
        }

        // Get projection expression from the interface (no reflection!)
        var projectionExpression = TResult.ProjectionExpression;
        
        if (!string.IsNullOrEmpty(projectionExpression))
        {
            builder = builder.WithProjection(projectionExpression);
        }

        return builder;
    }
}
