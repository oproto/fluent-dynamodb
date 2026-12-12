using Oproto.FluentDynamoDb.Attributes;
namespace Oproto.FluentDynamoDb.Metadata;
/// <summary>
/// The declaration of a blind index (<see cref="BlindIndexAttribute"/>): everything that decides which stored value an index
/// holds for a text. It is immutable.
/// </summary>
/// <remarks>
/// In this version the generator does not emit it yet, so <see cref="PropertyMetadata.BlindIndex"/> and
/// <see cref="PropertyMetadata.BoundBlindIndexes"/> are <c>null</c> in the metadata of every entity. The type exists so that
/// the later write and search code reads the declaration from one place.
/// </remarks>
public sealed class BlindIndexMetadata
{
    /// <summary>
    /// Gets the label of the index, which is the DynamoDB attribute name of the index property. It is part of the hashed message,
    /// so the same text gives a different stored value in each index.
    /// </summary>
    public string Label { get; init; } = string.Empty;
    /// <summary>
    /// Gets the C# name of the property that the index is derived from, or <c>null</c> when the index has no source. The
    /// metadata must not assume that a source exists: a later release can add an index whose value the caller assigns.
    /// </summary>
    public string? SourcePropertyName { get; init; }
    /// <summary>Gets the version of the key that the index uses, 1 to 2147483647. It is not stored in the item.</summary>
    public int KeyVersion { get; init; } = 1;
    /// <summary>Gets the name of the registered hasher that the index uses, or <c>null</c> for the default hasher.</summary>
    public string? ProviderName { get; init; }
    /// <summary>Gets the normalization applied before the value is hashed.</summary>
    public BlindIndexNormalization Normalization { get; init; } = BlindIndexNormalization.None;
    /// <summary>Gets the truncation length in bits, 8 to 256. 256 is no truncation.</summary>
    public int Bits { get; init; } = 256;
}
