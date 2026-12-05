namespace Oproto.FluentDynamoDb.SourceGenerator.Generators;

/// <summary>
/// The one place that builds the C# expression the generator emits to convert a scalar value between a .NET
/// type and its stored text or <c>AttributeValue</c>. A conversion is chosen by the form it appears in
/// (attribute value, key text, encrypted plaintext text), the direction (write or read), the type, and the
/// <c>DateTimeKind</c> and <c>Format</c> declared on the property. Every call site in the generators calls a
/// method here and none builds a conversion of its own.
/// </summary>
/// <remarks>
/// <para>
/// The methods return an expression and not statements. A caller adds the surrounding statement, the null and
/// nullable handling and the error scaffolding.
/// </para>
/// <para>
/// The conversions are migrated type family by family. This class holds the <see cref="DateTime"/> family.
/// The text that each method emits is the text the generator emitted before the conversions were consolidated,
/// including the differences between forms (for example the invariant culture of the attribute value form
/// against the current culture of the key text and encrypted text forms). The golden table in
/// <c>ScalarConversionGoldenCases</c> pins every one of them, so that a later change of a conversion is an edit
/// of one method here and of the rows it changes.
/// </para>
/// </remarks>
internal static class ScalarConversionEmitter
{
    /// <summary>
    /// The example formats that the generated error messages of a failed <see cref="DateTime"/> format parse list.
    /// </summary>
    internal const string DateTimeFormatExamples = "'o' (ISO 8601), 'yyyy-MM-dd' (date only), 'yyyy-MM-dd HH:mm:ss' (date and time)";

    /// <summary>
    /// Whether a type name, without its nullable marker, is <see cref="DateTime"/> (it does not match
    /// <see cref="DateTimeOffset"/>).
    /// </summary>
    /// <param name="baseType">The type name without a trailing <c>?</c>.</param>
    internal static bool IsDateTime(string baseType)
    {
        return baseType is "DateTime" or "System.DateTime";
    }

    // ---- Attribute value form --------------------------------------------------------------------------------

    /// <summary>
    /// The <c>AttributeValue</c> that stores a <see cref="DateTime"/>. Without a declared kind or format the value
    /// is written as <c>ToString("O")</c>. With either, the value is converted to the declared kind first
    /// (<c>Utc</c> and <c>Local</c> convert, <c>Unspecified</c> leaves the value as it is) and formatted with the
    /// declared format, or <c>O</c>, in the invariant culture.
    /// </summary>
    /// <param name="valueExpression">The expression of the <see cref="DateTime"/> value (already unwrapped from <c>DateTime?</c>).</param>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null.</param>
    /// <param name="format">The declared format string, or null or empty.</param>
    internal static string DateTimeAttributeValueWrite(string valueExpression, DateTimeKind? kind, string? format)
    {
        var hasFormat = !string.IsNullOrEmpty(format);

        if (!kind.HasValue && !hasFormat)
        {
            return $"new AttributeValue {{ S = {valueExpression}.ToString(\"O\") }}";
        }

        var convertedValue = valueExpression;

        // Apply DateTime Kind conversion if specified
        if (kind.HasValue)
        {
            convertedValue = kind.Value switch
            {
                DateTimeKind.Utc => $"{valueExpression}.ToUniversalTime()",
                DateTimeKind.Local => $"{valueExpression}.ToLocalTime()",
                _ => valueExpression
            };
        }

        // Apply format string if specified, otherwise use ISO 8601 (O format)
        var effectiveFormat = hasFormat ? format : "O";
        return $"new AttributeValue {{ S = {convertedValue}.ToString(\"{effectiveFormat}\", System.Globalization.CultureInfo.InvariantCulture) }}";
    }

    /// <summary>
    /// The <c>AttributeValue</c> that stores one <see cref="DateTime"/> element of a list. The declared kind and
    /// format of the property are not applied to an element.
    /// </summary>
    internal static string DateTimeAttributeValueWriteElement()
    {
        return "new AttributeValue { S = x.ToString(\"O\") }";
    }

