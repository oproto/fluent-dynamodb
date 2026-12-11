using Oproto.FluentDynamoDb.SourceGenerator.Models;
using System.Text;

namespace Oproto.FluentDynamoDb.SourceGenerator.Generators;

/// <summary>
/// Generates discriminator matching code for entity and projection hydration.
/// </summary>
internal static class DiscriminatorCodeGenerator
{
    /// <summary>
    /// The comparison of every discriminator check. The discriminator is stored key text, so it is compared by its characters:
    /// a culture-sensitive comparison skips ignorable characters and reads combining sequences and some letter pairs as one letter.
    /// </summary>
    private const string Ordinal = "global::System.StringComparison.Ordinal";

    /// <summary>
    /// Generates discriminator validation code for FromDynamoDb methods.
    /// </summary>
    /// <param name="discriminator">The discriminator configuration.</param>
    /// <param name="projectionTypeName">The name of the projection type for error messages.</param>
    /// <returns>Generated C# code for discriminator validation.</returns>
    public static string GenerateDiscriminatorValidation(DiscriminatorConfig discriminator, string projectionTypeName)
    {
        if (discriminator == null || !discriminator.IsValid)
            return string.Empty;

        var sb = new StringBuilder();
        
        sb.AppendLine("                // Validate discriminator value");
        sb.AppendLine($"                if (item.TryGetValue(\"{discriminator.PropertyName}\", out var discriminatorAttr))");
        sb.AppendLine("                {");
        sb.AppendLine("                    var actualDiscriminator = discriminatorAttr.S;");
        
        // Generate the matching logic based on strategy
        string matchCondition = GenerateMatchCondition(discriminator);
        
        sb.AppendLine($"                    if (!({matchCondition}))");
        sb.AppendLine("                    {");
        sb.AppendLine("                        throw global::Oproto.FluentDynamoDb.Mapping.DiscriminatorMismatchException.Create(");
        sb.AppendLine($"                            typeof({projectionTypeName}),");
        sb.AppendLine($"                            \"{GetExpectedValueForError(discriminator)}\",");
        sb.AppendLine("                            actualDiscriminator);");
        sb.AppendLine("                    }");
        sb.AppendLine("                }");
        sb.AppendLine("                else");
        sb.AppendLine("                {");
        sb.AppendLine("                    throw global::Oproto.FluentDynamoDb.Mapping.DiscriminatorMismatchException.Create(");
        sb.AppendLine($"                        typeof({projectionTypeName}),");
        sb.AppendLine($"                        \"{GetExpectedValueForError(discriminator)}\",");
        sb.AppendLine("                        null);");
        sb.AppendLine("                }");
        sb.AppendLine();

        return sb.ToString();
    }

    /// <summary>
    /// Generates the condition expression for matching discriminator values.
    /// </summary>
    internal static string GenerateMatchCondition(DiscriminatorConfig discriminator)
    {
        return discriminator.Strategy switch
        {
            DiscriminatorStrategy.ExactMatch => 
                $"actualDiscriminator == \"{EscapeString(discriminator.ExactValue ?? discriminator.Pattern)}\"",
            
            DiscriminatorStrategy.StartsWith =>
                $"actualDiscriminator != null && actualDiscriminator.StartsWith(\"{EscapeString(GetPatternText(discriminator))}\", {Ordinal})",
            
            DiscriminatorStrategy.EndsWith =>
                $"actualDiscriminator != null && actualDiscriminator.EndsWith(\"{EscapeString(GetPatternText(discriminator))}\", {Ordinal})",
            
            DiscriminatorStrategy.Contains =>
                $"actualDiscriminator != null && actualDiscriminator.Contains(\"{EscapeString(GetPatternText(discriminator))}\")",
            
            DiscriminatorStrategy.Complex =>
                GenerateComplexPatternMatch(discriminator.Pattern!),
            
            _ => "true"
        };
    }

