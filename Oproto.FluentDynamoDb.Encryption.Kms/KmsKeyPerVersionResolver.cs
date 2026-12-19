using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.Encryption.Kms;

/// <summary>
/// One KMS key per key version: the documented default of the KMS blind index profile. Every tenant of a key version shares the
/// key, and the tenant is separated in the message only.
/// </summary>
/// <remarks>
/// Use <see cref="KmsKeyPerTenantResolver"/> when each tenant needs its own key.
/// </remarks>
public sealed class KmsKeyPerVersionResolver : IKmsBlindIndexKeyResolver
{
    private readonly Dictionary<int, string> _keyIdByVersion;

    /// <summary>
    /// Creates the resolver from a map of key version to KMS key. The map is copied.
    /// </summary>
    /// <param name="keyIdByVersion">The KMS key id or key ARN of each key version. An alias is rejected.</param>
    /// <exception cref="ArgumentNullException">The map or a key id is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">The map is empty, or a key id is blank or an alias.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A key version is below 1.</exception>
    public KmsKeyPerVersionResolver(IReadOnlyDictionary<int, string> keyIdByVersion)
    {
        ArgumentNullException.ThrowIfNull(keyIdByVersion);
        if (keyIdByVersion.Count == 0)
        {
            throw new ArgumentException("At least one key id is required.", nameof(keyIdByVersion));
        }

        var copy = new Dictionary<int, string>(keyIdByVersion.Count);
        foreach (var pair in keyIdByVersion)
        {
            BlindIndexKeyVersions.RequireInRange(pair.Key, nameof(keyIdByVersion));
            KmsKeyReference.RequireFixedKey(pair.Value, pair.Key, nameof(keyIdByVersion));
            copy[pair.Key] = pair.Value;
        }

        _keyIdByVersion = copy;
    }

    /// <summary>Returns the key of the key version. The tenant is not used.</summary>
    /// <param name="keyVersion">The key version.</param>
    /// <param name="effectiveContextId">The canonical tenant id. Not used: the key is shared.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <exception cref="BlindIndexException">No key id is configured for the key version.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public Task<string> ResolveKeyIdAsync(int keyVersion, string? effectiveContextId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return _keyIdByVersion.TryGetValue(keyVersion, out var keyId)
            ? Task.FromResult(keyId)
            : throw new BlindIndexException($"Blind index KMS key resolver: no key id is configured for key version {keyVersion}.");
    }
}
