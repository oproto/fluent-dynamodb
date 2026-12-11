using System.Security.Cryptography;
using System.Text;
using Oproto.FluentDynamoDb.Mapping;

namespace Oproto.FluentDynamoDb.Providers.Encryption;

/// <summary>
/// Computes the blind index MAC with master keys that the application holds (profile L of the specification): the per-tenant key is
/// derived from the master key of the key version with HKDF-SHA-256, and the MAC is HMAC-SHA-256 of the message with that key.
/// BCL only, safe for trimming and Native AOT.
/// </summary>
/// <remarks>
/// <para>
/// The master key is never used as the HMAC key. A tenant has its own derived key, so the leak of one derived key exposes one
/// tenant. The key MUST NOT be the key that encrypts the field. A local key sits in process memory: for a field with a small
/// domain (a social security number, a date of birth) an attacker who holds the key can test guesses offline. A hasher that is
/// backed by a key service that cannot export its key is the alternative for such a field. The two are alternatives, not layers:
/// an index written with one cannot be searched with the other.
/// </para>
/// <para>
/// Every failure of a key provider is a <see cref="BlindIndexException"/> that names the type of the cause only. A cancellation is
/// a bare <see cref="OperationCanceledException"/>.
/// </para>
/// </remarks>
public sealed class LocalBlindIndexHasher : IBlindIndexHasher
{
    private const int MinMasterKeyOctets = 32;
    private const string KeyDomain = "oproto.fluentdynamodb.blind-index.key.v1";

    private static readonly byte[] KeyDomainBytes = Encoding.ASCII.GetBytes(KeyDomain);
    private static readonly byte[] Salt = new byte[32]; // 32 zero octets, the RFC 5869 default, passed explicitly

    private readonly Dictionary<int, byte[]>? _masterKeys;
    private readonly Func<int, CancellationToken, Task<byte[]>>? _masterKeyProvider;
    private readonly bool _requireContextId;

    /// <summary>
    /// Creates a hasher from master keys held in memory, one per key version. The key versions of the hasher are the keys of the
    /// dictionary, in ascending order. The dictionary and the arrays are copied.
    /// </summary>
    /// <param name="masterKeysByVersion">The master key of each key version: at least 32 octets of random data, never the encryption key.</param>
    /// <param name="requireContextId">When <c>true</c>, an operation without a tenant id (null, empty or white space only) fails.</param>
    /// <exception cref="ArgumentNullException">The dictionary or a key is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">The dictionary is empty, or a key is shorter than 32 octets.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A key version is below 1.</exception>
    public LocalBlindIndexHasher(IReadOnlyDictionary<int, byte[]> masterKeysByVersion, bool requireContextId = false)
    {
        ArgumentNullException.ThrowIfNull(masterKeysByVersion);
        if (masterKeysByVersion.Count == 0)
        {
            throw new ArgumentException("At least one master key is required.", nameof(masterKeysByVersion));
        }

        var keys = new Dictionary<int, byte[]>(masterKeysByVersion.Count);
        foreach (var pair in masterKeysByVersion)
        {
            BlindIndexKeyVersions.RequireInRange(pair.Key, nameof(masterKeysByVersion));
            if (pair.Value is null)
            {
                throw new ArgumentNullException(nameof(masterKeysByVersion), "A master key must not be null.");
            }

            if (pair.Value.Length < MinMasterKeyOctets)
            {
                throw new ArgumentException($"The master key of key version {pair.Key} is shorter than 32 octets.", nameof(masterKeysByVersion));
            }

            keys[pair.Key] = (byte[])pair.Value.Clone();
        }

        _masterKeys = keys;
        KeyVersions = BlindIndexKeyVersions.Snapshot(keys.Keys.OrderBy(v => v).ToArray(), nameof(masterKeysByVersion));
        _requireContextId = requireContextId;
    }

