using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Hydration;
using Oproto.FluentDynamoDb.Mapping;

namespace Oproto.FluentDynamoDb.Requests;

/// <summary>
/// Response wrapper for transaction get operations providing type-safe deserialization.
/// Provides indexed access to items with explicit type parameters for AOT-safe deserialization.
/// </summary>
/// <example>
/// <code>
/// var response = await DynamoDbTransactions.Get
///     .Add(userTable.Get(userId))
///     .Add(orderTable.Get(orderId))
///     .ExecuteAsync();
/// 
/// var user = response.GetItem&lt;User&gt;(0);
/// var order = response.GetItem&lt;Order&gt;(1);
/// </code>
/// </example>
public class TransactionGetResponse
{
    private readonly TransactGetItemsResponse _response;
    private readonly List<Dictionary<string, AttributeValue>?> _items;
    private readonly FluentDynamoDbOptions? _options;
    private readonly IReadOnlyList<FluentDynamoDbOptions?>? _itemOptions;

    /// <summary>
    /// Initializes a new instance of the TransactionGetResponse class.
    /// </summary>
    /// <param name="response">The underlying AWS SDK response.</param>
    /// <param name="options">Optional configuration options for entity deserialization (JSON, logging, etc.).</param>
    /// <param name="itemOptions">The options of the table of each requested item, in request order. An item is read with its own options; <paramref name="options"/> is the fallback.</param>
    internal TransactionGetResponse(
        TransactGetItemsResponse response,
        FluentDynamoDbOptions? options = null,
        IReadOnlyList<FluentDynamoDbOptions?>? itemOptions = null)
    {
        _response = response ?? throw new ArgumentNullException(nameof(response));
        _options = options;
        _itemOptions = itemOptions;
        _items = response.Responses?.Select(r => r?.Item).ToList() ?? new List<Dictionary<string, AttributeValue>?>();
    }

    /// <summary>
    /// Gets the underlying AWS SDK response.
    /// Provides access to consumed capacity and other metadata.
    /// </summary>
    public TransactGetItemsResponse RawResponse => _response;

    /// <summary>
    /// Gets the total number of items in the response.
    /// </summary>
    public int Count => _items.Count;

    /// <summary>
    /// Deserializes a single item at the specified index.
    /// Uses the source-generated FromDynamoDb method for AOT-safe deserialization.
    /// </summary>
    /// <typeparam name="TEntity">The entity type to deserialize to. Must have a FromDynamoDb method.</typeparam>
    /// <param name="index">The zero-based index of the item.</param>
    /// <returns>The deserialized entity, or null if the item is missing or empty.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when index is out of range.</exception>
    /// <exception cref="DynamoDbMappingException">Thrown when deserialization fails.</exception>
    /// <example>
    /// <code>
    /// var user = response.GetItem&lt;User&gt;(0);
    /// if (user != null)
    /// {
    ///     Console.WriteLine($"User: {user.Name}");
    /// }
    /// </code>
    /// </example>
    [SynchronousEntityRead]
    public TEntity? GetItem<TEntity>(int index) where TEntity : class, IDynamoDbEntity
        => GetItemCore<TEntity>(index, nameof(GetItem), nameof(GetItemAsync));

    // The options of the table the item at the index was requested from
    private FluentDynamoDbOptions? OptionsAt(int index)
        => _itemOptions != null && index >= 0 && index < _itemOptions.Count
            ? _itemOptions[index] ?? _options
            : _options;

    private TEntity? GetItemCore<TEntity>(int index, string syncMethod, string asyncMethod)
        where TEntity : class, IDynamoDbEntity
    {
        var item = ItemAt(index);
        if (item == null)
        {
            return null;
        }

        try
        {
            EntityReadMapper.ThrowIfRequiresAsync<TEntity>(OptionsAt(index), nameof(TransactionGetResponse), syncMethod, asyncMethod);

            // Call the static abstract FromDynamoDb method directly (AOT-safe)
            return TEntity.FromDynamoDb<TEntity>(item, OptionsAt(index));
        }
        catch (DynamoDbMappingException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw MappingFailure<TEntity>(index, item, ex);
        }
    }

