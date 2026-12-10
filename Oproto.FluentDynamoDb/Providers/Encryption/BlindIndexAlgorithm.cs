using Oproto.FluentDynamoDb.Attributes;

namespace Oproto.FluentDynamoDb.Providers.Encryption;

/// <summary>The blind index algorithm (STUB: implemented in the next commit).</summary>
public static class BlindIndexAlgorithm
{
    public static string? Normalize(string? value, BlindIndexNormalization normalization) => throw new NotImplementedException();

    public static byte[] BuildMessage(string? contextId, string label, string normalizedValue) => throw new NotImplementedException();

    public static string FormatStoredValue(ReadOnlySpan<byte> tag, int bits) => throw new NotImplementedException();

    public static Task<string?> ComputeStoredValueAsync(
        IBlindIndexHasher hasher,
        string? contextId,
        string label,
        BlindIndexNormalization normalization,
        int bits,
        int keyVersion,
        string? value,
        CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
