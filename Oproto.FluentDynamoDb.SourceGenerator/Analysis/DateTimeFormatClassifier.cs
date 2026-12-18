namespace Oproto.FluentDynamoDb.SourceGenerator.Analysis;
/// <summary>
/// What a <c>DateTime</c> format pattern writes about the zone of the value (GitHub issue #330, specification section 4.6). The
/// pattern is the <c>Format</c> of a property or the specifier of a key placeholder.
/// </summary>
internal enum ZoneClass
{
    /// <summary>The text is not a .NET format (a single character that is not a standard format, an unterminated quote, a
    /// trailing backslash or percent sign): .NET throws <see cref="FormatException"/> on the first write, so nothing is classified.</summary>
    NotClassified = 0,
    /// <summary>Class K: <c>o</c>, <c>O</c>, or a custom pattern with an unescaped <c>K</c>. The text carries the zone of the value.</summary>
    K,
    /// <summary>Class O: a custom pattern with <c>z</c>, <c>zz</c> or <c>zzz</c>. The text carries an offset: the real one for a
    /// <c>Utc</c> or <c>Local</c> value, the offset of the machine for an <c>Unspecified</c> value.</summary>
    O,
    /// <summary>Class C: <c>u</c>, <c>r</c>, <c>R</c>, or a custom pattern whose literal text has a zone token (a whole word
    /// <c>Z</c>, <c>GMT</c> or <c>UTC</c>). The text carries a literal zone label and no conversion happens.</summary>
    C,
    /// <summary>Class V: <c>U</c>. The clock is converted to UTC (an <c>Unspecified</c> value as local time) and no zone is written.</summary>
    V,
    /// <summary>Class N: every other standard letter and a custom pattern with none of the above. The clock, no zone.</summary>
    N
}
/// <summary>The result of a pattern for a declared kind.</summary>
internal enum ZoneVerdict
{
    /// <summary>The text says nothing false about the zone.</summary>
    Truthful = 0,
    /// <summary>The text claims a zone that the value does not have, or converts by the zone of the machine (DYNDB152).</summary>
    FalseClaim,
    /// <summary>A <c>Local</c> clock is written without a zone, so no other client can place it (DYNDB154).</summary>
    ZoneLoss
}
/// <summary>
/// The format classifier of the specification (section 4.6): it follows how .NET reads a custom pattern and then applies one
/// token rule. It is a guard rail and not a proof. The detected set is exactly the standard formats <c>o O u r R U</c>, the
/// custom specifiers <c>K z zz zzz</c> and a literal whole word <c>Z</c>, <c>GMT</c> or <c>UTC</c> (any case). A literal that
/// spells another zone name (<c>'CET'</c>, <c>'ZZ'</c>) is not detected (decision D24, option a).
/// </summary>
/// <remarks>
/// The zone words are compared with <see cref="StringComparison.OrdinalIgnoreCase"/>, which does not use the current culture, so
/// the result is the same on every build machine. A letter is <see cref="char.IsLetter(string, int)"/>, which reads a surrogate
/// pair as one letter. The reference implementation is <c>probe/classifier.py</c> of the specification.
/// </remarks>
internal static class DateTimeFormatClassifier
{
    private static readonly string[] ZoneWords = { "Z", "GMT", "UTC" };
    /// <summary>Classifies a pattern, and returns the first zone token as it is written when the class is <see cref="ZoneClass.C"/>
    /// because of a literal word.</summary>
    /// <param name="pattern">The pattern, as the string value of the argument.</param>
    /// <param name="zoneToken">The zone token (<c>Z</c>, <c>utc</c>, ...) that made the pattern class C, or <c>null</c> (the
    /// standard formats <c>u</c>, <c>r</c>, <c>R</c> have no token).</param>
    public static ZoneClass Classify(string pattern, out string? zoneToken)
    {
        zoneToken = null;
        if (pattern.Length == 1)
        {
            return pattern[0] switch
            {
                'o' or 'O' => ZoneClass.K,
                'u' or 'r' or 'R' => ZoneClass.C,
                'U' => ZoneClass.V,
                's' or 'd' or 'D' or 'f' or 'F' or 'g' or 'G' or 'm' or 'M' or 't' or 'T' or 'y' or 'Y' => ZoneClass.N,
                _ => ZoneClass.NotClassified
            };
        }
        if (!TryReadRuns(pattern, out var runs, out var hasK, out var hasZ))
        {
            return ZoneClass.NotClassified;
        }
        foreach (var run in runs)
        {
            var token = FindZoneToken(run);
            if (token != null)
            {
                zoneToken = token;
                return ZoneClass.C;
            }
        }
        if (hasZ)
        {
            return ZoneClass.O;
        }
        return hasK ? ZoneClass.K : ZoneClass.N;
    }
    /// <summary>Classifies a pattern.</summary>
    public static ZoneClass Classify(string pattern) => Classify(pattern, out _);
    /// <summary>
    /// The result of a class for a declared kind (the table of section 4.6). A value that has the declared kind is assumed: a
    /// property writer converts first, and <c>Strict</c> makes a key component arrive with its kind.
    /// </summary>
    public static ZoneVerdict Verdict(ZoneClass zoneClass, DateTimeKind kind)
    {
        switch (kind)
        {
            case DateTimeKind.Utc:
                return ZoneVerdict.Truthful;
            case DateTimeKind.Local:
                return zoneClass switch
                {
                    ZoneClass.C => ZoneVerdict.FalseClaim,
                    ZoneClass.V or ZoneClass.N => ZoneVerdict.ZoneLoss,
                    _ => ZoneVerdict.Truthful
                };
            default:
                return zoneClass switch
                {
                    ZoneClass.C or ZoneClass.O or ZoneClass.V => ZoneVerdict.FalseClaim,
                    _ => ZoneVerdict.Truthful
                };
        }
    }
    private static bool TryReadRuns(string pattern, out List<string> runs, out bool hasK, out bool hasZ)
    {
        var found = new List<string>();
        runs = found;
        hasK = false;
        hasZ = false;
        var current = new System.Text.StringBuilder();
        void EndRun()
        {
            if (current.Length > 0)
            {
                found.Add(current.ToString());
                current.Clear();
            }
        }
        var i = 0;
        var n = pattern.Length;
        while (i < n)
        {
            var c = pattern[i];
            if (c == '\'' || c == '"')
            {
                var end = pattern.IndexOf(c, i + 1);
                if (end < 0)
                {
                    return false;
                }
                current.Append(pattern, i + 1, end - i - 1);
                i = end + 1;
            }
            else if (c == '\\')
            {
                if (i + 1 >= n)
                {
                    return false;
                }
                // The next character is literal. A surrogate pair is one character
                var length = char.IsHighSurrogate(pattern[i + 1]) && i + 2 < n && char.IsLowSurrogate(pattern[i + 2]) ? 2 : 1;
                current.Append(pattern, i + 1, length);
                i += 1 + length;
            }
            else if (c == '%')
            {
                if (i + 1 >= n)
                {
                    return false;
                }
                EndRun();
                i++;
            }
            else if (IsSpecifierLetter(c))
            {
                EndRun();
                hasK |= c == 'K';
                hasZ |= c == 'z';
                i++;
            }
            else if (c == ':' || c == '/')
            {
                EndRun();
                i++;
            }
            else
            {
                current.Append(c);
                i++;
            }
        }
        EndRun();
        return true;
    }
    private static bool IsSpecifierLetter(char c) =>
        c is 'd' or 'f' or 'F' or 'g' or 'h' or 'H' or 'K' or 'm' or 'M' or 's' or 't' or 'y' or 'z';
    private static string? FindZoneToken(string run)
    {
        var start = -1;
        var i = 0;
        while (i < run.Length)
        {
            var width = char.IsHighSurrogate(run[i]) && i + 1 < run.Length && char.IsLowSurrogate(run[i + 1]) ? 2 : 1;
            var isLetter = char.IsLetter(run, i);
            if (isLetter)
            {
                if (start < 0)
                {
                    start = i;
                }
            }
            else if (start >= 0)
            {
                var found = ZoneTokenOrNull(run.Substring(start, i - start));
                if (found != null)
                {
                    return found;
                }
                start = -1;
            }
            i += width;
        }
        return start >= 0 ? ZoneTokenOrNull(run.Substring(start)) : null;
    }
    private static string? ZoneTokenOrNull(string token)
    {
        foreach (var word in ZoneWords)
        {
            // Ordinal and culture independent: a Turkish culture does not change the result, and the full-width Z is not a Z
            if (string.Equals(token, word, StringComparison.OrdinalIgnoreCase))
            {
                return token;
            }
        }
        return null;
    }
}
