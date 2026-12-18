namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// The patterns and the keys of the differential test of discriminator matching. The patterns are the ones that the documentation,
/// the examples and the tests of this repository use, shapes that a pattern can have, and every pattern of up to four characters over
/// <c>A</c>, <c>#</c> and <c>*</c>. The keys of a pattern are made from the pattern itself: keys that follow it, keys with an empty
/// wildcard, overlapping parts, parts in another order, missing parts, extra separators and the empty key.
/// </summary>
internal static class DiscriminatorMatchingCorpus
{
    /// <summary>Discriminator patterns that are written in docs/, examples/ and the test projects (also the ones that a unit test passes to the generator directly).</summary>
    private static readonly string[] Documented =
    {
        // No wildcard
        "USER", "ORDER", "USER#", "[ORDER]",
        // One wildcard at an end
        "USER#*", "ORDER#*", "INVOICE#*", "CAP#*", "EMPLOYEE#*", "audit#*", "ITEM#*", "PREFIX#*", "PLATFORM#*", "ORDER*", "TXN#*",
        "TENANT#*", "FIN#*", "CUSTOMER#*", "item#*", "TYPE.NAME#*", "STATUS#*", "SERVICE#*", "PRODUCT#*", "PAYMENT#*", "ORDER#PRIORITY*",
        "ORDER#DETAIL#*", "CHILD#*", "ADMIN#*", "user#*", "payment#*", "VERSION#*", "TYPE(1)#*", "SYSTEM#*", "SPECIAL#ITEM*", "PARENT#*",
        "LITERAL*", "INVOICE|*", "INVOICE_*", "INVOICE:*", "INVENTORY#*", "EMPLOYEE#DETAIL#*", "EMP#*", "COUNT+1#*", "COMMENT#*",
        "BASE#EXT#*", "LOCATION#*", "SVCACCT#*", "ADMIN#USER#*", "TENANT#PLATFORM#ROLE#*", "*",
        "*#USER", "*#SUFFIX", "*LITERAL", "*#PENDING", "*#HOURS", "*#LOG", "*#LINE", "*#PAYMENT", "*#AUDIT", "*#ADDRESS", "*#ACTIVE", "*#VARIANT",
        "*#TAIL", "*#ORDER", "*#123", "*#DETAIL#AUDIT",
        // One wildcard at both ends
        "*ITEM*", "*ORDER*", "*ORD*", "*segment*", "*LITERAL*", "*#USER#*", "*#ROLE#*", "*#LINE#*", "*#DATA#*", "*#PAYRATE#*", "*#GARNISHMENT#*",
        "*#DEDUCTION#*", "*#PRODUCT#*", "*#ORDER#*", "*#MIDDLE#*", "*#MID#*", "*#INFO#*", "*#CORE#*", "*#SUFFIX#*",
        // An inner wildcard
        "INVOICE#*#LINE#*", "INVOICE#*#LINE#*#ADJ#*", "ORDER#*#LINE#*", "ORDER#*#*", "ORDER#*#SHIPMENT#*", "CAP#*#*", "CAP#*#*#*", "USER#*#ROLE#*",
        "EMPLOYEE#*#PAYRATE#*", "EMPLOYEE#*#DEDUCTION#*", "EMPLOYEE#*#GARNISHMENT#*", "EMPLOYEE#*#LINE#*", "EMPLOYEE#*#LINE#ITEM#*", "TENANT#*#ROLE#*",
        "TENANT#*#USER#*", "TENANT#*#DEPT#*", "COMPANY#*#DEPT#*", "SVCACCT#*#ROLE#*", "PRODUCT#*#VARIANT#*", "CUSTOMER#*#ADDRESS#*", "TYPE#*#SUBTYPE#*",
        "PARENT#*#CHILD#*", "ENTITY#*#RELATED#*", "LOCATION#*#HOURS#*", "LOG#*#ENTRY#*", "INVOICE#*#PAYMENT#*", "PREFIX#*#SUFFIX#*", "USER#*#PREF#*",
        "A#*#B#*#C#*", "A#*#BC#*#DEF#*", "PREFIX##*##*", "audit#*#*", "X_*_*", "NS:*:*", "INVOICE_*_LINE_*", "INVOICE:*:LINE:*", "ORD*A", "ORD*B",
        "*#*#*#USER#*#*#*", "***",
        // The pattern ends with a literal after the last wildcard (the trailing bare separator of the unit tests)
        "EMPLOYEE#*#", "ORDER#*#", "NS:*:", "X_*_", "PREFIX#*#*#", "TYPE#*#VERSION#*#", "CAP#*#*#", "INVOICE#*#LINE", "USER#*#PROFILE", "ORDER*END",
    };

