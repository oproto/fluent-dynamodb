namespace Oproto.FluentDynamoDb.Encryption.Kms;

/// <summary>
/// Maps a key version and a tenant to the KMS key that computes the blind index MAC (profile K of the blind index specification).
/// Used by <see cref="KmsBlindIndexHasher"/>.
/// </summary>
/// <remarks>
/// <para>
/// The mapping is deployment configuration. It is not part of the stored text, so every writer of an index (this library, a
/// batch job, a client in another language) must use the same one.
/// </para>
/// <para>
/// For one key version the mapping from (key version, tenant) to a key MUST NOT change to a key with different key material:
/// every stored value of that key version would become unsearchable. A rotation creates a new key version and a new declared index.
/// </para>
/// <para>
/// Two resolvers are shipped: <see cref="KmsKeyPerVersionResolver"/> (one key per key version, the default) and
/// <see cref="KmsKeyPerTenantResolver"/> (a key per tenant). KMS cannot derive keys, so tenant isolation of the key exists only when
/// the mapping returns a different KMS key for each tenant; a resolver that returns the same key for every tenant still separates
/// tenants in the message.
/// </para>
/// </remarks>
public interface IKmsBlindIndexKeyResolver
{
    /// <summary>
    /// Returns the KMS key for a key version and a tenant. The key must be an HMAC key (key spec <c>HMAC_256</c>, usage
    /// <c>GENERATE_VERIFY_MAC</c>) that the caller may use with <c>kms:GenerateMac</c>.
    /// </summary>
    /// <param name="keyVersion">The key version of the declared index.</param>
    /// <param name="effectiveContextId">The canonical tenant id: <c>null</c> for none (never <c>""</c> and never an id of white space only).</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>
    /// A KMS key id or key ARN of a fixed key. An alias (<c>alias/...</c>, or an ARN whose resource starts with <c>alias/</c>) is
    /// rejected by the hasher, because an alias can be pointed at another key without any change to this mapping, which would
    /// make every stored value of the key version unsearchable. Must not be <c>null</c> or blank.
    /// </returns>
    Task<string> ResolveKeyIdAsync(int keyVersion, string? effectiveContextId, CancellationToken cancellationToken = default);
}