    /// <summary>
    /// Deserializes a single item at the specified index. Use this method for an entity with
    /// <c>[Encrypted]</c> or <c>[BlobStorage]</c> properties: it reads the item with the async hydrator, which
    /// decrypts the properties with the configured <see cref="Providers.Encryption.IFieldEncryptor"/> and loads
    /// the blobs with the configured blob storage provider. For other entities it returns what
    /// <see cref="GetItem{TEntity}(int)"/> returns.
    /// </summary>
    /// <typeparam name="TEntity">The entity type to deserialize to.</typeparam>
    /// <param name="index">The zero-based index of the item.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>The deserialized entity, or null if the item is missing or empty.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when index is out of range.</exception>
    /// <exception cref="DynamoDbMappingException">Thrown when deserialization fails.</exception>
    /// <example>
    /// <code>
    /// var user = await response.GetItemAsync&lt;User&gt;(0);
    /// </code>
    /// </example>
    public async Task<TEntity?> GetItemAsync<TEntity>(int index, CancellationToken cancellationToken = default)
        where TEntity : class, IDynamoDbEntity
    {
        var item = ItemAt(index);
        if (item == null)
        {
            return null;
        }

        try
        {
            return await EntityReadMapper.MapAsync<TEntity>(item, OptionsAt(index), cancellationToken).ConfigureAwait(false);
        }
        catch (DynamoDbMappingException)
        {
            throw;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw MappingFailure<TEntity>(index, item, ex);
        }
    }

    private Dictionary<string, AttributeValue>? ItemAt(int index)
    {
        if (index < 0 || index >= _items.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(index),
                $"Index {index} is out of range. Response contains {_items.Count} items.");
        }