    /// <summary>
    /// Creates a hasher whose master keys come from a function, for example a key store. The function is called on each use and
    /// is not called by the constructor, so a version that it cannot supply fails on first use.
    /// </summary>
    /// <param name="masterKeyProvider">Returns the master key of a key version: at least 32 octets. The library does not keep or change the array.</param>
    /// <param name="keyVersions">The key versions of the hasher: not empty, distinct, each from 1 to <see cref="int.MaxValue"/>. Copied.</param>
    /// <param name="requireContextId">When <c>true</c>, an operation without a tenant id (null, empty or white space only) fails.</param>
    /// <exception cref="ArgumentNullException"><paramref name="masterKeyProvider"/> or <paramref name="keyVersions"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="keyVersions"/> is empty or has a duplicate.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A key version is below 1.</exception>
    public LocalBlindIndexHasher(
        Func<int, CancellationToken, Task<byte[]>> masterKeyProvider,
        IReadOnlyList<int> keyVersions,
        bool requireContextId = false)
    {
        ArgumentNullException.ThrowIfNull(masterKeyProvider);

        _masterKeyProvider = masterKeyProvider;
        KeyVersions = BlindIndexKeyVersions.Snapshot(keyVersions, nameof(keyVersions));
        _requireContextId = requireContextId;
    }

    /// <inheritdoc />
    public IReadOnlyList<int> KeyVersions { get; }

    /// <summary>
    /// Returns <c>HMAC-SHA-256(HKDF-SHA-256(masterKey(keyVersion), tenant), message)</c>.
    /// </summary>
    /// <param name="message">The message built by <see cref="BlindIndexAlgorithm.BuildMessage"/>.</param>
    /// <param name="keyVersion">One of <see cref="KeyVersions"/>.</param>
    /// <param name="effectiveContextId">The tenant id. <c>null</c>, <c>""</c> and white space only are treated as none.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>The 32 octets of the MAC.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="keyVersion"/> is not one of <see cref="KeyVersions"/>.</exception>
    /// <exception cref="BlindIndexException">A tenant id is required and missing, the tenant id is invalid, or the key provider failed or returned no usable key.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public async Task<byte[]> ComputeMacAsync(
        ReadOnlyMemory<byte> message,
        int keyVersion,
        string? effectiveContextId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!ContainsVersion(keyVersion))
        {
            throw new ArgumentOutOfRangeException(nameof(keyVersion), "The key version is not one of the KeyVersions of this hasher.");
        }

        var context = BlindIndexAlgorithm.CanonicalizeContextId(effectiveContextId);
        if (context is null && _requireContextId)
        {
            throw new BlindIndexException("Blind index hasher: a tenant id is required.");
        }

        var info = BuildKeyDerivationInfo(context);
        var masterKey = _masterKeys is not null
            ? _masterKeys[keyVersion]
            : await ResolveMasterKeyAsync(keyVersion, cancellationToken).ConfigureAwait(false);

        var effectiveKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, masterKey, 32, Salt, info);
        try
        {
            return HMACSHA256.HashData(effectiveKey, message.Span);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(effectiveKey);
        }
    }

    private bool ContainsVersion(int keyVersion)
    {
        foreach (var version in KeyVersions)
        {
            if (version == keyVersion)
            {
                return true;
            }
        }

        return false;
    }

    private async Task<byte[]> ResolveMasterKeyAsync(int keyVersion, CancellationToken cancellationToken)
    {
        byte[]? key;
        try
        {
            var task = _masterKeyProvider!(keyVersion, cancellationToken)
                ?? throw new BlindIndexException("Blind index hasher: the master key provider returned no task.");
            key = await task.ConfigureAwait(false);
        }
        catch (BlindIndexException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception ex)
        {
            // The type of the cause only: its message may hold a secret.
            throw new BlindIndexException($"Blind index hasher: the master key provider failed ({ex.GetType().Name}).");
        }

        if (key is null || key.Length < MinMasterKeyOctets)
        {
            throw new BlindIndexException("Blind index hasher: the master key provider returned no key or a key shorter than 32 octets.");
        }

        return key;
    }

    /// <summary><c>field(DOMAIN_KEY) || field(UTF8(effectiveContextId or ""))</c>, the <c>info</c> of the HKDF.</summary>
    internal static byte[] BuildKeyDerivationInfo(string? effectiveContextId) =>
        BlindIndexAlgorithm.FrameKeyDerivationInfo(
            KeyDomainBytes,
            BlindIndexAlgorithm.EncodeContextId(BlindIndexAlgorithm.CanonicalizeContextId(effectiveContextId), label: null));

    /// <summary>The effective HMAC key of a tenant: HKDF-SHA-256 with 32 zero octets of salt and a length of 32.</summary>
    internal static byte[] DeriveEffectiveKey(byte[] masterKey, string? effectiveContextId) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, masterKey, 32, Salt, BuildKeyDerivationInfo(effectiveContextId));
}
