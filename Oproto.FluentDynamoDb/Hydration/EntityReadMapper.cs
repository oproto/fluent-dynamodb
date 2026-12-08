using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Entities;
using Oproto.FluentDynamoDb.Mapping;

namespace Oproto.FluentDynamoDb.Hydration;

/// <summary>
/// Maps one DynamoDB item to an entity for the response readers (batch get, transaction get, PartiQL and the
/// operation context). An entity with <c>[Encrypted]</c> or <c>[BlobStorage]</c> properties has a hydrator in the
/// registry and is mapped with <c>HydrateAsync</c>, the way <c>GetItemAsync</c> does. Any other entity is mapped
/// with the sync mapper.
/// </summary>
internal static class EntityReadMapper
{
    private static IEntityHydratorRegistry RegistryOf(FluentDynamoDbOptions? options)
        => options?.HydratorRegistry ?? DefaultEntityHydratorRegistry.Instance;

    /// <summary>
    /// Returns true when the entity can only be read through its async hydrator (it has <c>[Encrypted]</c> or
    /// <c>[BlobStorage]</c> properties). The generated table constructor registers that hydrator.
    /// </summary>
    internal static bool RequiresAsync<T>(FluentDynamoDbOptions? options) where T : class, IDynamoDbEntity
        => RegistryOf(options).GetHydrator<T>() != null;

    /// <summary>
    /// Throws a <see cref="DynamoDbMappingException"/> that names the async twin when the entity can only be read
    /// asynchronously. The inner exception is a <see cref="NotSupportedException"/> with the same text, as the
    /// generated sync mapper throws. The stored item is not attached to the exception. A reader that never wrapped
    /// the sync mapper's exception (<paramref name="wrapInMappingException"/> false) throws the
    /// <see cref="NotSupportedException"/> itself, as before.
    /// </summary>
    internal static void ThrowIfRequiresAsync<T>(
        FluentDynamoDbOptions? options, string owner, string syncMethod, string asyncMethod,
        bool wrapInMappingException = true)
        where T : class, IDynamoDbEntity
    {
        if (!RequiresAsync<T>(options))
        {
            return;
        }

        var name = typeof(T).Name;
        var message =
            $"{name} has [Encrypted] or [BlobStorage] properties and cannot be read with {owner}.{syncMethod}<{name}>. " +
            $"Use {owner}.{asyncMethod}<{name}> instead.";
        if (!wrapInMappingException)
        {
            throw new NotSupportedException(message);
        }

        throw new DynamoDbMappingException(
            message,
            typeof(T),
            MappingOperation.FromDynamoDb,
            innerException: new NotSupportedException(message));
    }

    /// <summary>
    /// Maps an item with the registered hydrator, or with the sync mapper when the entity has none.
    /// </summary>
    internal static Task<T> MapAsync<T>(
        Dictionary<string, AttributeValue> item,
        FluentDynamoDbOptions? options,
        CancellationToken cancellationToken)
        where T : class, IDynamoDbEntity
    {
        cancellationToken.ThrowIfCancellationRequested();

        var hydrator = RegistryOf(options).GetHydrator<T>();
        if (hydrator != null)
        {
            return hydrator.HydrateAsync(item, options?.BlobStorageProvider, options, cancellationToken);
        }

        return Task.FromResult(T.FromDynamoDb<T>(item, options));
    }
}
