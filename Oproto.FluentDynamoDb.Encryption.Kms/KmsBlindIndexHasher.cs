using Amazon.KeyManagementService;
using Amazon.KeyManagementService.Model;
using Oproto.FluentDynamoDb.Mapping;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.Encryption.Kms;

/// <summary>
/// Computes the blind index MAC with AWS KMS (profile K of the blind index specification): the library builds the message and KMS
/// <c>GenerateMac</c> returns <c>HMAC-SHA-256(key, message)</c>. The key bytes never leave KMS.
/// </summary>
/// <remarks>
/// <para>
/// <b>Key.</b> A key id (or key ARN) of an HMAC key (key spec <c>HMAC_256</c>, usage <c>GENERATE_VERIFY_MAC</c>) comes from the
/// <see cref="IKmsBlindIndexKeyResolver"/> for each (key version, tenant). It must be a fixed key: an alias is rejected with a
/// <see cref="BlindIndexException"/>, because an alias can be pointed at another key without any change to the configuration, and
/// every stored value of the key version would become unsearchable. The key MUST NOT be the key that encrypts the field. The
/// calling principal needs <c>kms:GenerateMac</c> on the key.
/// </para>
/// <para>
/// <b>Not a layer on top of the local hasher.</b> KMS cannot export a key, so an index written with this hasher cannot be searched
/// with <see cref="LocalBlindIndexHasher"/>, and the reverse. Switching means a new declared index with the other provider.
/// </para>
/// <para>
/// <b>What KMS receives.</b> The message holds the tenant id, the index attribute name and the normalized value, so KMS (and the
/// network path to it) sees the value that is indexed. The library makes one <c>GenerateMac</c> call for each MAC, does not cache a
/// result and does not retry; the retry policy of the AWS SDK client applies. The cost, the latency and the request quota of those
/// calls are not measured here.
/// </para>
/// <para>
/// <b>Failures.</b> Every exception of the resolver or of KMS, a <see cref="BlindIndexException"/> thrown by them included, is replaced by a new <see cref="BlindIndexException"/> that names the type of the cause
/// only: no value, tenant id, key reference, tag or message of the cause, no inner exception, no <see cref="Exception.Data"/>.
/// A cancelled token ends the operation with a bare <see cref="OperationCanceledException"/>. A timeout of the client while the
/// token is not cancelled is a failure of KMS, not a cancellation.
/// </para>
/// <para>
/// The hasher does not own the client: the caller creates, configures (region, credentials) and disposes it. It is safe for
/// concurrent use when the client and the resolver are.
/// </para>
/// </remarks>
public sealed class KmsBlindIndexHasher : IBlindIndexHasher
{
    private const int TagOctets = 32;
    private const int MaxMessageOctets = 4096; // the limit of kms:GenerateMac

    private readonly IAmazonKeyManagementService _kms;
    private readonly IKmsBlindIndexKeyResolver _keyResolver;
    private readonly bool _requireContextId;

    /// <summary>
    /// Creates a hasher that computes the MAC with KMS. Nothing is called by the constructor: the key of each
    /// (key version, tenant) is resolved and used on first use, and a mapping that is wrong fails then.
    /// </summary>
    /// <param name="kms">The KMS client. Not disposed by the hasher. It must call the region of the keys.</param>
    /// <param name="keyResolver">Maps (key version, tenant) to a KMS key id or key ARN of a fixed key.</param>
    /// <param name="keyVersions">The key versions of the hasher: not empty, distinct, each from 1 to <see cref="int.MaxValue"/>. Copied.</param>
    /// <param name="requireContextId">When <c>true</c>, an operation without a tenant id (null, empty or white space only) fails.</param>
    /// <exception cref="ArgumentNullException">An argument is <c>null</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="keyVersions"/> is empty or has a duplicate.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A key version is below 1.</exception>
    public KmsBlindIndexHasher(
        IAmazonKeyManagementService kms,
        IKmsBlindIndexKeyResolver keyResolver,
        IReadOnlyList<int> keyVersions,
        bool requireContextId = false)
    {
        ArgumentNullException.ThrowIfNull(kms);
        ArgumentNullException.ThrowIfNull(keyResolver);

        _kms = kms;
        _keyResolver = keyResolver;
        KeyVersions = BlindIndexKeyVersions.Snapshot(keyVersions, nameof(keyVersions));
        _requireContextId = requireContextId;
    }

    /// <inheritdoc />
    public IReadOnlyList<int> KeyVersions { get; }

