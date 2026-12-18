using Oproto.FluentDynamoDb.Providers.BlobStorage;
namespace Oproto.FluentDynamoDb.IntegrationTests.Infrastructure;

/// <summary>
/// In-memory blob storage provider for integration tests. No AWS call is made.
/// Counts the retrievals so a test can tell an eager load from a lazy one.
/// </summary>
internal sealed class InMemoryBlobProvider : IBlobStorageProvider
{
    private readonly Dictionary<string, byte[]> _blobs = new();
    private int _nextKey;

    /// <summary>Gets the reference keys passed to <see cref="RetrieveAsync"/>, in call order.</summary>
    public List<string> RetrievedKeys { get; } = new();

    /// <summary>Gets the number of blobs stored.</summary>
    public int Count => _blobs.Count;

    public Task<string> StoreAsync(Stream data, string? suggestedKey = null, CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        data.CopyTo(buffer);
        var key = suggestedKey ?? $"blob-{Interlocked.Increment(ref _nextKey)}";
        _blobs[key] = buffer.ToArray();
        return Task.FromResult(key);
    }

    public Task<string> StoreAsync(Stream data, BlobStoreOptions options, string? suggestedKey = null, CancellationToken cancellationToken = default)
        => StoreAsync(data, suggestedKey, cancellationToken);

    public Task<Stream> RetrieveAsync(string referenceKey, CancellationToken cancellationToken = default)
    {
        RetrievedKeys.Add(referenceKey);
        if (!_blobs.TryGetValue(referenceKey, out var bytes))
        {
            throw new KeyNotFoundException($"No blob stored under '{referenceKey}'.");
        }
        return Task.FromResult<Stream>(new MemoryStream(bytes));
    }

    public Task DeleteAsync(string referenceKey, CancellationToken cancellationToken = default)
    {
        _blobs.Remove(referenceKey);
        return Task.CompletedTask;
    }

    public Task<bool> ExistsAsync(string referenceKey, CancellationToken cancellationToken = default)
        => Task.FromResult(_blobs.ContainsKey(referenceKey));
}