    /// <summary>Shapes that a pattern can have, with literals that repeat and wildcards that touch.</summary>
    private static readonly string[] Synthetic =
    {
        "A*B", "A*A", "A*A*", "A*B*", "A**", "**A", "**A**", "A**B", "**", "*A*B", "*A*A*", "*A*B*C", "*A*B*C*", "A*B*C*", "A*B*C",
        "A#*#A#*", "A#*A#*", "A#*#A", "#*#", "##*##", "*#*", "A#*#*#", "A#**#", "ORDER#*ORDER#*", "ORDER#*ORDER#", "*#A#*#B#*", "*A#*#A#*",
        "A#*#B#*#C#*#D#*", "AB#*B#*", "AB#*#B#*", "AAA*AA*A", "A##*#", "A#*##*",
    };

    private static readonly Lazy<IReadOnlyList<string>> PatternList = new(() =>
    {
        var patterns = new List<string>(Documented);
        patterns.AddRange(Synthetic);
        patterns.AddRange(Exhaustive(new[] { 'A', '#', '*' }, 4));
        return patterns.Distinct(StringComparer.Ordinal).ToList();
    });

    /// <summary>The patterns of every entity of the generated test assembly.</summary>
    public static IReadOnlyList<string> Patterns => PatternList.Value;

    /// <summary>The patterns made of every sequence of up to four of the characters <c>A</c>, <c>#</c> and <c>*</c>.</summary>
    public static IReadOnlyList<string> ExhaustivePatterns { get; } = Exhaustive(new[] { 'A', '#', '*' }, 4).ToList();

    private static readonly string[] ExhaustiveKeys = Exhaustive(new[] { 'A', '#' }, 6).Prepend(string.Empty).ToArray();

    private static IEnumerable<string> Exhaustive(char[] alphabet, int maxLength)
    {
        var current = new List<string> { string.Empty };
        for (var length = 1; length <= maxLength; length++)
        {
            current = current.SelectMany(prefix => alphabet.Select(c => prefix + c)).ToList();
            foreach (var text in current)
            {
                yield return text;
            }
        }
    }

