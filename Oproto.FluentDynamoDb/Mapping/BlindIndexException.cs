namespace Oproto.FluentDynamoDb.Mapping;

/// <summary>
/// Thrown when the stored text of a blind index cannot be computed: an input that is not valid Unicode or is too long, a hasher
/// or key that is not valid, or a hasher that failed.
/// </summary>
/// <remarks>
/// The message names the index (its attribute name) or the configuration member and, for a failure of a hasher or a key
/// provider, the type of the cause. It never holds a value, a tenant id, a key, a tag or the message of the cause. The exception
/// has no inner exception and no <see cref="Exception.Data"/> entries.
/// </remarks>
public sealed class BlindIndexException : Exception
{
    internal BlindIndexException(string message)
        : base(message)
    {
    }
}
