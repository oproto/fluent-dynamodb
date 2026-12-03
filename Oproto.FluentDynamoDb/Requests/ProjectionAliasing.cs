namespace Oproto.FluentDynamoDb.Requests;

/// <summary>
/// Builds a projection expression from plain attribute names by aliasing every name
/// (<c>#proj0</c>, <c>#proj1</c>, ...). Aliasing every name, not only reserved words, keeps reserved words,
/// hyphens and dots out of the expression text and needs no list of reserved words.
/// </summary>
internal static class ProjectionAliasing
{
    private const string Prefix = "#proj";

    /// <summary>
    /// Builds the projection expression text for <paramref name="attributeNames"/>.
    /// </summary>
    /// <param name="attributeNames">Stored attribute names. Duplicates (ordinal) are requested once.</param>
    /// <param name="existingNames">Placeholders already used by the request. A candidate that is present is skipped.</param>
    /// <param name="aliasesOut">Receives the used placeholders (<c>#projN</c>) mapped to the attribute name.</param>
    /// <returns>The expression, for example <c>#proj0, #proj1</c>.</returns>
    /// <exception cref="ArgumentException">An element is null or empty.</exception>
    internal static string Build(
        IReadOnlyList<string> attributeNames,
        IReadOnlyDictionary<string, string>? existingNames,
        Dictionary<string, string> aliasesOut)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var parts = new List<string>(attributeNames.Count);
        var counter = 0;

        for (var i = 0; i < attributeNames.Count; i++)
        {
            var name = attributeNames[i];
            if (string.IsNullOrEmpty(name))
            {
                throw new ArgumentException(
                    $"Projected attribute name at index {i} is null or empty.", nameof(attributeNames));
            }

            if (!seen.Add(name))
            {
                continue;
            }

            string placeholder;
            do
            {
                placeholder = Prefix + counter.ToString(System.Globalization.CultureInfo.InvariantCulture);
                counter++;
            }
            while (existingNames != null && existingNames.ContainsKey(placeholder));

            aliasesOut[placeholder] = name;
            parts.Add(placeholder);
        }

        return string.Join(", ", parts);
    }
}
