using System.Text.Json;

namespace Oproto.FluentDynamoDb.UnitTests.BlindIndex;

/// <summary>
/// Loads <c>test-vectors.json</c> (the embedded resource), the conformance vectors of the blind index specification
/// (docs/reference/BlindIndexSpecification.md, section "Test vectors"). Only the four sets of the 1.2 conformance set are exposed:
/// <c>vectors</c>, <c>kdfVectors</c>, <c>directKeyVectors</c> and <c>errorVectors</c>, plus <c>primitiveVectors</c> (framing only).
/// <c>futureNormalizerVectors</c> are not part of the 1.2 conformance and are not read.
/// </summary>
internal static class BlindIndexVectors
{
    private static readonly Lazy<JsonDocument> Document = new(Load);

    private static JsonDocument Load()
    {
        using var stream = typeof(BlindIndexVectors).Assembly.GetManifestResourceStream("test-vectors.json")
            ?? throw new InvalidOperationException("The embedded resource test-vectors.json is missing.");
        return JsonDocument.Parse(stream);
    }

    public static IReadOnlyList<JsonElement> Set(string name) =>
        Document.Value.RootElement.GetProperty(name).EnumerateArray().ToList();

    public static JsonElement ById(string setName, string id) =>
        Set(setName).Single(v => v.GetProperty("id").GetString() == id);

    public static IEnumerable<object[]> Ids(string setName) =>
        Set(setName).Select(v => new object[] { v.GetProperty("id").GetString()! });

    public static IEnumerable<object[]> IdsWhere(string setName, Func<JsonElement, bool> predicate) =>
        Set(setName).Where(predicate).Select(v => new object[] { v.GetProperty("id").GetString()! });

    public static IEnumerable<object[]> StoredValueIds() => Ids("vectors");

    public static IEnumerable<object[]> IndexedStoredValueIds() =>
        IdsWhere("vectors", v => v.GetProperty("stored").ValueKind == JsonValueKind.String);

    public static IEnumerable<object[]> NoIndexIds() =>
        IdsWhere("vectors", v => v.GetProperty("stored").ValueKind == JsonValueKind.Null);

    public static IEnumerable<object[]> KdfIds() => Ids("kdfVectors");
    public static IEnumerable<object[]> DirectKeyIds() => Ids("directKeyVectors");
    public static IEnumerable<object[]> ErrorIds() => Ids("errorVectors");

    /// <summary>The master key of a key version, from the <c>masterKeys</c> map.</summary>
    public static byte[] MasterKey(int keyVersion) =>
        Convert.FromHexString(Document.Value.RootElement.GetProperty("masterKeys").GetProperty(keyVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)).GetString()!);

    public static IReadOnlyDictionary<int, byte[]> MasterKeys() =>
        Document.Value.RootElement.GetProperty("masterKeys").EnumerateObject()
            .ToDictionary(p => int.Parse(p.Name, System.Globalization.CultureInfo.InvariantCulture), p => Convert.FromHexString(p.Value.GetString()!));

    /// <summary>The raw key of the direct-key vectors (<c>directKeyHex</c>).</summary>
    public static byte[] DirectKey() =>
        Convert.FromHexString(Document.Value.RootElement.GetProperty("directKeyHex").GetString()!);

    /// <summary>
    /// A text field of a vector: a JSON string, JSON null (null), <c>{"repeat": "a", "count": n}</c> or
    /// <c>{"utf16BeHex": "d800"}</c> (UTF-16 code units, so a lone surrogate can be written).
    /// </summary>
    public static string? Text(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Null:
                return null;
            case JsonValueKind.String:
                return element.GetString();
            case JsonValueKind.Object when element.TryGetProperty("repeat", out var repeat):
                return string.Concat(Enumerable.Repeat(repeat.GetString()!, element.GetProperty("count").GetInt32()));
            case JsonValueKind.Object when element.TryGetProperty("utf16BeHex", out var hex):
                var bytes = Convert.FromHexString(hex.GetString()!);
                var chars = new char[bytes.Length / 2];
                for (var i = 0; i < chars.Length; i++)
                {
                    chars[i] = (char)((bytes[2 * i] << 8) | bytes[2 * i + 1]);
                }
                return new string(chars);
            default:
                throw new InvalidOperationException($"Unsupported vector text: {element}");
        }
    }

    public static string? Text(JsonElement vector, string property) => Text(vector.GetProperty(property));

    /// <summary>Lowercase hex (<c>Convert.ToHexStringLower</c> is not in .NET 8).</summary>
    public static string Lower(ReadOnlySpan<byte> bytes) => Convert.ToHexString(bytes).ToLowerInvariant();

    public static string Hex(JsonElement vector, string property) => vector.GetProperty(property).GetString()!;
}