    /// <summary>All keys that the test evaluates for a pattern, without duplicates.</summary>
    public static IReadOnlyList<string> KeysFor(string pattern)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal) { string.Empty, "x", "#", "##", "A", "A#", "#A", "A#A", "A##A", "###", pattern };
        if (ExhaustivePatterns.Contains(pattern, StringComparer.Ordinal))
        {
            keys.UnionWith(ExhaustiveKeys);
        }

        var segments = pattern.Split('*');
        var wildcardCount = segments.Length - 1;
        var literalIndexes = Enumerable.Range(0, segments.Length).Where(i => segments[i].Length > 0).ToArray();

        // Keys that follow the pattern, and keys whose wildcards are empty or hold a separator
        var fills = new List<string[]>();
        foreach (var fill in new[] { "x", string.Empty, "xy", "x#y", "x:y", "#", "##" })
        {
            fills.Add(Enumerable.Repeat(fill, wildcardCount).ToArray());
        }

        for (var j = 0; j < wildcardCount; j++)
        {
            foreach (var only in new[] { string.Empty, "#", "x#y", "##" })
            {
                var fill = Enumerable.Repeat("x", wildcardCount).ToArray();
                fill[j] = only;
                fills.Add(fill);
            }

            var single = Enumerable.Repeat(string.Empty, wildcardCount).ToArray();
            single[j] = "x";
            fills.Add(single);
        }

        var bases = new List<string>();
        foreach (var fill in fills)
        {
            bases.Add(Build(segments, fill));
        }

        keys.UnionWith(bases);

        var followed = Build(segments, Enumerable.Repeat("x", wildcardCount).ToArray());
        var emptied = Build(segments, Enumerable.Repeat(string.Empty, wildcardCount).ToArray());

        // Text before, after and around
        foreach (var key in new[] { followed, emptied })
        {
            keys.Add("z" + key);
            keys.Add(key + "z");
            keys.Add(key + "#");
            keys.Add(key + "##");
            keys.Add("#" + key);
            keys.Add(key + key);
            if (key.Length > 0)
            {
                keys.Add(key[1..]);
                keys.Add(key[..^1]);
            }
        }

        // Every proper prefix and suffix of a key that follows the pattern: parts missing at an end
        for (var length = 1; length < followed.Length; length++)
        {
            keys.Add(followed[..length]);
            keys.Add(followed[length..]);
        }

        // Extra and missing separators: every character that is not a letter or a digit is doubled, or removed
        for (var i = 0; i < followed.Length; i++)
        {
            if (char.IsLetterOrDigit(followed[i]))
            {
                continue;
            }

            keys.Add(followed.Insert(i, followed[i].ToString()));
            keys.Add(followed.Remove(i, 1));
        }

        // A part is missing
        foreach (var skipped in literalIndexes)
        {
            var copy = (string[])segments.Clone();
            copy[skipped] = string.Empty;
            keys.Add(Build(copy, Enumerable.Repeat("x", wildcardCount).ToArray()));
            keys.Add(Build(copy, Enumerable.Repeat(string.Empty, wildcardCount).ToArray()));
        }

        // Parts in another order: every swap of two parts, and the reverse
        foreach (var a in literalIndexes)
        {
            foreach (var b in literalIndexes.Where(b => b > a))
            {
                var copy = (string[])segments.Clone();
                (copy[a], copy[b]) = (copy[b], copy[a]);
                keys.Add(Build(copy, Enumerable.Repeat("x", wildcardCount).ToArray()));
                keys.Add(Build(copy, Enumerable.Repeat(string.Empty, wildcardCount).ToArray()));
            }
        }

        var reversed = literalIndexes.Select(i => segments[i]).Reverse().ToArray();
        var reversedSegments = (string[])segments.Clone();
        for (var k = 0; k < literalIndexes.Length; k++)
        {
            reversedSegments[literalIndexes[k]] = reversed[k];
        }

        keys.Add(Build(reversedSegments, Enumerable.Repeat("x", wildcardCount).ToArray()));

        // Overlapping parts: two neighbouring parts share the characters where one ends and the next one starts
        for (var k = 0; k + 1 < literalIndexes.Length; k++)
        {
            var left = segments[literalIndexes[k]];
            var right = segments[literalIndexes[k + 1]];
            for (var overlap = Math.Min(left.Length, right.Length); overlap >= 1; overlap--)
            {
                if (!left.EndsWith(right[..overlap], StringComparison.Ordinal))
                {
                    continue;
                }

                var merged = new List<string>();
                for (var s = 0; s < segments.Length; s++)
                {
                    merged.Add(s == literalIndexes[k] ? left + right[overlap..] : s == literalIndexes[k + 1] ? string.Empty : segments[s]);
                }

                // The wildcards between the two parts collapse with them
                var text = new System.Text.StringBuilder();
                for (var s = 0; s < merged.Count; s++)
                {
                    text.Append(merged[s]);
                    if (s < wildcardCount && !(s >= literalIndexes[k] && s < literalIndexes[k + 1]))
                    {
                        text.Append('x');
                    }
                }

                keys.Add(text.ToString());
                break;
            }
        }

        return keys.ToList();
    }

    private static string Build(string[] segments, string[] fills)
    {
        var text = new System.Text.StringBuilder();
        for (var i = 0; i < segments.Length; i++)
        {
            text.Append(segments[i]);
            if (i < fills.Length)
            {
                text.Append(fills[i]);
            }
        }

        return text.ToString();
    }
}