    /// <summary>
    /// Generates the condition for a pattern with more than one literal part or an inner wildcard, for example
    /// <c>INVOICE#*#LINE#*</c>. The condition has the same rules as the generated <c>MatchesEntity</c> and the stream router
    /// (<c>DiscriminatorStreamProcessorBuilder.MatchesComplexPattern</c>), which <c>docs/reference/DiscriminatorPatternMatching.md</c>
    /// defines, and a test runs the same cases through all places:
    /// the literal parts appear in the order of the pattern without overlapping each other (the first part is a prefix unless the
    /// pattern starts with a wildcard, every other part is searched from the end of the part before it); the key ends with the last
    /// part when the pattern ends with a literal; and a part that is also written inside the first part of a pattern that starts
    /// with a literal (the second <c>#</c> of <c>EMPLOYEE#*#</c>) has text on both sides: it is found at least one character after the
    /// first part, and, unless it closes a pattern that ends with a literal, at least one character before the end of the key.
    /// </summary>
    private static string GenerateComplexPatternMatch(string pattern)
    {
        var parts = pattern.Split(new[] { '*' }, StringSplitOptions.RemoveEmptyEntries);
        if (pattern.IndexOf('*') < 0)
            return $"actualDiscriminator == \"{EscapeString(pattern)}\"";
        if (parts.Length == 0)
            return "actualDiscriminator != null"; // The pattern has wildcards only: any text, also an empty one
        var leadingWildcard = pattern.StartsWith("*", StringComparison.Ordinal);
        var trailingWildcard = pattern.EndsWith("*", StringComparison.Ordinal);
        var conditions = new List<string> { "actualDiscriminator != null" };
        // Where the next part may start: a number while it is known at generation time, else the name of a position variable
        var cursor = "0";
        var firstMiddle = 0;
        var middleEnd = parts.Length;
        if (!leadingWildcard)
        {
            conditions.Add($"actualDiscriminator.StartsWith(\"{EscapeString(parts[0])}\", {Ordinal})");
            cursor = parts[0].Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
            firstMiddle = 1;
        }
        string? suffix = null;
        if (!trailingWildcard && middleEnd > firstMiddle)
        {
            suffix = parts[middleEnd - 1];
            middleEnd--;
        }
        for (var i = firstMiddle; i < middleEnd; i++)
        {
            var position = $"discPos{i}";
            conditions.Add($"actualDiscriminator.IndexOf(\"{EscapeString(parts[i])}\", {cursor}, {Ordinal}) is var {position} && {position} >= 0");
            cursor = $"{position} + {parts[i].Length.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        }
        if (suffix != null)
        {
            conditions.Add($"actualDiscriminator.EndsWith(\"{EscapeString(suffix)}\", {Ordinal})");
            if (cursor != "0")
            {
                // The suffix must not start inside the part before it
                conditions.Add($"actualDiscriminator.Length - {suffix.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)} >= {cursor}");
            }
        }
        if (!leadingWildcard)
        {
            // A part that is also written inside the first part is a repeated part: it has text on both sides
            var searchStart = (parts[0].Length + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var lengthChecked = false;
            for (var i = 1; i < parts.Length; i++)
            {
                if (parts[0].IndexOf(parts[i], StringComparison.Ordinal) < 0)
                    continue;
                var repeat = $"discRepeat{i}";
                if (!lengthChecked)
                {
                    // IndexOf throws when the start index is past the end of the text
                    conditions.Add($"actualDiscriminator.Length >= {searchStart}");
                    lengthChecked = true;
                }
                conditions.Add($"actualDiscriminator.IndexOf(\"{EscapeString(parts[i])}\", {searchStart}, {Ordinal}) is var {repeat} && {repeat} >= 0");
                var closesThePattern = i == parts.Length - 1 && !trailingWildcard;
                if (!closesThePattern)
                    conditions.Add($"{repeat} < actualDiscriminator.Length - 1");
            }
        }
        return string.Join(" && ", conditions);
    }
    /// <summary>
    /// Gets the pattern text without wildcards.
    /// </summary>
    private static string GetPatternText(DiscriminatorConfig discriminator)
    {
        if (string.IsNullOrEmpty(discriminator.Pattern))
            return string.Empty;

        return discriminator.Strategy switch
        {
            DiscriminatorStrategy.StartsWith => discriminator.Pattern.TrimEnd('*'),
            DiscriminatorStrategy.EndsWith => discriminator.Pattern.TrimStart('*'),
            DiscriminatorStrategy.Contains => discriminator.Pattern.Trim('*'),
            _ => discriminator.Pattern
        };
    }

    /// <summary>
    /// Gets the expected value string for error messages.
    /// </summary>
    internal static string GetExpectedValueForError(DiscriminatorConfig discriminator)
    {
        if (discriminator.Strategy == DiscriminatorStrategy.ExactMatch && !string.IsNullOrEmpty(discriminator.ExactValue))
            return EscapeString(discriminator.ExactValue);
        
        if (!string.IsNullOrEmpty(discriminator.Pattern))
            return EscapeString(discriminator.Pattern);
        
        return "unknown";
    }

    /// <summary>
    /// Escapes a string for use in generated C# code.
    /// </summary>
    private static string EscapeString(string? value)
    {
        if (value == null)
            return string.Empty;
        
        return value
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\n", "\\n")
            .Replace("\r", "\\r")
            .Replace("\t", "\\t");
    }

    /// <summary>
    /// Gets the discriminator property name to include in projection expressions.
    /// </summary>
    public static string? GetDiscriminatorPropertyName(DiscriminatorConfig? discriminator)
    {
        return discriminator?.IsValid == true ? discriminator.PropertyName : null;
    }
}
