using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Hydration;
using Oproto.FluentDynamoDb.Mapping;

namespace Oproto.FluentDynamoDb.Requests;

/// <summary>
/// Result wrapper for queries that return multiple entity types from a compound entity table.
/// Provides type-safe access to entities filtered by their discriminator.
/// </summary>
/// <remarks>
/// <para>
/// Compound entity tables store multiple entity types in the same table, typically using
/// a discriminator attribute to distinguish between types. This class allows filtering
/// the results by entity type using the entity's MatchesEntity method.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var result = await table.ExecutePartiQL&lt;Order&gt;(
///     "SELECT * FROM Orders WHERE pk = {0}",
///     "ORDER#456")
///     .ToCompoundEntityAsync();
/// 
/// var orders = result.GetEntities&lt;Order&gt;();
/// var orderLines = result.GetEntities&lt;OrderLine&gt;();
/// </code>
/// </example>
public class CompoundEntityResult
{
    private readonly List<Dictionary<string, AttributeValue>> _items;
    private readonly FluentDynamoDbOptions _options;

    /// <summary>
    /// Initializes a new instance of the CompoundEntityResult class.
    /// </summary>
    /// <param name="items">The raw DynamoDB items from the query response.</param>
    /// <param name="options">Configuration options for entity hydration.</param>
    internal CompoundEntityResult(List<Dictionary<string, AttributeValue>> items, FluentDynamoDbOptions? options)
    {
        _items = items ?? new List<Dictionary<string, AttributeValue>>();
        _options = options ?? new FluentDynamoDbOptions();
    }

    /// <summary>
    /// Gets the raw DynamoDB items from the query response.
    /// </summary>
    public IReadOnlyList<Dictionary<string, AttributeValue>> RawItems => _items;

    /// <summary>
    /// Gets the total number of items in the result.
    /// </summary>
    public int Count => _items.Count;

    /// <summary>
    /// Gets all entities of the specified type from the result.
    /// Uses the entity's MatchesEntity method to filter items.
    /// </summary>
    /// <typeparam name="TEntity">The entity type to filter and hydrate.</typeparam>
    /// <returns>A list of hydrated entities of the specified type.</returns>
    /// <example>
    /// <code>
    /// var orders = result.GetEntities&lt;Order&gt;();
    /// var orderLines = result.GetEntities&lt;OrderLine&gt;();
    /// </code>
    /// </example>
    [SynchronousEntityRead]
    public List<TEntity> GetEntities<TEntity>() where TEntity : class, IDynamoDbEntity
    {
        var matching = _items.Where(TEntity.MatchesEntity).ToList();
        if (matching.Count > 0)
        {
            EntityReadMapper.ThrowIfRequiresAsync<TEntity>(_options, nameof(CompoundEntityResult), nameof(GetEntities), nameof(GetEntitiesAsync), wrapInMappingException: false);
        }
        return matching
            .Select(item => TEntity.FromDynamoDb<TEntity>(item, _options))
            .ToList();
    }
    /// <summary>
    /// Gets all entities of the specified type from the result. Use this method for an entity with
    /// <c>[Encrypted]</c> or <c>[BlobStorage]</c> properties: it reads each item with the async hydrator, which
    /// decrypts the properties with the configured field encryptor and loads the blobs with the configured blob
    /// storage provider. For other entities it returns what <see cref="GetEntities{TEntity}"/> returns.
    /// </summary>
    /// <typeparam name="TEntity">The entity type to filter and hydrate.</typeparam>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>A list of hydrated entities of the specified type.</returns>
    /// <example>
    /// <code>
    /// var orders = await result.GetEntitiesAsync&lt;Order&gt;();
    /// </code>
    /// </example>
    public async Task<List<TEntity>> GetEntitiesAsync<TEntity>(CancellationToken cancellationToken = default)
        where TEntity : class, IDynamoDbEntity
    {
        var entities = new List<TEntity>();
        foreach (var item in _items.Where(TEntity.MatchesEntity))
        {
            entities.Add(await EntityReadMapper.MapAsync<TEntity>(item, _options, cancellationToken).ConfigureAwait(false));
        }
        return entities;
    }

    /// <summary>
    /// Gets the first entity of the specified type from the result, or null if not found.
    /// Uses the entity's MatchesEntity method to filter items.
    /// </summary>
    /// <typeparam name="TEntity">The entity type to filter and hydrate.</typeparam>
    /// <returns>The first hydrated entity of the specified type, or null if not found.</returns>
    /// <example>
    /// <code>
    /// var order = result.GetFirstEntity&lt;Order&gt;();
    /// </code>
    /// </example>
    [SynchronousEntityRead]
    public TEntity? GetFirstEntity<TEntity>() where TEntity : class, IDynamoDbEntity
    {
        var item = _items.FirstOrDefault(TEntity.MatchesEntity);
        if (item == null)
        {
            return null;
        }
        EntityReadMapper.ThrowIfRequiresAsync<TEntity>(_options, nameof(CompoundEntityResult), nameof(GetFirstEntity), nameof(GetFirstEntityAsync), wrapInMappingException: false);
        return TEntity.FromDynamoDb<TEntity>(item, _options);
    }
    /// <summary>
    /// Gets the first entity of the specified type from the result, or null if not found. Use this method for an
    /// entity with <c>[Encrypted]</c> or <c>[BlobStorage]</c> properties (see
    /// <see cref="GetEntitiesAsync{TEntity}(CancellationToken)"/>).
    /// </summary>
    /// <typeparam name="TEntity">The entity type to filter and hydrate.</typeparam>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>The first hydrated entity of the specified type, or null if not found.</returns>
    /// <example>
    /// <code>
    /// var order = await result.GetFirstEntityAsync&lt;Order&gt;();
    /// </code>
    /// </example>
    public async Task<TEntity?> GetFirstEntityAsync<TEntity>(CancellationToken cancellationToken = default)
        where TEntity : class, IDynamoDbEntity
    {
        var item = _items.FirstOrDefault(TEntity.MatchesEntity);
        if (item == null)
        {
            return null;
        }
        return await EntityReadMapper.MapAsync<TEntity>(item, _options, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Gets the count of entities of the specified type in the result.
    /// Uses the entity's MatchesEntity method to filter items.
    /// </summary>
    /// <typeparam name="TEntity">The entity type to count.</typeparam>
    /// <returns>The number of items matching the specified entity type.</returns>
    /// <example>
    /// <code>
    /// var orderCount = result.GetEntityCount&lt;Order&gt;();
    /// var lineCount = result.GetEntityCount&lt;OrderLine&gt;();
    /// </code>
    /// </example>
    public int GetEntityCount<TEntity>() where TEntity : class, IDynamoDbEntity
    {
        return _items.Count(TEntity.MatchesEntity);
    }
}
