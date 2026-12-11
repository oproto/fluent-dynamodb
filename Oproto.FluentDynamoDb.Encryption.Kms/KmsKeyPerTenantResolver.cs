using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.Encryption.Kms;

/// <summary>
/// One KMS key per tenant and key version: a function maps (key version, tenant) to the tenant's own key. A tenant that has no
/// key gets the shared key of the key version when one is configured, otherwise the call fails.
/// </summary>
/// <remarks>
/// A key per tenant gives each tenant a key of its own, so the leak or the revocation of one key concerns one tenant. KMS charges for
/// each key and limits their number; the price and the quota of a deployment are not measured here, see the AWS KMS pages.
/// </remarks>
public sealed class KmsKeyPerTenantResolver : IKmsBlindIndexKeyResolver
{
    private readonly Func<int, string?, string?> _keyIdFor;
    private readonly Dictionary<int, string> _fallbackByVersion;

    /// <summary>
    /// Creates the resolver.
    /// </summary>
    /// <param name="keyIdFor">
    /// Returns the KMS key id or key ARN of the tenant for a key version, or <c>null</c> (or blank) when the tenant has no key of its
    /// own. Called with <c>null</c> as the tenant when there is none. Must return a fixed key, never an alias: the hasher rejects an alias.
    /// A function that throws makes the hasher fail with a sanitized <see cref="BlindIndexException"/>.
    /// </param>
    /// <param name="fallbackByVersion">
    /// The shared key of each key version, for a tenant (or no tenant) that has no key of its own. Copied. Null or empty: there is no fallback.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="keyIdFor"/> or a fallback key id is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">A fallback key id is blank or an alias.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A fallback key version is below 1.</exception>
    public KmsKeyPerTenantResolver(Func<int, string?, string?> keyIdFor, IReadOnlyDictionary<int, string>? fallbackByVersion = null)
    {
        ArgumentNullException.ThrowIfNull(keyIdFor);

        var copy = new Dictionary<int, string>();
        if (fallbackByVersion is not null)
        {
            foreach (var pair in fallbackByVersion)
            {
                BlindIndexKeyVersions.RequireInRange(pair.Key, nameof(fallbackByVersion));
                KmsKeyReference.RequireFixedKey(pair.Value, pair.Key, nameof(fallbackByVersion));
                copy[pair.Key] = pair.Value;
            }
        }

        _keyIdFor = keyIdFor;
        _fallbackByVersion = copy;
    }

    /// <summary>Returns the key of the tenant, or the shared key of the key version.</summary>
    /// <param name="keyVersion">The key version.</param>
    /// <param name="effectiveContextId">The canonical tenant id, <c>null</c> for none.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <exception cref="BlindIndexException">The tenant has no key and the key version has no shared key.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public Task<string> ResolveKeyIdAsync(int keyVersion, string? effectiveContextId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var keyId = _keyIdFor(keyVersion, effectiveContextId);
        if (!string.IsNullOrWhiteSpace(keyId))
        {
            return Task.FromResult(keyId);
        }

        // Never name the tenant: it can be a customer identifier.
        return _fallbackByVersion.TryGetValue(keyVersion, out var fallback)
            ? Task.FromResult(fallback)
            : throw new BlindIndexException($"Blind index KMS key resolver: no key id is configured for key version {keyVersion} and the context id, and there is no shared key for the key version.");
    }
}
