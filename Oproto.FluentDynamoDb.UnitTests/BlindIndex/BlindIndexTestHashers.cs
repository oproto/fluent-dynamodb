using System.Security.Cryptography;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex;

/// <summary>A call that reached <see cref="IBlindIndexHasher.ComputeMacAsync"/>.</summary>
internal sealed record HasherCall(byte[] Message, int KeyVersion, string? EffectiveContextId);

/// <summary>
/// Wraps a hasher and records every call, so a test can assert that a hasher was (or was not) called and what it received.
/// </summary>
internal sealed class RecordingBlindIndexHasher : IBlindIndexHasher
{
    private readonly IBlindIndexHasher _inner;
    public List<HasherCall> Calls { get; } = new();

    public RecordingBlindIndexHasher(IBlindIndexHasher inner) => _inner = inner;

    public IReadOnlyList<int> KeyVersions => _inner.KeyVersions;

    public Task<byte[]> ComputeMacAsync(ReadOnlyMemory<byte> message, int keyVersion, string? effectiveContextId,
        CancellationToken cancellationToken = default)
    {
        Calls.Add(new HasherCall(message.ToArray(), keyVersion, effectiveContextId));
        return _inner.ComputeMacAsync(message, keyVersion, effectiveContextId, cancellationToken);
    }
}

/// <summary>
/// The "direct key" stand-in of the specification (profile K without KMS): HMAC-SHA-256 with a raw key, used as it is, no
/// derivation. It lets the direct-key vectors DK1 to DK3 run through <c>ComputeStoredValueAsync</c>.
/// </summary>
internal sealed class DirectKeyBlindIndexHasher : IBlindIndexHasher
{
    private readonly byte[] _key;

    public DirectKeyBlindIndexHasher(byte[] key, params int[] keyVersions)
    {
        _key = key;
        KeyVersions = keyVersions.Length == 0 ? new[] { 1 } : keyVersions;
    }

    public IReadOnlyList<int> KeyVersions { get; }

    public Task<byte[]> ComputeMacAsync(ReadOnlyMemory<byte> message, int keyVersion, string? effectiveContextId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(HMACSHA256.HashData(_key, message.Span));
}

/// <summary>A hasher whose behavior is a delegate, for the failure and the invalid-result tests.</summary>
internal sealed class DelegateBlindIndexHasher : IBlindIndexHasher
{
    private readonly Func<ReadOnlyMemory<byte>, int, string?, CancellationToken, Task<byte[]>> _compute;
    public List<HasherCall> Calls { get; } = new();

    public DelegateBlindIndexHasher(
        Func<ReadOnlyMemory<byte>, int, string?, CancellationToken, Task<byte[]>> compute,
        IReadOnlyList<int>? keyVersions = null)
    {
        _compute = compute;
        KeyVersions = keyVersions ?? new[] { 1 };
    }

    public IReadOnlyList<int> KeyVersions { get; }

    public Task<byte[]> ComputeMacAsync(ReadOnlyMemory<byte> message, int keyVersion, string? effectiveContextId,
        CancellationToken cancellationToken = default)
    {
        Calls.Add(new HasherCall(message.ToArray(), keyVersion, effectiveContextId));
        return _compute(message, keyVersion, effectiveContextId, cancellationToken);
    }
}

/// <summary>A hasher whose <see cref="KeyVersions"/> list can be changed after registration (snapshot test).</summary>
internal sealed class MutableKeyVersionsHasher : IBlindIndexHasher
{
    public List<int> Versions { get; }

    public MutableKeyVersionsHasher(params int[] versions) => Versions = versions.ToList();

    public IReadOnlyList<int> KeyVersions => Versions;

    public Task<byte[]> ComputeMacAsync(ReadOnlyMemory<byte> message, int keyVersion, string? effectiveContextId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new byte[32]);
}
