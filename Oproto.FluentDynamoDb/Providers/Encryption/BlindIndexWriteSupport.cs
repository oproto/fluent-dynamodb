using System.ComponentModel;
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Context;

namespace Oproto.FluentDynamoDb.Providers.Encryption;

/// <summary>
/// The write-side helper that the generated <c>ToDynamoDbAsync</c> of an entity with a bound blind index calls. It resolves the
/// hasher and the key version of the index from the options, reads the ambient tenant id, and computes the stored text with
/// <see cref="BlindIndexAlgorithm"/>. Public because generated code runs in the consumer's assembly. It is not an API to call
/// directly: use <see cref="BlindIndexAlgorithm.ComputeStoredValueAsync"/> to compute a stored text yourself.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class BlindIndexWriteSupport
{
    /// <summary>
    /// Computes the text that a blind index stores for the source text of an item that is being written.
    /// </summary>
    /// <param name="options">The options of the table that writes the item.</param>
    /// <param name="indexAttributeName">The DynamoDB attribute name of the index (its label).</param>
    /// <param name="providerName">The name of the registered hasher, or <c>null</c> for the default hasher.</param>
    /// <param name="keyVersion">The key version of the index.</param>
    /// <param name="normalization">The normalization of the index.</param>
    /// <param name="bits">The truncation length of the index, 8 to 256.</param>
    /// <param name="sourceText">The un-normalized source text, or <c>null</c>.</param>
    /// <param name="cancellationToken">Cancellation token for the operation.</param>
    /// <returns>The lowercase hexadecimal stored text, or <c>null</c> when the item gets no index attribute (a <c>null</c> source, or a source that is empty after normalization; neither needs a registered hasher or a key version).</returns>
    /// <exception cref="InvalidOperationException">No hasher is registered under the provider name, or the key version is not one of its versions. The message names the index and the provider and never a value, a key or a tenant id.</exception>
    /// <exception cref="BlindIndexException">The value is invalid or the hasher failed. The message is sanitized.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static async Task<string?> ComputeStoredValueAsync(
        FluentDynamoDbOptions? options,
        string indexAttributeName,
        string? providerName,
        int keyVersion,
        BlindIndexNormalization normalization,
        int bits,
        string? sourceText,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(indexAttributeName);

        // The hasher and the key version are resolved at step (5) of the algorithm, after the no-index decision: a null source,
        // and a source that is empty after normalization, have no index and need neither a registered hasher nor a key version.
        return await BlindIndexAlgorithm.ComputeStoredValueAsync(
            () => ResolveHasher(options, indexAttributeName, providerName, keyVersion),
            DynamoDbOperationContext.EncryptionContextId,
            indexAttributeName,
            normalization,
            bits,
            keyVersion,
            sourceText,
            cancellationToken).ConfigureAwait(false);
    }
    private static IBlindIndexHasher ResolveHasher(FluentDynamoDbOptions? options, string indexAttributeName, string? providerName, int keyVersion)
    {
        var hasher = options?.GetBlindIndexHasher(providerName);
        if (hasher is null)
        {
            throw new InvalidOperationException(
                $"The blind index '{indexAttributeName}' uses the {Describe(providerName)} hasher, but none is registered. " +
                "Register one with FluentDynamoDbOptions.WithBlindIndex.");
        }
        var versions = options!.GetBlindIndexKeyVersions(providerName);
        if (versions is null || !Contains(versions, keyVersion))
        {
            throw new InvalidOperationException(
                $"The blind index '{indexAttributeName}' uses key version {keyVersion}, which the {Describe(providerName)} hasher does not offer.");
        }
        return hasher;
    }
    private static string Describe(string? providerName) => providerName is null ? "default" : $"'{providerName}'";

    private static bool Contains(IReadOnlyList<int> versions, int keyVersion)
    {
        for (var i = 0; i < versions.Count; i++)
        {
            if (versions[i] == keyVersion)
            {
                return true;
            }
        }
        return false;
    }
}