        var item = _items[index];
        return item == null || item.Count == 0 ? null : item;
    }

    private static DynamoDbMappingException MappingFailure<TEntity>(
        int index, Dictionary<string, AttributeValue> item, Exception ex)
        => new DynamoDbMappingException(
            $"Failed to deserialize item at index {index} to type {typeof(TEntity).Name}.",
            typeof(TEntity),
            MappingOperation.FromDynamoDb,
            item,
            innerException: ex)
            .WithContext("Index", index);

    /// <summary>
    /// Deserializes multiple items of the same type at the specified indices.
    /// </summary>
    /// <typeparam name="TEntity">The entity type to deserialize to.</typeparam>
    /// <param name="indices">The zero-based indices of the items to retrieve.</param>
    /// <returns>A list of deserialized entities (nulls for missing items).</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when any index is out of range.</exception>
    /// <exception cref="DynamoDbMappingException">Thrown when deserialization fails for any item.</exception>
    /// <example>
    /// <code>
    /// var users = response.GetItems&lt;User&gt;(0, 2, 4);
    /// foreach (var user in users.Where(u => u != null))
    /// {
    ///     Console.WriteLine($"User: {user.Name}");
    /// }
    /// </code>
    /// </example>
    [SynchronousEntityRead]
    public List<TEntity?> GetItems<TEntity>(params int[] indices) where TEntity : class, IDynamoDbEntity
    {
        if (indices == null || indices.Length == 0)
        {
            return new List<TEntity?>();
        }

        return indices.Select(i => GetItemCore<TEntity>(i, nameof(GetItems), nameof(GetItemsAsync))).ToList();
    }

    /// <summary>
    /// Deserializes a contiguous range of items of the same type.
    /// </summary>
    /// <typeparam name="TEntity">The entity type to deserialize to.</typeparam>
    /// <param name="startIndex">The zero-based start index (inclusive).</param>
    /// <param name="endIndex">The zero-based end index (inclusive).</param>
    /// <returns>A list of deserialized entities (nulls for missing items).</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when indices are out of range or invalid.</exception>
    /// <exception cref="DynamoDbMappingException">Thrown when deserialization fails for any item.</exception>
    /// <example>
    /// <code>
    /// // Get items 0, 1, and 2
    /// var users = response.GetItemsRange&lt;User&gt;(0, 2);
    /// </code>
    /// </example>
    [SynchronousEntityRead]
    public List<TEntity?> GetItemsRange<TEntity>(int startIndex, int endIndex) where TEntity : class, IDynamoDbEntity
    {
        if (startIndex < 0 || startIndex >= _items.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(startIndex),
                $"Start index {startIndex} is out of range. Response contains {_items.Count} items.");
        }
        
        if (endIndex < startIndex || endIndex >= _items.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(endIndex),
                $"End index {endIndex} is invalid. Must be >= {startIndex} and < {_items.Count}.");
        }

        var result = new List<TEntity?>();
        for (int i = startIndex; i <= endIndex; i++)
        {
            result.Add(GetItemCore<TEntity>(i, nameof(GetItemsRange), nameof(GetItemsRangeAsync)));
        }
        return result;
    }

    /// <summary>
    /// Deserializes multiple items of the same type at the specified indices. Use this method for an entity with
    /// <c>[Encrypted]</c> or <c>[BlobStorage]</c> properties (see <see cref="GetItemAsync{TEntity}(int, CancellationToken)"/>).
    /// </summary>
    /// <typeparam name="TEntity">The entity type to deserialize to.</typeparam>
    /// <param name="indices">The zero-based indices of the items to retrieve.</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>A list of deserialized entities (nulls for missing items).</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when any index is out of range.</exception>
    /// <exception cref="DynamoDbMappingException">Thrown when deserialization fails for any item.</exception>
    public async Task<List<TEntity?>> GetItemsAsync<TEntity>(IEnumerable<int> indices, CancellationToken cancellationToken = default)
        where TEntity : class, IDynamoDbEntity
    {
        var result = new List<TEntity?>();
        if (indices == null)
        {
            return result;
        }

        foreach (var index in indices)
        {
            result.Add(await GetItemAsync<TEntity>(index, cancellationToken).ConfigureAwait(false));
        }
        return result;
    }

    /// <summary>
    /// Deserializes a contiguous range of items of the same type. Use this method for an entity with
    /// <c>[Encrypted]</c> or <c>[BlobStorage]</c> properties (see <see cref="GetItemAsync{TEntity}(int, CancellationToken)"/>).
    /// </summary>
    /// <typeparam name="TEntity">The entity type to deserialize to.</typeparam>
    /// <param name="startIndex">The zero-based start index (inclusive).</param>
    /// <param name="endIndex">The zero-based end index (inclusive).</param>
    /// <param name="cancellationToken">A cancellation token to cancel the operation.</param>
    /// <returns>A list of deserialized entities (nulls for missing items).</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when indices are out of range or invalid.</exception>
    /// <exception cref="DynamoDbMappingException">Thrown when deserialization fails for any item.</exception>
    public async Task<List<TEntity?>> GetItemsRangeAsync<TEntity>(int startIndex, int endIndex, CancellationToken cancellationToken = default)
        where TEntity : class, IDynamoDbEntity
    {
        if (startIndex < 0 || startIndex >= _items.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(startIndex),
                $"Start index {startIndex} is out of range. Response contains {_items.Count} items.");
        }

        if (endIndex < startIndex || endIndex >= _items.Count)
        {
            throw new ArgumentOutOfRangeException(
                nameof(endIndex),
                $"End index {endIndex} is invalid. Must be >= {startIndex} and < {_items.Count}.");
        }

        var result = new List<TEntity?>();
        for (int i = startIndex; i <= endIndex; i++)
        {
            result.Add(await GetItemAsync<TEntity>(i, cancellationToken).ConfigureAwait(false));
        }
        return result;
    }
}
