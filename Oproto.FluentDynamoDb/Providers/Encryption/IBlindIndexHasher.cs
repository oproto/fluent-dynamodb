namespace Oproto.FluentDynamoDb.Providers.Encryption;

/// <summary>
/// Computes the keyed hash (HMAC-SHA-256) behind a blind index. A sibling of <see cref="IFieldEncryptor"/>, registered with
/// <see cref="FluentDynamoDbOptions.WithBlindIndex(IBlindIndexHasher?)"/>.
/// </summary>
/// <remarks>
/// <para>
/// The library builds the message (<see cref="BlindIndexAlgorithm.BuildMessage"/>) and the implementation only computes
/// <c>HMAC-SHA-256(effectiveKey, message)</c>. The key MUST NOT be the key that encrypts the field.
/// </para>
/// <para>
/// A hasher that holds raw master keys implements the local profile of the specification (a per-tenant key derived with
/// HKDF-SHA-256, see <see cref="LocalBlindIndexHasher"/>). A hasher that is backed by a key service that cannot export its key
/// implements the key-id profile. A custom hasher that does something else is a different profile and cannot be read by another
/// client of the same table.
/// </para>
/// </remarks>
public interface IBlindIndexHasher
{
    /// <summary>
    /// The key versions this hasher is configured for (it has a key, or a key-id mapping, for each). Immutable, not empty,
    /// without duplicates, each from 1 to <see cref="int.MaxValue"/>. A declared index names one of them.
    /// </summary>
    /// <remarks>
    /// <see cref="FluentDynamoDbOptions"/> reads this property once when the hasher is registered and keeps a copy, so a change
    /// later has no effect. A version that no declared index uses is allowed: it lets
    /// <see cref="BlindIndexAlgorithm.ComputeStoredValueAsync"/> recompute an old stored value.
    /// </remarks>
    IReadOnlyList<int> KeyVersions { get; }

    /// <summary>
    /// Returns <c>HMAC-SHA-256(effectiveKey(keyVersion, effectiveContextId), message)</c>: exactly 32 octets.
    /// </summary>
    /// <param name="message">The message built by <see cref="BlindIndexAlgorithm.BuildMessage"/>. Must not be changed or interpreted, and must not be kept after the call returns.</param>
    /// <param name="keyVersion">The key version of the index. Must be one of <see cref="KeyVersions"/>.</param>
    /// <param name="effectiveContextId">
    /// The canonical context id: <c>null</c> for none (never <c>""</c> and never an id of white space only). The same value is in the message.
    /// </param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>The 32 octets of the MAC.</returns>
    Task<byte[]> ComputeMacAsync(
        ReadOnlyMemory<byte> message,
        int keyVersion,
        string? effectiveContextId,
        CancellationToken cancellationToken = default);
}
