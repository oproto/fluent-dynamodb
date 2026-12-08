using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Amazon.Lambda.DynamoDBEvents;
using Oproto.FluentDynamoDb.Providers.Encryption;
using Oproto.FluentDynamoDb.Streams.Exceptions;
using LambdaAttributeValue = Amazon.Lambda.DynamoDBEvents.DynamoDBEvent.AttributeValue;

namespace Oproto.FluentDynamoDb.Streams.Processing;

/// <summary>
/// Reads a stream record image into an entity with the mapper methods that the source generator emits for
/// <c>[GenerateStreamConversion]</c>. Shared by <see cref="TypedStreamProcessor{TEntity}"/> and
/// <see cref="TypeHandlerRegistration{TEntity}"/>.
/// </summary>
/// <remarks>
/// The asynchronous methods (<c>FromStreamImageAsync</c>, <c>FromDynamoDbStreamAsync</c>) exist exactly when the entity has an
/// <c>[Encrypted]</c> property, and they are preferred over the synchronous methods (<c>FromStreamImage</c>,
/// <c>FromDynamoDbStream</c>), which throw for such an entity. An entity with an asynchronous method needs an
/// <see cref="IFieldEncryptor"/>.
/// </remarks>
internal sealed class StreamEntityReader<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicMethods)] TEntity>
    where TEntity : class
{
    private const BindingFlags PublicStatic = BindingFlags.Public | BindingFlags.Static;

    private readonly MethodInfo? _fromStreamImageAsync;
    private readonly MethodInfo? _fromDynamoDbStreamAsync;
    private readonly MethodInfo? _fromStreamImage;
    private readonly MethodInfo? _fromDynamoDbStream;

    /// <summary>
    /// Finds the mapper methods of <typeparamref name="TEntity"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The entity has none of the four methods.</exception>
    public StreamEntityReader()
    {
        var entityType = typeof(TEntity);
        _fromStreamImageAsync = entityType.GetMethod(
            "FromStreamImageAsync",
            PublicStatic,
            null,
            new[] { typeof(DynamoDBEvent.StreamRecord), typeof(bool), typeof(IFieldEncryptor), typeof(CancellationToken) },
            null);
        _fromDynamoDbStreamAsync = entityType.GetMethod(
            "FromDynamoDbStreamAsync",
            PublicStatic,
            null,
            new[] { typeof(Dictionary<string, LambdaAttributeValue>), typeof(IFieldEncryptor), typeof(CancellationToken) },
            null);
        _fromStreamImage = entityType.GetMethod(
            "FromStreamImage",
            PublicStatic,
            null,
            new[] { typeof(DynamoDBEvent.StreamRecord), typeof(bool) },
            null);
        _fromDynamoDbStream = entityType.GetMethod(
            "FromDynamoDbStream",
            PublicStatic,
            null,
            new[] { typeof(Dictionary<string, LambdaAttributeValue>) },
            null);

        if (_fromStreamImageAsync == null && _fromDynamoDbStreamAsync == null
            && _fromStreamImage == null && _fromDynamoDbStream == null)
        {
            throw new InvalidOperationException(
                $"Entity type {entityType.Name} must have a static FromDynamoDbStream or FromStreamImage method. " +
                "Apply [GenerateStreamConversion] attribute to generate these methods.");
        }
    }

    /// <summary>
    /// Reads one image of a stream record into an entity.
    /// </summary>
    /// <param name="streamRecord">The stream record that holds the image.</param>
    /// <param name="image">The image to read (the new image when <paramref name="useNewImage"/> is true, otherwise the old image).</param>
    /// <param name="useNewImage">True when <paramref name="image"/> is the new image.</param>
    /// <param name="fieldEncryptor">The encryptor for an entity with <c>[Encrypted]</c> properties; null when none is configured.</param>
    /// <exception cref="StreamDeserializationException">
    /// The entity has asynchronous mapper methods (it has <c>[Encrypted]</c> properties) and <paramref name="fieldEncryptor"/> is null.
    /// </exception>
    public async Task<TEntity?> ReadAsync(
        DynamoDBEvent.StreamRecord streamRecord,
        Dictionary<string, LambdaAttributeValue> image,
        bool useNewImage,
        IFieldEncryptor? fieldEncryptor)
    {
        if (_fromStreamImageAsync != null || _fromDynamoDbStreamAsync != null)
        {
            if (fieldEncryptor == null)
            {
                var entityType = typeof(TEntity);
                var message =
                    $"Cannot deserialize the stream record to {entityType.Name}. " +
                    "The entity has [Encrypted] properties and no IFieldEncryptor is configured. " +
                    "Call WithFieldEncryptor(IFieldEncryptor) on the stream processor or on the DiscriminatorStreamProcessorBuilder.";
                throw new StreamDeserializationException(message, entityType, new InvalidOperationException(message));
            }

            var task = _fromStreamImageAsync != null
                ? _fromStreamImageAsync.Invoke(null, new object[] { streamRecord, useNewImage, fieldEncryptor, CancellationToken.None })
                : _fromDynamoDbStreamAsync!.Invoke(null, new object[] { image, fieldEncryptor, CancellationToken.None });
            return await ((Task<TEntity?>)task!).ConfigureAwait(false);
        }

        if (_fromStreamImage != null)
        {
            return (TEntity?)_fromStreamImage.Invoke(null, new object[] { streamRecord, useNewImage });
        }

        return (TEntity?)_fromDynamoDbStream!.Invoke(null, new object[] { image });
    }
}