    /// <summary>
    /// Returns the MAC that KMS <c>GenerateMac</c> computes for the message with the key of (key version, tenant).
    /// </summary>
    /// <param name="message">The message built by <see cref="BlindIndexAlgorithm.BuildMessage"/>: 1 to 4096 octets.</param>
    /// <param name="keyVersion">One of <see cref="KeyVersions"/>.</param>
    /// <param name="effectiveContextId">The tenant id. <c>null</c>, <c>""</c> and white space only are treated as none.</param>
    /// <param name="cancellationToken">Cancellation token for the operation, passed to the resolver and to KMS.</param>
    /// <returns>The 32 octets of the MAC.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="keyVersion"/> is not one of <see cref="KeyVersions"/>.</exception>
    /// <exception cref="BlindIndexException">
    /// A tenant id is required and missing, the message is empty or longer than 4096 octets, the resolver failed or returned no key,
    /// a blank key or an alias, KMS failed, or KMS returned no MAC or one that is not 32 octets.
    /// </exception>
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
            throw new BlindIndexException("Blind index KMS hasher: a tenant id is required.");
        }

        if (message.Length is 0 or > MaxMessageOctets)
        {
            throw new BlindIndexException("Blind index KMS hasher: the message is empty or longer than 4096 octets.");
        }

        var keyId = await ResolveKeyIdAsync(keyVersion, context, cancellationToken).ConfigureAwait(false);
        return await GenerateMacAsync(keyId, message, cancellationToken).ConfigureAwait(false);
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

    private async Task<string> ResolveKeyIdAsync(int keyVersion, string? context, CancellationToken cancellationToken)
    {
        string? keyId = null;
        var noTask = false;
        try
        {
            var task = _keyResolver.ResolveKeyIdAsync(keyVersion, context, cancellationToken);
            if (task is null)
            {
                noTask = true;
            }
            else
            {
                keyId = await task.ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Bare: no inner exception and not the message of the cause.
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception ex)
        {
            // Every exception from the resolver is replaced, a BlindIndexException too: a caller can hold an instance and attach Data,
            // Source or HelpLink. The type of the cause only: its message, its Data and its inner exceptions may hold a value, a tenant id or a key reference.
            throw new BlindIndexException($"Blind index KMS hasher: the key resolver failed ({ex.GetType().Name}).");
        }

        if (noTask)
        {
            throw new BlindIndexException("Blind index KMS hasher: the key resolver returned no task.");
        }
        if (string.IsNullOrWhiteSpace(keyId))
        {
            throw new BlindIndexException("Blind index KMS hasher: the key resolver returned no key id.");
        }

        if (KmsKeyReference.IsAlias(keyId))
        {
            // The reference is not echoed. An alias can be retargeted, which would make the stored values of the key version unsearchable.
            throw new BlindIndexException(
                "Blind index KMS hasher: the key resolver returned an alias. A key id or key ARN of a fixed key is required, because retargeting an alias would make the stored values of the key version unsearchable.");
        }

        return keyId;
    }

    private async Task<byte[]> GenerateMacAsync(string keyId, ReadOnlyMemory<byte> message, CancellationToken cancellationToken)
    {
        GenerateMacResponse? response = null;
        var noTask = false;
        // The request holds its own copy of the message: the caller's buffer is not kept after this call returns.
        using var messageStream = new MemoryStream(message.ToArray());
        try
        {
            var request = new GenerateMacRequest
            {
                KeyId = keyId,
                MacAlgorithm = MacAlgorithmSpec.HMAC_SHA_256,
                Message = messageStream
            };
            var task = _kms.GenerateMacAsync(request, cancellationToken);
            if (task is null)
            {
                noTask = true;
            }
            else
            {
                response = await task.ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception ex)
        {
            // Every exception from the client is replaced, a BlindIndexException too (see the resolver). The type of the cause only:
            // the message of an AWS SDK exception can hold the key reference and the request id.
            throw new BlindIndexException($"Blind index KMS hasher: the KMS call failed ({ex.GetType().Name}).");
        }
        if (noTask)
        {
            throw new BlindIndexException("Blind index KMS hasher: the KMS client returned no task.");
        }

        using var macStream = response?.Mac;
        if (macStream is null)
        {
            throw new BlindIndexException("Blind index KMS hasher: KMS returned no MAC.");
        }

        var mac = macStream.ToArray();
        if (mac.Length != TagOctets)
        {
            // A truncated or padded MAC is never used, and its length and bytes are not reported.
            throw new BlindIndexException("Blind index KMS hasher: KMS returned a MAC that is not 32 octets.");
        }

        return mac;
    }
}
