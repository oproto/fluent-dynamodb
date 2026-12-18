using System.Collections;
using System.Security.Cryptography;
using System.Text.Json;
using Amazon.KeyManagementService;
using Amazon.KeyManagementService.Model;
using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.Encryption.Kms.UnitTests.BlindIndex;

/// <summary>A <c>GenerateMac</c> request as the substitute client saw it, with the message copied at the time of the call.</summary>
internal sealed record KmsCall(string KeyId, MacAlgorithmSpec? MacAlgorithm, byte[] Message, CancellationToken Token);

/// <summary>
/// A substitute <see cref="IAmazonKeyManagementService"/> that behaves like KMS <c>GenerateMac</c> with HMAC-SHA-256 keys held in
/// memory (a key id maps to raw key material), records every call, and can be told to fail or to return another response.
/// </summary>
internal sealed class FakeKms
{
    private readonly Dictionary<string, byte[]> _keys;

    public FakeKms(IDictionary<string, byte[]>? keys = null)
    {
        _keys = keys is null ? new Dictionary<string, byte[]>() : new Dictionary<string, byte[]>(keys);
        Client = Substitute.For<IAmazonKeyManagementService>();
        Client.GenerateMacAsync(Arg.Any<GenerateMacRequest>(), Arg.Any<CancellationToken>())
            .Returns(call => Handle(call.Arg<GenerateMacRequest>(), call.Arg<CancellationToken>()));
    }

    public IAmazonKeyManagementService Client { get; }

    public List<KmsCall> Calls { get; } = new();

    /// <summary>When set, replaces the answer of the substitute. May throw (synchronously) or return a faulted task.</summary>
    public Func<GenerateMacRequest, CancellationToken, Task<GenerateMacResponse>>? Override { get; set; }

    public FakeKms WithKey(string keyId, byte[] material)
    {
        _keys[keyId] = material;
        return this;
    }

    private Task<GenerateMacResponse> Handle(GenerateMacRequest request, CancellationToken token)
    {
        var message = request.Message?.ToArray() ?? Array.Empty<byte>();
        Calls.Add(new KmsCall(request.KeyId, request.MacAlgorithm, message, token));

        if (Override is not null)
        {
            return Override(request, token);
        }

        if (!_keys.TryGetValue(request.KeyId, out var material))
        {
            throw new NotFoundException("Key not found");
        }

        var mac = HMACSHA256.HashData(material, message);
        return Task.FromResult(new GenerateMacResponse
        {
            KeyId = request.KeyId,
            MacAlgorithm = MacAlgorithmSpec.HMAC_SHA_256,
            Mac = new MemoryStream(mac)
        });
    }

    public static GenerateMacResponse ResponseWithMac(byte[]? mac) =>
        new() { MacAlgorithm = MacAlgorithmSpec.HMAC_SHA_256, Mac = mac is null ? null : new MemoryStream(mac) };
}

/// <summary>The conformance vectors of the blind index specification (<c>test-vectors.json</c>, linked from the main test project).</summary>
internal static class KmsVectors
{
    private static readonly Lazy<JsonDocument> Document = new(Load);

    private static JsonDocument Load()
    {
        using var stream = typeof(KmsVectors).Assembly.GetManifestResourceStream("test-vectors.json")
            ?? throw new InvalidOperationException("The embedded resource test-vectors.json is missing.");
        return JsonDocument.Parse(stream);
    }

    public static IReadOnlyList<JsonElement> Set(string name) => Document.Value.RootElement.GetProperty(name).EnumerateArray().ToList();

    public static JsonElement ById(string setName, string id) => Set(setName).Single(v => v.GetProperty("id").GetString() == id);

    public static IEnumerable<object[]> Ids(string setName, Func<JsonElement, bool>? where = null) =>
        Set(setName).Where(v => where?.Invoke(v) ?? true).Select(v => new object[] { v.GetProperty("id").GetString()! });

    /// <summary>Stored-value vectors that have an index (not V18 and V20: no index).</summary>
    public static IEnumerable<object[]> IndexedIds() => Ids("vectors", v => v.GetProperty("stored").ValueKind == JsonValueKind.String);

    public static IEnumerable<object[]> DirectKeyIds() => Ids("directKeyVectors");

    public static byte[] DirectKey() => Convert.FromHexString(Document.Value.RootElement.GetProperty("directKeyHex").GetString()!);

    public static string? Text(JsonElement vector, string property)
    {
        var element = vector.GetProperty(property);
        return element.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Object when element.TryGetProperty("repeat", out var repeat) =>
                string.Concat(Enumerable.Repeat(repeat.GetString()!, element.GetProperty("count").GetInt32())),
            _ => throw new InvalidOperationException($"Unsupported vector text: {element.ValueKind}")
        };
    }

    public static string Hex(JsonElement vector, string property) => vector.GetProperty(property).GetString()!;

    public static BlindIndexNormalization Normalization(JsonElement vector) =>
        Enum.Parse<BlindIndexNormalization>(vector.GetProperty("normalizer").GetString()!);

    /// <summary>
    /// The effective key of every (key version, canonical tenant) that the stored-value vectors use, as KMS key material:
    /// a profile K deployment whose KMS keys hold these bytes computes the same MAC as profile L. The tenant of a vector that has
    /// none (null, empty, white space only) is <c>null</c>.
    /// </summary>
    public static Dictionary<(int Version, string? Tenant), byte[]> EffectiveKeys()
    {
        var keys = new Dictionary<(int, string?), byte[]>();
        foreach (var vector in Set("vectors").Where(v => v.TryGetProperty("effectiveKeyHex", out var k) && k.ValueKind == JsonValueKind.String))
        {
            var tenant = Text(vector, "contextId");
            tenant = string.IsNullOrWhiteSpace(tenant) ? null : tenant;
            keys[(vector.GetProperty("keyVersion").GetInt32(), tenant)] = Convert.FromHexString(Hex(vector, "effectiveKeyHex"));
        }

        return keys;
    }
}

/// <summary>Every string an exception chain can hold, for the "nothing leaks" assertions.</summary>
internal static class LeakChain
{
    public static IEnumerable<(string Where, string Text)> ChainStrings(Exception root)
    {
        var seen = new HashSet<Exception>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<(string Path, Exception Ex)>();
        pending.Push((root.GetType().Name, root));
        while (pending.Count > 0)
        {
            var (path, ex) = pending.Pop();
            if (!seen.Add(ex))
            {
                continue;
            }

            yield return ($"{path}.Message", ex.Message);
            yield return ($"{path}.ToString()", ex.ToString());
            if (ex.Source is not null)
            {
                yield return ($"{path}.Source", ex.Source);
            }

            if (ex.HelpLink is not null)
            {
                yield return ($"{path}.HelpLink", ex.HelpLink);
            }

            foreach (DictionaryEntry entry in ex.Data)
            {
                yield return ($"{path}.Data[{entry.Key}]", $"{entry.Key}={entry.Value}");
            }

            if (ex is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions)
                {
                    pending.Push(($"{path}.InnerExceptions[{inner.GetType().Name}]", inner));
                }
            }

            if (ex.InnerException is not null)
            {
                pending.Push(($"{path}.InnerException[{ex.InnerException.GetType().Name}]", ex.InnerException));
            }
        }
    }
}

/// <summary>An exception that holds a marker in every place an exception can hold text.</summary>
internal sealed class LeakyException : Exception
{
    public LeakyException(string text, Exception? inner = null) : base(text, inner)
    {
        Data[text] = text;
        Data["value"] = text;
        HelpLink = text;
    }

    public override string ToString() => "LeakyException: " + Message;
}
