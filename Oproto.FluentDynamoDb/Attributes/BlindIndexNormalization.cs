namespace Oproto.FluentDynamoDb.Attributes;

/// <summary>
/// The named normalization rules of a blind index. The same rule is applied to the stored value and to the searched value, so
/// the two are compared in one form. The rules are defined by Unicode code points and never depend on a culture or a platform
/// setting, so a client in another language can reproduce them.
/// </summary>
/// <remarks>
/// The numeric values are part of the contract and never change. Unicode normalization forms (NFC, NFD, NFKC) are not applied by
/// any rule: <c>"Jos\u00E9"</c> and <c>"Jose\u0301"</c> give different digests.
/// </remarks>
public enum BlindIndexNormalization
{
    /// <summary>No change: the value is used as it is.</summary>
    None = 0,

    /// <summary>
    /// Removes code points of the Unicode White_Space property from the start and the end, repeatedly: U+0009 to U+000D, U+0020,
    /// U+0085, U+00A0, U+1680, U+2000 to U+200A, U+2028, U+2029, U+202F, U+205F and U+3000. Nothing else is removed.
    /// </summary>
    Trim = 1,

    /// <summary>
    /// Replaces the 26 code points U+0041 to U+005A with the code point 32 higher. Every other code point is unchanged: there is
    /// no Unicode case mapping, so <c>Ä</c> stays <c>Ä</c>.
    /// </summary>
    AsciiLowercase = 2,

    /// <summary><see cref="AsciiLowercase"/> applied to the result of <see cref="Trim"/>. Nothing else.</summary>
    Email = 3,

    /// <summary>Keeps only the code points U+0030 to U+0039, in order. Other decimal digits, for example U+0661, are dropped.</summary>
    DigitsOnly = 4
}
