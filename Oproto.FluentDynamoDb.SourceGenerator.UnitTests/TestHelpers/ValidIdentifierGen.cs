using System.Text;
using FsCheck;
using Microsoft.CodeAnalysis.CSharp;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

/// <summary>
/// Produces C# identifiers for the FsCheck property tests that put a generated name into test source
/// or into a generator model as a class, property, table or index-accessor name.
/// </summary>
/// <remarks>
/// A raw FsCheck string such as <c>as</c> or <c>do</c> is a reserved word, so
/// <c>public partial class as</c> is not valid C#, and the generator rightly writes it as <c>@as</c>.
/// Every name that leaves this class is a valid identifier and is neither a reserved nor a contextual
/// keyword. A keyword is made valid by a prefix, never by <c>@</c>, so the text assertions of the tests
/// can look for the plain name. Keyword handling of the generator itself is covered by
/// <c>KeywordAccessorNameTests</c> and <c>KeywordEntityTypeTests</c>.
/// </remarks>
public static class ValidIdentifierGen
{
    /// <summary>The longest name the tests produce.</summary>
    public const int DefaultMaxLength = 50;

    /// <summary>
    /// True when <paramref name="name"/> is a reserved keyword (<c>as</c>, <c>do</c>, <c>if</c>) or a
    /// contextual keyword (<c>var</c>, <c>record</c>, <c>file</c>).
    /// </summary>
    public static bool IsReservedWord(string name) =>
        SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None ||
        SyntaxFacts.GetContextualKeywordKind(name) != SyntaxKind.None;

    /// <summary>True when <paramref name="name"/> is a valid identifier that is not a keyword.</summary>
    public static bool IsValid(string? name) =>
        !string.IsNullOrEmpty(name) && SyntaxFacts.IsValidIdentifier(name) && !IsReservedWord(name);

    /// <summary>
    /// Turns any string into a valid, non-keyword identifier. Characters outside <c>[a-zA-Z0-9_]</c>
    /// (outside <c>[a-zA-Z0-9]</c> when <paramref name="allowUnderscore"/> is false) are removed, a name
    /// that is empty or does not start with a letter gets <paramref name="prefix"/>, a keyword gets
    /// <paramref name="prefix"/>, and the result is cut to <paramref name="maxLength"/> characters.
    /// </summary>
    /// <param name="raw">The generated text.</param>
    /// <param name="prefix">The prefix for an empty name, a name that does not start with a letter and a keyword. It must start with a letter and must not be a keyword.</param>
    /// <param name="maxLength">The maximum length of the result.</param>
    /// <param name="allowUnderscore">Whether <c>_</c> is kept.</param>
    public static string Sanitize(
        string? raw,
        string prefix = "Test",
        int maxLength = DefaultMaxLength,
        bool allowUnderscore = true)
    {
        if (!IsValid(prefix))
        {
            throw new ArgumentException("The prefix must be a valid identifier that is not a keyword.", nameof(prefix));
        }

        var sb = new StringBuilder(raw?.Length ?? 0);
        foreach (var c in raw ?? string.Empty)
        {
            if (IsAsciiLetterOrDigit(c) || (allowUnderscore && c == '_'))
            {
                sb.Append(c);
            }
        }

        var sanitized = sb.ToString();
        if (sanitized.Length == 0 || !IsAsciiLetter(sanitized[0]))
        {
            sanitized = prefix + sanitized;
        }

        sanitized = Truncate(sanitized, maxLength);

        if (IsReservedWord(sanitized))
        {
            // The prefix makes the name longer than any keyword, so the result is not a keyword.
            sanitized = Truncate(prefix + sanitized, maxLength);
        }

        return IsValid(sanitized)
            ? sanitized
            : throw new InvalidOperationException($"Could not make '{raw}' a valid identifier with prefix '{prefix}' and maximum length {maxLength}.");
    }

    /// <summary>
    /// A generator of identifiers. About half of the values are short (1 to 4 characters) so that the
    /// two-letter reserved words (<c>as</c>, <c>do</c>, <c>if</c>, <c>in</c>, <c>is</c>) are produced
    /// often, the others are up to <paramref name="maxLength"/> characters. A keyword is prefixed.
    /// </summary>
    public static Gen<string> Identifier(string prefix = "Test", int maxLength = DefaultMaxLength, bool allowUnderscore = true)
    {
        var first = Gen.Elements(LettersUpperAndLower);
        var rest = Gen.Elements(allowUnderscore ? BodyCharacters : BodyCharactersNoUnderscore);

        Gen<string> OfLength(Gen<int> length) =>
            from n in length
            from head in first
            from tail in Gen.ArrayOf(n - 1, rest)
            select Sanitize(head + new string(tail), prefix, maxLength, allowUnderscore);

        return Gen.Frequency(
            Tuple.Create(1, OfLength(Gen.Choose(1, Math.Min(4, maxLength)))),
            Tuple.Create(1, OfLength(Gen.Choose(1, maxLength))));
    }

    /// <summary>An <see cref="Arbitrary{T}"/> over <see cref="Identifier"/> for <c>Prop.ForAll</c>. It shrinks toward shorter valid identifiers.</summary>
    public static Arbitrary<string> Arbitrary(string prefix = "Test", int maxLength = DefaultMaxLength, bool allowUnderscore = true) =>
        Arb.From(
            Identifier(prefix, maxLength, allowUnderscore),
            (string name) => ShrinkIdentifier(name, prefix, maxLength, allowUnderscore));

    private static IEnumerable<string> ShrinkIdentifier(string name, string prefix, int maxLength, bool allowUnderscore)
    {
        for (var length = 1; length < name.Length; length++)
        {
            var shorter = Sanitize(name.Substring(0, length), prefix, maxLength, allowUnderscore);
            if (shorter != name)
            {
                yield return shorter;
            }
        }
    }

    private static string Truncate(string value, int maxLength) =>
        value.Length > maxLength ? value.Substring(0, maxLength) : value;

    private static bool IsAsciiLetter(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');

    private static bool IsAsciiLetterOrDigit(char c) => IsAsciiLetter(c) || (c >= '0' && c <= '9');

    private static readonly char[] LettersUpperAndLower =
        "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ".ToCharArray();

    private static readonly char[] BodyCharacters =
        "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789_".ToCharArray();

    private static readonly char[] BodyCharactersNoUnderscore =
        "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789".ToCharArray();
}
