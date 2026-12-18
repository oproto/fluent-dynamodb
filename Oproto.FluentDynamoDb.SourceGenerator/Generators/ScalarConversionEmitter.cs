using System.Text;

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
/// The conversions are migrated type family by family. This class holds the <see cref="DateTime"/>,
/// <see cref="DateTimeOffset"/>, <see cref="DateOnly"/>, <see cref="TimeOnly"/>, <see cref="TimeSpan"/> and
/// <see cref="char"/> families and the number, <see cref="bool"/>, <see cref="Guid"/>, enum and <c>Ulid</c>
/// families, together with the string, <c>byte[]</c> and default arms of the sites that handle them, the
/// <c>[TimeToLive]</c> epoch seconds, the <c>GeoLocation</c> coordinates, the dictionary values and the binary
/// set elements. The text
/// that each method emits is the text the generator emitted before the conversions were consolidated, except
/// for the scalar value text of issues #277 and #305: numbers, and the encrypted text of numbers,
/// <see cref="DateTime"/>, <see cref="DateTimeOffset"/>, <see cref="DateOnly"/> and <see cref="TimeOnly"/>, are
/// invariant now and are read with an invariant parse that has no fallback to the current culture. The key
/// text form keeps the current culture (the key text fix is a separate change). The golden table in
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
    /// The example formats that the generated error messages of a failed <see cref="DateTimeOffset"/> format
    /// parse and format list.
    /// </summary>
    internal const string DateTimeOffsetFormatExamples = "'o' (ISO 8601), 'yyyy-MM-dd HH:mm:ss zzz' (with timezone)";

    /// <summary>The example formats that the generated error message of a failed <see cref="DateOnly"/> format parse lists.</summary>
    internal const string DateOnlyFormatExamples = "'yyyy-MM-dd' (ISO 8601), 'MM/dd/yyyy' (US format)";

    /// <summary>The example formats that the generated error message of a failed <see cref="TimeOnly"/> format parse lists.</summary>
    internal const string TimeOnlyFormatExamples = "'HH:mm:ss' (24-hour), 'h:mm tt' (12-hour with AM/PM)";

    /// <summary>
    /// Whether a type name, without its nullable marker, is <see cref="DateTime"/> (it does not match
    /// <see cref="DateTimeOffset"/>).
    /// </summary>
    /// <param name="baseType">The type name without a trailing <c>?</c>.</param>
    internal static bool IsDateTime(string baseType)
    {
        return baseType is "DateTime" or "System.DateTime";
    }

    // ---- String literals in generated code ---------------------------------------------------------------------
    /// <summary>
    /// The regular C# string literal (with its double quotes) of a text that the user wrote, for example a
    /// <c>Format</c> or a key specifier. This is the one place that escapes such a text for generated code (issue #383).
    /// </summary>
    /// <param name="value">The text, as its value (a backslash is one backslash).</param>
    internal static string StringLiteral(string value)
    {
        return "\"" + EscapeLiteralText(value) + "\"";
    }

    /// <summary>
    /// The text escaped for the inside of a regular C# string literal: the backslash and the double quote, the
    /// newline, carriage return and tab, every other control character and the Unicode line and paragraph
    /// separators (U+2028, U+2029), which end a line in C#, as <c>\uXXXX</c>. A brace is not changed.
    /// </summary>
    /// <param name="value">The text, as its value.</param>
    internal static string EscapeLiteralText(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return value;
        }
        var sb = new StringBuilder(value.Length + 8);
        foreach (var c in value)
        {
            switch (c)
            {
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '"':
                    sb.Append("\\\"");
                    break;
                case '\n':
                    sb.Append("\\n");
                    break;
                case '\r':
                    sb.Append("\\r");
                    break;
                case '\t':
                    sb.Append("\\t");
                    break;
                default:
                    if (char.IsControl(c) || c == '\u2028' || c == '\u2029')
                    {
                        sb.Append("\\u").Append(((int)c).ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        sb.Append(c);
                    }
                    break;
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// The text escaped for the inside of a regular interpolated C# string (<c>$"..."</c>): as <see cref="EscapeLiteralText"/>,
    /// and a brace is doubled so that it is text and not a hole.
    /// </summary>
    /// <param name="value">The text, as its value.</param>
    internal static string InterpolatedLiteralText(string value)
    {
        return EscapeLiteralText(value).Replace("{", "{{").Replace("}", "}}");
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

        return $"new AttributeValue {{ S = {DateTimeFormattedText(valueExpression, kind, format)} }}";
    }

    /// <summary>
    /// The text that a <see cref="DateTime"/> with a declared kind or a format is stored as: the value converted to the declared
    /// kind first (<c>Utc</c> and <c>Local</c> convert, <c>Unspecified</c> leaves the value as it is), then formatted with the
    /// declared format, or <c>O</c>, in the invariant culture. <see cref="DateTimeAttributeValueWrite"/> stores it in <c>S</c>, and
    /// the plaintext of an <c>[Encrypted]</c> property with a <c>Format</c> is the same text (issue #425).
    /// </summary>
    /// <param name="valueExpression">The expression of the <see cref="DateTime"/> value (already unwrapped from <c>DateTime?</c>).</param>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null.</param>
    /// <param name="format">The declared format string, or null or empty.</param>
    internal static string DateTimeFormattedText(string valueExpression, DateTimeKind? kind, string? format)
    {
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
        var effectiveFormat = string.IsNullOrEmpty(format) ? "O" : format;
        return $"{convertedValue}.ToString({StringLiteral(effectiveFormat!)}, System.Globalization.CultureInfo.InvariantCulture)";
    }

    /// <summary>
    /// The <c>AttributeValue</c> that stores one <see cref="DateTime"/> element of a list or one value of a
    /// dictionary (the variable is <c>x</c>): the conversion of a scalar property with the same declaration, so the
    /// declared kind converts the value first and the format is applied (issue #380).
    /// </summary>
    /// <param name="kind">The declared <c>DateTimeKind</c> of the property, or null.</param>
    /// <param name="format">The declared format string of the property, or null or empty.</param>
    internal static string DateTimeAttributeValueWriteElement(DateTimeKind? kind, string? format)
    {
        return DateTimeAttributeValueWrite("x", kind, format);
    }

    /// <summary>
    /// Reads a <see cref="DateTime"/> that was stored without a format string (a property with a format reads
    /// through <see cref="DateTimeFormattedTryParse"/>). The text is parsed in the invariant culture and the
    /// declared kind is applied (issue #299). Without a declared kind the value is the date and time written in the
    /// text with <c>Unspecified</c> (<see cref="UndeclaredDateTimeParse"/>, issue #381).
    /// </summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression to read (its <c>S</c> member is parsed).</param>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null.</param>
    internal static string DateTimeAttributeValueRead(string valueExpression, DateTimeKind? kind)
    {
        if (kind.HasValue)
        {
            // Parse with default format and set Kind
            var parseExpression = $"DateTime.Parse({valueExpression}.S, System.Globalization.CultureInfo.InvariantCulture, {DateTimeParseStyles(kind.Value)})";
            return ApplyDeclaredDateTimeKind(kind.Value, parseExpression);
        }

        return UndeclaredDateTimeParse("Parse", $"{valueExpression}.S", null);
    }

    /// <summary>
    /// The read of a <see cref="DateTime"/> with no declared kind: the date and time that the text holds, with
    /// <c>DateTimeKind.Unspecified</c>, whatever zone designator the text has and whatever time zone the machine runs
    /// in (issue #381). The text is parsed as a <see cref="DateTimeOffset"/> that assumes UTC for a text without a zone,
    /// and the clock of that offset value is taken: <c>...09:30:00Z</c>, <c>...09:30:00+01:00</c> and <c>...09:30:00</c> are all
    /// 09:30. A text that ends in <c>Z</c> and a text without a zone read this way before. An offset used to be converted
    /// to the local time of the machine, which differs between machines, and a format with a zone (<c>o</c>, <c>zzz</c>,
    /// <c>K</c>) returned the local time with <c>Local</c>.
    /// </summary>
    /// <param name="method">The <see cref="DateTimeOffset"/> method: <c>Parse</c>, <c>ParseExact</c>, <c>TryParse</c> or <c>TryParseExact</c>.</param>
    /// <param name="textExpression">The string expression to parse.</param>
    /// <param name="formatLiteral">The C# literal of the format for <c>ParseExact</c> and <c>TryParseExact</c>, or null.</param>
    /// <param name="outVariable">The <c>out</c> variable of a <c>Try</c> method, or null.</param>
    private static string UndeclaredDateTimeParse(string method, string textExpression, string? formatLiteral, string? outVariable = null)
    {
        var arguments = formatLiteral == null
            ? $"{textExpression}, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal"
            : $"{textExpression}, {formatLiteral}, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal";
        return outVariable == null
            ? $"DateTimeOffset.{method}({arguments}).DateTime"
            : $"DateTimeOffset.{method}({arguments}, out var {outVariable})";
    }

    /// <summary>Whether a format string is the round-trip format <c>o</c> or <c>O</c>, which a read parses without the exact digit count.</summary>
    private static bool IsRoundTripFormat(string format)
    {
        return format is "o" or "O";
    }

    /// <summary>
    /// The lambda that reads one <see cref="DateTime"/> element of a list: the read of a scalar property with the same
    /// declaration (<see cref="DateTimeCollectionValueRead"/>), so the declared kind and format are applied and the
    /// result does not depend on the time zone of the machine (issue #380). One case differs from a scalar: an element
    /// with no declared kind and no format, or the round-trip format <c>o</c>, keeps the kind of its text, as a list element has since issue #299 (a text
    /// that ends in <c>Z</c> or has an offset is the UTC instant with <c>DateTimeKind.Utc</c>, a text without a zone is a
    /// clock time with <c>Unspecified</c>), and an offset is now converted to UTC instead of to the local time of the machine.
    /// A scalar property with no declared kind returns <c>Unspecified</c> for every text.
    /// </summary>
    /// <param name="kind">The declared <c>DateTimeKind</c> of the property, or null.</param>
    /// <param name="format">The declared format string of the property, or null or empty.</param>
    internal static string DateTimeAttributeValueReadElement(DateTimeKind? kind, string? format)
    {
        // The round-trip format reads like no format (issue #381), so Format = "o" does not change what an element reads.
        if (!kind.HasValue && (string.IsNullOrEmpty(format) || IsRoundTripFormat(format!)))
        {
            return "x => DateTime.Parse(x.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal)";
        }

        return $"x => {DateTimeCollectionValueRead("x", kind, format)}";
    }

    /// <summary>
    /// Reads a <see cref="DateTime"/> that is an element of a list or a value of a dictionary from the <c>S</c> of its
    /// <c>AttributeValue</c>: with a format the parse of the format (<see cref="FormattedAttributeValueRead"/>, which
    /// throws for a text that does not match), without one the parse of a property that has no format
    /// (<see cref="DateTimeAttributeValueRead"/>). Both apply the declared kind.
    /// </summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression (its <c>S</c> member is parsed).</param>
    /// <param name="kind">The declared <c>DateTimeKind</c> of the property, or null.</param>
    /// <param name="format">The declared format string of the property, or null or empty.</param>
    internal static string DateTimeCollectionValueRead(string valueExpression, DateTimeKind? kind, string? format)
    {
        return string.IsNullOrEmpty(format)
            ? DateTimeAttributeValueRead(valueExpression, kind)
            : FormattedAttributeValueRead("DateTime", kind, format!, valueExpression)!;
    }

    /// <summary>
    /// The condition of the <c>if</c> that reads a <see cref="DateTime"/> stored with a format string. The text is
    /// parsed in the invariant culture with the styles of the declared kind and the parsed value is
    /// <c>out var parsed</c>. The format <c>o</c> parses any ISO 8601 round-trip text (any number of fraction digits,
    /// <c>Z</c>, an offset or no zone), as a property without a format does (issue #381). With no declared kind the text
    /// is parsed to a <see cref="DateTimeOffset"/> (<see cref="UndeclaredDateTimeParse"/>), and
    /// <see cref="DateTimeFormattedParsedValue"/> takes its <c>DateTime</c>.
    /// </summary>
    /// <param name="variableName">The name of the <c>AttributeValue</c> variable (its <c>S</c> member is parsed).</param>
    /// <param name="format">The declared format string.</param>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null.</param>
    internal static string DateTimeFormattedTryParse(string variableName, string format, DateTimeKind? kind)
    {
        return DateTimeFormattedTryParseText($"{variableName}.S", format, kind, "parsed");
    }

    /// <summary>
    /// <see cref="DateTimeFormattedTryParse"/> for any text expression and out variable: the encrypted read parses the decrypted text
    /// with the same call (issue #425).
    /// </summary>
    /// <param name="textExpression">The string expression to parse.</param>
    /// <param name="format">The declared format string.</param>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null.</param>
    /// <param name="outVariable">The name of the <c>out</c> variable.</param>
    private static string DateTimeFormattedTryParseText(string textExpression, string format, DateTimeKind? kind, string outVariable)
    {
        var roundTrip = IsRoundTripFormat(format);
        if (!kind.HasValue)
        {
            return roundTrip
                ? UndeclaredDateTimeParse("TryParse", textExpression, null, outVariable)
                : UndeclaredDateTimeParse("TryParseExact", textExpression, StringLiteral(format), outVariable);
        }
        return roundTrip
            ? $"DateTime.TryParse({textExpression}, System.Globalization.CultureInfo.InvariantCulture, {DateTimeParseStyles(kind.Value)}, out var {outVariable})"
            : $"DateTime.TryParseExact({textExpression}, {StringLiteral(format)}, System.Globalization.CultureInfo.InvariantCulture, {DateTimeParseStyles(kind.Value)}, out var {outVariable})";
    }

    /// <summary>
    /// The value assigned after <see cref="DateTimeFormattedTryParse"/> succeeded: <c>parsed</c> with the declared
    /// kind applied, or the <c>DateTime</c> of <c>parsed</c> (a <see cref="DateTimeOffset"/>) when no kind is declared.
    /// </summary>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null.</param>
    internal static string DateTimeFormattedParsedValue(DateTimeKind? kind)
    {
        return DateTimeFormattedParsedValueText(kind, "parsed");
    }

    private static string DateTimeFormattedParsedValueText(DateTimeKind? kind, string parsedVariable)
    {
        return kind.HasValue ? ApplyDeclaredDateTimeKind(kind.Value, parsedVariable) : $"{parsedVariable}.DateTime";
    }

    // ---- Key text form ---------------------------------------------------------------------------------------

    /// <summary>The custom format of a <see cref="DateTime"/> and <see cref="DateTimeOffset"/> inside a key string (the <c>Z</c> is a literal).</summary>
    private const string KeyTextDateTimeFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
    /// <summary>The same format as <see cref="KeyTextDateTimeFormat"/> with the literals quoted, for <c>ParseExact</c>.</summary>
    private const string KeyTextDateTimeParseFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";
    /// <summary>
    /// The text of a <see cref="DateTime"/> inside a key string: <c>yyyy-MM-ddTHH:mm:ss.fffZ</c> in the invariant
    /// culture, so that the calendar (th-TH, ar-SA, fa-IR) and the time separator (fi-FI) of the current culture play
    /// no part. The clock time is written as it is, without a conversion to UTC and without a check of the
    /// <c>Kind</c> (an enforcement mode is a separate feature, #330). A <see cref="DateTimeOffset"/> has its own
    /// text, <see cref="DateTimeOffsetKeyTextWrite"/> (issue #304).
    /// </summary>
    /// <param name="parameterName">The expression of the value.</param>
    internal static string DateTimeKeyTextWrite(string parameterName)
    {
        return $"{parameterName}.ToString(\"{KeyTextDateTimeFormat}\", System.Globalization.CultureInfo.InvariantCulture)";
    }

    /// <summary>
    /// The text of a <see cref="DateTimeOffset"/> inside a key string: the UTC instant, written as
    /// <c>ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", InvariantCulture)</c> (issue #304). A key identifies
    /// a moment, so one instant has exactly one key and the keys sort by instant. The text equals the text of a
    /// <see cref="DateTime"/> that holds the UTC clock time (and the text the old code wrote for offset 0).
    /// The offset is not stored, a read returns offset +00:00, and a fraction of a second is cut to three digits.
    /// </summary>
    /// <param name="parameterName">The expression of the value.</param>
    internal static string DateTimeOffsetKeyTextWrite(string parameterName)
    {
        return $"{parameterName}.ToUniversalTime().ToString(\"{KeyTextDateTimeFormat}\", System.Globalization.CultureInfo.InvariantCulture)";
    }

    /// <summary>
    /// Reads a <see cref="DateTime"/> from a component of a key string. Without a format specifier the text is
    /// <see cref="DateTimeKeyTextWrite"/> and is read with <c>ParseExact</c> in the invariant culture, with the
    /// <c>Utc</c> kind and no conversion of the clock time. A text of the old culture form (<c>12/25/2024 2:30:45 PM</c>)
    /// fails with a <see cref="FormatException"/> and is never read as another value. A component with a format
    /// specifier (<c>{Date:dd.MM.yyyy}</c>) was written with the invariant culture and the specifier, so it is read with
    /// <c>DateTime.ParseExact(text, specifier, InvariantCulture, RoundtripKind)</c>: the specifier that wrote the text
    /// reads it, and a day-first specifier is never read month first.
    /// </summary>
    /// <param name="valueExpression">The string expression to parse (for example <c>parts[0]</c>).</param>
    /// <param name="specifier">The format specifier of the placeholder of the component (<c>yyyy-MM-dd</c>), or <c>null</c> when it has none.</param>
    internal static string DateTimeKeyTextRead(string valueExpression, string? specifier = null)
    {
        return specifier != null
            ? $"DateTime.ParseExact({valueExpression}, {SpecifierLiteral(specifier)}, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind)"
            : $"DateTime.ParseExact({valueExpression}, \"{KeyTextDateTimeParseFormat}\", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal)";
    }
    // ---- Encrypted text form ---------------------------------------------------------------------------------

    /// <summary>
    /// The plaintext of an encrypted <see cref="DateTime"/>: <c>ToString("O", InvariantCulture)</c>, the text an
    /// unencrypted property stores. It keeps the ticks and the kind (issue #305). The same text is written for a
    /// <see cref="DateTimeOffset"/>, a <see cref="DateOnly"/> and a <see cref="TimeOnly"/> (their <c>"O"</c> forms).
    /// A <c>Format</c> is not used, because the writer does not apply it to an encrypted property.
    /// </summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string RoundtripEncryptedTextWrite(string valueExpression)
    {
        return $"{valueExpression}.ToString(\"O\", System.Globalization.CultureInfo.InvariantCulture)";
    }

    // ---- Numbers, bool, Guid, Ulid and enums: text primitives ------------------------------------------------
    // Every form that converts one of these types to or from text goes through one of these methods, so that a
    // change of the text of a type (for example the culture of a number, issue #277) is an edit here.

    /// <summary>
    /// The text of a number: <c>ToString(CultureInfo.InvariantCulture)</c> (issue #277). The attribute value
    /// (<c>N</c>), number set, stream, TTL and encrypted text forms use it. A number is written without a group
    /// separator and with <c>.</c> as the decimal separator. For <see cref="double"/> and <see cref="float"/> the
    /// text is the shortest string that reads back to the same value (the default of .NET Core 3.0 and later), for
    /// example <c>1234567.891</c>, <c>0.1</c> and <c>1.7976931348623157E+308</c>. A number with a format string is
    /// written by <see cref="NumberFormattedText"/>. The key text form uses this method and
    /// <see cref="NumberFromText"/> too (issues #295 and #304).
    /// </summary>
    /// <param name="valueExpression">The expression of the number (already unwrapped from a nullable).</param>
    internal static string NumberToText(string valueExpression)
    {
        return $"{valueExpression}.ToString(System.Globalization.CultureInfo.InvariantCulture)";
    }

    /// <summary>
    /// Parses a number from text that <see cref="NumberToText"/> wrote:
    /// <c>{type}.Parse(text, NumberStyles.X, CultureInfo.InvariantCulture)</c> (issue #277). The styles are
    /// <c>Integer</c> for the integer types, <c>Float</c> for <c>float</c> and <c>double</c> (their round-trip text can
    /// have an exponent) and <c>AllowLeadingSign | AllowDecimalPoint</c> for <c>decimal</c> (its text never has an
    /// exponent, and <c>decimal.Parse("1E-300", NumberStyles.Float)</c> would silently read 0).
    /// None allows a group separator, because a write never emits one. A text such as <c>3,5</c> that an older
    /// version wrote in a comma culture therefore fails with a <see cref="FormatException"/>. With the default
    /// styles of <c>double.Parse</c> (<c>AllowThousands</c>) the same text would read as 35.
    /// </summary>
    /// <param name="typeKeyword">The C# keyword of the number type (for example <c>int</c>).</param>
    /// <param name="textExpression">The string expression to parse.</param>
    internal static string NumberFromText(string typeKeyword, string textExpression)
    {
        return $"{typeKeyword}.Parse({textExpression}, System.Globalization.NumberStyles.{NumberStyleNames(typeKeyword)}, System.Globalization.CultureInfo.InvariantCulture)";
    }
    /// <summary>
    /// The <c>NumberStyles</c> a number of the type is parsed with (see <see cref="NumberFromText"/>), as the text that
    /// follows <c>System.Globalization.NumberStyles.</c>.
    /// </summary>
    /// <param name="typeKeyword">The C# keyword of the number type (for example <c>int</c>).</param>
    private static string NumberStyleNames(string typeKeyword)
    {
        return typeKeyword switch
        {
            "float" or "double" => "Float",
            "decimal" => "AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint",
            _ => "Integer"
        };
    }

    /// <summary>
    /// The C# keyword of a number type name (keyword or <c>System.</c> name), or null when the name is not one of
    /// the eleven number types.
    /// </summary>
    /// <param name="baseType">The type name without a trailing <c>?</c>.</param>
    internal static string? NumberKeyword(string baseType)
    {
        return baseType switch
        {
            "int" or "System.Int32" => "int",
            "long" or "System.Int64" => "long",
            "double" or "System.Double" => "double",
            "float" or "System.Single" => "float",
            "decimal" or "System.Decimal" => "decimal",
            "ulong" or "System.UInt64" => "ulong",
            "uint" or "System.UInt32" => "uint",
            "ushort" or "System.UInt16" => "ushort",
            "byte" or "System.Byte" => "byte",
            "sbyte" or "System.SByte" => "sbyte",
            "short" or "System.Int16" => "short",
            _ => null
        };
    }

    /// <summary>
    /// Whether a type name, without its nullable marker, is one of the eleven number types that the attribute
    /// value form writes (both the keyword and the <c>System.</c> spelling).
    /// </summary>
    /// <param name="baseType">The type name without a trailing <c>?</c>.</param>
    internal static bool IsNumber(string baseType)
    {
        return baseType is "int" or "System.Int32" or "long" or "System.Int64"
            or "double" or "System.Double" or "float" or "System.Single"
            or "decimal" or "System.Decimal" or "ulong" or "System.UInt64"
            or "uint" or "System.UInt32" or "ushort" or "System.UInt16"
            or "byte" or "System.Byte" or "sbyte" or "System.SByte"
            or "short" or "System.Int16";
    }

    /// <summary>The text of a <see cref="bool"/> parsed from text: <c>bool.Parse(text)</c>.</summary>
    /// <param name="textExpression">The string expression to parse.</param>
    internal static string BoolFromText(string textExpression)
    {
        return $"bool.Parse({textExpression})";
    }

    /// <summary>The text of a <see cref="Guid"/>: <c>ToString()</c>.</summary>
    /// <param name="valueExpression">The expression of the value.</param>
    internal static string GuidToText(string valueExpression)
    {
        return $"{valueExpression}.ToString()";
    }

    /// <summary>Parses a <see cref="Guid"/> from text: <c>Guid.Parse(text)</c>.</summary>
    /// <param name="textExpression">The string expression to parse.</param>
    internal static string GuidFromText(string textExpression)
    {
        return $"Guid.Parse({textExpression})";
    }

    /// <summary>The text of a <c>Ulid</c>: <c>ToString()</c>.</summary>
    /// <param name="valueExpression">The expression of the value.</param>
    internal static string UlidToText(string valueExpression)
    {
        return $"{valueExpression}.ToString()";
    }

    /// <summary>Parses a <c>Ulid</c> from text: <c>Ulid.Parse(text)</c>.</summary>
    /// <param name="textExpression">The string expression to parse.</param>
    internal static string UlidFromText(string textExpression)
    {
        return $"Ulid.Parse({textExpression})";
    }

    /// <summary>The text of an enum value (its name): <c>ToString()</c>.</summary>
    /// <param name="valueExpression">The expression of the value.</param>
    internal static string EnumToText(string valueExpression)
    {
        return $"{valueExpression}.ToString()";
    }

    /// <summary>Parses an enum value from its name: <c>Enum.Parse&lt;T&gt;(text)</c>.</summary>
    /// <param name="enumType">The enum type name without a nullable marker.</param>
    /// <param name="textExpression">The string expression to parse.</param>
    internal static string EnumFromText(string enumType, string textExpression)
    {
        return $"Enum.Parse<{enumType}>({textExpression})";
    }

    /// <summary>
    /// The text of any type that has no conversion of its own at the site: <c>ToString()</c>.
    /// </summary>
    /// <param name="valueExpression">The expression of the value.</param>
    internal static string ToStringText(string valueExpression)
    {
        return $"{valueExpression}.ToString()";
    }

    /// <summary>
    /// Parses a type that has no conversion of its own at the site, on the assumption that it has a
    /// <c>Parse(string)</c> method: <c>{type}.Parse(text)</c>. For an enum the result does not compile.
    /// </summary>
    /// <param name="typeName">The type name without a nullable marker.</param>
    /// <param name="textExpression">The string expression to parse.</param>
    internal static string ParseFromText(string typeName, string textExpression)
    {
        return $"{typeName}.Parse({textExpression})";
    }

    // ---- Numbers, bool, Guid, Ulid, enums, string and byte[]: attribute value form ----------------------------

    /// <summary>The <c>AttributeValue</c> that stores a number as <c>N</c>.</summary>
    /// <param name="valueExpression">The expression of the number (already unwrapped from a nullable).</param>
    internal static string NumberAttributeValueWrite(string valueExpression)
    {
        return $"new AttributeValue {{ N = {NumberToText(valueExpression)} }}";
    }

    /// <summary>
    /// Reads a number from the <c>N</c> of an <c>AttributeValue</c>. The caller selects the type keyword.
    /// </summary>
    /// <param name="typeKeyword">The C# keyword of the number type.</param>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string NumberAttributeValueRead(string typeKeyword, string valueExpression)
    {
        return NumberFromText(typeKeyword, $"{valueExpression}.N");
    }

    /// <summary>The lambda that reads one number element of a list from the <c>N</c> of its <c>AttributeValue</c>.</summary>
    /// <param name="typeKeyword">The C# keyword of the number type.</param>
    internal static string NumberAttributeValueReadElement(string typeKeyword)
    {
        return $"x => {NumberFromText(typeKeyword, "x.N")}";
    }

    /// <summary>The lambda that writes one number of a number set (<c>NS</c>) as text.</summary>
    internal static string NumberSetWriteElement()
    {
        return $"x => {NumberToText("x")}";
    }

    /// <summary>
    /// The lambda that reads one number of a number set (<c>NS</c>) from its text. A type without an arm (for
    /// example <c>sbyte</c>) falls back to the text itself, <c>x =&gt; x</c>.
    /// </summary>
    /// <param name="numericType">The element type name, as keyword or <c>System.</c> name.</param>
    internal static string NumberSetReadElement(string numericType)
    {
        return numericType switch
        {
            "int" or "System.Int32" => $"x => {NumberFromText("int", "x")}",
            "long" or "System.Int64" => $"x => {NumberFromText("long", "x")}",
            "double" or "System.Double" => $"x => {NumberFromText("double", "x")}",
            "float" or "System.Single" => $"x => {NumberFromText("float", "x")}",
            "decimal" or "System.Decimal" => $"x => {NumberFromText("decimal", "x")}",
            "byte" or "System.Byte" => $"x => {NumberFromText("byte", "x")}",
            "short" or "System.Int16" => $"x => {NumberFromText("short", "x")}",
            "uint" or "System.UInt32" => $"x => {NumberFromText("uint", "x")}",
            "ulong" or "System.UInt64" => $"x => {NumberFromText("ulong", "x")}",
            "ushort" or "System.UInt16" => $"x => {NumberFromText("ushort", "x")}",
            _ => "x => x" // fallback to string
        };
    }

    /// <summary>
    /// The <c>AttributeValue</c> that stores a number with a format string as <c>S</c>, formatted in the
    /// invariant culture.
    /// </summary>
    /// <param name="valueExpression">The expression of the number (already unwrapped from a nullable).</param>
    /// <param name="format">The declared format string.</param>
    internal static string NumberFormattedAttributeValueWrite(string valueExpression, string format)
    {
        return $"new AttributeValue {{ S = {NumberFormattedText(valueExpression, format)} }}";
    }

    /// <summary>
    /// A number with a format string as text, formatted in the invariant culture (the right side of
    /// <c>var formatted = ...</c> in the formatted write block).
    /// </summary>
    /// <param name="valueExpression">The expression of the number.</param>
    /// <param name="format">The declared format string.</param>
    internal static string NumberFormattedText(string valueExpression, string format)
    {
        return InvariantFormattedText(valueExpression, format);
    }

    /// <summary>
    /// <c>ToString(format, InvariantCulture)</c> of a value: the text of a value with a format string.
    /// </summary>
    private static string InvariantFormattedText(string valueExpression, string format)
    {
        return $"{valueExpression}.ToString({StringLiteral(format)}, System.Globalization.CultureInfo.InvariantCulture)";
    }

    /// <summary>
    /// A value of any other type with a format string as text, through <c>IFormattable</c> in the invariant
    /// culture. A type that is not <c>IFormattable</c> (for example <c>bool</c>) does not compile.
    /// </summary>
    /// <param name="valueExpression">The expression of the value.</param>
    /// <param name="format">The declared format string.</param>
    internal static string FormattableText(string valueExpression, string format)
    {
        return $"((IFormattable){valueExpression}).ToString({StringLiteral(format)}, System.Globalization.CultureInfo.InvariantCulture)";
    }

    /// <summary>
    /// The condition of the <c>if</c> that reads a number stored with a format string: the text is parsed in
    /// the invariant culture with <c>NumberStyles.Any</c> and the parsed value is <c>out var parsed</c>.
    /// </summary>
    /// <param name="typeKeyword">The C# keyword of the number type.</param>
    /// <param name="variableName">The name of the <c>AttributeValue</c> variable (its <c>S</c> member is parsed).</param>
    internal static string NumberFormattedTryParse(string typeKeyword, string variableName)
    {
        return NumberFormattedTryParseText(typeKeyword, $"{variableName}.S", "parsed");
    }

    /// <summary>
    /// The noun phrase that the error text of a formatted number read uses after "Ensure the stored value is":
    /// what the stored text must be for the number type.
    /// </summary>
    /// <param name="typeKeyword">The C# keyword of the number type (see <see cref="NumberKeyword"/>).</param>
    internal static string NumberFormattedParseDescription(string typeKeyword)
    {
        return typeKeyword switch
        {
            "int" => "a valid integer",
            "long" => "a valid long integer",
            "double" => "a valid double-precision number",
            "float" => "a valid single-precision number",
            "decimal" => "a valid decimal number",
            "short" => "a valid short integer",
            "ushort" => "a valid unsigned short integer",
            "uint" => "a valid unsigned integer",
            "ulong" => "a valid unsigned long integer",
            "byte" => "a valid unsigned byte",
            "sbyte" => "a valid signed byte",
            _ => $"a valid {typeKeyword} value"
        };
    }

    private static string NumberFormattedTryParseText(string typeKeyword, string textExpression, string outVariable)
    {
        return $"{typeKeyword}.TryParse({textExpression}, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var {outVariable})";
    }

    /// <summary>
    /// The value assigned by the formatted read block for a type that has no format parse of its own: the
    /// stored text.
    /// </summary>
    /// <param name="variableName">The name of the <c>AttributeValue</c> variable.</param>
    internal static string FormattedReadFallback(string variableName)
    {
        return $"{variableName}.S";
    }

    /// <summary>The <c>AttributeValue</c> that stores a <see cref="bool"/> as <c>BOOL</c>.</summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string BoolAttributeValueWrite(string valueExpression)
    {
        return $"new AttributeValue {{ BOOL = {valueExpression} }}";
    }

    /// <summary>
    /// Reads a <see cref="bool"/> from the <c>BOOL</c> of an <c>AttributeValue</c>. A missing value is
    /// <c>false</c> unless the property is nullable, in which case it stays <c>null</c>.
    /// </summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    /// <param name="isNullable">Whether the property is nullable.</param>
    internal static string BoolAttributeValueRead(string valueExpression, bool isNullable)
    {
        return isNullable ? $"{valueExpression}.BOOL" : $"{valueExpression}.BOOL ?? false";
    }

    /// <summary>The lambda that reads one <see cref="bool"/> element of a list. A missing value is <c>false</c>.</summary>
    internal static string BoolAttributeValueReadElement()
    {
        return "x => x.BOOL ?? false";
    }

    /// <summary>The <c>AttributeValue</c> that stores a <see cref="Guid"/> as <c>S</c>.</summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string GuidAttributeValueWrite(string valueExpression)
    {
        return $"new AttributeValue {{ S = {GuidToText(valueExpression)} }}";
    }

    /// <summary>Reads a <see cref="Guid"/> from the <c>S</c> of an <c>AttributeValue</c>.</summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string GuidAttributeValueRead(string valueExpression)
    {
        return GuidFromText($"{valueExpression}.S");
    }

    /// <summary>The lambda that reads one <see cref="Guid"/> element of a list.</summary>
    internal static string GuidAttributeValueReadElement()
    {
        return $"x => {GuidFromText("x.S")}";
    }

    /// <summary>The <c>AttributeValue</c> that stores a <c>Ulid</c> as <c>S</c>.</summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string UlidAttributeValueWrite(string valueExpression)
    {
        return $"new AttributeValue {{ S = {UlidToText(valueExpression)} }}";
    }

    /// <summary>Reads a <c>Ulid</c> from the <c>S</c> of an <c>AttributeValue</c>.</summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string UlidAttributeValueRead(string valueExpression)
    {
        return UlidFromText($"{valueExpression}.S");
    }

    /// <summary>The lambda that reads one <c>Ulid</c> element of a list.</summary>
    internal static string UlidAttributeValueReadElement()
    {
        return $"x => {UlidFromText("x.S")}";
    }

    /// <summary>
    /// The <c>AttributeValue</c> that stores one enum element of a list as its name. The element is never null, so there
    /// is no null check (it would be CS0472).
    /// </summary>
    internal static string EnumAttributeValueWriteElement()
    {
        return EnumAttributeValueWrite("x");
    }
    /// <summary>The <c>AttributeValue</c> that stores an enum as its name in <c>S</c>.</summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string EnumAttributeValueWrite(string valueExpression)
    {
        return $"new AttributeValue {{ S = {EnumToText(valueExpression)} }}";
    }

    /// <summary>
    /// The <c>AttributeValue</c> that stores an enum with a format string as <c>S</c>, formatted in the
    /// invariant culture (for example <c>D</c> for the number).
    /// </summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    /// <param name="format">The declared format string.</param>
    internal static string EnumFormattedAttributeValueWrite(string valueExpression, string format)
    {
        return $"new AttributeValue {{ S = {EnumFormattedText(valueExpression, format)} }}";
    }

    /// <summary>
    /// An enum with a format string as text (<c>D</c>: the number, <c>G</c>: the name, <c>F</c>: the name or the flag names).
    /// </summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    /// <param name="format">The declared format string.</param>
    internal static string EnumFormattedText(string valueExpression, string format)
    {
        // Enum.ToString(string, IFormatProvider) is obsolete (CS0618) and an enum has no culture: the format alone is used
        return $"{valueExpression}.ToString({StringLiteral(format)})";
    }

    /// <summary>
    /// Reads an enum from the name in the <c>S</c> of an <c>AttributeValue</c>. A type that no other arm of the
    /// reader handles is read this way too (it matches the write, which stores an unknown type with
    /// <c>ToString()</c>).
    /// </summary>
    /// <param name="enumType">The enum type name without a nullable marker.</param>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string EnumAttributeValueRead(string enumType, string valueExpression)
    {
        return EnumFromText(enumType, $"{valueExpression}.S");
    }
    /// <summary>
    /// Reads an enum that was stored with a format string (issue #248). The formats <c>G</c> (the name), <c>F</c> (the
    /// name, or the flag names) and <c>D</c> (the number) are all read by <c>Enum.Parse</c>, which accepts a name, a number
    /// and a list of flag names. Any other format is rejected by DYNDB138, because it cannot be reversed.
    /// </summary>
    /// <param name="enumType">The enum type name without a nullable marker.</param>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string EnumFormattedAttributeValueRead(string enumType, string valueExpression)
    {
        return EnumFromText(enumType, $"{valueExpression}.S");
    }

    /// <summary>
    /// The <c>AttributeValue</c> that stores a type with no arm of its own as <c>S</c>, through <c>ToString()</c>.
    /// </summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string DefaultAttributeValueWrite(string valueExpression)
    {
        return $"new AttributeValue {{ S = {ToStringText(valueExpression)} }}";
    }

    /// <summary>
    /// The <c>AttributeValue</c> that stores one element of a list whose type has no arm of its own: the
    /// <c>ToString()</c> of the element, or an empty string for a null element.
    /// </summary>
    internal static string DefaultAttributeValueWriteElement()
    {
        return $"new AttributeValue {{ S = x != null ? {ToStringText("x")} : string.Empty }}";
    }

    /// <summary>
    /// Whether a type has no text format that the mapper applies and reads back: <c>string</c>, <c>Guid</c>,
    /// <c>Ulid</c>, <c>bool</c> and <c>byte[]</c>. A <c>Format</c> on a property of such a type is error DYNDB145
    /// (<see cref="Analysis.PropertyShapeValidator"/>): the formatted write casts the value to <c>IFormattable</c>,
    /// which these types are not, and the formatted read assigns text to the property (GitHub issues #340 and #362).
    /// <c>char</c> and <c>TimeSpan</c> are DYNDB128 and an enum with a format that cannot be reversed is DYNDB138.
    /// </summary>
    /// <param name="baseType">The type name without a nullable marker (<see cref="PropertyMappingEmitter.GetBaseType"/>).</param>
    internal static bool HasNoFormat(string baseType)
    {
        return baseType is "string" or "System.String" or "String"
            or "Guid" or "System.Guid"
            or "Ulid" or "System.Ulid"
            or "bool" or "System.Boolean" or "Boolean"
            or "byte[]" or "System.Byte[]";
    }

    /// <summary>
    /// The <c>AttributeValue</c> that stores a value of a type that has a format string but no format of its
    /// own (<c>bool</c>, <c>Guid</c>, <c>char</c>, <c>TimeSpan</c> and others): the format is ignored.
    /// </summary>
    /// <param name="valueExpression">The expression of the value.</param>
    internal static string FormatIgnoredAttributeValueWrite(string valueExpression)
    {
        return $"new AttributeValue {{ S = {ToStringText(valueExpression)} }}";
    }

    /// <summary>The <c>AttributeValue</c> that stores a string as <c>S</c>.</summary>
    /// <param name="valueExpression">The expression of the string.</param>
    internal static string StringAttributeValueWrite(string valueExpression)
    {
        return $"new AttributeValue {{ S = {valueExpression} }}";
    }

    /// <summary>Reads a string from the <c>S</c> of an <c>AttributeValue</c>.</summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string StringAttributeValueRead(string valueExpression)
    {
        return $"{valueExpression}.S";
    }

    /// <summary>
    /// The lambda that reads one string element of a list from the <c>S</c> of its <c>AttributeValue</c>. A type
    /// with no arm of its own is read as that string.
    /// </summary>
    internal static string StringAttributeValueReadElement()
    {
        return "x => x.S";
    }

    /// <summary>The <c>AttributeValue</c> that stores a <c>byte[]</c> as <c>B</c>.</summary>
    /// <param name="valueExpression">The expression of the array.</param>
    internal static string ByteArrayAttributeValueWrite(string valueExpression)
    {
        return $"new AttributeValue {{ B = new System.IO.MemoryStream({valueExpression}) }}";
    }

    /// <summary>The <c>AttributeValue</c> that stores one <c>byte[]</c> element of a list as <c>B</c>.</summary>
    internal static string ByteArrayAttributeValueWriteElement()
    {
        return "new AttributeValue { B = new MemoryStream(x) }";
    }

    /// <summary>Reads a <c>byte[]</c> from the <c>B</c> of an <c>AttributeValue</c>.</summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string ByteArrayAttributeValueRead(string valueExpression)
    {
        return $"{valueExpression}.B.ToArray()";
    }

    /// <summary>The lambda that reads one <c>byte[]</c> element of a list from the <c>B</c> of its <c>AttributeValue</c>.</summary>
    internal static string ByteArrayAttributeValueReadElement()
    {
        return "x => x.B.ToArray()";
    }

    /// <summary>
    /// The example formats that the generated error message of a failed format string names for a type.
    /// </summary>
    /// <param name="baseType">The type name without a nullable marker.</param>
    internal static string FormattedWriteExamples(string baseType)
    {
        return baseType switch
        {
            "DateTimeOffset" or "System.DateTimeOffset" => DateTimeOffsetFormatExamples,
            "DateOnly" or "System.DateOnly" => "'o' (ISO 8601), 'yyyy-MM-dd' (ISO date), 'MM/dd/yyyy' (US format), 'd' (short date)",
            "TimeOnly" or "System.TimeOnly" => "'o' (ISO 8601), 'HH:mm:ss' (24-hour), 'h:mm tt' (12-hour with AM/PM), 't' (short time)",
            "decimal" or "System.Decimal" => "'F2' (2 decimal places), 'F4' (4 decimal places), 'N2' (with thousand separators)",
            "double" or "System.Double" or "float" or "System.Single" => "'F2' (2 decimal places), 'E' (scientific notation), 'G' (general)",
            "int" or "System.Int32" or "long" or "System.Int64" => "'D5' (zero-padded to 5 digits), 'N0' (with thousand separators), 'X' (hexadecimal)",
            _ => "'G' (general format)"
        };
    }

    // ---- Numbers, bool, Guid, Ulid and enums: encrypted text form ---------------------------------------------

    /// <summary>
    /// The plaintext of an encrypted property that is not a string or a <see cref="TimeSpan"/>. A number is its
    /// invariant text (<see cref="NumberToText"/>), <see cref="DateTime"/>, <see cref="DateTimeOffset"/>,
    /// <see cref="DateOnly"/> and <see cref="TimeOnly"/> are <c>ToString("O", InvariantCulture)</c>
    /// (<see cref="RoundtripEncryptedTextWrite"/>, issues #277 and #305), and <c>bool</c>, <c>Guid</c>, <c>Ulid</c>,
    /// <c>char</c> and enums are <c>ToString()</c>.
    /// </summary>
    /// <param name="propertyAccess">The expression of the property value.</param>
    /// <param name="baseType">The property type name without a nullable marker.</param>
    internal static string EncryptedTextWriteDefault(string propertyAccess, string baseType)
    {
        if (IsNumber(baseType))
        {
            return NumberToText(propertyAccess);
        }

        if (IsRoundtripDateOrTime(baseType))
        {
            return RoundtripEncryptedTextWrite(propertyAccess);
        }

        return ToStringText(propertyAccess);
    }

    private static bool IsRoundtripDateOrTime(string baseType)
    {
        return IsDateTime(baseType)
            || baseType is "DateTimeOffset" or "System.DateTimeOffset"
                or "DateOnly" or "System.DateOnly"
                or "TimeOnly" or "System.TimeOnly";
    }

    private static bool TakesInvariantEncryptedText(string baseType)
    {
        return IsNumber(baseType) || IsRoundtripDateOrTime(baseType);
    }

    // ---- Stream form -----------------------------------------------------------------------------------------

    /// <summary>
    /// Reads a number of a DynamoDB stream record from its <c>N</c> text, in the invariant culture, like the entity
    /// mapper does (issue #277). Every one of the eleven number types has an arm (issue #292: before, the types
    /// <c>sbyte</c>, <c>ushort</c>, <c>uint</c> and <c>ulong</c> were read as JSON text from an <c>S</c> attribute).
    /// </summary>
    /// <param name="type">The type name (keyword, CLR name or <c>System.</c> name).</param>
    /// <param name="value">The string expression to parse.</param>
    internal static string StreamNumberRead(string type, string value)
    {
        var keyword = NumberKeyword(type) ?? type switch
        {
            "Int32" => "int",
            "Int64" => "long",
            "Decimal" => "decimal",
            "Double" => "double",
            "Single" => "float",
            "Int16" => "short",
            "Byte" => "byte",
            "SByte" => "sbyte",
            "UInt16" => "ushort",
            "UInt32" => "uint",
            "UInt64" => "ulong",
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "Not one of the eleven number types.")
        };
        return NumberFromText(keyword, value);
    }

    /// <summary>Reads a <see cref="bool"/> of a DynamoDB stream record from a <c>BOOL</c> that has a value.</summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string StreamBoolRead(string valueExpression)
    {
        return $"{valueExpression}.BOOL.Value";
    }

    /// <summary>
    /// Whether the stream mapper reads a property of this type as a single value: a number, <c>bool</c>,
    /// <c>string</c>, <c>byte[]</c>, <c>DateTime</c>, <c>DateTimeOffset</c>, <c>DateOnly</c>, <c>TimeOnly</c>,
    /// <c>TimeSpan</c>, <c>char</c>, <c>Guid</c>, <c>Ulid</c> or an enum. Every other type is reported by the
    /// generator (<c>DYNDB131</c>) and not read.
    /// </summary>
    /// <param name="baseType">The type name without a nullable marker.</param>
    /// <param name="isEnum">Whether the type is an enum, from semantic analysis.</param>
    internal static bool IsStreamScalar(string baseType, bool isEnum)
    {
        return isEnum
            || IsNumber(baseType)
            || IsDateTime(baseType)
            || baseType is "string" or "System.String"
                or "bool" or "System.Boolean"
                or "byte[]" or "System.Byte[]"
                or "DateTimeOffset" or "System.DateTimeOffset"
                or "DateOnly" or "System.DateOnly"
                or "TimeOnly" or "System.TimeOnly"
                or "TimeSpan" or "System.TimeSpan"
                or "char" or "System.Char"
                or "Guid" or "System.Guid"
                or "Ulid" or "System.Ulid";
    }

    /// <summary>
    /// The member of a Lambda <c>AttributeValue</c> that holds a stream property: <c>N</c> for a number and a
    /// <c>TimeSpan</c> (its tick count), <c>BOOL</c> for a <c>bool</c>, <c>B</c> for a <c>byte[]</c> and <c>S</c>
    /// for every other type. A property that has a format string and a type with a format parse is stored as
    /// formatted text in <c>S</c>.
    /// </summary>
    /// <param name="baseType">The type name without a nullable marker.</param>
    /// <param name="hasFormat">Whether the property declares a format string.</param>
    internal static string StreamAttributeMember(string baseType, bool hasFormat)
    {
        if (hasFormat && StreamFormattedTryParse(baseType, "v", "f", null) != null)
        {
            return "S";
        }

        if (IsNumber(baseType) || baseType is "TimeSpan" or "System.TimeSpan")
        {
            return "N";
        }

        if (baseType is "bool" or "System.Boolean")
        {
            return "BOOL";
        }

        return baseType is "byte[]" or "System.Byte[]" ? "B" : "S";
    }

    /// <summary>
    /// Reads a property of a DynamoDB stream record that has no format string: the conversion of its type from
    /// the <c>S</c>, <c>N</c>, <c>B</c> or <c>BOOL</c> member of the Lambda <c>AttributeValue</c>
    /// (<see cref="StreamAttributeMember"/>). The expression is the one the entity mapper reads the same
    /// attribute with, except for a <c>bool</c> (the caller checked that <c>BOOL</c> has a value) and a number
    /// (<see cref="StreamNumberRead"/>).
    /// </summary>
    /// <param name="propertyType">The property type name as written, with a trailing <c>?</c> for a nullable.</param>
    /// <param name="isEnum">Whether the type is an enum, from semantic analysis.</param>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null.</param>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string StreamAttributeValueRead(string propertyType, bool isEnum, DateTimeKind? kind, string valueExpression)
    {
        var baseType = PropertyMappingEmitter.GetBaseType(propertyType);
        if (NumberKeyword(baseType) is { } keyword)
        {
            return StreamNumberRead(keyword, $"{valueExpression}.N");
        }

        return baseType switch
        {
            "bool" or "System.Boolean" => StreamBoolRead(valueExpression),
            "char" or "System.Char" => StreamCharRead(valueExpression),
            "TimeSpan" or "System.TimeSpan" => StreamTimeSpanRead($"{valueExpression}.N"),
            "string" or "System.String" => StringAttributeValueRead(valueExpression),
            _ => AttributeValueRead(propertyType, isEnum, false, kind, valueExpression)
        };
    }

    /// <summary>
    /// The condition of the <c>if</c> that reads a stream property that has a format string: the text of its
    /// <c>S</c> is parsed in the invariant culture with the declared format and the value is <c>out var parsed</c>.
    /// A <c>DateTime</c>, <c>DateTimeOffset</c>, <c>DateOnly</c>, <c>TimeOnly</c> and the eleven number types have
    /// a format parse. Null for every other type.
    /// </summary>
    /// <param name="baseType">The type name without a nullable marker.</param>
    /// <param name="variableName">The name of the <c>AttributeValue</c> variable (its <c>S</c> member is parsed).</param>
    /// <param name="format">The declared format string.</param>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null (used by <c>DateTime</c>).</param>
    internal static string? StreamFormattedTryParse(string baseType, string variableName, string format, DateTimeKind? kind)
    {
        if (IsDateTime(baseType))
        {
            return DateTimeFormattedTryParse(variableName, format, kind);
        }

        if (baseType is "DateTimeOffset" or "System.DateTimeOffset")
        {
            return DateTimeOffsetFormattedTryParse(variableName, format);
        }

        if (baseType is "DateOnly" or "System.DateOnly")
        {
            return DateOnlyFormattedTryParse(variableName, format);
        }

        if (baseType is "TimeOnly" or "System.TimeOnly")
        {
            return TimeOnlyFormattedTryParse(variableName, format);
        }

        return NumberKeyword(baseType) is { } keyword ? NumberFormattedTryParse(keyword, variableName) : null;
    }

    /// <summary>
    /// The value that the stream mapper assigns after <see cref="StreamFormattedTryParse"/> succeeded: <c>parsed</c>,
    /// with the declared kind applied for a <c>DateTime</c>.
    /// </summary>
    /// <param name="baseType">The type name without a nullable marker.</param>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null.</param>
    internal static string StreamFormattedParsedValue(string baseType, DateTimeKind? kind)
    {
        return IsDateTime(baseType) ? DateTimeFormattedParsedValue(kind) : "parsed";
    }

    /// <summary>
    /// The lambda that reads one element of a list property of a stream record: the lambda of the entity mapper
    /// (<see cref="AttributeValueReadElement"/>), with the declared kind and format of the property for a
    /// <c>DateTime</c> element, or null when the element type has no arm (an enum, a nested type, a nullable value type).
    /// </summary>
    /// <param name="elementType">The element type name.</param>
    /// <param name="kind">The declared <c>DateTimeKind</c> of the property (used by <c>DateTime</c>), or null.</param>
    /// <param name="format">The declared format string of the property (used by <c>DateTime</c>), or null or empty.</param>
    internal static string? StreamListElementRead(string elementType, DateTimeKind? kind = null, string? format = null)
    {
        var baseType = PropertyMappingEmitter.GetBaseType(elementType);
        var isNullableValue = elementType.EndsWith("?", StringComparison.Ordinal)
            && baseType is not ("string" or "System.String" or "byte[]" or "System.Byte[]");
        if (isNullableValue || !IsStreamScalar(baseType, false))
        {
            return null;
        }

        return AttributeValueReadElement(baseType, kind, format);
    }

    /// <summary>
    /// The lambda that reads one number of a number set (<c>NS</c>) of a stream record, for each of the eleven
    /// number types (the entity mapper has no arm for <c>sbyte</c>), in the invariant culture.
    /// </summary>
    /// <param name="numericType">The element type name, as keyword or <c>System.</c> name.</param>
    internal static string StreamNumberSetReadElement(string numericType)
    {
        return $"x => {StreamNumberRead(numericType, "x")}";
    }

    /// <summary>
    /// The <c>DateTime</c> of the Unix epoch, the declaration that the TTL read of a <c>DateTime</c> adds
    /// <c>seconds</c> to (<see cref="TtlDateTimeRead"/>).
    /// </summary>
    internal static string TtlEpochDeclaration()
    {
        return "var epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);";
    }

    // ---- Keys-only projection form -----------------------------------------------------------------------------

    /// <summary>
    /// Reads a <c>string</c> key of a keys-only projection from the <c>S</c> of its <c>AttributeValue</c>, or an
    /// empty string (the record property is not nullable).
    /// </summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string KeysOnlyStringRead(string valueExpression)
    {
        return $"{valueExpression}.S ?? string.Empty";
    }

    // ---- DateTimeOffset, DateOnly, TimeOnly, TimeSpan and char: text primitives -------------------------------
    // Every form that converts one of these types to or from text goes through one of these methods.

    /// <summary>
    /// The text of a <see cref="DateTimeOffset"/> in the attribute value form: <c>ToString("O")</c> (the
    /// <c>"O"</c> format does not depend on the culture, so the call has no culture argument). The key text form does not use it (it writes the UTC instant,
    /// <see cref="DateTimeOffsetKeyTextWrite"/>, issue #304).
    /// </summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string DateTimeOffsetToText(string valueExpression)
    {
        return $"{valueExpression}.ToString(\"O\")";
    }

    /// <summary>
    /// Parses a <see cref="DateTimeOffset"/> that the attribute value form stored:
    /// <c>DateTimeOffset.Parse(text, CultureInfo.InvariantCulture)</c> (issue #305). The text is
    /// <see cref="DateTimeOffsetToText"/> (<c>"O"</c>, invariant), so the current culture and its calendar play no part.
    /// </summary>
    /// <param name="textExpression">The string expression to parse.</param>
    internal static string DateTimeOffsetFromText(string textExpression)
    {
        return $"DateTimeOffset.Parse({textExpression}, System.Globalization.CultureInfo.InvariantCulture)";
    }

    /// <summary>
    /// Parses a <see cref="DateTimeOffset"/> from a component of a key string. Without a format specifier the text
    /// is <see cref="DateTimeOffsetKeyTextWrite"/>, the UTC instant, and is read with <c>ParseExact</c> in the
    /// invariant culture as offset +00:00. A text of the old culture form fails with a <see cref="FormatException"/>.
    /// A component with a format specifier (<c>{Created:O}</c>) is read with
    /// <c>DateTimeOffset.ParseExact(text, specifier, InvariantCulture)</c>, which keeps the offset of the text.
    /// </summary>
    /// <param name="textExpression">The string expression to parse.</param>
    /// <param name="specifier">The format specifier of the placeholder of the component, or <c>null</c> when it has none.</param>
    internal static string DateTimeOffsetKeyTextRead(string textExpression, string? specifier = null)
    {
        return specifier != null
            ? $"DateTimeOffset.ParseExact({textExpression}, {SpecifierLiteral(specifier)}, System.Globalization.CultureInfo.InvariantCulture)"
            : $"DateTimeOffset.ParseExact({textExpression}, \"{KeyTextDateTimeParseFormat}\", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal)";
    }


    /// <summary>The text of a <see cref="DateOnly"/>: <c>ToString("O")</c> in the invariant culture.</summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string DateOnlyToText(string valueExpression)
    {
        return $"{valueExpression}.ToString(\"O\", System.Globalization.CultureInfo.InvariantCulture)";
    }

    /// <summary>Parses a <see cref="DateOnly"/> that <see cref="DateOnlyToText"/> wrote: <c>ParseExact(text, "O")</c> in the invariant culture.</summary>
    /// <param name="textExpression">The string expression to parse.</param>
    internal static string DateOnlyFromText(string textExpression)
    {
        return $"DateOnly.ParseExact({textExpression}, \"O\", System.Globalization.CultureInfo.InvariantCulture)";
    }

    /// <summary>
    /// Parses a <see cref="DateOnly"/> from a component of a key string (issue #295). Without a format specifier
    /// the text is <see cref="DateOnlyToText"/> and is read with <c>ParseExact(text, "O", InvariantCulture)</c>, so a text
    /// of the old culture form (<c>12/25/2024</c>) fails with a <see cref="FormatException"/>. A component with a format
    /// specifier (<c>{Day:dd.MM.yyyy}</c>) is read with <c>DateOnly.ParseExact(text, specifier, InvariantCulture)</c>.
    /// </summary>
    /// <param name="textExpression">The string expression to parse.</param>
    /// <param name="specifier">The format specifier of the placeholder of the component, or <c>null</c> when it has none.</param>
    internal static string DateOnlyKeyTextRead(string textExpression, string? specifier = null)
    {
        return specifier != null
            ? $"DateOnly.ParseExact({textExpression}, {SpecifierLiteral(specifier)}, System.Globalization.CultureInfo.InvariantCulture)"
            : DateOnlyFromText(textExpression);
    }

    /// <summary>The text of a <see cref="TimeOnly"/>: <c>ToString("O")</c> in the invariant culture.</summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string TimeOnlyToText(string valueExpression)
    {
        return $"{valueExpression}.ToString(\"O\", System.Globalization.CultureInfo.InvariantCulture)";
    }

    /// <summary>Parses a <see cref="TimeOnly"/> that <see cref="TimeOnlyToText"/> wrote: <c>ParseExact(text, "O")</c> in the invariant culture.</summary>
    /// <param name="textExpression">The string expression to parse.</param>
    internal static string TimeOnlyFromText(string textExpression)
    {
        return $"TimeOnly.ParseExact({textExpression}, \"O\", System.Globalization.CultureInfo.InvariantCulture)";
    }

    /// <summary>
    /// Parses a <see cref="TimeOnly"/> from a component of a key string (issue #295). Without a format specifier
    /// the text is <see cref="TimeOnlyToText"/> and is read with <c>ParseExact(text, "O", InvariantCulture)</c>, so a text
    /// of the old culture form (<c>2:30 PM</c>, <c>14:30</c>) fails with a <see cref="FormatException"/>. A component with a
    /// format specifier (<c>{Time:HHmm}</c>) is read with <c>TimeOnly.ParseExact(text, specifier, InvariantCulture)</c>.
    /// </summary>
    /// <param name="textExpression">The string expression to parse.</param>
    /// <param name="specifier">The format specifier of the placeholder of the component, or <c>null</c> when it has none.</param>
    internal static string TimeOnlyKeyTextRead(string textExpression, string? specifier = null)
    {
        return specifier != null
            ? $"TimeOnly.ParseExact({textExpression}, {SpecifierLiteral(specifier)}, System.Globalization.CultureInfo.InvariantCulture)"
            : TimeOnlyFromText(textExpression);
    }

    /// <summary>
    /// The text of a <see cref="TimeSpan"/>: its tick count in the invariant culture. The attribute value, key text
    /// and encrypted text forms all store this text, so that a value reads back the same in every form.
    /// </summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable, unless <paramref name="conditionalAccess"/>).</param>
    /// <param name="conditionalAccess">Whether the value is a <c>TimeSpan?</c> that is read with <c>?.</c> (the key text of a nullable component).</param>
    internal static string TimeSpanToText(string valueExpression, bool conditionalAccess = false)
    {
        var access = conditionalAccess ? "?." : ".";
        return $"{valueExpression}{access}Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)";
    }

    /// <summary>Parses a <see cref="TimeSpan"/> from its tick count: <c>TimeSpan.FromTicks(long.Parse(text, InvariantCulture))</c>.</summary>
    /// <param name="textExpression">The string expression to parse.</param>
    internal static string TimeSpanFromText(string textExpression)
    {
        return $"TimeSpan.FromTicks(long.Parse({textExpression}, System.Globalization.CultureInfo.InvariantCulture))";
    }

    /// <summary>The text of a <see cref="char"/>: <c>ToString()</c>.</summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string CharToText(string valueExpression)
    {
        return $"{valueExpression}.ToString()";
    }

    /// <summary>Parses a <see cref="char"/> from a one-character text: <c>char.Parse(text)</c>.</summary>
    /// <param name="textExpression">The string expression to parse.</param>
    internal static string CharFromText(string textExpression)
    {
        return $"char.Parse({textExpression})";
    }

    // ---- DateTimeOffset, DateOnly, TimeOnly, TimeSpan and char: attribute value form -------------------------

    /// <summary>The <c>AttributeValue</c> that stores a <see cref="DateTimeOffset"/> as <c>S</c>. A declared kind is not applied.</summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string DateTimeOffsetAttributeValueWrite(string valueExpression)
    {
        return $"new AttributeValue {{ S = {DateTimeOffsetToText(valueExpression)} }}";
    }

    /// <summary>Reads a <see cref="DateTimeOffset"/> from the <c>S</c> of an <c>AttributeValue</c>.</summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string DateTimeOffsetAttributeValueRead(string valueExpression)
    {
        return DateTimeOffsetFromText($"{valueExpression}.S");
    }

    /// <summary>The lambda that reads one <see cref="DateTimeOffset"/> element of a list.</summary>
    internal static string DateTimeOffsetAttributeValueReadElement()
    {
        return $"x => {DateTimeOffsetFromText("x.S")}";
    }

    /// <summary>
    /// The <c>AttributeValue</c> that stores a <see cref="DateTimeOffset"/> with a format string as <c>S</c>,
    /// formatted in the invariant culture.
    /// </summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    /// <param name="format">The declared format string.</param>
    internal static string DateTimeOffsetFormattedAttributeValueWrite(string valueExpression, string format)
    {
        return $"new AttributeValue {{ S = {InvariantFormattedText(valueExpression, format)} }}";
    }

    /// <summary>
    /// A <see cref="DateTimeOffset"/> with a format string as text, formatted in the invariant culture (the right
    /// side of <c>var formatted = ...</c> in the formatted write block).
    /// </summary>
    /// <param name="valueExpression">The expression of the value.</param>
    /// <param name="format">The declared format string.</param>
    internal static string DateTimeOffsetFormattedText(string valueExpression, string format)
    {
        return InvariantFormattedText(valueExpression, format);
    }

    /// <summary>
    /// The condition of the <c>if</c> that reads a <see cref="DateTimeOffset"/> stored with a format string: the
    /// text is parsed in the invariant culture without styles and the parsed value is <c>out var parsed</c>.
    /// </summary>
    /// <param name="variableName">The name of the <c>AttributeValue</c> variable (its <c>S</c> member is parsed).</param>
    /// <param name="format">The declared format string.</param>
    internal static string DateTimeOffsetFormattedTryParse(string variableName, string format)
    {
        return FormattedDateTryParse("DateTimeOffset", variableName, format);
    }

    /// <summary>The <c>AttributeValue</c> that stores a <see cref="DateOnly"/> as <c>S</c>.</summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string DateOnlyAttributeValueWrite(string valueExpression)
    {
        return $"new AttributeValue {{ S = {DateOnlyToText(valueExpression)} }}";
    }

    /// <summary>Reads a <see cref="DateOnly"/> from the <c>S</c> of an <c>AttributeValue</c>.</summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string DateOnlyAttributeValueRead(string valueExpression)
    {
        return DateOnlyFromText($"{valueExpression}.S");
    }

    /// <summary>The lambda that reads one <see cref="DateOnly"/> element of a list.</summary>
    internal static string DateOnlyAttributeValueReadElement()
    {
        return $"x => {DateOnlyFromText("x.S")}";
    }

    /// <summary>
    /// The <c>AttributeValue</c> that stores a <see cref="DateOnly"/> with a format string as <c>S</c>, formatted
    /// in the invariant culture.
    /// </summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    /// <param name="format">The declared format string.</param>
    internal static string DateOnlyFormattedAttributeValueWrite(string valueExpression, string format)
    {
        return $"new AttributeValue {{ S = {InvariantFormattedText(valueExpression, format)} }}";
    }

    /// <summary>A <see cref="DateOnly"/> with a format string as text, formatted in the invariant culture.</summary>
    /// <param name="valueExpression">The expression of the value.</param>
    /// <param name="format">The declared format string.</param>
    internal static string DateOnlyFormattedText(string valueExpression, string format)
    {
        return InvariantFormattedText(valueExpression, format);
    }

    /// <summary>
    /// The condition of the <c>if</c> that reads a <see cref="DateOnly"/> stored with a format string (invariant
    /// culture, no styles, the parsed value is <c>out var parsed</c>).
    /// </summary>
    /// <param name="variableName">The name of the <c>AttributeValue</c> variable (its <c>S</c> member is parsed).</param>
    /// <param name="format">The declared format string.</param>
    internal static string DateOnlyFormattedTryParse(string variableName, string format)
    {
        return FormattedDateTryParse("DateOnly", variableName, format);
    }

    /// <summary>The <c>AttributeValue</c> that stores a <see cref="TimeOnly"/> as <c>S</c>.</summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string TimeOnlyAttributeValueWrite(string valueExpression)
    {
        return $"new AttributeValue {{ S = {TimeOnlyToText(valueExpression)} }}";
    }

    /// <summary>Reads a <see cref="TimeOnly"/> from the <c>S</c> of an <c>AttributeValue</c>.</summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string TimeOnlyAttributeValueRead(string valueExpression)
    {
        return TimeOnlyFromText($"{valueExpression}.S");
    }

    /// <summary>The lambda that reads one <see cref="TimeOnly"/> element of a list.</summary>
    internal static string TimeOnlyAttributeValueReadElement()
    {
        return $"x => {TimeOnlyFromText("x.S")}";
    }

    /// <summary>
    /// The <c>AttributeValue</c> that stores a <see cref="TimeOnly"/> with a format string as <c>S</c>, formatted
    /// in the invariant culture.
    /// </summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    /// <param name="format">The declared format string.</param>
    internal static string TimeOnlyFormattedAttributeValueWrite(string valueExpression, string format)
    {
        return $"new AttributeValue {{ S = {InvariantFormattedText(valueExpression, format)} }}";
    }

    /// <summary>A <see cref="TimeOnly"/> with a format string as text, formatted in the invariant culture.</summary>
    /// <param name="valueExpression">The expression of the value.</param>
    /// <param name="format">The declared format string.</param>
    internal static string TimeOnlyFormattedText(string valueExpression, string format)
    {
        return InvariantFormattedText(valueExpression, format);
    }

    /// <summary>
    /// The condition of the <c>if</c> that reads a <see cref="TimeOnly"/> stored with a format string (invariant
    /// culture, no styles, the parsed value is <c>out var parsed</c>).
    /// </summary>
    /// <param name="variableName">The name of the <c>AttributeValue</c> variable (its <c>S</c> member is parsed).</param>
    /// <param name="format">The declared format string.</param>
    internal static string TimeOnlyFormattedTryParse(string variableName, string format)
    {
        return FormattedDateTryParse("TimeOnly", variableName, format);
    }

    private static string FormattedDateTryParse(string typeName, string variableName, string format)
    {
        return FormattedDateTryParseText(typeName, $"{variableName}.S", format, "parsed");
    }

    private static string FormattedDateTryParseText(string typeName, string textExpression, string format, string outVariable)
    {
        return $"{typeName}.TryParseExact({textExpression}, {StringLiteral(format)}, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var {outVariable})";
    }

    /// <summary>The <c>AttributeValue</c> that stores a <see cref="TimeSpan"/> as its tick count in <c>N</c>.</summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string TimeSpanAttributeValueWrite(string valueExpression)
    {
        return $"new AttributeValue {{ N = {TimeSpanToText(valueExpression)} }}";
    }

    /// <summary>Reads a <see cref="TimeSpan"/> from the tick count in the <c>N</c> of an <c>AttributeValue</c>.</summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string TimeSpanAttributeValueRead(string valueExpression)
    {
        return TimeSpanFromText($"{valueExpression}.N");
    }

    /// <summary>The lambda that reads one <see cref="TimeSpan"/> element of a list.</summary>
    internal static string TimeSpanAttributeValueReadElement()
    {
        return $"x => {TimeSpanFromText("x.N")}";
    }

    /// <summary>The <c>AttributeValue</c> that stores a <see cref="char"/> as a one-character <c>S</c>.</summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string CharAttributeValueWrite(string valueExpression)
    {
        return $"new AttributeValue {{ S = {CharToText(valueExpression)} }}";
    }

    /// <summary>Reads a <see cref="char"/> from the <c>S</c> of an <c>AttributeValue</c>.</summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string CharAttributeValueRead(string valueExpression)
    {
        return CharFromText($"{valueExpression}.S");
    }

    /// <summary>The lambda that reads one <see cref="char"/> element of a list.</summary>
    internal static string CharAttributeValueReadElement()
    {
        return $"x => {CharFromText("x.S")}";
    }

    // ---- The attribute value dispatchers ---------------------------------------------------------------------
    // The arms of a dispatcher are the conversions above. A dispatcher keeps the type coverage and the spellings
    // of the site it replaces: the sites handle different sets of types and the differences are pinned by the
    // golden table.

    /// <summary>
    /// The <c>AttributeValue</c> expression that stores a property value: the conversion of the property type,
    /// with the declared kind and format string applied. A nullable value type is unwrapped with <c>.Value</c>.
    /// </summary>
    /// <param name="propertyType">The property type name as written, with a trailing <c>?</c> for a nullable.</param>
    /// <param name="isEnum">Whether the type is an enum, from semantic analysis.</param>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null.</param>
    /// <param name="format">The declared format string, or null or empty.</param>
    /// <param name="valueExpression">The expression of the property value.</param>
    /// <param name="check">
    /// The <c>Strict</c> run-time check of a <see cref="DateTime"/> property, or null (every other mode and every other type). It
    /// wraps the raw value, so the kind of the value is validated before the conversion of the declared kind (issue #330).
    /// </param>
    internal static string AttributeValueWrite(string propertyType, bool isEnum, DateTimeKind? kind, string? format, string valueExpression, DateTimeKindCheck? check = null)
    {
        var baseType = PropertyMappingEmitter.GetBaseType(propertyType);

        // For nullable value types (e.g., DateTime?, int?), we need to access .Value before calling ToString
        // Check if the property type contains "?" which indicates a nullable value type
        // Exclude string since it's a reference type and doesn't have .Value
        var isNullableValueType = propertyType.Contains("?") && baseType != "string";
        var actualValue = isNullableValueType ? $"{valueExpression}.Value" : valueExpression;

        // DateTime: the declared Kind and format string are applied here
        if (IsDateTime(baseType))
        {
            return DateTimeAttributeValueWrite(check != null ? check.Require(actualValue) : actualValue, kind, format);
        }

        // Handle format strings for other types
        if (!string.IsNullOrEmpty(format))
        {
            return FormattedAttributeValueWrite(baseType, isEnum, actualValue, format!);
        }

        return baseType switch
        {
            "string" => StringAttributeValueWrite(valueExpression),
            "int" or "System.Int32" => NumberAttributeValueWrite(actualValue),
            "long" or "System.Int64" => NumberAttributeValueWrite(actualValue),
            "double" or "System.Double" => NumberAttributeValueWrite(actualValue),
            "float" or "System.Single" => NumberAttributeValueWrite(actualValue),
            "decimal" or "System.Decimal" => NumberAttributeValueWrite(actualValue),
            "ulong" or "System.UInt64" => NumberAttributeValueWrite(actualValue),
            "uint" or "System.UInt32" => NumberAttributeValueWrite(actualValue),
            "ushort" or "System.UInt16" => NumberAttributeValueWrite(actualValue),
            "byte" or "System.Byte" => NumberAttributeValueWrite(actualValue),
            "sbyte" or "System.SByte" => NumberAttributeValueWrite(actualValue),
            "short" or "System.Int16" => NumberAttributeValueWrite(actualValue),
            "bool" or "System.Boolean" => BoolAttributeValueWrite(actualValue),
            "DateTimeOffset" or "System.DateTimeOffset" => DateTimeOffsetAttributeValueWrite(actualValue),
            "DateOnly" or "System.DateOnly" => DateOnlyAttributeValueWrite(actualValue),
            "TimeOnly" or "System.TimeOnly" => TimeOnlyAttributeValueWrite(actualValue),
            "TimeSpan" or "System.TimeSpan" => TimeSpanAttributeValueWrite(actualValue),
            "char" or "System.Char" => CharAttributeValueWrite(actualValue),
            "Guid" or "System.Guid" => GuidAttributeValueWrite(actualValue),
            "Ulid" or "System.Ulid" => UlidAttributeValueWrite(actualValue),
            "byte[]" or "System.Byte[]" => ByteArrayAttributeValueWrite(valueExpression),
            _ when isEnum => EnumAttributeValueWrite(actualValue),
            _ => DefaultAttributeValueWrite(actualValue)
        };
    }

    /// <summary>
    /// The <c>AttributeValue</c> expression that stores a property value that has a format string (the
    /// <c>DateTime</c> is handled before). A type without a format of its own ignores the format string.
    /// </summary>
    private static string FormattedAttributeValueWrite(string baseType, bool isEnum, string valueExpression, string format)
    {
        // For numeric types and other IFormattable types, apply format string
        if (baseType is "int" or "System.Int32" or "long" or "System.Int64" or
            "double" or "System.Double" or "float" or "System.Single" or
            "decimal" or "System.Decimal" or
            "ulong" or "System.UInt64" or "uint" or "System.UInt32" or
            "ushort" or "System.UInt16" or "byte" or "System.Byte" or
            "sbyte" or "System.SByte" or "short" or "System.Int16")
        {
            return NumberFormattedAttributeValueWrite(valueExpression, format);
        }

        // For DateTimeOffset with format
        if (baseType is "DateTimeOffset" or "System.DateTimeOffset")
        {
            return DateTimeOffsetFormattedAttributeValueWrite(valueExpression, format);
        }

        // For DateOnly with format
        if (baseType is "DateOnly" or "System.DateOnly")
        {
            return DateOnlyFormattedAttributeValueWrite(valueExpression, format);
        }

        // For TimeOnly with format
        if (baseType is "TimeOnly" or "System.TimeOnly")
        {
            return TimeOnlyFormattedAttributeValueWrite(valueExpression, format);
        }

        // For enum types with format (e.g., Format="D" for numeric representation)
        if (isEnum)
        {
            return EnumFormattedAttributeValueWrite(valueExpression, format);
        }

        // Default: no format application
        return FormatIgnoredAttributeValueWrite(valueExpression);
    }

    /// <summary>
    /// The <c>AttributeValue</c> expression that stores one element of a list. A <see cref="DateTime"/> element is
    /// written with the declared kind and format string of the property (issue #380). The format string of a list
    /// of another element type is not applied.
    /// </summary>
    /// <param name="elementType">The element type name.</param>
    /// <param name="isEnum">Whether the element type is an enum, from semantic analysis.</param>
    /// <param name="kind">The declared <c>DateTimeKind</c> of the property (used by <c>DateTime</c>), or null.</param>
    /// <param name="format">The declared format string of the property (used by <c>DateTime</c>), or null or empty.</param>
    /// <param name="check">The <c>Strict</c> check of a <see cref="DateTime"/> element, or null. The element lambda then has the index <c>i</c>.</param>
    internal static string AttributeValueWriteElement(string elementType, bool isEnum = false, DateTimeKind? kind = null, string? format = null, DateTimeKindCheck? check = null)
    {
        if (isEnum)
        {
            return EnumAttributeValueWriteElement();
        }
        var baseType = PropertyMappingEmitter.GetBaseType(elementType);

        return baseType switch
        {
            "string" or "System.String" => StringAttributeValueWrite("x"),
            "int" or "System.Int32" => NumberAttributeValueWrite("x"),
            "long" or "System.Int64" => NumberAttributeValueWrite("x"),
            "double" or "System.Double" => NumberAttributeValueWrite("x"),
            "float" or "System.Single" => NumberAttributeValueWrite("x"),
            "decimal" or "System.Decimal" => NumberAttributeValueWrite("x"),
            "ulong" or "System.UInt64" => NumberAttributeValueWrite("x"),
            "uint" or "System.UInt32" => NumberAttributeValueWrite("x"),
            "ushort" or "System.UInt16" => NumberAttributeValueWrite("x"),
            "byte" or "System.Byte" => NumberAttributeValueWrite("x"),
            "sbyte" or "System.SByte" => NumberAttributeValueWrite("x"),
            "short" or "System.Int16" => NumberAttributeValueWrite("x"),
            "bool" or "System.Boolean" => BoolAttributeValueWrite("x"),
            "DateTime" or "System.DateTime" => check != null
                ? DateTimeAttributeValueWrite(check.RequireElement("x"), kind, format)
                : DateTimeAttributeValueWriteElement(kind, format),
            "DateTimeOffset" or "System.DateTimeOffset" => DateTimeOffsetAttributeValueWrite("x"),
            "DateOnly" or "System.DateOnly" => DateOnlyAttributeValueWrite("x"),
            "TimeOnly" or "System.TimeOnly" => TimeOnlyAttributeValueWrite("x"),
            "TimeSpan" or "System.TimeSpan" => TimeSpanAttributeValueWrite("x"),
            "char" or "System.Char" => CharAttributeValueWrite("x"),
            "Guid" or "System.Guid" => GuidAttributeValueWrite("x"),
            "Ulid" or "System.Ulid" => UlidAttributeValueWrite("x"),
            "byte[]" or "System.Byte[]" => ByteArrayAttributeValueWriteElement(),
            _ => DefaultAttributeValueWriteElement()
        };
    }

    /// <summary>
    /// The expression that reads a property value that was stored without a format string from an
    /// <c>AttributeValue</c>: the conversion of the property type. A type that no arm handles is read as an enum
    /// (it matches the write, which stores an unknown type with <c>ToString()</c>).
    /// </summary>
    /// <param name="propertyType">The property type name as written, with a trailing <c>?</c> for a nullable.</param>
    /// <param name="isEnum">Whether the type is an enum, from semantic analysis.</param>
    /// <param name="isNullable">Whether the property is nullable (a nullable <c>bool</c> stays <c>null</c> when missing).</param>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null.</param>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string AttributeValueRead(string propertyType, bool isEnum, bool isNullable, DateTimeKind? kind, string valueExpression)
    {
        var baseType = PropertyMappingEmitter.GetBaseType(propertyType);

        // DateTime: the declared Kind is applied here
        if (IsDateTime(baseType))
        {
            return DateTimeAttributeValueRead(valueExpression, kind);
        }

        return baseType switch
        {
            "string" => StringAttributeValueRead(valueExpression),
            "int" or "System.Int32" => NumberAttributeValueRead("int", valueExpression),
            "long" or "System.Int64" => NumberAttributeValueRead("long", valueExpression),
            "double" or "System.Double" => NumberAttributeValueRead("double", valueExpression),
            "float" or "System.Single" => NumberAttributeValueRead("float", valueExpression),
            "decimal" or "System.Decimal" => NumberAttributeValueRead("decimal", valueExpression),
            "ulong" or "System.UInt64" => NumberAttributeValueRead("ulong", valueExpression),
            "uint" or "System.UInt32" => NumberAttributeValueRead("uint", valueExpression),
            "ushort" or "System.UInt16" => NumberAttributeValueRead("ushort", valueExpression),
            "byte" or "System.Byte" => NumberAttributeValueRead("byte", valueExpression),
            "sbyte" or "System.SByte" => NumberAttributeValueRead("sbyte", valueExpression),
            "short" or "System.Int16" => NumberAttributeValueRead("short", valueExpression),
            "bool" or "System.Boolean" => BoolAttributeValueRead(valueExpression, isNullable),
            "DateTimeOffset" or "System.DateTimeOffset" => DateTimeOffsetAttributeValueRead(valueExpression),
            "DateOnly" or "System.DateOnly" => DateOnlyAttributeValueRead(valueExpression),
            "TimeOnly" or "System.TimeOnly" => TimeOnlyAttributeValueRead(valueExpression),
            "TimeSpan" or "System.TimeSpan" => TimeSpanAttributeValueRead(valueExpression),
            "char" or "System.Char" => CharAttributeValueRead(valueExpression),
            "Guid" or "System.Guid" => GuidAttributeValueRead(valueExpression),
            "Ulid" or "System.Ulid" => UlidAttributeValueRead(valueExpression),
            "byte[]" or "System.Byte[]" => ByteArrayAttributeValueRead(valueExpression),
            _ when isEnum => EnumAttributeValueRead(baseType, valueExpression),
            // Fallback for unrecognized non-primitive types: treat as enum (matches the
            // ToDynamoDb pattern where unknown types serialize via .ToString()).
            // This ensures correct behavior both when IsEnum is explicitly set by the
            // EntityAnalyzer and when PropertyModel is constructed without semantic analysis.
            _ => EnumAttributeValueRead(baseType, valueExpression)
        };
    }

    /// <summary>
    /// The lambda that reads one element of a list from its <c>AttributeValue</c>. A <see cref="DateTime"/> element is
    /// read with the declared kind and format string of the property (issue #380). A type that no arm handles (an enum
    /// among them) is read as its text.
    /// </summary>
    /// <param name="elementType">The element type name.</param>
    /// <param name="isEnum">Whether the element type is an enum, from semantic analysis: it is read with <c>Enum.Parse</c> (issue #248).</param>
    /// <param name="kind">The declared <c>DateTimeKind</c> of the property (used by <c>DateTime</c>), or null.</param>
    /// <param name="format">The declared format string of the property (used by <c>DateTime</c>), or null or empty.</param>
    internal static string AttributeValueReadElement(string elementType, bool isEnum, DateTimeKind? kind = null, string? format = null)
    {
        // An enum is stored as its name in S (see AttributeValueWriteElement); the element type name is the enum itself
        return isEnum
            ? $"x => {EnumFromText(PropertyMappingEmitter.GetBaseType(elementType), "x.S")}"
            : AttributeValueReadElement(elementType, kind, format);
    }
    /// <summary>
    /// The lambda that reads one element of a list from its <c>AttributeValue</c>: the conversion of the element type.
    /// </summary>
    /// <param name="elementType">The element type name as written.</param>
    /// <param name="kind">The declared <c>DateTimeKind</c> of the property (used by <c>DateTime</c>), or null.</param>
    /// <param name="format">The declared format string of the property (used by <c>DateTime</c>), or null or empty.</param>
    internal static string AttributeValueReadElement(string elementType, DateTimeKind? kind = null, string? format = null)
    {
        var baseType = PropertyMappingEmitter.GetBaseType(elementType);

        return baseType switch
        {
            "string" or "System.String" => StringAttributeValueReadElement(),
            "int" or "System.Int32" => NumberAttributeValueReadElement("int"),
            "long" or "System.Int64" => NumberAttributeValueReadElement("long"),
            "double" or "System.Double" => NumberAttributeValueReadElement("double"),
            "float" or "System.Single" => NumberAttributeValueReadElement("float"),
            "decimal" or "System.Decimal" => NumberAttributeValueReadElement("decimal"),
            "ulong" or "System.UInt64" => NumberAttributeValueReadElement("ulong"),
            "uint" or "System.UInt32" => NumberAttributeValueReadElement("uint"),
            "ushort" or "System.UInt16" => NumberAttributeValueReadElement("ushort"),
            "byte" or "System.Byte" => NumberAttributeValueReadElement("byte"),
            "sbyte" or "System.SByte" => NumberAttributeValueReadElement("sbyte"),
            "short" or "System.Int16" => NumberAttributeValueReadElement("short"),
            "bool" or "System.Boolean" => BoolAttributeValueReadElement(),
            "DateTime" or "System.DateTime" => DateTimeAttributeValueReadElement(kind, format),
            "DateTimeOffset" or "System.DateTimeOffset" => DateTimeOffsetAttributeValueReadElement(),
            "DateOnly" or "System.DateOnly" => DateOnlyAttributeValueReadElement(),
            "TimeOnly" or "System.TimeOnly" => TimeOnlyAttributeValueReadElement(),
            "TimeSpan" or "System.TimeSpan" => TimeSpanAttributeValueReadElement(),
            "char" or "System.Char" => CharAttributeValueReadElement(),
            "Guid" or "System.Guid" => GuidAttributeValueReadElement(),
            "Ulid" or "System.Ulid" => UlidAttributeValueReadElement(),
            "byte[]" or "System.Byte[]" => ByteArrayAttributeValueReadElement(),
            _ => StringAttributeValueReadElement()
        };
    }

    // ---- Stream and keys-only forms --------------------------------------------------------------------------

    /// <summary>Reads a <see cref="char"/> of a DynamoDB stream record from the one-character text of its <c>S</c>.</summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string StreamCharRead(string valueExpression)
    {
        return CharFromText($"{valueExpression}.S");
    }

    /// <summary>Reads a <see cref="TimeSpan"/> of a DynamoDB stream record from the tick count text of its <c>N</c>.</summary>
    /// <param name="textExpression">The <c>N</c> text expression (for example <c>item.N</c>).</param>
    internal static string StreamTimeSpanRead(string textExpression)
    {
        return TimeSpanFromText(textExpression);
    }

    /// <summary>
    /// Reads a key of a keys-only projection from the <c>AttributeValue</c> of its attribute. A <c>string</c> key
    /// is read as <c>S</c>, or an empty string (<see cref="KeysOnlyStringRead"/>). A key with a format string and a
    /// type that has a format parse (<see cref="FormattedAttributeValueRead"/>) is read from the formatted text of its
    /// <c>S</c>, as the entity mapper reads it. Every other key is read with the attribute value form of the entity
    /// mapper (<see cref="AttributeValueRead"/>): the same arm for the type, an invariant parse and the declared
    /// <c>DateTimeKind</c>, so a record property holds what the entity property holds (issue #319). Before that fix a
    /// type without an arm of its own (<c>Guid</c>, <c>DateTime</c>, <c>DateTimeOffset</c>, <c>DateOnly</c>,
    /// <c>TimeOnly</c>, an enum, <c>Ulid</c>, <c>float</c> and the other number types) was read as the text of its
    /// <c>S</c>, which does not compile for a property of another type than string.
    /// </summary>
    /// <param name="propertyType">The property type name as written, with a trailing <c>?</c> for a nullable.</param>
    /// <param name="isEnum">Whether the type is an enum, from semantic analysis.</param>
    /// <param name="isNullable">Whether the property is nullable (a nullable <c>bool</c> stays <c>null</c> when the attribute has no <c>BOOL</c>).</param>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null.</param>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    /// <param name="format">The declared format string of the key property, or null or empty.</param>
    internal static string KeysOnlyAttributeValueRead(string propertyType, bool isEnum, bool isNullable, DateTimeKind? kind, string valueExpression, string? format = null)
    {
        var baseType = PropertyMappingEmitter.GetBaseType(propertyType);
        if (baseType is "string" or "String" or "System.String")
        {
            return KeysOnlyStringRead(valueExpression);
        }
        if (!string.IsNullOrEmpty(format) && FormattedAttributeValueRead(baseType, kind, format!, valueExpression) is { } formatted)
        {
            return formatted;
        }
        return AttributeValueRead(propertyType, isEnum, isNullable, kind, valueExpression);
    }
    /// <summary>
    /// The expression that reads a property stored with a format string from the formatted text of the <c>S</c> of an
    /// <c>AttributeValue</c>: the parse of the type with the declared format in the invariant culture and the same
    /// styles as the <c>TryParse</c> of the entity mapper (<see cref="StreamFormattedTryParse"/>), with the declared
    /// kind applied to a <c>DateTime</c>. Unlike that <c>TryParse</c>, a text that does not match the format throws a
    /// <see cref="FormatException"/>, as every other read of a keys-only record does. A <c>DateTime</c>,
    /// <c>DateTimeOffset</c>, <c>DateOnly</c>, <c>TimeOnly</c> and the eleven number types have a format parse. Null
    /// for every other type: the write ignores the format there, and <see cref="AttributeValueRead"/> reads it.
    /// </summary>
    /// <param name="baseType">The type name without a nullable marker.</param>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null (used by <c>DateTime</c>).</param>
    /// <param name="format">The declared format string.</param>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression (its <c>S</c> member is parsed).</param>
    internal static string? FormattedAttributeValueRead(string baseType, DateTimeKind? kind, string format, string valueExpression)
    {
        const string invariant = "System.Globalization.CultureInfo.InvariantCulture";
        if (IsDateTime(baseType))
        {
            var roundTrip = IsRoundTripFormat(format);
            if (!kind.HasValue)
            {
                return roundTrip
                    ? UndeclaredDateTimeParse("Parse", $"{valueExpression}.S", null)
                    : UndeclaredDateTimeParse("ParseExact", $"{valueExpression}.S", StringLiteral(format));
            }

            var parse = roundTrip
                ? $"DateTime.Parse({valueExpression}.S, {invariant}, {DateTimeParseStyles(kind.Value)})"
                : $"DateTime.ParseExact({valueExpression}.S, {StringLiteral(format)}, {invariant}, {DateTimeParseStyles(kind.Value)})";
            return ApplyDeclaredDateTimeKind(kind.Value, parse);
        }
        var dateType = baseType switch
        {
            "DateTimeOffset" or "System.DateTimeOffset" => "DateTimeOffset",
            "DateOnly" or "System.DateOnly" => "DateOnly",
            "TimeOnly" or "System.TimeOnly" => "TimeOnly",
            _ => null
        };
        if (dateType != null)
        {
            return $"{dateType}.ParseExact({valueExpression}.S, {StringLiteral(format)}, {invariant}, System.Globalization.DateTimeStyles.None)";
        }
        return NumberKeyword(baseType) is { } keyword
            ? $"{keyword}.Parse({valueExpression}.S, System.Globalization.NumberStyles.Any, {invariant})"
            : null;
    }
    // ---- Key text form ---------------------------------------------------------------------------------------

    /// <summary>
    /// Writes a component of a key string (a prefixed key, a computed key, an index key) as text. The tests run
    /// in this order, and the order is part of the output:
    /// <list type="number">
    /// <item><c>TimeSpan</c> (also nullable) is its tick count, with <c>?.</c> for a nullable component.</item>
    /// <item><c>string</c> and every type that ends in <c>?</c> are returned as they are, not converted.</item>
    /// <item>A type name that contains <c>Guid</c> or <c>Ulid</c> is its <c>ToString()</c>.</item>
    /// <item><see cref="DateTimeOffset"/> is the UTC instant (<see cref="DateTimeOffsetKeyTextWrite"/>, issue #304), and
    /// any other type name that contains <c>DateTime</c> is <c>ToString("yyyy-MM-ddTHH:mm:ss.fffZ", InvariantCulture)</c>
    /// (<see cref="DateTimeKeyTextWrite"/>).</item>
    /// <item>A number is its <c>ToString(InvariantCulture)</c> (<see cref="NumberToText"/>), <see cref="DateOnly"/> and
    /// <see cref="TimeOnly"/> are their <c>"O"</c> forms in the invariant culture (<see cref="DateOnlyToText"/>,
    /// <see cref="TimeOnlyToText"/>, issue #295), and any other type (enums, <c>bool</c>, <c>char</c>) is its
    /// <c>ToString()</c>. None of the texts depends on the current culture.</item>
    /// </list>
    /// </summary>
    /// <param name="parameterName">The expression of the component value.</param>
    /// <param name="propertyType">The type name as it is declared, with its nullable marker.</param>
    internal static string KeyTextWrite(string parameterName, string propertyType)
    {
        // A TimeSpan component of a key string is its tick count, the same text that
        // Extract*Components and the stored number form use. Checked before the nullable
        // shortcut below so that TimeSpan? does not fall back to the "c" format of ToString().
        if (propertyType.TrimEnd('?') is "TimeSpan" or "System.TimeSpan")
        {
            return TimeSpanToText(parameterName, conditionalAccess: propertyType.EndsWith("?"));
        }

        // Handle different types appropriately
        if (propertyType == "string" || propertyType.EndsWith("?"))
        {
            return parameterName;
        }

        // Handle Guid types
        if (propertyType.Contains("Guid"))
        {
            return GuidToText(parameterName);
        }

        // Handle Ulid types (common in DynamoDB scenarios)
        if (propertyType.Contains("Ulid"))
        {
            return UlidToText(parameterName);
        }

        // A DateTimeOffset is its UTC instant (the DateTime name test below would also match it)
        if (propertyType is "DateTimeOffset" or "System.DateTimeOffset")
        {
            return DateTimeOffsetKeyTextWrite(parameterName);
        }
        // Handle DateTime types
        if (propertyType.Contains("DateTime"))
        {
            return DateTimeKeyTextWrite(parameterName);
        }
        // DateOnly and TimeOnly are their "O" forms
        if (propertyType is "DateOnly" or "System.DateOnly")
        {
            return DateOnlyToText(parameterName);
        }
        if (propertyType is "TimeOnly" or "System.TimeOnly")
        {
            return TimeOnlyToText(parameterName);
        }
        // Handle numeric types (a number type that ends in ? was returned above)
        if (IsNumber(propertyType))
        {
            return NumberToText(parameterName);
        }

        // Default to ToString() for other types (including enums)
        return ToStringText(parameterName);
    }

    /// <summary>
    /// The two places that build a computed key with a <c>Format</c>: the mapper writes the stored text, the
    /// generated <c>Keys</c> class builds the lookup text. Both call <see cref="KeyFormatArgument"/> and
    /// <see cref="KeyFormatCall"/>, so they choose the text of a component by one rule (issue #326).
    /// </summary>
    internal enum KeyFormatSide
    {
        /// <summary>The mapper (<c>ToDynamoDb</c>): the component is a property of the entity and is passed as the typed value unless the rule says otherwise.</summary>
        Mapper,
        /// <summary>The <c>Keys.Pk</c>/<c>Keys.Sk</c> builder: the component is a parameter and is passed as text unless the rule says otherwise.</summary>
        Keys,
    }

    /// <summary>
    /// The argument that <c>string.Format</c> receives for one placeholder of a computed key <c>Format</c>. The rule
    /// is the same for the mapper and the key builder (issue #326):
    /// <list type="number">
    /// <item>A placeholder with a format specifier gets the typed value (cast to <c>object</c> in the key
    /// builder), and <c>string.Format</c> applies the specifier.</item>
    /// <item>A component of a type whose <c>ToString()</c> depends on the culture or differs from the key text (every
    /// number, <c>DateTime</c>, <c>DateTimeOffset</c>, <c>DateOnly</c>, <c>TimeOnly</c>, <c>TimeSpan</c>) gets
    /// <see cref="KeyTextWrite"/> on both sides, the one invariant text that <c>Keys.Extract*Components</c> and the
    /// mapper read (issues #295, #304 and #326).</item>
    /// <item>Every other component (<c>string</c>, <c>bool</c>, <c>Guid</c>, enums, <c>char</c>) keeps the form it had:
    /// the typed value in the mapper, <see cref="KeyTextWrite"/> in the key builder. Their text is the same in both
    /// and does not depend on the culture.</item>
    /// </list>
    /// </summary>
    /// <param name="expression">The expression of the component: <c>typedEntity.X</c> or a parameter name.</param>
    /// <param name="propertyType">The type name as it is declared, with its nullable marker.</param>
    /// <param name="hasSpecifier">Whether the placeholder of this component has a format specifier.</param>
    /// <param name="side">Which generated code calls this method.</param>
    internal static string KeyFormatArgument(string expression, string propertyType, bool hasSpecifier, KeyFormatSide side)
    {
        if (hasSpecifier)
        {
            return side == KeyFormatSide.Keys ? $"(object){expression}" : expression;
        }
        var isTimeSpan = propertyType.TrimEnd('?') is "TimeSpan" or "System.TimeSpan";
        var isCultureText = propertyType is "DateTime" or "System.DateTime" or "DateTimeOffset" or "System.DateTimeOffset"
            or "DateOnly" or "System.DateOnly" or "TimeOnly" or "System.TimeOnly" || IsNumber(propertyType);
        if (isTimeSpan || isCultureText)
        {
            return KeyTextWrite(expression, propertyType);
        }
        return side == KeyFormatSide.Keys ? KeyTextWrite(expression, propertyType) : expression;
    }

    /// <summary>
    /// The <c>string.Format</c> call of a computed key <c>Format</c>. It uses the invariant culture as soon as one
    /// placeholder has a format specifier, and the current culture otherwise.
    /// </summary>
    /// <param name="format">The composite format string as the user wrote it. It is written into the call as an escaped string literal.</param>
    /// <param name="arguments">The arguments, joined with <c>, </c> (see <see cref="KeyFormatArgument"/>).</param>
    /// <param name="anyPlaceholderHasSpecifier">Whether any placeholder of the format has a format specifier.</param>
    internal static string KeyFormatCall(string format, string arguments, bool anyPlaceholderHasSpecifier)
    {
        return anyPlaceholderHasSpecifier
            ? $"string.Format(System.Globalization.CultureInfo.InvariantCulture, {StringLiteral(format)}, {arguments})"
            : $"string.Format({StringLiteral(format)}, {arguments})";
    }

    /// <summary>
    /// Reads a component of a key string in the generated <c>Keys</c> class (<c>Extract*Components</c>). Only
    /// <c>string</c>, <c>int</c>, <c>long</c>, <c>double</c>, <c>float</c>, <c>decimal</c>, <c>bool</c>,
    /// <c>DateTime</c>, <c>DateTimeOffset</c>, <c>DateOnly</c>, <c>TimeOnly</c>, <c>TimeSpan</c>, <c>char</c>,
    /// <c>Guid</c> and <c>Ulid</c> have an arm, and the other integer types (<c>short</c>, <c>ushort</c>, <c>uint</c>,
    /// <c>ulong</c>, <c>byte</c>, <c>sbyte</c>) are read as numbers. Every other type is read as an enum. Every read is
    /// invariant and has no fallback to the culture of the process: a text of the old culture form fails with a
    /// <see cref="FormatException"/>.
    /// </summary>
    /// <param name="valueExpression">The string expression to convert (for example <c>parts[0]</c>).</param>
    /// <param name="baseType">The type name without a nullable marker.</param>
    /// <param name="specifier">The format specifier of the placeholder of the component, or <c>null</c> when it has none (the text of a date or time type is then read with <c>ParseExact</c> of that specifier in the invariant culture, not with <c>ParseExact</c> of the key text).</param>
    internal static string KeyTextReadForKeysClass(string valueExpression, string baseType, string? specifier = null)
    {
        return KeyTextReadCore(valueExpression, baseType, specifier);
    }

    /// <summary>
    /// Reads a component of a key string for an <c>[Extracted]</c> property in the mapper. A property that the
    /// analyzer found to be an enum is read as an enum first. The other types are read as in
    /// <see cref="KeyTextReadForKeysClass"/>, so that the extraction and the mapper read the same text the same way.
    /// </summary>
    /// <param name="valueExpression">The string expression to convert (for example <c>skParts[1]</c>).</param>
    /// <param name="baseType">The type name without a nullable marker.</param>
    /// <param name="isEnum">Whether the analyzer found the property type to be an enum.</param>
    /// <param name="specifier">The format specifier of the placeholder of the component, or <c>null</c> when it has none.</param>
    internal static string KeyTextReadForMapper(string valueExpression, string baseType, bool isEnum, string? specifier = null)
    {
        // Check enum first using the reliable Roslyn-based IsEnum flag
        if (isEnum)
        {
            return EnumFromText(baseType, valueExpression);
        }

        return KeyTextReadCore(valueExpression, baseType, specifier);
    }
    /// <summary>The C# string literal of a format specifier (see <see cref="StringLiteral"/>).</summary>
    private static string SpecifierLiteral(string specifier)
    {
        return StringLiteral(specifier);
    }
    private static string KeyTextReadCore(string valueExpression, string baseType, string? specifier)
    {
        switch (baseType)
        {
            case "string" or "String" or "System.String":
                return valueExpression;
            case "int" or "System.Int32":
                return NumberFromText("int", valueExpression);
            case "long" or "System.Int64":
                return NumberFromText("long", valueExpression);
            case "double" or "System.Double":
                return NumberFromText("double", valueExpression);
            case "float" or "System.Single":
                return NumberFromText("float", valueExpression);
            case "decimal" or "System.Decimal":
                return NumberFromText("decimal", valueExpression);
            case "bool" or "System.Boolean":
                return BoolFromText(valueExpression);
            case "DateTime" or "System.DateTime":
                return DateTimeKeyTextRead(valueExpression, specifier);
            case "DateTimeOffset" or "System.DateTimeOffset":
                return DateTimeOffsetKeyTextRead(valueExpression, specifier);
            case "DateOnly" or "System.DateOnly":
                return DateOnlyKeyTextRead(valueExpression, specifier);
            case "TimeOnly" or "System.TimeOnly":
                return TimeOnlyKeyTextRead(valueExpression, specifier);
            // A TimeSpan component of a key string is its tick count, see KeyTextWrite
            case "TimeSpan" or "System.TimeSpan":
                return TimeSpanFromText(valueExpression);
            case "char" or "System.Char":
                return CharFromText(valueExpression);
            case "Guid" or "System.Guid":
                return GuidFromText(valueExpression);
            case "Ulid" or "System.Ulid":
                return UlidFromText(valueExpression);
            // Any non-primitive type in an extracted property context must be an enum: extracted properties can
            // only be simple types parseable from string split parts. The isEnum flag is set from Roslyn semantic
            // analysis; this fallback handles cases where the flag isn't explicitly set (e.g., programmatic model
            // construction). The other integer types (short, ushort, uint, ulong, byte, sbyte) are numbers: they are
            // written with ToString(InvariantCulture) and read with the invariant Integer styles.
            default:
                var numberKeyword = NumberKeyword(baseType);
                return numberKeyword != null
                    ? NumberFromText(numberKeyword, valueExpression)
                    : EnumFromText(baseType, valueExpression);
        }
    }

    // ---- Encrypted text form ---------------------------------------------------------------------------------

    /// <summary>
    /// The plaintext of an encrypted property that the encryptor receives: a string as it is, a
    /// <see cref="TimeSpan"/> as its tick count, and every other type as its invariant text (see
    /// <see cref="EncryptedTextWriteDefault"/>, issues #277 and #305).
    /// </summary>
    /// <param name="baseType">The type name without a nullable marker.</param>
    /// <param name="propertyAccess">The expression of the property value (for example <c>typedEntity.Ssn</c>).</param>
    /// <param name="nullForgiving">
    /// Whether the property is nullable and its null check has been emitted: the access gets a <c>!</c> (and a
    /// <c>.Value</c> for a <see cref="TimeSpan"/>), and the text of any other type a trailing <c>!</c>.
    /// </param>
    /// <param name="check">The <c>Strict</c> check of an encrypted <see cref="DateTime"/>, or null. The plaintext is the one of every other mode.</param>
    /// <param name="kind">The declared <c>DateTimeKind</c> of the property, or null (used with a <paramref name="format"/>).</param>
    /// <param name="format">
    /// The declared <c>Format</c>, or null. For a type that applies it (<see cref="EncryptedFormatApplies"/>) the plaintext is the text that a
    /// property that is not encrypted stores in <c>S</c> with the same <c>Format</c> (issue #425). A type that does not apply it, and a
    /// property without a <c>Format</c>, get the invariant text.
    /// </param>
    /// <param name="isEnum">Whether the type is an enum, from semantic analysis (used with a <paramref name="format"/>).</param>
    internal static string EncryptedTextWrite(
        string baseType, string propertyAccess, bool nullForgiving, DateTimeKindCheck? check = null,
        DateTimeKind? kind = null, string? format = null, bool isEnum = false)
    {
        if (EncryptedFormatWritesFormattedText(baseType, isEnum, format))
        {
            return EncryptedFormattedTextWrite(baseType, propertyAccess, nullForgiving, check, kind, format!);
        }
        if (check != null && IsDateTime(baseType))
        {
            return RoundtripEncryptedTextWrite(check.Require(nullForgiving ? $"{propertyAccess}!.Value" : propertyAccess));
        }

        // For string properties, use directly (with the null-forgiving operator for a nullable property)
        if (baseType == "string" || baseType == "System.String")
        {
            return nullForgiving ? $"{propertyAccess}!" : propertyAccess;
        }

        // TimeSpan is encrypted as its tick count, the same value an unencrypted property stores
        if (baseType is "TimeSpan" or "System.TimeSpan")
        {
            return TimeSpanToText(nullForgiving ? $"{propertyAccess}!.Value" : propertyAccess);
        }

        // A number and a date or time type are formatted with an invariant culture argument, which Nullable<T> has
        // no overload for: after the null check the value is read with .Value (as for a TimeSpan above).
        if (nullForgiving && TakesInvariantEncryptedText(baseType))
        {
            return EncryptedTextWriteDefault($"{propertyAccess}!.Value", baseType);
        }

        // For other types, convert to string first (ToString() on nullable value types after null check is safe)
        return nullForgiving
            ? EncryptedTextWriteDefault($"{propertyAccess}!", baseType) + "!"
            : EncryptedTextWriteDefault(propertyAccess, baseType);
    }

    /// <summary>
    /// Whether the <c>Format</c> of an <c>[Encrypted]</c> property is applied before the value is encrypted (issue #425). It is applied to
    /// exactly the types for which a property that is not encrypted stores the text of its <c>Format</c> in <c>S</c>: <see cref="DateTime"/>,
    /// <see cref="DateTimeOffset"/>, <see cref="DateOnly"/>, <see cref="TimeOnly"/>, the eleven number types, and an enum whose format is
    /// <c>D</c>, <c>G</c> or <c>F</c> (the formats that DYNDB138 accepts, case-insensitive, not trimmed). Every other type (<c>string</c>,
    /// <c>Guid</c>, <c>Ulid</c>, <c>bool</c>, <c>byte[]</c>, an enum with another format) has no text of a <c>Format</c> on a plain property, so
    /// the <c>Format</c> stays ignored, as the Put ignored it before. <c>UpdateExpressionTranslator.AppliesFormat</c> repeats this decision at
    /// run time (the runtime library cannot reference the generator); a unit test keeps the two equal.
    /// </summary>
    /// <param name="baseType">The type name without a nullable marker.</param>
    /// <param name="isEnum">Whether the type is an enum, from semantic analysis.</param>
    /// <param name="format">The declared <c>Format</c>, or null or empty.</param>
    internal static bool EncryptedFormatApplies(string baseType, bool isEnum, string? format)
    {
        if (string.IsNullOrEmpty(format))
        {
            return false;
        }
        if (isEnum)
        {
            return format!.ToUpperInvariant() is "D" or "G" or "F";
        }
        return IsDateTime(baseType) || IsRoundtripDateOrTime(baseType) || IsNumber(baseType);
    }

    /// <summary>
    /// Whether the plaintext differs from the invariant text because of the <c>Format</c>: <see cref="EncryptedFormatApplies"/>, except an
    /// enum with the format <c>G</c>, whose text is the name that <c>ToString()</c> writes without a <c>Format</c>.
    /// </summary>
    private static bool EncryptedFormatWritesFormattedText(string baseType, bool isEnum, string? format)
    {
        return EncryptedFormatApplies(baseType, isEnum, format)
            && !(isEnum && format!.ToUpperInvariant() == "G");
    }

    /// <summary>
    /// The plaintext of an encrypted property that applies its <c>Format</c>: the text of a plain property with the same <c>Format</c>
    /// (<see cref="DateTimeFormattedText"/>, <see cref="DateTimeOffsetFormattedText"/>, <see cref="DateOnlyFormattedText"/>,
    /// <see cref="TimeOnlyFormattedText"/>, <see cref="NumberFormattedText"/>, <see cref="EnumFormattedText"/>).
    /// </summary>
    private static string EncryptedFormattedTextWrite(
        string baseType, string propertyAccess, bool nullForgiving, DateTimeKindCheck? check, DateTimeKind? kind, string format)
    {
        // Every type that applies a Format is a value type: a nullable one is read with .Value after its null check
        var value = nullForgiving ? $"{propertyAccess}!.Value" : propertyAccess;
        if (IsDateTime(baseType))
        {
            return DateTimeFormattedText(check != null ? check.Require(value) : value, kind, format);
        }
        if (baseType is "DateTimeOffset" or "System.DateTimeOffset")
        {
            return DateTimeOffsetFormattedText(value, format);
        }
        if (baseType is "DateOnly" or "System.DateOnly")
        {
            return DateOnlyFormattedText(value, format);
        }
        if (baseType is "TimeOnly" or "System.TimeOnly")
        {
            return TimeOnlyFormattedText(value, format);
        }
        if (IsNumber(baseType))
        {
            return NumberFormattedText(value, format);
        }
        return EnumFormattedText(value, format);
    }

    /// <summary>Whether the type name (without a nullable marker) is a byte array, which is stored as <c>B</c> (issue #247).</summary>
    internal static bool IsByteArray(string baseType) => baseType is "byte[]" or "System.Byte[]";

    /// <summary>
    /// The plaintext of an encrypted <c>byte[]</c> property that the encryptor receives (issue #279): a copy of the
    /// property's own bytes. A text step would lose or corrupt them (UTF-8 of arbitrary bytes is lossy), and a copy
    /// keeps an encryptor that clears its input from changing the entity.
    /// </summary>
    /// <param name="propertyAccess">The expression of the property value (for example <c>typedEntity.Secret</c>).</param>
    /// <param name="nullForgiving">Whether the property is nullable and its null check has been emitted.</param>
    internal static string EncryptedBytesWrite(string propertyAccess, bool nullForgiving)
    {
        return $"(byte[]){propertyAccess}{(nullForgiving ? "!" : string.Empty)}.Clone()";
    }

    /// <summary>
    /// The statement that assigns the decrypted bytes of an encrypted <c>byte[]</c> property (issue #279). The bytes are
    /// the property value, so there is nothing to parse.
    /// </summary>
    /// <param name="target">The expression the value is assigned to (for example <c>entity.Secret</c>).</param>
    /// <param name="plaintextVariable">The name of the variable that holds the decrypted bytes.</param>
    internal static string EncryptedBytesRead(string target, string plaintextVariable)
    {
        return $"{target} = {plaintextVariable};";
    }

    /// <summary>
    /// The statements that read the plaintext of an encrypted property that the encryptor returned, in the invariant
    /// text that <see cref="EncryptedTextWrite"/> wrote (issues #277 and #305), and assign the value to the property.
    /// There is no fallback to the current culture: a text of the old form is rejected.
    /// </summary>
    /// <remarks>
    /// The text is parsed with <c>TryParse</c> or <c>TryParseExact</c>, never with <c>Parse</c> (issue #344). The
    /// exception that <c>Parse</c> throws quotes the text that failed to parse (<c>String '12/28/1990' was not
    /// recognized as a valid DateOnly.</c>), and the text is the decrypted value of the property. When the text is not
    /// valid the statements throw a <see cref="FormatException"/> whose message holds the name of the property and the
    /// type (<see cref="SanitizedParseFailure"/>) and has no inner exception. <c>string</c>, the eleven number types,
    /// <c>bool</c>, <c>DateTime</c>, <c>DateTimeOffset</c>, <c>DateOnly</c>, <c>TimeOnly</c>, <c>Guid</c>,
    /// <c>TimeSpan</c> and <c>char</c> have an arm. Every other type is read with <c>{type}.Parse(text)</c>, which
    /// does not compile for an enum, inside a <c>try</c> block whose <c>catch</c> throws the same sanitized exception.
    /// An enum (reported by semantic analysis, issue #314) is read with <c>Enum.TryParse&lt;T&gt;</c>.
    /// </remarks>
    /// <param name="baseType">The type name without a nullable marker.</param>
    /// <param name="kind">The declared <c>DateTimeKind</c>, or null (used by <c>DateTime</c>).</param>
    /// <param name="stringVariable">The name of the variable that holds the decrypted text.</param>
    /// <param name="propertyName">The name of the property, as it appears in the exception message.</param>
    /// <param name="target">The expression the value is assigned to (for example <c>entity.BirthDate</c>).</param>
    /// <param name="parsedVariable">The name of the variable that receives the parsed value.</param>
    /// <param name="isEnum">Whether the type is an enum, from semantic analysis: it is read with <c>Enum.TryParse</c> (issue #314).</param>
    /// <param name="sanitizeAssignmentFor">
    /// The text of the type of the property (for example <c>int?</c>), or null. When it is set, the final assignment to
    /// <paramref name="target"/> is wrapped in a <c>try</c> block whose <c>catch</c> throws the sanitized exception
    /// (<see cref="SanitizedAssignmentLines"/>), because the setter of the property receives the decrypted value and an
    /// exception that it throws can hold it (issue #349). When it is null the lines are the ones of issue #344.
    /// </param>
    /// <param name="format">
    /// The declared <c>Format</c> of the property, or null. For a type that applies it (<see cref="EncryptedFormatApplies"/>) the text is parsed
    /// as the text of the <c>Format</c> first (an exact parse), and the lines above are the <c>else</c> branch: the fallback to the invariant
    /// text of earlier 1.2 builds (issue #425). With no <c>Format</c> the lines are the invariant ones only.
    /// </param>
    /// <returns>The lines of the statements, without indentation.</returns>
    internal static IReadOnlyList<string> EncryptedTextReadLines(
        string baseType, DateTimeKind? kind, string stringVariable, string propertyName, string target, string parsedVariable,
        bool isEnum = false, string? sanitizeAssignmentFor = null, string? format = null)
    {
        var invariantLines = EncryptedInvariantTextReadLines(
            baseType, kind, stringVariable, propertyName, target, parsedVariable, isEnum, sanitizeAssignmentFor);
        if (!EncryptedFormatReadsFirst(baseType, isEnum, format))
        {
            return invariantLines;
        }
        // A property that declares a Format applies it on the write (issue #425), so the text is read as the text of the Format first.
        // A text that does not parse that way is read as the invariant text that a Put of an earlier 1.2 build wrote. Both parses are exact
        // (an exact date or time format, a number that formats back to the same text): a text is never guessed into another value.
        // Both failing throws the sanitized exception of the invariant lines, which holds neither text.
        var formattedVariable = parsedVariable + "Formatted";
        var (condition, assigned) = EncryptedFormattedTextRead(baseType, kind, stringVariable, formattedVariable, format!);
        var assignment = $"{target} = {assigned};";
        var formattedAssignment = sanitizeAssignmentFor != null
            ? SanitizedAssignmentLines(assignment, propertyName, sanitizeAssignmentFor)
            : new[] { assignment };
        var lines = new List<string> { $"if ({condition})", "{" };
        lines.AddRange(formattedAssignment.Select(line => "    " + line));
        lines.Add("}");
        lines.Add("else");
        lines.Add("{");
        lines.AddRange(invariantLines.Select(line => "    " + line));
        lines.Add("}");
        return lines;
    }

    /// <summary>
    /// Whether the read of an encrypted property parses the text of its <c>Format</c> before the invariant text: the types that apply the
    /// <c>Format</c> on the write (<see cref="EncryptedFormatApplies"/>), except an enum (<c>Enum.TryParse</c> reads the name and the
    /// number of every format that is applied) and a date or time with the round-trip format <c>o</c> or <c>O</c>, whose plain read is a
    /// lenient <c>TryParse</c> that accepts culture text: the strict <c>"O"</c> read of the invariant lines is the exact parse of that format.
    /// </summary>
    private static bool EncryptedFormatReadsFirst(string baseType, bool isEnum, string? format)
    {
        if (isEnum || !EncryptedFormatApplies(baseType, isEnum, format))
        {
            return false;
        }
        return !(IsRoundtripDateOrTime(baseType) && IsRoundTripFormat(format!));
    }

    /// <summary>
    /// The condition and the assigned value of the read of the text of a <c>Format</c>: the same parse calls as the read of a plain
    /// property (<see cref="DateTimeFormattedTryParseText"/>, <see cref="FormattedDateTryParseText"/>,
    /// <see cref="NumberFormattedTryParseText"/>), on the decrypted text. A number must also format back to the text: its plain parse
    /// is <c>NumberStyles.Any</c>, which accepts a group separator in any place (<c>1234,5</c> is 12345) and an exponent, so the
    /// round trip is the exact parse of a number.
    /// </summary>
    private static (string Condition, string Assigned) EncryptedFormattedTextRead(
        string baseType, DateTimeKind? kind, string stringVariable, string parsedVariable, string format)
    {
        if (IsDateTime(baseType))
        {
            return (DateTimeFormattedTryParseText(stringVariable, format, kind, parsedVariable), DateTimeFormattedParsedValueText(kind, parsedVariable));
        }
        if (baseType is "DateTimeOffset" or "System.DateTimeOffset")
        {
            return (FormattedDateTryParseText("DateTimeOffset", stringVariable, format, parsedVariable), parsedVariable);
        }
        if (baseType is "DateOnly" or "System.DateOnly")
        {
            return (FormattedDateTryParseText("DateOnly", stringVariable, format, parsedVariable), parsedVariable);
        }
        if (baseType is "TimeOnly" or "System.TimeOnly")
        {
            return (FormattedDateTryParseText("TimeOnly", stringVariable, format, parsedVariable), parsedVariable);
        }
        var keyword = NumberKeyword(baseType)!;
        var roundTrip = $"string.Equals({NumberFormattedText(parsedVariable, format)}, {stringVariable}, StringComparison.Ordinal)";
        return ($"{NumberFormattedTryParseText(keyword, stringVariable, parsedVariable)} && {roundTrip}", parsedVariable);
    }

    private static IReadOnlyList<string> EncryptedInvariantTextReadLines(
        string baseType, DateTimeKind? kind, string stringVariable, string propertyName, string target, string parsedVariable,
        bool isEnum, string? sanitizeAssignmentFor)
    {
        var lines = EncryptedTextReadLinesCore(baseType, kind, stringVariable, propertyName, target, parsedVariable, isEnum);
        if (sanitizeAssignmentFor == null || lines.Count == 0)
        {
            return lines;
        }
        // The last line of every arm but the default one is the assignment. The default arm ends in the closing brace of
        // its own try block, whose catch already replaces every exception, including the one of the setter.
        var assignment = lines[lines.Count - 1];
        if (!assignment.StartsWith($"{target} = ", StringComparison.Ordinal))
        {
            return lines;
        }
        var guarded = new List<string>(lines.Take(lines.Count - 1));
        guarded.AddRange(SanitizedAssignmentLines(assignment, propertyName, sanitizeAssignmentFor));
        return guarded;
    }
    /// <summary>
    /// The statements that run an assignment to a property inside a <c>try</c> block whose <c>catch</c> throws
    /// <c>DynamoDbMappingException.SanitizeSensitiveFailure</c>: the setter of the property can throw, and the exception can
    /// hold the value that it was given, which is decrypted (issue #349). The exception that the catch throws names the
    /// property and the type only.
    /// </summary>
    /// <param name="assignment">The assignment statement, for example <c>entity.Ssn = SsnParsed;</c>.</param>
    /// <param name="propertyName">The name of the property.</param>
    /// <param name="typeText">The text of the type of the property, for the <c>typeof</c> expression.</param>
    internal static IReadOnlyList<string> SanitizedAssignmentLines(string assignment, string propertyName, string typeText)
    {
        return new[]
        {
            "try",
            "{",
            $"    {assignment}",
            "}",
            "catch (Exception assignmentFailure)",
            "{",
            $"    throw DynamoDbMappingException.SanitizeSensitiveFailure(\"{propertyName}\", typeof({typeText}), assignmentFailure);",
            "}"
        };
    }
    private static IReadOnlyList<string> EncryptedTextReadLinesCore(
        string baseType, DateTimeKind? kind, string stringVariable, string propertyName, string target, string parsedVariable,
        bool isEnum)
    {
        // For string properties, use directly
        if (baseType == "string" || baseType == "System.String")
        {
            return new[] { $"{target} = {stringVariable};" };
        }

        var typeName = SanitizedTypeName(baseType);

        // An enum is stored as its name (see EncryptedTextWrite) and read with Enum.TryParse, like the plain enum read
        // (Enum.Parse). No other type of this method is an enum, so the check comes first.
        if (isEnum)
        {
            return TryParseLines($"Enum.TryParse<{baseType}>({stringVariable}, out var {parsedVariable})", parsedVariable, propertyName, typeName, target);
        }

        var numberKeyword = NumberKeyword(baseType);
        if (numberKeyword != null)
        {
            return TryParseLines(NumberTryParse(numberKeyword, stringVariable, parsedVariable), parsedVariable, propertyName, typeName, target);
        }

        if (baseType == "bool" || baseType == "System.Boolean")
        {
            return TryParseLines($"bool.TryParse({stringVariable}, out var {parsedVariable})", parsedVariable, propertyName, typeName, target);
        }

        if (IsDateTime(baseType))
        {
            // The declared kind is applied the same way as for an unencrypted property (issue #299). With no declared kind the
            // value is the date and time of the text with Unspecified, in every time zone (issue #381)
            if (!kind.HasValue)
            {
                return TryParseLines(
                    UndeclaredDateTimeParse("TryParseExact", stringVariable, "\"O\"", parsedVariable),
                    parsedVariable, propertyName, typeName, target,
                    $"{parsedVariable}.DateTime");
            }

            var styles = DateTimeParseStyles(kind.Value);
            return TryParseLines(
                $"DateTime.TryParseExact({stringVariable}, \"O\", System.Globalization.CultureInfo.InvariantCulture, {styles}, out var {parsedVariable})",
                parsedVariable, propertyName, typeName, target,
                ApplyDeclaredDateTimeKind(kind.Value, parsedVariable));
        }

        if (baseType is "DateTimeOffset" or "System.DateTimeOffset")
        {
            return TryParseLines(
                $"DateTimeOffset.TryParseExact({stringVariable}, \"O\", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var {parsedVariable})",
                parsedVariable, propertyName, typeName, target);
        }

        if (baseType is "DateOnly" or "System.DateOnly")
        {
            return TryParseLines(
                $"DateOnly.TryParseExact({stringVariable}, \"O\", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var {parsedVariable})",
                parsedVariable, propertyName, typeName, target);
        }

        if (baseType is "TimeOnly" or "System.TimeOnly")
        {
            return TryParseLines(
                $"TimeOnly.TryParseExact({stringVariable}, \"O\", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var {parsedVariable})",
                parsedVariable, propertyName, typeName, target);
        }

        if (baseType == "Guid" || baseType == "System.Guid")
        {
            return TryParseLines($"Guid.TryParse({stringVariable}, out var {parsedVariable})", parsedVariable, propertyName, typeName, target);
        }

        // TimeSpan: encrypted values hold the tick count as text, see EncryptedTextWrite
        if (baseType == "TimeSpan" || baseType == "System.TimeSpan")
        {
            return TryParseLines(
                NumberTryParse("long", stringVariable, parsedVariable), parsedVariable, propertyName, typeName, target,
                $"TimeSpan.FromTicks({parsedVariable})");
        }

        if (baseType == "char" || baseType == "System.Char")
        {
            return TryParseLines($"char.TryParse({stringVariable}, out var {parsedVariable})", parsedVariable, propertyName, typeName, target);
        }

        // Default: assume the type has a Parse method that takes a string. There is no TryParse to assume, so the
        // exception of Parse is caught and dropped.
        return new[]
        {
            "try",
            "{",
            $"    {target} = {ParseFromText(baseType, stringVariable)};",
            "}",
            "catch (Exception)",
            "{",
            $"    throw {SanitizedParseFailure(propertyName, typeName)};",
            "}"
        };
    }

    /// <summary>
    /// The exception that the encrypted read throws when the decrypted text is not valid for the type:
    /// <c>new FormatException("The decrypted value of 'BirthDate' is not a valid DateOnly in the expected invariant text form.")</c>.
    /// The message names the property and the type and nothing else, because the text is the decrypted value of the
    /// property and must not reach an exception message, a log or <c>ToString()</c> (issue #344).
    /// </summary>
    /// <param name="propertyName">The name of the property.</param>
    /// <param name="typeName">The name of the type, without a namespace prefix of <c>System</c>.</param>
    internal static string SanitizedParseFailure(string propertyName, string typeName)
    {
        return $"new FormatException(\"{SanitizedParseFailureMessage(propertyName, typeName)}\")";
    }

    /// <summary>The message of <see cref="SanitizedParseFailure"/>.</summary>
    /// <param name="propertyName">The name of the property.</param>
    /// <param name="typeName">The name of the type.</param>
    internal static string SanitizedParseFailureMessage(string propertyName, string typeName)
    {
        return $"The decrypted value of '{propertyName}' is not a valid {typeName} in the expected invariant text form.";
    }

    /// <summary>The type name that the message of <see cref="SanitizedParseFailure"/> shows: the name without <c>System.</c>.</summary>
    /// <param name="baseType">The type name without a nullable marker.</param>
    private static string SanitizedTypeName(string baseType)
    {
        return baseType.StartsWith("System.", StringComparison.Ordinal) && baseType.IndexOf('.', 7) < 0
            ? baseType.Substring("System.".Length)
            : baseType;
    }

    /// <summary>
    /// <c>{type}.TryParse(text, NumberStyles.X, CultureInfo.InvariantCulture, out var parsed)</c>: the styles of
    /// <see cref="NumberFromText"/> without the exception.
    /// </summary>
    private static string NumberTryParse(string typeKeyword, string textExpression, string parsedVariable)
    {
        return $"{typeKeyword}.TryParse({textExpression}, System.Globalization.NumberStyles.{NumberStyleNames(typeKeyword)}, System.Globalization.CultureInfo.InvariantCulture, out var {parsedVariable})";
    }

    /// <summary>
    /// <c>if (!tryParse) { throw sanitized; }</c> followed by the assignment of the parsed value.
    /// </summary>
    /// <param name="tryParse">The <c>TryParse</c> call that declares the parsed variable with <c>out var</c>.</param>
    /// <param name="parsedVariable">The name of the parsed variable.</param>
    /// <param name="propertyName">The name of the property.</param>
    /// <param name="typeName">The name of the type.</param>
    /// <param name="target">The expression the value is assigned to.</param>
    /// <param name="assigned">The expression assigned to the target, or null for the parsed variable itself.</param>
    private static IReadOnlyList<string> TryParseLines(
        string tryParse, string parsedVariable, string propertyName, string typeName, string target, string? assigned = null)
    {
        return new[]
        {
            $"if (!{tryParse})",
            "{",
            $"    throw {SanitizedParseFailure(propertyName, typeName)};",
            "}",
            $"{target} = {assigned ?? parsedVariable};"
        };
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
    /// </list>
    /// No declared kind has no styles here: <see cref="UndeclaredDateTimeParse"/> reads it (issue #381).
    /// </summary>
    private static string DateTimeParseStyles(DateTimeKind kind)
    {
        return kind switch
        {
            DateTimeKind.Utc => "System.Globalization.DateTimeStyles.AdjustToUniversal",
            DateTimeKind.Local => "System.Globalization.DateTimeStyles.AssumeLocal",
            _ => "System.Globalization.DateTimeStyles.AdjustToUniversal"
        };
    }

    // ---- [TimeToLive] DateTime and DateTimeOffset: Unix epoch seconds ----------------------------------------
    /// <summary>
    /// The UTC value of a <see cref="DateTime"/> TTL property: <c>ToUniversalTime()</c>. An <c>Unspecified</c>
    /// value is treated as local time and the declared <c>DateTimeKind</c> is ignored.
    /// </summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string TtlDateTimeToUtc(string valueExpression)
    {
        return $"{valueExpression}.ToUniversalTime()";
    }
    /// <summary>
    /// The Unix epoch seconds of a UTC <see cref="DateTime"/>: <c>(utc - epoch).Ticks / TimeSpan.TicksPerSecond</c>, the whole
    /// seconds in integer arithmetic. <c>TotalSeconds</c> is a <see cref="double"/> that rounds a value within 30 microseconds below a
    /// whole second up to it, which made <c>DateTime.MaxValue</c> the seconds of year 10000 (issue #446). The generated code declares
    /// <c>epoch</c> before it.
    /// </summary>
    /// <param name="utcExpression">The expression of the UTC value.</param>
    internal static string TtlDateTimeSeconds(string utcExpression)
    {
        return $"({utcExpression} - epoch).Ticks / TimeSpan.TicksPerSecond";
    }
    /// <summary>The Unix epoch seconds of a <see cref="DateTimeOffset"/>: <c>ToUnixTimeSeconds()</c>.</summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string TtlDateTimeOffsetSeconds(string valueExpression)
    {
        return $"{valueExpression}.ToUnixTimeSeconds()";
    }
    /// <summary>
    /// The <c>AttributeValue</c> that stores the Unix epoch seconds held in the generated variable <c>seconds</c>
    /// as <c>N</c>. The text is invariant, like every number of the attribute value form (issue #277).
    /// </summary>
    internal static string TtlAttributeValueWrite()
    {
        return NumberAttributeValueWrite("seconds");
    }
    /// <summary>
    /// The text of a TTL value in the error message and context of a failed TTL write: <c>ToString("O")</c>.
    /// </summary>
    /// <param name="valueExpression">The expression of the value (already unwrapped from a nullable).</param>
    internal static string TtlValueErrorText(string valueExpression)
    {
        return $"{valueExpression}.ToString(\"O\")";
    }
    /// <summary>
    /// Reads the Unix epoch seconds from the <c>N</c> of an <c>AttributeValue</c>: <c>long.Parse(v.N, NumberStyles.Integer, InvariantCulture)</c>
    /// (issue #277).
    /// </summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string TtlSecondsRead(string valueExpression)
    {
        return NumberAttributeValueRead("long", valueExpression);
    }
    /// <summary>
    /// The <see cref="DateTime"/> of the generated variable <c>seconds</c>: <c>epoch.AddSeconds(seconds)</c>. The
    /// result is <c>Utc</c> whatever <c>DateTimeKind</c> the property declares.
    /// </summary>
    internal static string TtlDateTimeRead()
    {
        return "epoch.AddSeconds(seconds)";
    }
    /// <summary>The <see cref="DateTimeOffset"/> of the generated variable <c>seconds</c>: <c>FromUnixTimeSeconds(seconds)</c>.</summary>
    internal static string TtlDateTimeOffsetRead()
    {
        return "DateTimeOffset.FromUnixTimeSeconds(seconds)";
    }
    // ---- GeoLocation coordinates ------------------------------------------------------------------------------
    /// <summary>
    /// The <c>AttributeValue</c> that stores one coordinate (latitude or longitude) of a <c>GeoLocation</c> as
    /// <c>N</c>: <c>ToString(InvariantCulture)</c>, unlike the other number sites.
    /// </summary>
    /// <param name="coordinateExpression">The expression of the <see cref="double"/> coordinate.</param>
    internal static string GeoCoordinateAttributeValueWrite(string coordinateExpression)
    {
        return $"new AttributeValue {{ N = {coordinateExpression}.ToString(System.Globalization.CultureInfo.InvariantCulture) }}";
    }
    /// <summary>Reads one coordinate of a <c>GeoLocation</c> from text: <c>double.Parse(text, InvariantCulture)</c>.</summary>
    /// <param name="textExpression">The string expression to parse.</param>
    internal static string GeoCoordinateFromText(string textExpression)
    {
        return $"double.Parse({textExpression}, System.Globalization.CultureInfo.InvariantCulture)";
    }
    // ---- Map (dictionary) values and binary set elements ------------------------------------------------------
    /// <summary>The <c>AttributeValue</c> that stores a value of a <c>Dictionary&lt;string, string&gt;</c> as <c>S</c>.</summary>
    /// <param name="valueExpression">The expression of the dictionary value.</param>
    internal static string DictionaryStringValueWrite(string valueExpression)
    {
        return $"new AttributeValue {{ S = {valueExpression} }}";
    }
    /// <summary>
    /// The <c>AttributeValue</c> that stores a value of a <c>Dictionary&lt;string, object&gt;</c> that is not an
    /// <c>AttributeValue</c> as <c>S</c>: <c>Convert.ToString(value, InvariantCulture)</c>, an empty string for null (issue #277).
    /// </summary>
    /// <param name="valueExpression">The expression of the dictionary value.</param>
    internal static string DictionaryObjectValueWrite(string valueExpression)
    {
        return $"new AttributeValue {{ S = Convert.ToString({valueExpression}, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty }}";
    }
    /// <summary>Reads a value of a <c>Dictionary&lt;string, string&gt;</c> from the <c>S</c> of its <c>AttributeValue</c>.</summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string DictionaryStringValueRead(string valueExpression)
    {
        return $"{valueExpression}.S";
    }
    /// <summary>
    /// Reads a value of a <c>Dictionary&lt;string, object&gt;</c>: the <c>AttributeValue</c> itself, cast to
    /// <c>object</c>.
    /// </summary>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    internal static string DictionaryObjectValueRead(string valueExpression)
    {
        return $"(object){valueExpression}";
    }
    /// <summary>
    /// The <c>AttributeValue</c> that stores a value of a <c>Dictionary&lt;string, T&gt;</c> whose value type is a scalar
    /// (a number, bool, Guid, date or time, enum or <c>byte[]</c>): the conversion of the type, as for a property, without a
    /// declared kind or format (issue #248).
    /// </summary>
    /// <param name="valueType">The value type name as written, without a nullable marker.</param>
    /// <param name="isEnum">Whether the value type is an enum, from semantic analysis.</param>
    /// <param name="valueExpression">The expression of the dictionary value.</param>
    /// <param name="kind">The declared <c>DateTimeKind</c> of the property (used by a <c>DateTime</c> value), or null.</param>
    /// <param name="format">The declared format string of the property (used by a <c>DateTime</c> value), or null or empty.</param>
    /// <param name="check">The <c>Strict</c> check of a <see cref="DateTime"/> value, or null. The loop variable of the key must be <c>kvp</c>.</param>
    internal static string MapValueWrite(string valueType, bool isEnum, string valueExpression, DateTimeKind? kind = null, string? format = null, DateTimeKindCheck? check = null)
    {
        // The kind and format of the property apply to a DateTime value (issue #380). The format string of a dictionary of another
        // value type was never applied to its values and still is not.
        return IsDateTime(PropertyMappingEmitter.GetBaseType(valueType))
            ? AttributeValueWrite(valueType, isEnum, kind, format, check != null ? check.RequireMapValue(valueExpression, "kvp.Key") : valueExpression)
            : AttributeValueWrite(valueType, isEnum, null, null, valueExpression);
    }
    /// <summary>
    /// Reads a value of a <c>Dictionary&lt;string, T&gt;</c> whose value type is a scalar from its <c>AttributeValue</c>
    /// (issue #248).
    /// </summary>
    /// <param name="valueType">The value type name as written, without a nullable marker.</param>
    /// <param name="isEnum">Whether the value type is an enum, from semantic analysis.</param>
    /// <param name="valueExpression">The <c>AttributeValue</c> expression.</param>
    /// <param name="kind">The declared <c>DateTimeKind</c> of the property (used by a <c>DateTime</c> value), or null.</param>
    /// <param name="format">The declared format string of the property (used by a <c>DateTime</c> value), or null or empty.</param>
    internal static string MapValueRead(string valueType, bool isEnum, string valueExpression, DateTimeKind? kind = null, string? format = null)
    {
        return IsDateTime(PropertyMappingEmitter.GetBaseType(valueType))
            ? DateTimeCollectionValueRead(valueExpression, kind, format)
            : AttributeValueRead(valueType, isEnum, false, null, valueExpression);
    }
    /// <summary>The <c>MemoryStream</c> that stores one <c>byte[]</c> element of a binary set (<c>BS</c>).</summary>
    /// <param name="valueExpression">The expression of the array.</param>
    internal static string BinarySetElementWrite(string valueExpression)
    {
        return $"new MemoryStream({valueExpression})";
    }
    /// <summary>The lambda that writes one <c>byte[]</c> of a binary set (<c>BS</c>) as a <c>MemoryStream</c>.</summary>
    internal static string BinarySetWriteElement()
    {
        return $"x => {BinarySetElementWrite("x")}";
    }
    /// <summary>Reads one <c>byte[]</c> element of a binary set (<c>BS</c>) from its <c>MemoryStream</c>.</summary>
    /// <param name="valueExpression">The expression of the <c>MemoryStream</c>.</param>
    internal static string BinarySetElementRead(string valueExpression)
    {
        return $"{valueExpression}.ToArray()";
    }
    /// <summary>The lambda that reads one <c>byte[]</c> of a binary set (<c>BS</c>) from its <c>MemoryStream</c>.</summary>
    internal static string BinarySetReadElement()
    {
        return $"x => {BinarySetElementRead("x")}";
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