    /// <summary>
    /// Reads a <see cref="DateTime"/> that was stored without a format string (a property with a format reads
    /// through <see cref="DateTimeFormattedTryParse"/>). The text is parsed in the invariant culture and the
    /// declared kind is applied (issue #299). Without a declared kind the value is <c>Unspecified</c>.
    /// </summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression to read (its <c>S</c> member is parsed).</param>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null.</param>
    internal static string DateTimeAttributeValueRead(string valueExpression, DateTimeKind? kind)
    {
        if (kind.HasValue)
        {
            // Parse with default format and set Kind
            var parseExpression = $"DateTime.Parse({valueExpression}.S, System.Globalization.CultureInfo.InvariantCulture, {DateTimeParseStyles(kind, roundtripUnspecified: true)})";
            return ApplyDeclaredDateTimeKind(kind.Value, parseExpression);
        }

        // No Kind specified - default to Unspecified
        // Parse and explicitly set Kind to Unspecified to ensure consistent behavior
        return $"DateTime.SpecifyKind(DateTime.Parse({valueExpression}.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind), DateTimeKind.Unspecified)";
    }

    /// <summary>
    /// The lambda that reads one <see cref="DateTime"/> element of a list. The declared kind of the property is
    /// not applied to an element and the value keeps the kind that the parse gives it.
    /// </summary>
    internal static string DateTimeAttributeValueReadElement()
    {
        return "x => DateTime.Parse(x.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind)";
    }

    /// <summary>
    /// The condition of the <c>if</c> that reads a <see cref="DateTime"/> stored with a format string. The text is
    /// parsed in the invariant culture with the styles of the declared kind and the parsed value is
    /// <c>out var parsed</c>.
    /// </summary>
    /// <param name="variableName">The name of the <c>AttributeValue</c> variable (its <c>S</c> member is parsed).</param>
    /// <param name="format">The declared format string.</param>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null.</param>
    internal static string DateTimeFormattedTryParse(string variableName, string format, DateTimeKind? kind)
    {
        return $"DateTime.TryParseExact({variableName}.S, \"{format}\", System.Globalization.CultureInfo.InvariantCulture, {DateTimeParseStyles(kind)}, out var parsed)";
    }

    /// <summary>
    /// The value assigned after <see cref="DateTimeFormattedTryParse"/> succeeded: <c>parsed</c> with the declared
    /// kind applied, or <c>parsed</c> itself when no kind is declared.
    /// </summary>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null.</param>
    internal static string DateTimeFormattedParsedValue(DateTimeKind? kind)
    {
        return kind.HasValue ? ApplyDeclaredDateTimeKind(kind.Value, "parsed") : "parsed";
    }

    // ---- Key text form ---------------------------------------------------------------------------------------

    /// <summary>
    /// The text of a <see cref="DateTime"/> inside a key string: <c>yyyy-MM-ddTHH:mm:ss.fffZ</c> in the current
    /// culture, without a conversion to UTC. The caller selects this for every type name that contains
    /// <c>DateTime</c>, which includes <see cref="DateTimeOffset"/> (issue #304).
    /// </summary>
    /// <param name="parameterName">The expression of the value.</param>
    internal static string DateTimeKeyTextWrite(string parameterName)
    {
        return $"{parameterName}.ToString(\"yyyy-MM-ddTHH:mm:ss.fffZ\")";
    }

    /// <summary>
    /// Reads a <see cref="DateTime"/> from a component of a key string. A key text ends in <c>Z</c>
    /// (<see cref="DateTimeKeyTextWrite"/>) and must keep its clock time, so it is not converted to local time. The
    /// current culture is kept for keys that were written with <c>string.Format</c>.
    /// </summary>
    /// <param name="valueExpression">The string expression to parse (for example <c>parts[0]</c>).</param>
    internal static string DateTimeKeyTextRead(string valueExpression)
    {
        return $"DateTime.Parse({valueExpression}, System.Globalization.CultureInfo.CurrentCulture, System.Globalization.DateTimeStyles.RoundtripKind)";
    }

