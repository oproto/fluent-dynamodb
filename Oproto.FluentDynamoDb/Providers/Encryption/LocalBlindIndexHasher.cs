namespace Oproto.FluentDynamoDb.Providers.Encryption;

/// <summary>Local profile hasher (STUB: implemented in the next commit).</summary>
public sealed class LocalBlindIndexHasher : IBlindIndexHasher
{
    public LocalBlindIndexHasher(IReadOnlyDictionary<int, byte[]> masterKeysByVersion, bool requireContextId = false)
        => throw new NotImplementedException();

    public LocalBlindIndexHasher(Func<int, CancellationToken, Task<byte[]>> masterKeyProvider, IReadOnlyList<int> keyVersions, bool requireContextId = false)
        => throw new NotImplementedException();

    public IReadOnlyList<int> KeyVersions => throw new NotImplementedException();

    public Task<byte[]> ComputeMacAsync(ReadOnlyMemory<byte> message, int keyVersion, string? effectiveContextId, CancellationToken cancellationToken = default)
        => throw new NotImplementedException();

    internal static byte[] BuildKeyDerivationInfo(string? effectiveContextId) => throw new NotImplementedException();

    internal static byte[] DeriveEffectiveKey(ReadOnlySpan<byte> masterKey, string? effectiveContextId) => throw new NotImplementedException();
}
