namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// A small matcher for discriminator patterns, written from <c>docs/reference/DiscriminatorPatternMatching.md</c> and not from the
/// library code. The differential tests compare the generated <c>MatchesEntity</c>, the generated stream mapper and projection mapper,
/// and <c>DiscriminatorStreamProcessorBuilder</c> with it. Every comparison is ordinal.
/// </summary>
internal static class DiscriminatorReferenceMatcher
{
    /// <summary>Rule 1 of the specification: the shape of the pattern decides which rule applies.</summary>
    public static bool Matches(string pattern, string key)
    {
        var wildcards = pattern.Count(c => c == '*');

        if (wildcards == 0)
        {
            return key == pattern;
        }

        var text = pattern.Trim('*');
        if (wildcards == 1 && pattern[0] == '*')
        {
            return key.EndsWith(text, StringComparison.Ordinal);
        }

        if (wildcards == 1 && pattern[^1] == '*')
        {
            return key.StartsWith(text, StringComparison.Ordinal);
        }

        if (wildcards == 2 && pattern.Length > 2 && pattern[0] == '*' && pattern[^1] == '*')
        {
            return key.Contains(text, StringComparison.Ordinal);
        }

        return PartsAreInOrder(pattern, key) && RepeatedPartsHaveTextAround(pattern, key) && EndsWithTheLastPart(pattern, key);
    }

    /// <summary>Rule 1: a pattern that is matched by its literal parts (every shape except none, one wildcard at an end, or both ends).</summary>
    public static bool IsPartsPattern(string pattern)
    {
        var wildcards = pattern.Count(c => c == '*');
        if (wildcards == 0)
        {
            return false;
        }

        if (wildcards == 1 && (pattern[0] == '*' || pattern[^1] == '*'))
        {
            return false;
        }

        return !(wildcards == 2 && pattern.Length > 2 && pattern[0] == '*' && pattern[^1] == '*');
    }

    /// <summary>The literal parts of a pattern: the texts between the wildcards, without the empty ones.</summary>
    public static string[] Parts(string pattern) => pattern.Split('*', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>
    /// Rule 2, the ordering rule. The first part is a prefix when the pattern does not start with a wildcard. Each further part is
    /// found from the end of the part before it. A part never overlaps the one before it.
    /// </summary>
    public static bool PartsAreInOrder(string pattern, string key)
    {
        var parts = Parts(pattern);
        var anchored = pattern[0] != '*';
        var position = 0;

        for (var i = 0; i < parts.Length; i++)
        {
            if (i == 0 && anchored)
            {
                if (!key.StartsWith(parts[0], StringComparison.Ordinal))
                {
                    return false;
                }

                position = parts[0].Length;
                continue;
            }

            var found = IndexFrom(key, parts[i], position);
            if (found < 0)
            {
                return false;
            }

            position = found + parts[i].Length;
        }

        return true;
    }

    /// <summary>
    /// Rule 3, the one-plus rule. In a pattern that starts with a literal, a later part that is also written inside the first part
    /// (the <c>#</c> of <c>EMPLOYEE#</c>) is a repeated part. It is searched from one character after the end of the first part. Unless it is
    /// the last literal of a pattern that does not end with a wildcard, the place where it is found is not the last character of the key.
    /// </summary>
    public static bool RepeatedPartsHaveTextAround(string pattern, string key)
    {
        if (pattern[0] == '*')
        {
            return true;
        }

        var parts = Parts(pattern);
        for (var i = 1; i < parts.Length; i++)
        {
            if (!parts[0].Contains(parts[i], StringComparison.Ordinal))
            {
                continue;
            }

            var found = IndexFrom(key, parts[i], parts[0].Length + 1);
            if (found < 0)
            {
                return false;
            }

            var closesThePattern = i == parts.Length - 1 && pattern[^1] != '*';
            if (!closesThePattern && found >= key.Length - 1)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Rule 4, the end of the key. A pattern that ends with a literal needs a key that ends with its last part, as written in the pattern.
    /// A pattern that ends with a wildcard has no rule for the end of the key.
    /// </summary>
    public static bool EndsWithTheLastPart(string pattern, string key)
    {
        if (pattern[^1] == '*')
        {
            return true;
        }
        var parts = Parts(pattern);
        return parts.Length == 0 || key.EndsWith(parts[^1], StringComparison.Ordinal);
    }
    /// <summary>The key follows the pattern in the sense of the ordering and end rules: the parts are in order and do not overlap, and the key ends with the last literal.</summary>
    public static bool Follows(string pattern, string key) => !IsPartsPattern(pattern) ? Matches(pattern, key) : PartsAreInOrder(pattern, key) && EndsWithTheLastPart(pattern, key);

    private static int IndexFrom(string key, string part, int start) =>
        start > key.Length ? -1 : key.IndexOf(part, start, StringComparison.Ordinal);
}