    // ---- Encrypted text form ---------------------------------------------------------------------------------

    /// <summary>
    /// Reads the plaintext of an encrypted <see cref="DateTime"/>. The writer stores <c>ToString()</c> (current
    /// culture, no zone), so the text is parsed with the current culture and stays accepted as it was. The
    /// declared kind is applied the same way as for an unencrypted property (issue #299): <c>Utc</c> and
    /// <c>Local</c> read a clock time as that kind and convert a zone-bearing text to it, <c>Unspecified</c> and
    /// no declared kind return the clock time with <see cref="DateTimeKind.Unspecified"/>. A <c>Format</c> is
    /// not used, because the writer does not apply it to an encrypted property.
    /// </summary>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null.</param>
    /// <param name="stringVariable">The name of the variable that holds the decrypted text.</param>
    internal static string DateTimeEncryptedTextRead(DateTimeKind? kind, string stringVariable)
    {
        var styles = DateTimeParseStyles(kind, roundtripUnspecified: true);
        var parseExpression = $"DateTime.Parse({stringVariable}, System.Globalization.CultureInfo.CurrentCulture, {styles})";
        return ApplyDeclaredDateTimeKind(kind ?? DateTimeKind.Unspecified, parseExpression);
    }

    // ---- Shared helpers --------------------------------------------------------------------------------------

    /// <summary>
    /// The <c>DateTimeStyles</c> the generated reader parses a stored <see cref="DateTime"/> with. A string that
    /// ends in <c>Z</c> or carries an offset denotes an instant, a string without a zone denotes a clock time.
    /// The reader applies the declared kind to the parsed value, so the style must produce a value that the kind
    /// can take as it is (issue #299):
    /// <list type="bullet">
    /// <item><c>Utc</c>: <c>AdjustToUniversal</c> converts the instant to UTC and leaves a clock time unchanged.
    /// <c>None</c> and <c>RoundtripKind</c> would convert it to local time (or keep a local kind), and relabelling
    /// that as UTC shifts it by the machine's offset.</item>
    /// <item><c>Local</c>: <c>AssumeLocal</c> converts the instant to local time and reads a clock time as local.</item>
    /// <item><c>Unspecified</c>: <c>AdjustToUniversal</c>, so the result does not depend on the machine's zone.
    /// The reader then drops the kind and keeps the clock time.</item>
    /// <item>No declared kind: <c>RoundtripKind</c> when there is no format and <c>None</c> with a format, as before.</item>
    /// </list>
    /// </summary>
    private static string DateTimeParseStyles(DateTimeKind? kind, bool roundtripUnspecified = false)
    {
        return kind switch
        {
            DateTimeKind.Utc => "System.Globalization.DateTimeStyles.AdjustToUniversal",
            DateTimeKind.Local => "System.Globalization.DateTimeStyles.AssumeLocal",
            DateTimeKind.Unspecified => "System.Globalization.DateTimeStyles.AdjustToUniversal",
            _ => roundtripUnspecified
                ? "System.Globalization.DateTimeStyles.RoundtripKind"
                : "System.Globalization.DateTimeStyles.None"
        };
    }

    /// <summary>
    /// Wraps a parse expression (parsed with <see cref="DateTimeParseStyles"/>) so the value carries the declared kind.
    /// </summary>
    private static string ApplyDeclaredDateTimeKind(DateTimeKind kind, string parseExpression)
    {
        return kind switch
        {
            DateTimeKind.Utc => $"DateTime.SpecifyKind({parseExpression}, DateTimeKind.Utc)",
            DateTimeKind.Local => $"DateTime.SpecifyKind({parseExpression}, DateTimeKind.Local)",
            _ => $"DateTime.SpecifyKind({parseExpression}, DateTimeKind.Unspecified)"
        };
    }
}
