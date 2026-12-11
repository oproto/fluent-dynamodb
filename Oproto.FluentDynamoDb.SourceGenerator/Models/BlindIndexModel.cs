using Microsoft.CodeAnalysis;
namespace Oproto.FluentDynamoDb.SourceGenerator.Models;
/// <summary>
/// The declaration of a blind index, read from <c>[BlindIndex]</c> on a property (the index property). The analysis does
/// not emit code for it in this version.
/// </summary>
internal sealed class BlindIndexModel
{
    /// <summary>Gets or sets the C# name of the index property that has the attribute.</summary>
    public string PropertyName { get; set; } = string.Empty;
    /// <summary>
    /// Gets or sets the label of the index: the DynamoDB attribute name of the index property. It is empty when the property has
    /// no <c>[DynamoDbAttribute]</c> (BIDX001).
    /// </summary>
    public string Label { get; set; } = string.Empty;
    /// <summary>
    /// Gets or sets the C# name of the source property, or <c>null</c> when the attribute has no <c>Source</c>. Nothing may
    /// assume that a source exists: a later release can add an index without one.
    /// </summary>
    public string? SourcePropertyName { get; set; }
    /// <summary>Gets or sets the key version, default 1. It is the value as written, so a range error (BIDX005) can be reported.</summary>
    public int KeyVersion { get; set; } = 1;
    /// <summary>Gets or sets the provider name, or <c>null</c> for the default provider.</summary>
    public string? ProviderName { get; set; }
    /// <summary>
    /// Gets or sets the member name of <c>BlindIndexNormalization</c> (<c>None</c>, <c>Trim</c>, <c>AsciiLowercase</c>,
    /// <c>Email</c> or <c>DigitsOnly</c>). The generator has no copy of the enum.
    /// </summary>
    public string Normalization { get; set; } = "None";
    /// <summary>Gets or sets the truncation length in bits, default 256. It is the value as written (BIDX005).</summary>
    public int Bits { get; set; } = 256;
    /// <summary>
    /// Gets or sets a value indicating whether <c>Source</c> was written but cannot be read as a compile-time string. It is
    /// reported as BIDX006, like a missing source, and never with DYNDB159.
    /// </summary>
    public bool SourceUnreadable { get; set; }
    /// <summary>
    /// Gets the names of the settings (<c>KeyVersion</c>, <c>Provider</c>, <c>Normalization</c>, <c>Bits</c>) whose argument is
    /// present and cannot be read as a valid constant (not a constant, or an enum value that <c>BlindIndexNormalization</c>
    /// does not define). They are reported as BIDX005 and keep their default in the model.
    /// </summary>
    public HashSet<string> UnreadableSettings { get; } = new(StringComparer.Ordinal);
    /// <summary>Gets or sets the location of the attribute, for the diagnostics.</summary>
    public Location? Location { get; set; }
    /// <summary>
    /// Gets or sets a value indicating whether the declaration has no error. Only a valid declaration is linked from its source
    /// property (<see cref="PropertyModel.BoundBlindIndexes"/>), so later code never sees a declaration that was rejected.
    /// </summary>
    public bool IsValid { get; set; } = true;
}
