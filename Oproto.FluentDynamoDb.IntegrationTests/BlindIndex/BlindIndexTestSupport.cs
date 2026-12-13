using Amazon.Runtime;
using Amazon.DynamoDBv2.Model;
using Oproto.FluentDynamoDb.Providers.Encryption;

namespace Oproto.FluentDynamoDb.IntegrationTests.BlindIndex;

/// <summary>Wraps a hasher and records the key version of every MAC it computes (a regression guard against hashing one value twice).</summary>
internal sealed class CountingBlindIndexHasher : IBlindIndexHasher
{
    private readonly IBlindIndexHasher _inner;
    private readonly List<int> _calls = new();

    public CountingBlindIndexHasher(IBlindIndexHasher inner) => _inner = inner;

    public IReadOnlyList<int> KeyVersions => _inner.KeyVersions;

    /// <summary>The key versions of the MACs computed since the last <see cref="Reset"/>, in call order.</summary>
    public IReadOnlyList<int> Calls { get { lock (_calls) { return _calls.ToArray(); } } }

    public void Reset() { lock (_calls) { _calls.Clear(); } }

    public Task<byte[]> ComputeMacAsync(ReadOnlyMemory<byte> message, int keyVersion, string? effectiveContextId, CancellationToken cancellationToken = default)
    {
        lock (_calls) { _calls.Add(keyVersion); }
        return _inner.ComputeMacAsync(message, keyVersion, effectiveContextId, cancellationToken);
    }
}

/// <summary>
/// A DynamoDB client (same endpoint and credentials as the fixture's client) that counts the requests it sends by operation name
/// and sends them on to DynamoDB Local.
/// </summary>
public sealed class RequestCountingDynamoDb : AmazonDynamoDBClient
{
    private readonly Dictionary<string, int> _counts = new();

    private RequestCountingDynamoDb(AmazonDynamoDBConfig config) : base(new BasicAWSCredentials("dummy", "dummy"), config)
    {
    }

    /// <summary>Creates a counting client for the same endpoint as <paramref name="target"/> (the fixture's client).</summary>
    public static RequestCountingDynamoDb Wrap(IAmazonDynamoDB target) =>
        new(new AmazonDynamoDBConfig { ServiceURL = ((AmazonDynamoDBClient)target).Config.ServiceURL, AuthenticationRegion = "us-east-1" });

    public int CountOf(string operation) { lock (_counts) { return _counts.GetValueOrDefault(operation); } }

    public int Total { get { lock (_counts) { return _counts.Values.Sum(); } } }

    public void Reset() { lock (_counts) { _counts.Clear(); } }

    private void Count(string operation) { lock (_counts) { _counts[operation] = _counts.GetValueOrDefault(operation) + 1; } }

    public override Task<QueryResponse> QueryAsync(QueryRequest request, CancellationToken cancellationToken = default) { Count("QueryAsync"); return base.QueryAsync(request, cancellationToken); }
    public override Task<ScanResponse> ScanAsync(ScanRequest request, CancellationToken cancellationToken = default) { Count("ScanAsync"); return base.ScanAsync(request, cancellationToken); }
    public override Task<PutItemResponse> PutItemAsync(PutItemRequest request, CancellationToken cancellationToken = default) { Count("PutItemAsync"); return base.PutItemAsync(request, cancellationToken); }
    public override Task<UpdateItemResponse> UpdateItemAsync(UpdateItemRequest request, CancellationToken cancellationToken = default) { Count("UpdateItemAsync"); return base.UpdateItemAsync(request, cancellationToken); }
    public override Task<GetItemResponse> GetItemAsync(GetItemRequest request, CancellationToken cancellationToken = default) { Count("GetItemAsync"); return base.GetItemAsync(request, cancellationToken); }
    public override Task<DeleteItemResponse> DeleteItemAsync(DeleteItemRequest request, CancellationToken cancellationToken = default) { Count("DeleteItemAsync"); return base.DeleteItemAsync(request, cancellationToken); }
}
