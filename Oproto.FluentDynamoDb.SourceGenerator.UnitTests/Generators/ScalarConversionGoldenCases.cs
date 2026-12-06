namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// The golden table of the scalar conversion code that the source generator emits. Each row is the conversion
/// lines (see <see cref="ScalarConversionProbe"/>) of a one-property entity, captured from the generator before the
/// conversion code was consolidated into a shared emitter. A later fix changes the rows it affects, in this file,
/// on purpose, and each changed row carries a comment that names the issue. Done: #277 (numbers use the current
/// culture) changed every number row of the attribute value, stream, keys-only, table SetKey, time-to-live and
/// encrypted-text forms, and #305 changed the encrypted-text rows of DateTime, DateTimeOffset, DateOnly and TimeOnly
/// and the attribute value read of DateTimeOffset. A decimal is read with <c>AllowLeadingSign | AllowDecimalPoint</c>
/// (no exponent, no group separator), so that <c>1E-300</c> fails and never reads as 0; float and double keep
/// <c>NumberStyles.Float</c>. The key-text rows (a number or a date inside a key string) were not
/// changed on purpose. Still to come: #295 the key-text extraction rows of DateOnly and TimeOnly, #304 the key-text
/// rows of DateTimeOffset.
/// #292 changed the stream rows (<c>StreamMapper.FromDynamoDbStream</c>): every type that the entity mapper converts is read
/// with the same conversion from the same member, a list or set is built with Select, a Format string is parsed with the
/// format, and a type with no stream conversion is not read (DYNDB131) and has no conversion line.
/// The time-to-live and GeoLocation rows pin two conversions that the shared emitter leaves in place (they are
/// out of its scope), so that a change of them shows up here.
/// </summary>
/// <remarks>
/// Each line reads <c>{file}.{method} | {generated line}</c>. The entity name is written as <c>&lt;Entity&gt;</c>.
/// A row whose expected text is <c>&lt;no conversion line&gt;</c> pins that the generator emits the entity but no
/// conversion for the property (an unsupported combination that the generator skips). Combinations that the analyzer
/// rejects (a Format on char or TimeSpan, a key Prefix on char or TimeSpan) emit no entity and have no row.
/// Where a nullable value type has no row of its own, the nullable form of the non-nullable row was not captured.
/// </remarks>
internal static class ScalarConversionGoldenCases
{
    /// <summary>
    /// The example formats that the error message of a failed format string on a write names, by type. They are
    /// message text and not a conversion line, so no row captures them, and they are pinned here with the rows.
    /// </summary>
    public static IReadOnlyDictionary<string, string> FormattedWriteExamples { get; } = new Dictionary<string, string>
    {
        ["System.DateTimeOffset"] = "'o' (ISO 8601), 'yyyy-MM-dd HH:mm:ss zzz' (with timezone)",
        ["System.DateOnly"] = "'o' (ISO 8601), 'yyyy-MM-dd' (ISO date), 'MM/dd/yyyy' (US format), 'd' (short date)",
        ["System.TimeOnly"] = "'o' (ISO 8601), 'HH:mm:ss' (24-hour), 'h:mm tt' (12-hour with AM/PM), 't' (short time)",
        ["System.Decimal"] = "'F2' (2 decimal places), 'F4' (4 decimal places), 'N2' (with thousand separators)",
        ["System.Double"] = "'F2' (2 decimal places), 'E' (scientific notation), 'G' (general)",
        ["System.Int64"] = "'D5' (zero-padded to 5 digits), 'N0' (with thousand separators), 'X' (hexadecimal)",
        ["System.Guid"] = "'G' (general format)",
    };

    public static IReadOnlyList<ScalarConversionGoldenCase> All { get; } = new ScalarConversionGoldenCase[]
    {
        // ---- Attribute value: ToDynamoDb and FromDynamoDb of a plain property (S, N, BOOL, B, SS, NS, BS, L) ----
        new(ScalarConversionForm.AttributeValue, "string", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "byte[]", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { S = x != null ? x.ToString() : string.Empty }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<object>(goldenpropValue.L.Select(x => x.S));
            """),
        new(ScalarConversionForm.AttributeValue, "Uri", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString() };
            Entity.FromDynamoDb | entity.GoldenProp = Enum.Parse<Uri>(goldenpropValue.S);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "int", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = int.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "int?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = int.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "long", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = long.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "long?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = long.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "short", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = short.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "short?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = short.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "byte", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = byte.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "byte?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = byte.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "sbyte", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = sbyte.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "sbyte?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = sbyte.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "ushort", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = ushort.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "ushort?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = ushort.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "uint", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = uint.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "uint?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = uint.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "ulong", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = ulong.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "ulong?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = ulong.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "float", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = float.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "float?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = float.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "double", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = double.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "double?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = double.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "decimal", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = decimal.Parse(goldenpropValue.N, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "decimal?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = decimal.Parse(goldenpropValue.N, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.AttributeValue, "bool", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { BOOL = typedEntity.GoldenProp };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.BOOL ?? false;
            """),
        new(ScalarConversionForm.AttributeValue, "bool?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { BOOL = typedEntity.GoldenProp.Value };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.BOOL;
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O") };
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(DateTime.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind), DateTimeKind.Unspecified);
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToString("O") };
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(DateTime.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind), DateTimeKind.Unspecified);
            """),
        // #305: a DateTimeOffset is read with DateTimeOffset.Parse(text, InvariantCulture), so the current culture and its calendar play no part (the stored text is the invariant "O" text).
        new(ScalarConversionForm.AttributeValue, "DateTimeOffset", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O") };
            Entity.FromDynamoDb | entity.GoldenProp = DateTimeOffset.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #305: a DateTimeOffset is read with DateTimeOffset.Parse(text, InvariantCulture), so the current culture and its calendar play no part (the stored text is the invariant "O" text).
        new(ScalarConversionForm.AttributeValue, "DateTimeOffset?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToString("O") };
            Entity.FromDynamoDb | entity.GoldenProp = DateTimeOffset.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.AttributeValue, "DateOnly", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = DateOnly.ParseExact(goldenpropValue.S, "O", System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.AttributeValue, "DateOnly?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = DateOnly.ParseExact(goldenpropValue.S, "O", System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.AttributeValue, "TimeOnly", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = TimeOnly.ParseExact(goldenpropValue.S, "O", System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.AttributeValue, "TimeOnly?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = TimeOnly.ParseExact(goldenpropValue.S, "O", System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.AttributeValue, "TimeSpan", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = TimeSpan.FromTicks(long.Parse(goldenpropValue.N, System.Globalization.CultureInfo.InvariantCulture));
            """),
        new(ScalarConversionForm.AttributeValue, "TimeSpan?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.Value.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = TimeSpan.FromTicks(long.Parse(goldenpropValue.N, System.Globalization.CultureInfo.InvariantCulture));
            """),
        new(ScalarConversionForm.AttributeValue, "char", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString() };
            Entity.FromDynamoDb | entity.GoldenProp = char.Parse(goldenpropValue.S);
            """),
        new(ScalarConversionForm.AttributeValue, "char?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToString() };
            Entity.FromDynamoDb | entity.GoldenProp = char.Parse(goldenpropValue.S);
            """),
        new(ScalarConversionForm.AttributeValue, "Guid", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString() };
            Entity.FromDynamoDb | entity.GoldenProp = Guid.Parse(goldenpropValue.S);
            """),
        new(ScalarConversionForm.AttributeValue, "Guid?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToString() };
            Entity.FromDynamoDb | entity.GoldenProp = Guid.Parse(goldenpropValue.S);
            """),
        new(ScalarConversionForm.AttributeValue, "Ulid", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString() };
            Entity.FromDynamoDb | entity.GoldenProp = Ulid.Parse(goldenpropValue.S);
            """),
        new(ScalarConversionForm.AttributeValue, "Ulid?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToString() };
            Entity.FromDynamoDb | entity.GoldenProp = Ulid.Parse(goldenpropValue.S);
            """),
        new(ScalarConversionForm.AttributeValue, "Color", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString() };
            Entity.FromDynamoDb | entity.GoldenProp = Enum.Parse<Gold.Color>(goldenpropValue.S);
            """),
        new(ScalarConversionForm.AttributeValue, "Color?", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToString() };
            Entity.FromDynamoDb | entity.GoldenProp = Enum.Parse<Gold.Color>(goldenpropValue.S);
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime", null, "yyyy-MM-dd",
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | if (DateTime.TryParseExact(goldenpropValue.S, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse DateTime value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'yyyy-MM-dd'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTime formats: 'o' (ISO 8601), 'yyyy-MM-dd' (date only), 'yyyy-MM-dd HH:mm:ss' (date and time).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime", null, "o",
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("o", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | if (DateTime.TryParseExact(goldenpropValue.S, "o", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse DateTime value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'o'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTime formats: 'o' (ISO 8601), 'yyyy-MM-dd' (date only), 'yyyy-MM-dd HH:mm:ss' (date and time).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime", "Utc", null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(DateTime.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal), DateTimeKind.Utc);
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime", "Utc", "yyyy-MM-dd",
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToUniversalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | if (DateTime.TryParseExact(goldenpropValue.S, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
            Entity.FromDynamoDb | $"Failed to parse DateTime value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'yyyy-MM-dd'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTime formats: 'o' (ISO 8601), 'yyyy-MM-dd' (date only), 'yyyy-MM-dd HH:mm:ss' (date and time).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime", "Utc", "o",
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToUniversalTime().ToString("o", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | if (DateTime.TryParseExact(goldenpropValue.S, "o", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
            Entity.FromDynamoDb | $"Failed to parse DateTime value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'o'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTime formats: 'o' (ISO 8601), 'yyyy-MM-dd' (date only), 'yyyy-MM-dd HH:mm:ss' (date and time).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime", "Local", null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToLocalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(DateTime.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal), DateTimeKind.Local);
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime", "Local", "yyyy-MM-dd",
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToLocalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | if (DateTime.TryParseExact(goldenpropValue.S, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(parsed, DateTimeKind.Local);
            Entity.FromDynamoDb | $"Failed to parse DateTime value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'yyyy-MM-dd'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTime formats: 'o' (ISO 8601), 'yyyy-MM-dd' (date only), 'yyyy-MM-dd HH:mm:ss' (date and time).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime", "Local", "o",
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToLocalTime().ToString("o", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | if (DateTime.TryParseExact(goldenpropValue.S, "o", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(parsed, DateTimeKind.Local);
            Entity.FromDynamoDb | $"Failed to parse DateTime value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'o'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTime formats: 'o' (ISO 8601), 'yyyy-MM-dd' (date only), 'yyyy-MM-dd HH:mm:ss' (date and time).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime", "Unspecified", null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(DateTime.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal), DateTimeKind.Unspecified);
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime", "Unspecified", "yyyy-MM-dd",
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | if (DateTime.TryParseExact(goldenpropValue.S, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified);
            Entity.FromDynamoDb | $"Failed to parse DateTime value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'yyyy-MM-dd'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTime formats: 'o' (ISO 8601), 'yyyy-MM-dd' (date only), 'yyyy-MM-dd HH:mm:ss' (date and time).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime", "Unspecified", "o",
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("o", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | if (DateTime.TryParseExact(goldenpropValue.S, "o", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified);
            Entity.FromDynamoDb | $"Failed to parse DateTime value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'o'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTime formats: 'o' (ISO 8601), 'yyyy-MM-dd' (date only), 'yyyy-MM-dd HH:mm:ss' (date and time).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime?", null, "yyyy-MM-dd",
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | if (DateTime.TryParseExact(goldenpropValue.S, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse DateTime value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'yyyy-MM-dd'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTime formats: 'o' (ISO 8601), 'yyyy-MM-dd' (date only), 'yyyy-MM-dd HH:mm:ss' (date and time).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime?", null, "o",
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToString("o", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | if (DateTime.TryParseExact(goldenpropValue.S, "o", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse DateTime value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'o'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTime formats: 'o' (ISO 8601), 'yyyy-MM-dd' (date only), 'yyyy-MM-dd HH:mm:ss' (date and time).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime?", "Utc", null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(DateTime.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal), DateTimeKind.Utc);
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime?", "Utc", "yyyy-MM-dd",
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToUniversalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | if (DateTime.TryParseExact(goldenpropValue.S, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
            Entity.FromDynamoDb | $"Failed to parse DateTime value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'yyyy-MM-dd'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTime formats: 'o' (ISO 8601), 'yyyy-MM-dd' (date only), 'yyyy-MM-dd HH:mm:ss' (date and time).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime?", "Utc", "o",
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToUniversalTime().ToString("o", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | if (DateTime.TryParseExact(goldenpropValue.S, "o", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
            Entity.FromDynamoDb | $"Failed to parse DateTime value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'o'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTime formats: 'o' (ISO 8601), 'yyyy-MM-dd' (date only), 'yyyy-MM-dd HH:mm:ss' (date and time).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime?", "Local", null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToLocalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(DateTime.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal), DateTimeKind.Local);
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime?", "Local", "yyyy-MM-dd",
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToLocalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | if (DateTime.TryParseExact(goldenpropValue.S, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(parsed, DateTimeKind.Local);
            Entity.FromDynamoDb | $"Failed to parse DateTime value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'yyyy-MM-dd'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTime formats: 'o' (ISO 8601), 'yyyy-MM-dd' (date only), 'yyyy-MM-dd HH:mm:ss' (date and time).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime?", "Local", "o",
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToLocalTime().ToString("o", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | if (DateTime.TryParseExact(goldenpropValue.S, "o", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(parsed, DateTimeKind.Local);
            Entity.FromDynamoDb | $"Failed to parse DateTime value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'o'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTime formats: 'o' (ISO 8601), 'yyyy-MM-dd' (date only), 'yyyy-MM-dd HH:mm:ss' (date and time).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime?", "Unspecified", null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(DateTime.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal), DateTimeKind.Unspecified);
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime?", "Unspecified", "yyyy-MM-dd",
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | if (DateTime.TryParseExact(goldenpropValue.S, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified);
            Entity.FromDynamoDb | $"Failed to parse DateTime value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'yyyy-MM-dd'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTime formats: 'o' (ISO 8601), 'yyyy-MM-dd' (date only), 'yyyy-MM-dd HH:mm:ss' (date and time).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateTime?", "Unspecified", "o",
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.Value.ToString("o", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | if (DateTime.TryParseExact(goldenpropValue.S, "o", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified);
            Entity.FromDynamoDb | $"Failed to parse DateTime value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'o'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTime formats: 'o' (ISO 8601), 'yyyy-MM-dd' (date only), 'yyyy-MM-dd HH:mm:ss' (date and time).");
            """),
        new(ScalarConversionForm.AttributeValue, "int", null, "D5",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.ToString("D5", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | if (int.TryParse(goldenpropValue.S, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse int value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr'). " +
            Entity.FromDynamoDb | $"Ensure the stored value is a valid integer. " +
            """),
        new(ScalarConversionForm.AttributeValue, "int?", null, "D5",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.Value.ToString("D5", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | if (int.TryParse(goldenpropValue.S, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse int value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr'). " +
            Entity.FromDynamoDb | $"Ensure the stored value is a valid integer. " +
            """),
        new(ScalarConversionForm.AttributeValue, "long", null, "D",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | if (long.TryParse(goldenpropValue.S, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse long value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr'). " +
            Entity.FromDynamoDb | $"Ensure the stored value is a valid long integer. " +
            """),
        new(ScalarConversionForm.AttributeValue, "long?", null, "D",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.Value.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | if (long.TryParse(goldenpropValue.S, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse long value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr'). " +
            Entity.FromDynamoDb | $"Ensure the stored value is a valid long integer. " +
            """),
        new(ScalarConversionForm.AttributeValue, "short", null, "D",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "short?", null, "D",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.Value.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "byte", null, "D",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "byte?", null, "D",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.Value.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "sbyte", null, "D",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "sbyte?", null, "D",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.Value.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "ushort", null, "D",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "ushort?", null, "D",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.Value.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "uint", null, "D",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "uint?", null, "D",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.Value.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "ulong", null, "D",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "ulong?", null, "D",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.Value.ToString("D", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "float", null, "F2",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | if (float.TryParse(goldenpropValue.S, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse float value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr'). " +
            Entity.FromDynamoDb | $"Ensure the stored value is a valid single-precision number. " +
            """),
        new(ScalarConversionForm.AttributeValue, "float?", null, "F2",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.Value.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | if (float.TryParse(goldenpropValue.S, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse float value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr'). " +
            Entity.FromDynamoDb | $"Ensure the stored value is a valid single-precision number. " +
            """),
        new(ScalarConversionForm.AttributeValue, "double", null, "F2",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | if (double.TryParse(goldenpropValue.S, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse double value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr'). " +
            Entity.FromDynamoDb | $"Ensure the stored value is a valid double-precision number. " +
            """),
        new(ScalarConversionForm.AttributeValue, "double?", null, "F2",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.Value.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | if (double.TryParse(goldenpropValue.S, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse double value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr'). " +
            Entity.FromDynamoDb | $"Ensure the stored value is a valid double-precision number. " +
            """),
        new(ScalarConversionForm.AttributeValue, "decimal", null, "F2",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | if (decimal.TryParse(goldenpropValue.S, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse decimal value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr'). " +
            Entity.FromDynamoDb | $"Ensure the stored value is a valid decimal number. " +
            """),
        new(ScalarConversionForm.AttributeValue, "decimal?", null, "F2",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.Value.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | if (decimal.TryParse(goldenpropValue.S, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse decimal value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr'). " +
            Entity.FromDynamoDb | $"Ensure the stored value is a valid decimal number. " +
            """),
        new(ScalarConversionForm.AttributeValue, "DateTimeOffset", null, "o",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | if (DateTimeOffset.TryParseExact(goldenpropValue.S, "o", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse DateTimeOffset value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'o'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTimeOffset formats: 'o' (ISO 8601), 'yyyy-MM-dd HH:mm:ss zzz' (with timezone).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateTimeOffset?", null, "o",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.Value.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | if (DateTimeOffset.TryParseExact(goldenpropValue.S, "o", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse DateTimeOffset value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'o'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTimeOffset formats: 'o' (ISO 8601), 'yyyy-MM-dd HH:mm:ss zzz' (with timezone).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateOnly", null, "yyyy-MM-dd",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | if (DateOnly.TryParseExact(goldenpropValue.S, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse DateOnly value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'yyyy-MM-dd'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateOnly formats: 'yyyy-MM-dd' (ISO 8601), 'MM/dd/yyyy' (US format).");
            """),
        new(ScalarConversionForm.AttributeValue, "DateOnly?", null, "yyyy-MM-dd",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | if (DateOnly.TryParseExact(goldenpropValue.S, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse DateOnly value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'yyyy-MM-dd'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateOnly formats: 'yyyy-MM-dd' (ISO 8601), 'MM/dd/yyyy' (US format).");
            """),
        new(ScalarConversionForm.AttributeValue, "TimeOnly", null, "HH:mm",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | if (TimeOnly.TryParseExact(goldenpropValue.S, "HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse TimeOnly value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'HH:mm'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common TimeOnly formats: 'HH:mm:ss' (24-hour), 'h:mm tt' (12-hour with AM/PM).");
            """),
        new(ScalarConversionForm.AttributeValue, "TimeOnly?", null, "HH:mm",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.Value.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | if (TimeOnly.TryParseExact(goldenpropValue.S, "HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse TimeOnly value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'HH:mm'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common TimeOnly formats: 'HH:mm:ss' (24-hour), 'h:mm tt' (12-hour with AM/PM).");
            """),
        new(ScalarConversionForm.AttributeValue, "Color", null, "D",
            """
            Entity.ToDynamoDb | var formatted = ((IFormattable)typedEntity.GoldenProp).ToString("D", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "Color?", null, "D",
            """
            Entity.ToDynamoDb | var formatted = ((IFormattable)typedEntity.GoldenProp.Value).ToString("D", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "Guid", null, "N",
            """
            Entity.ToDynamoDb | "N", "GoldenProp", "System.Guid");
            Entity.ToDynamoDb | var formatted = ((IFormattable)typedEntity.GoldenProp).ToString("N", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.ToDynamoDb | $"Invalid format string 'N' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') of type 'System.Guid'. " +
            Entity.FromDynamoDb | "GoldenProp", "System.Guid", "N");
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "Guid?", null, "N",
            """
            Entity.ToDynamoDb | "N", "GoldenProp", "System.Guid");
            Entity.ToDynamoDb | var formatted = ((IFormattable)typedEntity.GoldenProp.Value).ToString("N", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.ToDynamoDb | $"Invalid format string 'N' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') of type 'System.Guid'. " +
            Entity.FromDynamoDb | "GoldenProp", "System.Guid", "N");
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "bool", null, "G",
            """
            Entity.ToDynamoDb | var formatted = ((IFormattable)typedEntity.GoldenProp).ToString("G", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "bool?", null, "G",
            """
            Entity.ToDynamoDb | var formatted = ((IFormattable)typedEntity.GoldenProp.Value).ToString("G", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "string", null, "X",
            """
            Entity.ToDynamoDb | var formatted = ((IFormattable)typedEntity.GoldenProp).ToString("X", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "Ulid", null, "G",
            """
            Entity.ToDynamoDb | var formatted = ((IFormattable)typedEntity.GoldenProp).ToString("G", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.AttributeValue, "Ulid?", null, "G",
            """
            Entity.ToDynamoDb | var formatted = ((IFormattable)typedEntity.GoldenProp.Value).ToString("G", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        // #305: a DateTimeOffset is read with DateTimeOffset.Parse(text, InvariantCulture), so the current culture and its calendar play no part (the stored text is the invariant "O" text).
        new(ScalarConversionForm.AttributeValue, "DateTimeOffset", "Utc", null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O") };
            Entity.FromDynamoDb | entity.GoldenProp = DateTimeOffset.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.AttributeValue, "DateTimeOffset", "Utc", "o",
            """
            Entity.ToDynamoDb | var formatted = typedEntity.GoldenProp.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = formatted };
            Entity.FromDynamoDb | if (DateTimeOffset.TryParseExact(goldenpropValue.S, "o", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
            Entity.FromDynamoDb | entity.GoldenProp = parsed;
            Entity.FromDynamoDb | $"Failed to parse DateTimeOffset value '{goldenpropValue.S}' for property 'GoldenProp' (DynamoDB attribute: 'golden_attr') using format 'o'. " +
            Entity.FromDynamoDb | $"Ensure the stored value matches the format string. " +
            Entity.FromDynamoDb | $"Common DateTimeOffset formats: 'o' (ISO 8601), 'yyyy-MM-dd HH:mm:ss zzz' (with timezone).");
            """),
        new(ScalarConversionForm.AttributeValue, "List<string>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { S = x }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<string>(goldenpropValue.L.Select(x => x.S));
            """),
        new(ScalarConversionForm.AttributeValue, "HashSet<string>", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { SS = typedEntity.GoldenProp.ToList() };
            Entity.FromDynamoDb | if (goldenpropValue.SS != null && goldenpropValue.SS.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", "String Set", goldenpropValue.SS.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new HashSet<string>(goldenpropValue.SS);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "List<int>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { N = x.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<int>(goldenpropValue.L.Select(x => int.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "HashSet<int>", null, null,
            """
            Entity.ToDynamoDb | NS = typedEntity.GoldenProp.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.NS != null && goldenpropValue.NS.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", "Number Set", goldenpropValue.NS.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new HashSet<int>(goldenpropValue.NS.Select(x => int.Parse(x, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "List<long>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { N = x.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<long>(goldenpropValue.L.Select(x => long.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "HashSet<long>", null, null,
            """
            Entity.ToDynamoDb | NS = typedEntity.GoldenProp.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.NS != null && goldenpropValue.NS.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", "Number Set", goldenpropValue.NS.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new HashSet<long>(goldenpropValue.NS.Select(x => long.Parse(x, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "List<decimal>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { N = x.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<decimal>(goldenpropValue.L.Select(x => decimal.Parse(x.N, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "HashSet<decimal>", null, null,
            """
            Entity.ToDynamoDb | NS = typedEntity.GoldenProp.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.NS != null && goldenpropValue.NS.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", "Number Set", goldenpropValue.NS.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new HashSet<decimal>(goldenpropValue.NS.Select(x => decimal.Parse(x, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "List<double>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { N = x.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<double>(goldenpropValue.L.Select(x => double.Parse(x.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "HashSet<double>", null, null,
            """
            Entity.ToDynamoDb | NS = typedEntity.GoldenProp.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.NS != null && goldenpropValue.NS.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", "Number Set", goldenpropValue.NS.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new HashSet<double>(goldenpropValue.NS.Select(x => double.Parse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "List<float>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { N = x.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<float>(goldenpropValue.L.Select(x => float.Parse(x.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "HashSet<float>", null, null,
            """
            Entity.ToDynamoDb | NS = typedEntity.GoldenProp.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.NS != null && goldenpropValue.NS.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", "Number Set", goldenpropValue.NS.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new HashSet<float>(goldenpropValue.NS.Select(x => float.Parse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "List<short>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { N = x.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<short>(goldenpropValue.L.Select(x => short.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "HashSet<short>", null, null,
            """
            Entity.ToDynamoDb | NS = typedEntity.GoldenProp.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.NS != null && goldenpropValue.NS.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", "Number Set", goldenpropValue.NS.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new HashSet<short>(goldenpropValue.NS.Select(x => short.Parse(x, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "List<byte>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { N = x.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<byte>(goldenpropValue.L.Select(x => byte.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "HashSet<byte>", null, null,
            """
            Entity.ToDynamoDb | NS = typedEntity.GoldenProp.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.NS != null && goldenpropValue.NS.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", "Number Set", goldenpropValue.NS.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new HashSet<byte>(goldenpropValue.NS.Select(x => byte.Parse(x, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "List<sbyte>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { N = x.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<sbyte>(goldenpropValue.L.Select(x => sbyte.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        new(ScalarConversionForm.AttributeValue, "HashSet<sbyte>", null, null,
            """
            Entity.ToDynamoDb | throw new NotSupportedException($"HashSet<sbyte> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            Entity.FromDynamoDb | throw new NotSupportedException($"HashSet<sbyte> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "List<uint>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { N = x.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<uint>(goldenpropValue.L.Select(x => uint.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "HashSet<uint>", null, null,
            """
            Entity.ToDynamoDb | NS = typedEntity.GoldenProp.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.NS != null && goldenpropValue.NS.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", "Number Set", goldenpropValue.NS.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new HashSet<uint>(goldenpropValue.NS.Select(x => uint.Parse(x, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "List<ulong>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { N = x.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<ulong>(goldenpropValue.L.Select(x => ulong.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "HashSet<ulong>", null, null,
            """
            Entity.ToDynamoDb | NS = typedEntity.GoldenProp.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.NS != null && goldenpropValue.NS.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", "Number Set", goldenpropValue.NS.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new HashSet<ulong>(goldenpropValue.NS.Select(x => ulong.Parse(x, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "List<ushort>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { N = x.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<ushort>(goldenpropValue.L.Select(x => ushort.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "HashSet<ushort>", null, null,
            """
            Entity.ToDynamoDb | NS = typedEntity.GoldenProp.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.NS != null && goldenpropValue.NS.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", "Number Set", goldenpropValue.NS.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new HashSet<ushort>(goldenpropValue.NS.Select(x => ushort.Parse(x, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        new(ScalarConversionForm.AttributeValue, "List<bool>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { BOOL = x }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<bool>(goldenpropValue.L.Select(x => x.BOOL ?? false));
            """),
        new(ScalarConversionForm.AttributeValue, "HashSet<bool>", null, null,
            """
            Entity.ToDynamoDb | throw new NotSupportedException($"HashSet<bool> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            Entity.FromDynamoDb | throw new NotSupportedException($"HashSet<bool> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            """),
        new(ScalarConversionForm.AttributeValue, "List<DateTime>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { S = x.ToString("O") }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<System.DateTime>(goldenpropValue.L.Select(x => DateTime.Parse(x.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind)));
            """),
        new(ScalarConversionForm.AttributeValue, "HashSet<DateTime>", null, null,
            """
            Entity.ToDynamoDb | throw new NotSupportedException($"HashSet<System.DateTime> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            Entity.FromDynamoDb | throw new NotSupportedException($"HashSet<System.DateTime> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            """),
        // #305: a DateTimeOffset is read with DateTimeOffset.Parse(text, InvariantCulture), so the current culture and its calendar play no part (the stored text is the invariant "O" text).
        new(ScalarConversionForm.AttributeValue, "List<DateTimeOffset>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { S = x.ToString("O") }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<System.DateTimeOffset>(goldenpropValue.L.Select(x => DateTimeOffset.Parse(x.S, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        new(ScalarConversionForm.AttributeValue, "HashSet<DateTimeOffset>", null, null,
            """
            Entity.ToDynamoDb | throw new NotSupportedException($"HashSet<System.DateTimeOffset> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            Entity.FromDynamoDb | throw new NotSupportedException($"HashSet<System.DateTimeOffset> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            """),
        new(ScalarConversionForm.AttributeValue, "List<DateOnly>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { S = x.ToString("O", System.Globalization.CultureInfo.InvariantCulture) }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<System.DateOnly>(goldenpropValue.L.Select(x => DateOnly.ParseExact(x.S, "O", System.Globalization.CultureInfo.InvariantCulture)));
            """),
        new(ScalarConversionForm.AttributeValue, "HashSet<DateOnly>", null, null,
            """
            Entity.ToDynamoDb | throw new NotSupportedException($"HashSet<System.DateOnly> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            Entity.FromDynamoDb | throw new NotSupportedException($"HashSet<System.DateOnly> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            """),
        new(ScalarConversionForm.AttributeValue, "List<TimeOnly>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { S = x.ToString("O", System.Globalization.CultureInfo.InvariantCulture) }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<System.TimeOnly>(goldenpropValue.L.Select(x => TimeOnly.ParseExact(x.S, "O", System.Globalization.CultureInfo.InvariantCulture)));
            """),
        new(ScalarConversionForm.AttributeValue, "HashSet<TimeOnly>", null, null,
            """
            Entity.ToDynamoDb | throw new NotSupportedException($"HashSet<System.TimeOnly> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            Entity.FromDynamoDb | throw new NotSupportedException($"HashSet<System.TimeOnly> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            """),
        new(ScalarConversionForm.AttributeValue, "List<TimeSpan>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { N = x.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<System.TimeSpan>(goldenpropValue.L.Select(x => TimeSpan.FromTicks(long.Parse(x.N, System.Globalization.CultureInfo.InvariantCulture))));
            """),
        new(ScalarConversionForm.AttributeValue, "HashSet<TimeSpan>", null, null,
            """
            Entity.ToDynamoDb | throw new NotSupportedException($"HashSet<System.TimeSpan> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            Entity.FromDynamoDb | throw new NotSupportedException($"HashSet<System.TimeSpan> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            """),
        new(ScalarConversionForm.AttributeValue, "List<char>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { S = x.ToString() }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<char>(goldenpropValue.L.Select(x => char.Parse(x.S)));
            """),
        new(ScalarConversionForm.AttributeValue, "HashSet<char>", null, null,
            """
            Entity.ToDynamoDb | throw new NotSupportedException($"HashSet<char> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            Entity.FromDynamoDb | throw new NotSupportedException($"HashSet<char> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            """),
        new(ScalarConversionForm.AttributeValue, "List<Guid>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { S = x.ToString() }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<System.Guid>(goldenpropValue.L.Select(x => Guid.Parse(x.S)));
            """),
        new(ScalarConversionForm.AttributeValue, "HashSet<Guid>", null, null,
            """
            Entity.ToDynamoDb | throw new NotSupportedException($"HashSet<System.Guid> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            Entity.FromDynamoDb | throw new NotSupportedException($"HashSet<System.Guid> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            """),
        new(ScalarConversionForm.AttributeValue, "List<Ulid>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { S = x.ToString() }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<System.Ulid>(goldenpropValue.L.Select(x => Ulid.Parse(x.S)));
            """),
        new(ScalarConversionForm.AttributeValue, "HashSet<Ulid>", null, null,
            """
            Entity.ToDynamoDb | throw new NotSupportedException($"HashSet<System.Ulid> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            Entity.FromDynamoDb | throw new NotSupportedException($"HashSet<System.Ulid> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            """),
        new(ScalarConversionForm.AttributeValue, "List<byte[]>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { B = new MemoryStream(x) }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<byte[]>(goldenpropValue.L.Select(x => x.B.ToArray()));
            """),
        new(ScalarConversionForm.AttributeValue, "HashSet<byte[]>", null, null,
            """
            Entity.ToDynamoDb | BS = typedEntity.GoldenProp.Select(x => new MemoryStream(x)).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.BS != null && goldenpropValue.BS.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", "Binary Set", goldenpropValue.BS.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new HashSet<byte[]>(goldenpropValue.BS.Select(x => x.ToArray()));
            """),
        new(ScalarConversionForm.AttributeValue, "List<Color>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { S = x != null ? x.ToString() : string.Empty }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<Gold.Color>(goldenpropValue.L.Select(x => x.S));
            """),
        new(ScalarConversionForm.AttributeValue, "HashSet<Color>", null, null,
            """
            Entity.ToDynamoDb | throw new NotSupportedException($"HashSet<Gold.Color> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            Entity.FromDynamoDb | throw new NotSupportedException($"HashSet<Gold.Color> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            """),
        new(ScalarConversionForm.AttributeValue, "List<DateTime>", "Utc", null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { S = x.ToString("O") }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<System.DateTime>(goldenpropValue.L.Select(x => DateTime.Parse(x.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind)));
            """),
        new(ScalarConversionForm.AttributeValue, "List<DateTime>", "Local", null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { S = x.ToString("O") }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<System.DateTime>(goldenpropValue.L.Select(x => DateTime.Parse(x.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind)));
            """),
        new(ScalarConversionForm.AttributeValue, "List<DateTime>", null, "yyyy-MM-dd",
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { S = x.ToString("O") }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<System.DateTime>(goldenpropValue.L.Select(x => DateTime.Parse(x.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind)));
            """),
        new(ScalarConversionForm.AttributeValue, "HashSet<DateTime>", "Utc", null,
            """
            Entity.ToDynamoDb | throw new NotSupportedException($"HashSet<System.DateTime> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            Entity.FromDynamoDb | throw new NotSupportedException($"HashSet<System.DateTime> is not supported. Use HashSet<string>, HashSet<int>, HashSet<decimal>, or HashSet<byte[]>");
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "List<int>", null, "D5",
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { N = x.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<int>(goldenpropValue.L.Select(x => int.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.AttributeValue, "List<int?>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { N = x.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<int>(goldenpropValue.L.Select(x => int.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        new(ScalarConversionForm.AttributeValue, "List<DateTime?>", null, null,
            """
            Entity.ToDynamoDb | L = typedEntity.GoldenProp.Select(x => new AttributeValue { S = x.ToString("O") }).ToList()
            Entity.FromDynamoDb | if (goldenpropValue.L != null && goldenpropValue.L.Count > 0)
            Entity.FromDynamoDb | "GoldenProp", goldenpropValue.L.Count);
            Entity.FromDynamoDb | entity.GoldenProp = new List<System.DateTime>(goldenpropValue.L.Select(x => DateTime.Parse(x.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind)));
            """),
        new(ScalarConversionForm.AttributeValue, "Dictionary<string, string>", null, null,
            """
            Entity.ToDynamoDb | goldenpropMap[kvp.Key] = new AttributeValue { S = kvp.Value };
            """),
        new(ScalarConversionForm.AttributeValue, "Dictionary<string, int>", null, null,
            """
            <no conversion line>
            """),
        // #277: the text of a dictionary value is Convert.ToString(value, InvariantCulture).
        new(ScalarConversionForm.AttributeValue, "Dictionary<string, object>", null, null,
            """
            Entity.ToDynamoDb | goldenpropMap[kvp.Key] = new AttributeValue { S = Convert.ToString(kvp.Value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty };
            """),

        // ---- Encrypted text: the plaintext that the encryptor receives and returns ----
        new(ScalarConversionForm.EncryptedText, "string", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp);
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "int", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!int.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2). A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "int?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!int.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "long", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!long.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2). A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "long?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!long.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "short", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!short.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2). A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "short?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!short.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "byte", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!byte.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2). A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "byte?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!byte.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "sbyte", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!sbyte.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2). A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "sbyte?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!sbyte.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "ushort", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!ushort.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2). A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "ushort?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!ushort.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "uint", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!uint.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2). A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "uint?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!uint.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "ulong", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!ulong.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2). A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "ulong?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!ulong.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "float", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!float.TryParse(GoldenPropString, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2). A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "float?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!float.TryParse(GoldenPropString, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "double", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!double.TryParse(GoldenPropString, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2). A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "double?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!double.TryParse(GoldenPropString, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "decimal", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!decimal.TryParse(GoldenPropString, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2). A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "decimal?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!decimal.TryParse(GoldenPropString, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "bool", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString());
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!bool.TryParse(GoldenPropString, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "bool?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.ToString()!);
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!bool.TryParse(GoldenPropString, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text.
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "DateTime", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!DateTime.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = DateTime.SpecifyKind(GoldenPropParsed, DateTimeKind.Unspecified);
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text. A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "DateTime?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!DateTime.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = DateTime.SpecifyKind(GoldenPropParsed, DateTimeKind.Unspecified);
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text.
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "DateTimeOffset", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!DateTimeOffset.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text. A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "DateTimeOffset?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!DateTimeOffset.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text.
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "DateOnly", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!DateOnly.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text. A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "DateOnly?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!DateOnly.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text.
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "TimeOnly", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!TimeOnly.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text. A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "TimeOnly?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!TimeOnly.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "TimeSpan", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!long.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = TimeSpan.FromTicks(GoldenPropParsed);
            """),
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "TimeSpan?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!long.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = TimeSpan.FromTicks(GoldenPropParsed);
            """),
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "char", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString());
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!char.TryParse(GoldenPropString, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "char?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.ToString()!);
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!char.TryParse(GoldenPropString, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "Guid", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString());
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!Guid.TryParse(GoldenPropString, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "Guid?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.ToString()!);
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!Guid.TryParse(GoldenPropString, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        new(ScalarConversionForm.EncryptedText, "Ulid", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString());
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | entity.GoldenProp = System.Ulid.Parse(GoldenPropString);
            """),
        new(ScalarConversionForm.EncryptedText, "Ulid?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.ToString()!);
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | entity.GoldenProp = System.Ulid.Parse(GoldenPropString);
            """),
        // #344, #314: an encrypted enum is stored as its name and read with Enum.TryParse (the row had {type}.Parse(text), which does not compile for an enum); a text that does not parse throws the sanitized FormatException.
        new(ScalarConversionForm.EncryptedText, "Color", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString());
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!Enum.TryParse<Gold.Color>(GoldenPropString, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #344, #314: an encrypted enum is stored as its name and read with Enum.TryParse (the row had {type}.Parse(text), which does not compile for an enum); a text that does not parse throws the sanitized FormatException.
        new(ScalarConversionForm.EncryptedText, "Color?", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.ToString()!);
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!Enum.TryParse<Gold.Color>(GoldenPropString, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text.
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "DateTime", "Utc", null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!DateTime.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = DateTime.SpecifyKind(GoldenPropParsed, DateTimeKind.Utc);
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text.
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "DateTime", "Local", null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!DateTime.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = DateTime.SpecifyKind(GoldenPropParsed, DateTimeKind.Local);
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text.
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "DateTime", "Unspecified", null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!DateTime.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = DateTime.SpecifyKind(GoldenPropParsed, DateTimeKind.Unspecified);
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text.
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "DateTime", "Utc", "yyyy-MM-dd",
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!DateTime.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = DateTime.SpecifyKind(GoldenPropParsed, DateTimeKind.Utc);
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text.
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "DateTime", null, "yyyy-MM-dd",
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!DateTime.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = DateTime.SpecifyKind(GoldenPropParsed, DateTimeKind.Unspecified);
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text. A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "DateTime?", "Utc", null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!DateTime.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = DateTime.SpecifyKind(GoldenPropParsed, DateTimeKind.Utc);
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text. A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "DateTime?", "Local", null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!DateTime.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = DateTime.SpecifyKind(GoldenPropParsed, DateTimeKind.Local);
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text. A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "DateTime?", "Unspecified", null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!DateTime.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = DateTime.SpecifyKind(GoldenPropParsed, DateTimeKind.Unspecified);
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text. A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "DateTime?", "Utc", "yyyy-MM-dd",
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!DateTime.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = DateTime.SpecifyKind(GoldenPropParsed, DateTimeKind.Utc);
            """),
        // #305: an encrypted DateTime, DateTimeOffset, DateOnly or TimeOnly is written as ToString("O", InvariantCulture) and read with ParseExact("O"); there is no fallback to the old current-culture text (decision A2). Put and Update write the same text. A nullable property is read with .Value after the null check, because Nullable<T> has no ToString(string, IFormatProvider).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "DateTime?", null, "yyyy-MM-dd",
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp!.Value.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!DateTime.TryParseExact(GoldenPropString, "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = DateTime.SpecifyKind(GoldenPropParsed, DateTimeKind.Unspecified);
            """),
        // #277: an encrypted number is written with ToString(InvariantCulture) and read with the invariant culture and no AllowThousands; there is no fallback to the old current-culture text (decision A2).
        // #344: the decrypted text is parsed with TryParse, so the exception does not quote it; a text that does not parse throws a FormatException that names the property and the type (the throw line holds no value and is not a conversion line of the probe).
        new(ScalarConversionForm.EncryptedText, "int", null, "D5",
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | if (!int.TryParse(GoldenPropString, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var GoldenPropParsed))
            Entity.FromDynamoDbAsync | entity.GoldenProp = GoldenPropParsed;
            """),
        new(ScalarConversionForm.EncryptedText, "byte[]", null, null,
            """
            Entity.ToDynamoDbAsync | var GoldenPropPlaintext = System.Text.Encoding.UTF8.GetBytes(typedEntity.GoldenProp.ToString());
            Entity.ToDynamoDbAsync | item["golden_attr"] = new AttributeValue { B = new MemoryStream(GoldenPropCiphertext) };
            Entity.FromDynamoDbAsync | if (goldenpropValue.B != null)
            Entity.FromDynamoDbAsync | using (var ms = goldenpropValue.B)
            Entity.FromDynamoDbAsync | GoldenPropCiphertext = ms.ToArray();
            Entity.FromDynamoDbAsync | var GoldenPropString = System.Text.Encoding.UTF8.GetString(GoldenPropPlaintext);
            Entity.FromDynamoDbAsync | entity.GoldenProp = byte[].Parse(GoldenPropString);
            """),

        // ---- Key text: partition key with Prefix on the property ----
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "string", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp, "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "int", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = int.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "long", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = long.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "short", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = short.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "byte", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = byte.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "sbyte", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = sbyte.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "ushort", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = ushort.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "uint", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = uint.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "ulong", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = ulong.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "float", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = float.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "double", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = double.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "decimal", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = decimal.Parse(goldenpropValue.N, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "bool", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { BOOL = typedEntity.GoldenProp };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.BOOL ?? false;
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString();
            """),
        // #304: the key text of a DateTime is yyyy-MM-ddTHH:mm:ss.fffZ in the invariant culture (the calendar and time separator of the current culture play no part), the clock time without a conversion, read with ParseExact in the invariant culture and no fallback to old text.
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "DateTime", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O") };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(DateTime.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind), DateTimeKind.Unspecified);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #305: a DateTimeOffset is read with DateTimeOffset.Parse(text, InvariantCulture), so the current culture and its calendar play no part (the stored text is the invariant "O" text).
        // #304: the key text of a DateTimeOffset is the UTC instant (ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", InvariantCulture)), read with ParseExact as offset +00:00.
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "DateTimeOffset", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O") };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = DateTimeOffset.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #295: the key text of a DateOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "DateOnly", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = DateOnly.ParseExact(goldenpropValue.S, "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #295: the key text of a TimeOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "TimeOnly", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = TimeOnly.ParseExact(goldenpropValue.S, "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "Guid", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString() };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = Guid.Parse(goldenpropValue.S);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString();
            """),
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "Ulid", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString() };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = Ulid.Parse(goldenpropValue.S);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString();
            """),
        new(ScalarConversionForm.KeyTextPartitionPrefixed, "Color", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString() };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = Enum.Parse<Gold.Color>(goldenpropValue.S);
            Entity.Pk | var keyValue = "G#" + goldenProp.ToString();
            """),

        // ---- Key text: sort key with Prefix on the property ----
        new(ScalarConversionForm.KeyTextSortPrefixed, "string", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp, "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortPrefixed, "int", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = int.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortPrefixed, "long", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = long.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortPrefixed, "short", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = short.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortPrefixed, "byte", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = byte.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortPrefixed, "sbyte", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = sbyte.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortPrefixed, "ushort", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = ushort.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortPrefixed, "uint", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = uint.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortPrefixed, "ulong", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = ulong.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortPrefixed, "float", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = float.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortPrefixed, "double", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = double.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortPrefixed, "decimal", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = decimal.Parse(goldenpropValue.N, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.KeyTextSortPrefixed, "bool", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { BOOL = typedEntity.GoldenProp };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.BOOL ?? false;
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString();
            """),
        // #304: the key text of a DateTime is yyyy-MM-ddTHH:mm:ss.fffZ in the invariant culture (the calendar and time separator of the current culture play no part), the clock time without a conversion, read with ParseExact in the invariant culture and no fallback to old text.
        new(ScalarConversionForm.KeyTextSortPrefixed, "DateTime", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O") };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(DateTime.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind), DateTimeKind.Unspecified);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #305: a DateTimeOffset is read with DateTimeOffset.Parse(text, InvariantCulture), so the current culture and its calendar play no part (the stored text is the invariant "O" text).
        // #304: the key text of a DateTimeOffset is the UTC instant (ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", InvariantCulture)), read with ParseExact as offset +00:00.
        new(ScalarConversionForm.KeyTextSortPrefixed, "DateTimeOffset", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O") };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = DateTimeOffset.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #295: the key text of a DateOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextSortPrefixed, "DateOnly", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = DateOnly.ParseExact(goldenpropValue.S, "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #295: the key text of a TimeOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextSortPrefixed, "TimeOnly", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = TimeOnly.ParseExact(goldenpropValue.S, "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.KeyTextSortPrefixed, "Guid", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString() };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = Guid.Parse(goldenpropValue.S);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString();
            """),
        new(ScalarConversionForm.KeyTextSortPrefixed, "Ulid", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString() };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = Ulid.Parse(goldenpropValue.S);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString();
            """),
        new(ScalarConversionForm.KeyTextSortPrefixed, "Color", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString() };
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = Oproto.FluentDynamoDb.Utility.KeyPrefixHelper.ApplyKeyPrefix(typedEntity.GoldenProp.ToString(), "G", "#", resolvedMode) };
            Entity.FromDynamoDb | entity.GoldenProp = Enum.Parse<Gold.Color>(goldenpropValue.S);
            Entity.Sk | var keyValue = "G#" + goldenProp.ToString();
            """),

        // ---- Key text: computed partition key, Separator ----
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "int", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = int.Parse(pkParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: int.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "int?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = int.Parse(pkParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.static | return (GoldenProp: int.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "long", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = long.Parse(pkParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: long.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "long?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = long.Parse(pkParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.static | return (GoldenProp: long.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "short", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = short.Parse(pkParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: short.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "short?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = short.Parse(pkParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.static | return (GoldenProp: short.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "byte", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = byte.Parse(pkParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: byte.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "byte?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = byte.Parse(pkParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.static | return (GoldenProp: byte.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "sbyte", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = sbyte.Parse(pkParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: sbyte.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "sbyte?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = sbyte.Parse(pkParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.static | return (GoldenProp: sbyte.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "ushort", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = ushort.Parse(pkParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: ushort.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "ushort?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = ushort.Parse(pkParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.static | return (GoldenProp: ushort.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "uint", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = uint.Parse(pkParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: uint.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "uint?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = uint.Parse(pkParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.static | return (GoldenProp: uint.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "ulong", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = ulong.Parse(pkParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: ulong.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "ulong?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = ulong.Parse(pkParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.static | return (GoldenProp: ulong.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "float", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = float.Parse(pkParts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: float.Parse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "float?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = float.Parse(pkParts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.static | return (GoldenProp: float.Parse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "double", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = double.Parse(pkParts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: double.Parse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "double?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = double.Parse(pkParts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.static | return (GoldenProp: double.Parse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "decimal", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = decimal.Parse(pkParts[0], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: decimal.Parse(parts[0], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "decimal?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = decimal.Parse(pkParts[0], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            Entity.static | return (GoldenProp: decimal.Parse(parts[0], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "bool", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString() + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = bool.Parse(pkParts[0]);
            Entity.Pk | var keyValue = goldenProp.ToString() + "#" + marker;
            Entity.static | return (GoldenProp: bool.Parse(parts[0]), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "bool?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = bool.Parse(pkParts[0]);
            Entity.static | return (GoldenProp: bool.Parse(parts[0]), Marker: parts[1]);
            """),
        // #304: the key text of a DateTime is yyyy-MM-ddTHH:mm:ss.fffZ in the invariant culture (the calendar and time separator of the current culture play no part), the clock time without a conversion, read with ParseExact in the invariant culture and no fallback to old text.
        new(ScalarConversionForm.KeyTextPartitionSeparator, "DateTime", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.ParseExact(pkParts[0], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal);
            Entity.Pk | var keyValue = goldenProp.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: DateTime.ParseExact(parts[0], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal), Marker: parts[1]);
            """),
        // #304: the key text of a DateTime is yyyy-MM-ddTHH:mm:ss.fffZ in the invariant culture (the calendar and time separator of the current culture play no part), the clock time without a conversion, read with ParseExact in the invariant culture and no fallback to old text.
        new(ScalarConversionForm.KeyTextPartitionSeparator, "DateTime?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.ParseExact(pkParts[0], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal);
            Entity.static | return (GoldenProp: DateTime.ParseExact(parts[0], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal), Marker: parts[1]);
            """),
        // #304: the key text of a DateTimeOffset is the UTC instant (ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", InvariantCulture)), read with ParseExact as offset +00:00.
        new(ScalarConversionForm.KeyTextPartitionSeparator, "DateTimeOffset", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = DateTimeOffset.ParseExact(pkParts[0], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal);
            Entity.Pk | var keyValue = goldenProp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: DateTimeOffset.ParseExact(parts[0], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal), Marker: parts[1]);
            """),
        // #304: the key text of a DateTimeOffset is the UTC instant (ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", InvariantCulture)), read with ParseExact as offset +00:00.
        new(ScalarConversionForm.KeyTextPartitionSeparator, "DateTimeOffset?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = DateTimeOffset.ParseExact(pkParts[0], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal);
            Entity.static | return (GoldenProp: DateTimeOffset.ParseExact(parts[0], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal), Marker: parts[1]);
            """),
        // #295: the key text of a DateOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "DateOnly", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = DateOnly.ParseExact(pkParts[0], "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = goldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: DateOnly.ParseExact(parts[0], "O", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295: the key text of a DateOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "DateOnly?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = DateOnly.ParseExact(pkParts[0], "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.static | return (GoldenProp: DateOnly.ParseExact(parts[0], "O", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295: the key text of a TimeOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "TimeOnly", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = TimeOnly.ParseExact(pkParts[0], "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = goldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: TimeOnly.ParseExact(parts[0], "O", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295: the key text of a TimeOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextPartitionSeparator, "TimeOnly?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = TimeOnly.ParseExact(pkParts[0], "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.static | return (GoldenProp: TimeOnly.ParseExact(parts[0], "O", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "TimeSpan", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = TimeSpan.FromTicks(long.Parse(pkParts[0], System.Globalization.CultureInfo.InvariantCulture));
            Entity.Pk | var keyValue = goldenProp.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: TimeSpan.FromTicks(long.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture)), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "TimeSpan?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp?.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = TimeSpan.FromTicks(long.Parse(pkParts[0], System.Globalization.CultureInfo.InvariantCulture));
            Entity.Pk | var keyValue = goldenProp?.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: TimeSpan.FromTicks(long.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture)), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "char", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString() + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = char.Parse(pkParts[0]);
            Entity.Pk | var keyValue = goldenProp.ToString() + "#" + marker;
            Entity.static | return (GoldenProp: char.Parse(parts[0]), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "char?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = char.Parse(pkParts[0]);
            Entity.static | return (GoldenProp: char.Parse(parts[0]), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "Guid", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString() + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = Guid.Parse(pkParts[0]);
            Entity.Pk | var keyValue = goldenProp.ToString() + "#" + marker;
            Entity.static | return (GoldenProp: Guid.Parse(parts[0]), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "Guid?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = Guid.Parse(pkParts[0]);
            Entity.static | return (GoldenProp: Guid.Parse(parts[0]), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "Ulid", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString() + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = Ulid.Parse(pkParts[0]);
            Entity.Pk | var keyValue = goldenProp.ToString() + "#" + marker;
            Entity.static | return (GoldenProp: Ulid.Parse(parts[0]), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "Ulid?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = Ulid.Parse(pkParts[0]);
            Entity.static | return (GoldenProp: Ulid.Parse(parts[0]), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "Color", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = typedEntity.GoldenProp.ToString() + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = Enum.Parse<Gold.Color>(pkParts[0]);
            Entity.Pk | var keyValue = goldenProp.ToString() + "#" + marker;
            Entity.static | return (GoldenProp: Enum.Parse<Gold.Color>(parts[0]), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "Color?", null, null,
            """
            Entity.FromDynamoDb | entity.GoldenProp = Enum.Parse<Gold.Color>(pkParts[0]);
            Entity.static | return (GoldenProp: Enum.Parse<Gold.Color>(parts[0]), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextPartitionSeparator, "string", null, null,
            """
            <no conversion line>
            """),

        // ---- Key text: computed sort key, Separator ----
        new(ScalarConversionForm.KeyTextSortSeparator, "string", null, null,
            """
            <no conversion line>
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSeparator, "int", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = int.Parse(skParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: int.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSeparator, "long", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = long.Parse(skParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: long.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSeparator, "short", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = short.Parse(skParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: short.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSeparator, "byte", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = byte.Parse(skParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: byte.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSeparator, "sbyte", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = sbyte.Parse(skParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: sbyte.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSeparator, "ushort", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = ushort.Parse(skParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: ushort.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSeparator, "uint", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = uint.Parse(skParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: uint.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSeparator, "ulong", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = ulong.Parse(skParts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: ulong.Parse(parts[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSeparator, "float", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = float.Parse(skParts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: float.Parse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSeparator, "double", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = double.Parse(skParts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: double.Parse(parts[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSeparator, "decimal", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = decimal.Parse(skParts[0], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: decimal.Parse(parts[0], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextSortSeparator, "bool", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString() + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = bool.Parse(skParts[0]);
            Entity.Sk | var keyValue = goldenProp.ToString() + "#" + marker;
            Entity.static | return (GoldenProp: bool.Parse(parts[0]), Marker: parts[1]);
            """),
        // #304: the key text of a DateTime is yyyy-MM-ddTHH:mm:ss.fffZ in the invariant culture (the calendar and time separator of the current culture play no part), the clock time without a conversion, read with ParseExact in the invariant culture and no fallback to old text.
        new(ScalarConversionForm.KeyTextSortSeparator, "DateTime", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.ParseExact(skParts[0], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal);
            Entity.Sk | var keyValue = goldenProp.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: DateTime.ParseExact(parts[0], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal), Marker: parts[1]);
            """),
        // #304: the key text of a DateTimeOffset is the UTC instant (ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", InvariantCulture)), read with ParseExact as offset +00:00.
        new(ScalarConversionForm.KeyTextSortSeparator, "DateTimeOffset", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = DateTimeOffset.ParseExact(skParts[0], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal);
            Entity.Sk | var keyValue = goldenProp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: DateTimeOffset.ParseExact(parts[0], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal), Marker: parts[1]);
            """),
        // #295: the key text of a DateOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextSortSeparator, "DateOnly", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = DateOnly.ParseExact(skParts[0], "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = goldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: DateOnly.ParseExact(parts[0], "O", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        // #295: the key text of a TimeOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextSortSeparator, "TimeOnly", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = TimeOnly.ParseExact(skParts[0], "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = goldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: TimeOnly.ParseExact(parts[0], "O", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextSortSeparator, "TimeSpan", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = TimeSpan.FromTicks(long.Parse(skParts[0], System.Globalization.CultureInfo.InvariantCulture));
            Entity.Sk | var keyValue = goldenProp.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) + "#" + marker;
            Entity.static | return (GoldenProp: TimeSpan.FromTicks(long.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture)), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextSortSeparator, "char", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString() + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = char.Parse(skParts[0]);
            Entity.Sk | var keyValue = goldenProp.ToString() + "#" + marker;
            Entity.static | return (GoldenProp: char.Parse(parts[0]), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextSortSeparator, "Guid", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString() + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = Guid.Parse(skParts[0]);
            Entity.Sk | var keyValue = goldenProp.ToString() + "#" + marker;
            Entity.static | return (GoldenProp: Guid.Parse(parts[0]), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextSortSeparator, "Ulid", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString() + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = Ulid.Parse(skParts[0]);
            Entity.Sk | var keyValue = goldenProp.ToString() + "#" + marker;
            Entity.static | return (GoldenProp: Ulid.Parse(parts[0]), Marker: parts[1]);
            """),
        new(ScalarConversionForm.KeyTextSortSeparator, "Color", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = typedEntity.GoldenProp.ToString() + "#" + typedEntity.Marker;
            Entity.FromDynamoDb | entity.GoldenProp = Enum.Parse<Gold.Color>(skParts[0]);
            Entity.Sk | var keyValue = goldenProp.ToString() + "#" + marker;
            Entity.static | return (GoldenProp: Enum.Parse<Gold.Color>(parts[0]), Marker: parts[1]);
            """),

        // ---- Key text: computed partition key, named-placeholder Format ----
        new(ScalarConversionForm.KeyTextPartitionFormat, "string", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionFormat, "int", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = int.Parse(pkParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: int.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionFormat, "long", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = long.Parse(pkParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: long.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionFormat, "short", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = short.Parse(pkParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: short.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionFormat, "byte", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = byte.Parse(pkParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: byte.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionFormat, "sbyte", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = sbyte.Parse(pkParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: sbyte.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionFormat, "ushort", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = ushort.Parse(pkParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: ushort.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionFormat, "uint", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = uint.Parse(pkParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: uint.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionFormat, "ulong", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = ulong.Parse(pkParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: ulong.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionFormat, "float", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = float.Parse(pkParts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: float.Parse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionFormat, "double", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = double.Parse(pkParts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: double.Parse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextPartitionFormat, "decimal", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = decimal.Parse(pkParts[1], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: decimal.Parse(parts[1], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextPartitionFormat, "bool", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = bool.Parse(pkParts[1]);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(), marker);
            Entity.static | return (GoldenProp: bool.Parse(parts[1]), Marker: parts[3]);
            """),
        // Issue #326: the mapper writes a DateTime without a format specifier as the key text of Keys.Pk
        // (ScalarConversionEmitter.KeyFormatArgument), not as the culture's default DateTime text.
        // #304: the key text of a DateTime is yyyy-MM-ddTHH:mm:ss.fffZ in the invariant culture (the calendar and time separator of the current culture play no part), the clock time without a conversion, read with ParseExact in the invariant culture and no fallback to old text.
        new(ScalarConversionForm.KeyTextPartitionFormat, "DateTime", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.ParseExact(pkParts[1], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: DateTime.ParseExact(parts[1], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal), Marker: parts[3]);
            """),
        // #304: the key text of a DateTimeOffset is the UTC instant (ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", InvariantCulture)), read with ParseExact as offset +00:00.
        new(ScalarConversionForm.KeyTextPartitionFormat, "DateTimeOffset", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = DateTimeOffset.ParseExact(pkParts[1], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: DateTimeOffset.ParseExact(parts[1], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal), Marker: parts[3]);
            """),
        // #295: the key text of a DateOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextPartitionFormat, "DateOnly", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = DateOnly.ParseExact(pkParts[1], "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: DateOnly.ParseExact(parts[1], "O", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295: the key text of a TimeOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextPartitionFormat, "TimeOnly", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = TimeOnly.ParseExact(pkParts[1], "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: TimeOnly.ParseExact(parts[1], "O", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextPartitionFormat, "TimeSpan", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = TimeSpan.FromTicks(long.Parse(pkParts[1], System.Globalization.CultureInfo.InvariantCulture));
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: TimeSpan.FromTicks(long.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture)), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextPartitionFormat, "char", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = char.Parse(pkParts[1]);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(), marker);
            Entity.static | return (GoldenProp: char.Parse(parts[1]), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextPartitionFormat, "Guid", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = Guid.Parse(pkParts[1]);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(), marker);
            Entity.static | return (GoldenProp: Guid.Parse(parts[1]), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextPartitionFormat, "Ulid", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = Ulid.Parse(pkParts[1]);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(), marker);
            Entity.static | return (GoldenProp: Ulid.Parse(parts[1]), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextPartitionFormat, "Color", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = Enum.Parse<Gold.Color>(pkParts[1]);
            Entity.Pk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(), marker);
            Entity.static | return (GoldenProp: Enum.Parse<Gold.Color>(parts[1]), Marker: parts[3]);
            """),
        // #295: a placeholder with a format specifier is written by string.Format with the invariant culture and read with the same invariant NumberStyles as a number without a specifier (a text of the old culture form fails with a FormatException).
        new(ScalarConversionForm.KeyTextPartitionFormat, "int", null, "D4",
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:D4}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = int.Parse(pkParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:D4}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: int.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295: a placeholder with a format specifier is written by string.Format with the invariant culture and read with the same invariant NumberStyles as a number without a specifier (a text of the old culture form fails with a FormatException).
        new(ScalarConversionForm.KeyTextPartitionFormat, "long", null, "D8",
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:D8}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = long.Parse(pkParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:D8}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: long.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295: a placeholder with a format specifier is written by string.Format with the invariant culture and read with the same invariant NumberStyles as a number without a specifier (a text of the old culture form fails with a FormatException).
        new(ScalarConversionForm.KeyTextPartitionFormat, "decimal", null, "F2",
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:F2}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = decimal.Parse(pkParts[1], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:F2}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: decimal.Parse(parts[1], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295: a placeholder with a format specifier is written by string.Format with the invariant culture and read with the same invariant NumberStyles as a number without a specifier (a text of the old culture form fails with a FormatException).
        new(ScalarConversionForm.KeyTextPartitionFormat, "double", null, "F2",
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:F2}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = double.Parse(pkParts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:F2}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: double.Parse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295: a DateTime with a format specifier is written by string.Format with the invariant culture and read with DateTime.ParseExact of that specifier in the invariant culture (the text is not the key text).
        new(ScalarConversionForm.KeyTextPartitionFormat, "DateTime", null, "yyyy-MM-dd",
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:yyyy-MM-dd}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.ParseExact(pkParts[1], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind);
            Entity.Pk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:yyyy-MM-dd}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: DateTime.ParseExact(parts[1], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind), Marker: parts[3]);
            """),
        // #304: a DateTimeOffset with a format specifier is written by string.Format with the invariant culture and read with DateTimeOffset.ParseExact of that specifier in the invariant culture (a specifier such as O keeps the offset).
        new(ScalarConversionForm.KeyTextPartitionFormat, "DateTimeOffset", null, "yyyy-MM-dd",
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:yyyy-MM-dd}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = DateTimeOffset.ParseExact(pkParts[1], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:yyyy-MM-dd}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: DateTimeOffset.ParseExact(parts[1], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295: a DateOnly with a format specifier is written by string.Format with the invariant culture and read with DateOnly.ParseExact of that specifier in the invariant culture.
        new(ScalarConversionForm.KeyTextPartitionFormat, "DateOnly", null, "yyyy-MM-dd",
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:yyyy-MM-dd}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = DateOnly.ParseExact(pkParts[1], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:yyyy-MM-dd}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: DateOnly.ParseExact(parts[1], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295: a TimeOnly with a format specifier is written by string.Format with the invariant culture and read with TimeOnly.ParseExact of that specifier in the invariant culture.
        new(ScalarConversionForm.KeyTextPartitionFormat, "TimeOnly", null, "HH:mm",
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:HH:mm}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = TimeOnly.ParseExact(pkParts[1], "HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Pk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:HH:mm}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: TimeOnly.ParseExact(parts[1], "HH:mm", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextPartitionFormat, "TimeSpan", null, "c",
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:c}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = TimeSpan.FromTicks(long.Parse(pkParts[1], System.Globalization.CultureInfo.InvariantCulture));
            Entity.Pk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:c}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: TimeSpan.FromTicks(long.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture)), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextPartitionFormat, "Guid", null, "N",
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:N}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = Guid.Parse(pkParts[1]);
            Entity.Pk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:N}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: Guid.Parse(parts[1]), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextPartitionFormat, "Color", null, "D",
            """
            Entity.ToDynamoDb | typedEntity.Pk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:D}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = Enum.Parse<Gold.Color>(pkParts[1]);
            Entity.Pk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:D}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: Enum.Parse<Gold.Color>(parts[1]), Marker: parts[3]);
            """),

        // ---- Key text: computed sort key, named-placeholder Format ----
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortFormat, "int", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = int.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: int.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortFormat, "int?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = int.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: int.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortFormat, "long", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = long.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: long.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortFormat, "long?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = long.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: long.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortFormat, "short", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = short.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: short.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "short?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = short.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: short.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortFormat, "byte", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = byte.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: byte.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "byte?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = byte.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: byte.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortFormat, "sbyte", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = sbyte.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: sbyte.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "sbyte?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = sbyte.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: sbyte.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortFormat, "ushort", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = ushort.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: ushort.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "ushort?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = ushort.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: ushort.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortFormat, "uint", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = uint.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: uint.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "uint?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = uint.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: uint.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortFormat, "ulong", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = ulong.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: ulong.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "ulong?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = ulong.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: ulong.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortFormat, "float", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = float.Parse(skParts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: float.Parse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortFormat, "float?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = float.Parse(skParts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: float.Parse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortFormat, "double", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = double.Parse(skParts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: double.Parse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortFormat, "double?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = double.Parse(skParts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: double.Parse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortFormat, "decimal", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = decimal.Parse(skParts[1], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: decimal.Parse(parts[1], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortFormat, "decimal?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = decimal.Parse(skParts[1], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: decimal.Parse(parts[1], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "bool", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = bool.Parse(skParts[1]);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(), marker);
            Entity.static | return (GoldenProp: bool.Parse(parts[1]), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "bool?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = bool.Parse(skParts[1]);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: bool.Parse(parts[1]), Marker: parts[3]);
            """),
        // Issue #326: the mapper writes a DateTime without a format specifier as the key text of Keys.Sk
        // (ScalarConversionEmitter.KeyFormatArgument), not as the culture's default DateTime text.
        // #304: the key text of a DateTime is yyyy-MM-ddTHH:mm:ss.fffZ in the invariant culture (the calendar and time separator of the current culture play no part), the clock time without a conversion, read with ParseExact in the invariant culture and no fallback to old text.
        new(ScalarConversionForm.KeyTextSortFormat, "DateTime", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.ParseExact(skParts[1], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: DateTime.ParseExact(parts[1], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal), Marker: parts[3]);
            """),
        // #304: the key text of a DateTime is yyyy-MM-ddTHH:mm:ss.fffZ in the invariant culture (the calendar and time separator of the current culture play no part), the clock time without a conversion, read with ParseExact in the invariant culture and no fallback to old text.
        new(ScalarConversionForm.KeyTextSortFormat, "DateTime?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.ParseExact(skParts[1], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: DateTime.ParseExact(parts[1], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal), Marker: parts[3]);
            """),
        // #304: the key text of a DateTimeOffset is the UTC instant (ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", InvariantCulture)), read with ParseExact as offset +00:00.
        new(ScalarConversionForm.KeyTextSortFormat, "DateTimeOffset", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = DateTimeOffset.ParseExact(skParts[1], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: DateTimeOffset.ParseExact(parts[1], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal), Marker: parts[3]);
            """),
        // #304: the key text of a DateTimeOffset is the UTC instant (ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", InvariantCulture)), read with ParseExact as offset +00:00.
        new(ScalarConversionForm.KeyTextSortFormat, "DateTimeOffset?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = DateTimeOffset.ParseExact(skParts[1], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: DateTimeOffset.ParseExact(parts[1], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal), Marker: parts[3]);
            """),
        // #295: the key text of a DateOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextSortFormat, "DateOnly", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = DateOnly.ParseExact(skParts[1], "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: DateOnly.ParseExact(parts[1], "O", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295: the key text of a DateOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextSortFormat, "DateOnly?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = DateOnly.ParseExact(skParts[1], "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: DateOnly.ParseExact(parts[1], "O", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295: the key text of a TimeOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextSortFormat, "TimeOnly", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = TimeOnly.ParseExact(skParts[1], "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: TimeOnly.ParseExact(parts[1], "O", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295: the key text of a TimeOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextSortFormat, "TimeOnly?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = TimeOnly.ParseExact(skParts[1], "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: TimeOnly.ParseExact(parts[1], "O", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "TimeSpan", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = TimeSpan.FromTicks(long.Parse(skParts[1], System.Globalization.CultureInfo.InvariantCulture));
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: TimeSpan.FromTicks(long.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture)), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "TimeSpan?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp?.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture), typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = TimeSpan.FromTicks(long.Parse(skParts[1], System.Globalization.CultureInfo.InvariantCulture));
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp?.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture), marker);
            Entity.static | return (GoldenProp: TimeSpan.FromTicks(long.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture)), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "char", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = char.Parse(skParts[1]);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(), marker);
            Entity.static | return (GoldenProp: char.Parse(parts[1]), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "char?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = char.Parse(skParts[1]);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: char.Parse(parts[1]), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "Guid", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = Guid.Parse(skParts[1]);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(), marker);
            Entity.static | return (GoldenProp: Guid.Parse(parts[1]), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "Guid?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = Guid.Parse(skParts[1]);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: Guid.Parse(parts[1]), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "Ulid", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = Ulid.Parse(skParts[1]);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(), marker);
            Entity.static | return (GoldenProp: Ulid.Parse(parts[1]), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "Ulid?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = Ulid.Parse(skParts[1]);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: Ulid.Parse(parts[1]), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "Color", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = Enum.Parse<Gold.Color>(skParts[1]);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp.ToString(), marker);
            Entity.static | return (GoldenProp: Enum.Parse<Gold.Color>(parts[1]), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "Color?", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = Enum.Parse<Gold.Color>(skParts[1]);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            Entity.static | return (GoldenProp: Enum.Parse<Gold.Color>(parts[1]), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "string", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.Sk | var keyValue = string.Format("G#{0}#M#{1}", goldenProp, marker);
            """),
        // #295: a placeholder with a format specifier is written by string.Format with the invariant culture and read with the same invariant NumberStyles as a number without a specifier (a text of the old culture form fails with a FormatException).
        new(ScalarConversionForm.KeyTextSortFormat, "int", null, "D4",
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:D4}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = int.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:D4}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: int.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295: a placeholder with a format specifier is written by string.Format with the invariant culture and read with the same invariant NumberStyles as a number without a specifier (a text of the old culture form fails with a FormatException).
        new(ScalarConversionForm.KeyTextSortFormat, "long", null, "D8",
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:D8}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = long.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:D8}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: long.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295: a placeholder with a format specifier is written by string.Format with the invariant culture and read with the same invariant NumberStyles as a number without a specifier (a text of the old culture form fails with a FormatException).
        new(ScalarConversionForm.KeyTextSortFormat, "decimal", null, "F2",
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:F2}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = decimal.Parse(skParts[1], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:F2}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: decimal.Parse(parts[1], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295: a placeholder with a format specifier is written by string.Format with the invariant culture and read with the same invariant NumberStyles as a number without a specifier (a text of the old culture form fails with a FormatException).
        new(ScalarConversionForm.KeyTextSortFormat, "double", null, "F2",
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:F2}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = double.Parse(skParts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:F2}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: double.Parse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295: a DateTime with a format specifier is written by string.Format with the invariant culture and read with DateTime.ParseExact of that specifier in the invariant culture (the text is not the key text).
        new(ScalarConversionForm.KeyTextSortFormat, "DateTime", null, "yyyy-MM-dd",
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:yyyy-MM-dd}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.ParseExact(skParts[1], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind);
            Entity.Sk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:yyyy-MM-dd}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: DateTime.ParseExact(parts[1], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind), Marker: parts[3]);
            """),
        // #304: a DateTimeOffset with a format specifier is written by string.Format with the invariant culture and read with DateTimeOffset.ParseExact of that specifier in the invariant culture (a specifier such as O keeps the offset).
        new(ScalarConversionForm.KeyTextSortFormat, "DateTimeOffset", null, "yyyy-MM-dd",
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:yyyy-MM-dd}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = DateTimeOffset.ParseExact(skParts[1], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:yyyy-MM-dd}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: DateTimeOffset.ParseExact(parts[1], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295: a DateOnly with a format specifier is written by string.Format with the invariant culture and read with DateOnly.ParseExact of that specifier in the invariant culture.
        new(ScalarConversionForm.KeyTextSortFormat, "DateOnly", null, "yyyy-MM-dd",
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:yyyy-MM-dd}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = DateOnly.ParseExact(skParts[1], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:yyyy-MM-dd}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: DateOnly.ParseExact(parts[1], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        // #295: a TimeOnly with a format specifier is written by string.Format with the invariant culture and read with TimeOnly.ParseExact of that specifier in the invariant culture.
        new(ScalarConversionForm.KeyTextSortFormat, "TimeOnly", null, "HH:mm",
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:HH:mm}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = TimeOnly.ParseExact(skParts[1], "HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:HH:mm}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: TimeOnly.ParseExact(parts[1], "HH:mm", System.Globalization.CultureInfo.InvariantCulture), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "TimeSpan", null, "c",
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:c}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = TimeSpan.FromTicks(long.Parse(skParts[1], System.Globalization.CultureInfo.InvariantCulture));
            Entity.Sk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:c}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: TimeSpan.FromTicks(long.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture)), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "Guid", null, "N",
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:N}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = Guid.Parse(skParts[1]);
            Entity.Sk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:N}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: Guid.Parse(parts[1]), Marker: parts[3]);
            """),
        new(ScalarConversionForm.KeyTextSortFormat, "Color", null, "D",
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:D}#M#{1}", typedEntity.GoldenProp, typedEntity.Marker);
            Entity.FromDynamoDb | entity.GoldenProp = Enum.Parse<Gold.Color>(skParts[1]);
            Entity.Sk | var keyValue = string.Format(System.Globalization.CultureInfo.InvariantCulture, "G#{0:D}#M#{1}", (object)goldenProp, marker);
            Entity.static | return (GoldenProp: Enum.Parse<Gold.Color>(parts[1]), Marker: parts[3]);
            """),

        // ---- Key text: computed sort key with one placeholder (single-value extraction) ----
        new(ScalarConversionForm.KeyTextSortSingle, "string", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSingle, "int", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.FromDynamoDb | entity.GoldenProp = int.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ExtractSkComponents | return int.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSingle, "long", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.FromDynamoDb | entity.GoldenProp = long.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ExtractSkComponents | return long.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSingle, "short", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.FromDynamoDb | entity.GoldenProp = short.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ExtractSkComponents | return short.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSingle, "byte", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.FromDynamoDb | entity.GoldenProp = byte.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ExtractSkComponents | return byte.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSingle, "sbyte", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.FromDynamoDb | entity.GoldenProp = sbyte.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ExtractSkComponents | return sbyte.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSingle, "ushort", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.FromDynamoDb | entity.GoldenProp = ushort.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ExtractSkComponents | return ushort.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSingle, "uint", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.FromDynamoDb | entity.GoldenProp = uint.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ExtractSkComponents | return uint.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSingle, "ulong", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.FromDynamoDb | entity.GoldenProp = ulong.Parse(skParts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ExtractSkComponents | return ulong.Parse(parts[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSingle, "float", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.FromDynamoDb | entity.GoldenProp = float.Parse(skParts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ExtractSkComponents | return float.Parse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSingle, "double", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.FromDynamoDb | entity.GoldenProp = double.Parse(skParts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ExtractSkComponents | return double.Parse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #295, #304: the key text of a number is ToString(InvariantCulture), read with the invariant culture and the NumberStyles of #277 (no thousands separator, so "1234,5" fails and never reads as 12345).
        new(ScalarConversionForm.KeyTextSortSingle, "decimal", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.FromDynamoDb | entity.GoldenProp = decimal.Parse(skParts[1], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ExtractSkComponents | return decimal.Parse(parts[1], System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.KeyTextSortSingle, "bool", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp);
            Entity.FromDynamoDb | entity.GoldenProp = bool.Parse(skParts[1]);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString());
            Entity.ExtractSkComponents | return bool.Parse(parts[1]);
            """),
        // Issue #326: the mapper writes a DateTime without a format specifier as the key text of Keys.Sk.
        // #304: the key text of a DateTime is yyyy-MM-ddTHH:mm:ss.fffZ in the invariant culture (the calendar and time separator of the current culture play no part), the clock time without a conversion, read with ParseExact in the invariant culture and no fallback to old text.
        new(ScalarConversionForm.KeyTextSortSingle, "DateTime", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture));
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.ParseExact(skParts[1], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ExtractSkComponents | return DateTime.ParseExact(parts[1], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal);
            """),
        // #304: the key text of a DateTimeOffset is the UTC instant (ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", InvariantCulture)), read with ParseExact as offset +00:00.
        new(ScalarConversionForm.KeyTextSortSingle, "DateTimeOffset", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture));
            Entity.FromDynamoDb | entity.GoldenProp = DateTimeOffset.ParseExact(skParts[1], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ExtractSkComponents | return DateTimeOffset.ParseExact(parts[1], "yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal);
            """),
        // #295: the key text of a DateOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextSortSingle, "DateOnly", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.FromDynamoDb | entity.GoldenProp = DateOnly.ParseExact(skParts[1], "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ExtractSkComponents | return DateOnly.ParseExact(parts[1], "O", System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #295: the key text of a TimeOnly is its "O" form in the invariant culture, read with ParseExact (the extraction of the Keys class has the arm now, it used to throw).
        new(ScalarConversionForm.KeyTextSortSingle, "TimeOnly", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.FromDynamoDb | entity.GoldenProp = TimeOnly.ParseExact(skParts[1], "O", System.Globalization.CultureInfo.InvariantCulture);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            Entity.ExtractSkComponents | return TimeOnly.ParseExact(parts[1], "O", System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.KeyTextSortSingle, "TimeSpan", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.FromDynamoDb | entity.GoldenProp = TimeSpan.FromTicks(long.Parse(skParts[1], System.Globalization.CultureInfo.InvariantCulture));
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Entity.ExtractSkComponents | return TimeSpan.FromTicks(long.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture));
            """),
        new(ScalarConversionForm.KeyTextSortSingle, "char", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp);
            Entity.FromDynamoDb | entity.GoldenProp = char.Parse(skParts[1]);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString());
            Entity.ExtractSkComponents | return char.Parse(parts[1]);
            """),
        new(ScalarConversionForm.KeyTextSortSingle, "Guid", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp);
            Entity.FromDynamoDb | entity.GoldenProp = Guid.Parse(skParts[1]);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString());
            Entity.ExtractSkComponents | return Guid.Parse(parts[1]);
            """),
        new(ScalarConversionForm.KeyTextSortSingle, "Ulid", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp);
            Entity.FromDynamoDb | entity.GoldenProp = Ulid.Parse(skParts[1]);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString());
            Entity.ExtractSkComponents | return Ulid.Parse(parts[1]);
            """),
        new(ScalarConversionForm.KeyTextSortSingle, "Color", null, null,
            """
            Entity.ToDynamoDb | typedEntity.Sk = string.Format("G#{0}", typedEntity.GoldenProp);
            Entity.FromDynamoDb | entity.GoldenProp = Enum.Parse<Gold.Color>(skParts[1]);
            Entity.Sk | var keyValue = string.Format("G#{0}", goldenProp.ToString());
            Entity.ExtractSkComponents | return Enum.Parse<Gold.Color>(parts[1]);
            """),

        // ---- Key text: GSI partition key ----
        new(ScalarConversionForm.KeyTextGsi, "string", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.S;
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.KeyTextGsi, "int", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = int.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.KeyTextGsi, "long", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = long.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.KeyTextGsi, "short", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = short.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.KeyTextGsi, "byte", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = byte.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.KeyTextGsi, "sbyte", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = sbyte.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.KeyTextGsi, "ushort", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = ushort.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.KeyTextGsi, "uint", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = uint.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.KeyTextGsi, "ulong", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = ulong.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.KeyTextGsi, "float", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = float.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.KeyTextGsi, "double", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = double.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.KeyTextGsi, "decimal", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = decimal.Parse(goldenpropValue.N, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.KeyTextGsi, "bool", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { BOOL = typedEntity.GoldenProp };
            Entity.FromDynamoDb | entity.GoldenProp = goldenpropValue.BOOL ?? false;
            """),
        new(ScalarConversionForm.KeyTextGsi, "DateTime", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O") };
            Entity.FromDynamoDb | entity.GoldenProp = DateTime.SpecifyKind(DateTime.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind), DateTimeKind.Unspecified);
            """),
        // #305: a DateTimeOffset is read with DateTimeOffset.Parse(text, InvariantCulture), so the current culture and its calendar play no part (the stored text is the invariant "O" text).
        new(ScalarConversionForm.KeyTextGsi, "DateTimeOffset", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O") };
            Entity.FromDynamoDb | entity.GoldenProp = DateTimeOffset.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.KeyTextGsi, "DateOnly", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = DateOnly.ParseExact(goldenpropValue.S, "O", System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.KeyTextGsi, "TimeOnly", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = TimeOnly.ParseExact(goldenpropValue.S, "O", System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.KeyTextGsi, "TimeSpan", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { N = typedEntity.GoldenProp.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | entity.GoldenProp = TimeSpan.FromTicks(long.Parse(goldenpropValue.N, System.Globalization.CultureInfo.InvariantCulture));
            """),
        new(ScalarConversionForm.KeyTextGsi, "char", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString() };
            Entity.FromDynamoDb | entity.GoldenProp = char.Parse(goldenpropValue.S);
            """),
        new(ScalarConversionForm.KeyTextGsi, "Guid", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString() };
            Entity.FromDynamoDb | entity.GoldenProp = Guid.Parse(goldenpropValue.S);
            """),
        new(ScalarConversionForm.KeyTextGsi, "Ulid", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString() };
            Entity.FromDynamoDb | entity.GoldenProp = Ulid.Parse(goldenpropValue.S);
            """),
        new(ScalarConversionForm.KeyTextGsi, "Color", null, null,
            """
            Entity.ToDynamoDb | item["golden_attr"] = new AttributeValue { S = typedEntity.GoldenProp.ToString() };
            Entity.FromDynamoDb | entity.GoldenProp = Enum.Parse<Gold.Color>(goldenpropValue.S);
            """),

        // ---- Stream mapper: FromDynamoDbStream ----
        new(ScalarConversionForm.Stream, "string", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = goldenpropValue.S;
            """),
        new(ScalarConversionForm.Stream, "byte[]", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.B != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = goldenpropValue.B.ToArray();
            """),
        // #292: there is no JSON fallback any more. A type that has no stream conversion is not read: the property keeps its default and DYNDB131 reports it.
        new(ScalarConversionForm.Stream, "Uri", null, null,
            """
            <no conversion line>
            """),
        new(ScalarConversionForm.Stream, "Dictionary<string, string>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.M != null)
            StreamMapper.FromDynamoDbStream | var dict = new Dictionary<string, string>();
            StreamMapper.FromDynamoDbStream | foreach (var kvp in goldenpropValue.M)
            StreamMapper.FromDynamoDbStream | if (kvp.Value.S != null)
            StreamMapper.FromDynamoDbStream | dict[kvp.Key] = kvp.Value.S;
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = dict;
            """),
        // #292: a type with no stream conversion is not read: the property keeps its default and DYNDB131 reports it.
        new(ScalarConversionForm.Stream, "Dictionary<string, int>", null, null,
            """
            <no conversion line>
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.Stream, "int", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = int.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.Stream, "int?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = int.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.Stream, "long", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = long.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.Stream, "long?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = long.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.Stream, "short", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = short.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.Stream, "short?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = short.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.Stream, "byte", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = byte.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.Stream, "byte?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = byte.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "sbyte", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = sbyte.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "sbyte?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = sbyte.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "ushort", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = ushort.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "ushort?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = ushort.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "uint", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = uint.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "uint?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = uint.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "ulong", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = ulong.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "ulong?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = ulong.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.Stream, "float", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = float.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.Stream, "float?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = float.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.Stream, "double", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = double.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.Stream, "double?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = double.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.Stream, "decimal", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = decimal.Parse(goldenpropValue.N, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.Stream, "decimal?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = decimal.Parse(goldenpropValue.N, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.Stream, "bool", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.BOOL.HasValue)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = goldenpropValue.BOOL.Value;
            """),
        new(ScalarConversionForm.Stream, "bool?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.BOOL.HasValue)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = goldenpropValue.BOOL.Value;
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "DateTime", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = DateTime.SpecifyKind(DateTime.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind), DateTimeKind.Unspecified);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "DateTime?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = DateTime.SpecifyKind(DateTime.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind), DateTimeKind.Unspecified);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "DateTimeOffset", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = DateTimeOffset.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "DateTimeOffset?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = DateTimeOffset.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "DateOnly", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = DateOnly.ParseExact(goldenpropValue.S, "O", System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "DateOnly?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = DateOnly.ParseExact(goldenpropValue.S, "O", System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "TimeOnly", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = TimeOnly.ParseExact(goldenpropValue.S, "O", System.Globalization.CultureInfo.InvariantCulture);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "TimeOnly?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = TimeOnly.ParseExact(goldenpropValue.S, "O", System.Globalization.CultureInfo.InvariantCulture);
            """),
        new(ScalarConversionForm.Stream, "TimeSpan", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = TimeSpan.FromTicks(long.Parse(goldenpropValue.N, System.Globalization.CultureInfo.InvariantCulture));
            """),
        new(ScalarConversionForm.Stream, "TimeSpan?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.N != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = TimeSpan.FromTicks(long.Parse(goldenpropValue.N, System.Globalization.CultureInfo.InvariantCulture));
            """),
        new(ScalarConversionForm.Stream, "char", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = char.Parse(goldenpropValue.S);
            """),
        new(ScalarConversionForm.Stream, "char?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = char.Parse(goldenpropValue.S);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "Guid", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = Guid.Parse(goldenpropValue.S);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "Guid?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = Guid.Parse(goldenpropValue.S);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "Ulid", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = Ulid.Parse(goldenpropValue.S);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "Ulid?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = Ulid.Parse(goldenpropValue.S);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "Color", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = Enum.Parse<Gold.Color>(goldenpropValue.S);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "Color?", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = Enum.Parse<Gold.Color>(goldenpropValue.S);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "DateTime", "Utc", null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = DateTime.SpecifyKind(DateTime.Parse(goldenpropValue.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal), DateTimeKind.Utc);
            """),
        // #292: the type was read as JSON text from an S attribute (a bare ISO date is not valid JSON), and skipped when the attribute was not S. It is read with the conversion of the entity mapper, from the member that the entity mapper writes.
        new(ScalarConversionForm.Stream, "DateTime", null, "yyyy-MM-dd",
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | if (DateTime.TryParseExact(goldenpropValue.S, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = parsed;
            StreamMapper.FromDynamoDbStream | else
            StreamMapper.FromDynamoDbStream | throw new DynamoDbMappingException(
            StreamMapper.FromDynamoDbStream | $"Failed to parse the DateTime value '{goldenpropValue.S}' of property 'GoldenProp' (DynamoDB attribute: 'golden_attr') with the declared format string.");
            """),
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<string>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<string>(goldenpropValue.L.Select(x => x.S));
            """),
        new(ScalarConversionForm.Stream, "HashSet<string>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.SS != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new HashSet<string>(goldenpropValue.SS);
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<int>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<int>(goldenpropValue.L.Select(x => int.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "HashSet<int>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.NS != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new HashSet<int>(goldenpropValue.NS.Select(x => int.Parse(x, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<long>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<long>(goldenpropValue.L.Select(x => long.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "HashSet<long>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.NS != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new HashSet<long>(goldenpropValue.NS.Select(x => long.Parse(x, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<decimal>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<decimal>(goldenpropValue.L.Select(x => decimal.Parse(x.N, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "HashSet<decimal>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.NS != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new HashSet<decimal>(goldenpropValue.NS.Select(x => decimal.Parse(x, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<double>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<double>(goldenpropValue.L.Select(x => double.Parse(x.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "HashSet<double>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.NS != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new HashSet<double>(goldenpropValue.NS.Select(x => double.Parse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<float>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<float>(goldenpropValue.L.Select(x => float.Parse(x.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "HashSet<float>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.NS != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new HashSet<float>(goldenpropValue.NS.Select(x => float.Parse(x, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<short>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<short>(goldenpropValue.L.Select(x => short.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "HashSet<short>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.NS != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new HashSet<short>(goldenpropValue.NS.Select(x => short.Parse(x, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<byte>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<byte>(goldenpropValue.L.Select(x => byte.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "HashSet<byte>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.NS != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new HashSet<byte>(goldenpropValue.NS.Select(x => byte.Parse(x, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<sbyte>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<sbyte>(goldenpropValue.L.Select(x => sbyte.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #292: the row changed with the stream mapper.
        new(ScalarConversionForm.Stream, "HashSet<sbyte>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.NS != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new HashSet<sbyte>(goldenpropValue.NS.Select(x => sbyte.Parse(x, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<uint>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<uint>(goldenpropValue.L.Select(x => uint.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #292: the row changed with the stream mapper.
        new(ScalarConversionForm.Stream, "HashSet<uint>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.NS != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new HashSet<uint>(goldenpropValue.NS.Select(x => uint.Parse(x, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<ulong>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<ulong>(goldenpropValue.L.Select(x => ulong.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #292: the row changed with the stream mapper.
        new(ScalarConversionForm.Stream, "HashSet<ulong>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.NS != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new HashSet<ulong>(goldenpropValue.NS.Select(x => ulong.Parse(x, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<ushort>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<ushort>(goldenpropValue.L.Select(x => ushort.Parse(x.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #292: the row changed with the stream mapper.
        new(ScalarConversionForm.Stream, "HashSet<ushort>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.NS != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new HashSet<ushort>(goldenpropValue.NS.Select(x => ushort.Parse(x, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<bool>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<bool>(goldenpropValue.L.Select(x => x.BOOL ?? false));
            """),
        // #292: a type with no stream conversion is not read: the property keeps its default and DYNDB131 reports it.
        new(ScalarConversionForm.Stream, "HashSet<bool>", null, null,
            """
            <no conversion line>
            """),
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<DateTime>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<System.DateTime>(goldenpropValue.L.Select(x => DateTime.Parse(x.S, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind)));
            """),
        // #292: a type with no stream conversion is not read: the property keeps its default and DYNDB131 reports it.
        new(ScalarConversionForm.Stream, "HashSet<DateTime>", null, null,
            """
            <no conversion line>
            """),
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<DateTimeOffset>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<System.DateTimeOffset>(goldenpropValue.L.Select(x => DateTimeOffset.Parse(x.S, System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #292: a type with no stream conversion is not read: the property keeps its default and DYNDB131 reports it.
        new(ScalarConversionForm.Stream, "HashSet<DateTimeOffset>", null, null,
            """
            <no conversion line>
            """),
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<DateOnly>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<System.DateOnly>(goldenpropValue.L.Select(x => DateOnly.ParseExact(x.S, "O", System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #292: a type with no stream conversion is not read: the property keeps its default and DYNDB131 reports it.
        new(ScalarConversionForm.Stream, "HashSet<DateOnly>", null, null,
            """
            <no conversion line>
            """),
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<TimeOnly>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<System.TimeOnly>(goldenpropValue.L.Select(x => TimeOnly.ParseExact(x.S, "O", System.Globalization.CultureInfo.InvariantCulture)));
            """),
        // #292: a type with no stream conversion is not read: the property keeps its default and DYNDB131 reports it.
        new(ScalarConversionForm.Stream, "HashSet<TimeOnly>", null, null,
            """
            <no conversion line>
            """),
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<TimeSpan>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<System.TimeSpan>(goldenpropValue.L.Select(x => TimeSpan.FromTicks(long.Parse(x.N, System.Globalization.CultureInfo.InvariantCulture))));
            """),
        // #292: a type with no stream conversion is not read: the property keeps its default and DYNDB131 reports it.
        new(ScalarConversionForm.Stream, "HashSet<TimeSpan>", null, null,
            """
            <no conversion line>
            """),
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<char>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<char>(goldenpropValue.L.Select(x => char.Parse(x.S)));
            """),
        // #292: a type with no stream conversion is not read: the property keeps its default and DYNDB131 reports it.
        new(ScalarConversionForm.Stream, "HashSet<char>", null, null,
            """
            <no conversion line>
            """),
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<Guid>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<System.Guid>(goldenpropValue.L.Select(x => Guid.Parse(x.S)));
            """),
        // #292: a type with no stream conversion is not read: the property keeps its default and DYNDB131 reports it.
        new(ScalarConversionForm.Stream, "HashSet<Guid>", null, null,
            """
            <no conversion line>
            """),
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<Ulid>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<System.Ulid>(goldenpropValue.L.Select(x => Ulid.Parse(x.S)));
            """),
        // #292: a type with no stream conversion is not read: the property keeps its default and DYNDB131 reports it.
        new(ScalarConversionForm.Stream, "HashSet<Ulid>", null, null,
            """
            <no conversion line>
            """),
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<byte[]>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<byte[]>(goldenpropValue.L.Select(x => x.B.ToArray()));
            """),
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "HashSet<byte[]>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.BS != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new HashSet<byte[]>(goldenpropValue.BS.Select(x => x.ToArray()));
            """),
        // #292: the loop variable 'item' shadowed the parameter (CS0136). The list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "List<Color>", null, null,
            """
            <no conversion line>
            """),
        // #292: a type with no stream conversion is not read: the property keeps its default and DYNDB131 reports it.
        new(ScalarConversionForm.Stream, "HashSet<Color>", null, null,
            """
            <no conversion line>
            """),
        // #292: a property with a Format string is stored as formatted text in S (as the entity mapper writes it). The stream mapper parses it with the same format, in the invariant culture, and throws when the text does not match.
        new(ScalarConversionForm.Stream, "int", null, "D5",
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | if (int.TryParse(goldenpropValue.S, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = parsed;
            StreamMapper.FromDynamoDbStream | else
            StreamMapper.FromDynamoDbStream | throw new DynamoDbMappingException(
            StreamMapper.FromDynamoDbStream | $"Failed to parse the int value '{goldenpropValue.S}' of property 'GoldenProp' (DynamoDB attribute: 'golden_attr') with the declared format string.");
            """),
        // #292: a property with a Format string is stored as formatted text in S (as the entity mapper writes it). The stream mapper parses it with the same format, in the invariant culture, and throws when the text does not match.
        new(ScalarConversionForm.Stream, "DateOnly", null, "MM/dd/yyyy",
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | if (DateOnly.TryParseExact(goldenpropValue.S, "MM/dd/yyyy", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = parsed;
            StreamMapper.FromDynamoDbStream | else
            StreamMapper.FromDynamoDbStream | throw new DynamoDbMappingException(
            StreamMapper.FromDynamoDbStream | $"Failed to parse the DateOnly value '{goldenpropValue.S}' of property 'GoldenProp' (DynamoDB attribute: 'golden_attr') with the declared format string.");
            """),
        // #292: a property with a Format string is stored as formatted text in S (as the entity mapper writes it). The stream mapper parses it with the same format, in the invariant culture, and throws when the text does not match.
        new(ScalarConversionForm.Stream, "TimeOnly", null, "h:mm tt",
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | if (TimeOnly.TryParseExact(goldenpropValue.S, "h:mm tt", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = parsed;
            StreamMapper.FromDynamoDbStream | else
            StreamMapper.FromDynamoDbStream | throw new DynamoDbMappingException(
            StreamMapper.FromDynamoDbStream | $"Failed to parse the TimeOnly value '{goldenpropValue.S}' of property 'GoldenProp' (DynamoDB attribute: 'golden_attr') with the declared format string.");
            """),
        // #292: a property with a Format string is stored as formatted text in S (as the entity mapper writes it). The stream mapper parses it with the same format, in the invariant culture, and throws when the text does not match.
        new(ScalarConversionForm.Stream, "DateTimeOffset", null, "yyyy-MM-dd'T'HH:mm:ssK",
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | if (DateTimeOffset.TryParseExact(goldenpropValue.S, "yyyy-MM-dd'T'HH:mm:ssK", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = parsed;
            StreamMapper.FromDynamoDbStream | else
            StreamMapper.FromDynamoDbStream | throw new DynamoDbMappingException(
            StreamMapper.FromDynamoDbStream | $"Failed to parse the DateTimeOffset value '{goldenpropValue.S}' of property 'GoldenProp' (DynamoDB attribute: 'golden_attr') with the declared format string.");
            """),
        // #292: a property with a Format string is stored as formatted text in S (as the entity mapper writes it). The stream mapper parses it with the same format, in the invariant culture, and throws when the text does not match.
        new(ScalarConversionForm.Stream, "DateTime", "Utc", "yyyy-MM-dd HH:mm",
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | if (DateTime.TryParseExact(goldenpropValue.S, "yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal, out var parsed))
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
            StreamMapper.FromDynamoDbStream | else
            StreamMapper.FromDynamoDbStream | throw new DynamoDbMappingException(
            StreamMapper.FromDynamoDbStream | $"Failed to parse the DateTime value '{goldenpropValue.S}' of property 'GoldenProp' (DynamoDB attribute: 'golden_attr') with the declared format string.");
            """),
        // #292: a property with a Format string is stored as formatted text in S (as the entity mapper writes it). The stream mapper parses it with the same format, in the invariant culture, and throws when the text does not match.
        new(ScalarConversionForm.Stream, "DateTime?", null, "yyyy-MM-dd",
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | if (DateTime.TryParseExact(goldenpropValue.S, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var parsed))
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = parsed;
            StreamMapper.FromDynamoDbStream | else
            StreamMapper.FromDynamoDbStream | throw new DynamoDbMappingException(
            StreamMapper.FromDynamoDbStream | $"Failed to parse the DateTime value '{goldenpropValue.S}' of property 'GoldenProp' (DynamoDB attribute: 'golden_attr') with the declared format string.");
            """),
        // #292: new row, pins the stream form of this type.
        new(ScalarConversionForm.Stream, "string", null, "X",
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.S != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = goldenpropValue.S;
            """),
        // #292: a list or set is built with the element conversion of the entity mapper.
        new(ScalarConversionForm.Stream, "IList<string>", null, null,
            """
            StreamMapper.FromDynamoDbStream | if (item.TryGetValue("golden_attr", out var goldenpropValue))
            StreamMapper.FromDynamoDbStream | if (goldenpropValue.L != null)
            StreamMapper.FromDynamoDbStream | entity.GoldenProp = new List<string>(goldenpropValue.L.Select(x => x.S));
            """),
        // #292: a type with no stream conversion is not read: the property keeps its default and DYNDB131 reports it.
        new(ScalarConversionForm.Stream, "List<int?>", null, null,
            """
            <no conversion line>
            """),
        // #292: a type with no stream conversion is not read: the property keeps its default and DYNDB131 reports it.
        new(ScalarConversionForm.Stream, "string[]", null, null,
            """
            <no conversion line>
            """),
        // #292: a type with no stream conversion is not read: the property keeps its default and DYNDB131 reports it.
        new(ScalarConversionForm.Stream, "bool", null, "G",
            """
            <no conversion line>
            """),

        // ---- Keys-only projection record in the table class ----
        new(ScalarConversionForm.KeysOnlyRecord, "string", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? goldenpropAttr.S ?? string.Empty : string.Empty,
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.KeysOnlyRecord, "int", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? int.Parse(goldenpropAttr.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture) : 0,
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.KeysOnlyRecord, "long", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? long.Parse(goldenpropAttr.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture) : 0L,
            """),
        new(ScalarConversionForm.KeysOnlyRecord, "short", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? goldenpropAttr.S ?? string.Empty : default!,
            """),
        new(ScalarConversionForm.KeysOnlyRecord, "byte", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? goldenpropAttr.S ?? string.Empty : default!,
            """),
        new(ScalarConversionForm.KeysOnlyRecord, "sbyte", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? goldenpropAttr.S ?? string.Empty : default!,
            """),
        new(ScalarConversionForm.KeysOnlyRecord, "ushort", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? goldenpropAttr.S ?? string.Empty : default!,
            """),
        new(ScalarConversionForm.KeysOnlyRecord, "uint", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? goldenpropAttr.S ?? string.Empty : default!,
            """),
        new(ScalarConversionForm.KeysOnlyRecord, "ulong", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? goldenpropAttr.S ?? string.Empty : default!,
            """),
        new(ScalarConversionForm.KeysOnlyRecord, "float", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? goldenpropAttr.S ?? string.Empty : default!,
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.KeysOnlyRecord, "double", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? double.Parse(goldenpropAttr.N, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture) : 0.0,
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.KeysOnlyRecord, "decimal", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? decimal.Parse(goldenpropAttr.N, System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture) : 0m,
            """),
        new(ScalarConversionForm.KeysOnlyRecord, "bool", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? goldenpropAttr.BOOL : false,
            """),
        new(ScalarConversionForm.KeysOnlyRecord, "DateTime", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? goldenpropAttr.S ?? string.Empty : default!,
            """),
        new(ScalarConversionForm.KeysOnlyRecord, "DateTimeOffset", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? goldenpropAttr.S ?? string.Empty : default!,
            """),
        new(ScalarConversionForm.KeysOnlyRecord, "DateOnly", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? goldenpropAttr.S ?? string.Empty : default!,
            """),
        new(ScalarConversionForm.KeysOnlyRecord, "TimeOnly", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? goldenpropAttr.S ?? string.Empty : default!,
            """),
        new(ScalarConversionForm.KeysOnlyRecord, "TimeSpan", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? TimeSpan.FromTicks(long.Parse(goldenpropAttr.N, System.Globalization.CultureInfo.InvariantCulture)) : default!,
            """),
        new(ScalarConversionForm.KeysOnlyRecord, "char", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? char.Parse(goldenpropAttr.S) : default!,
            """),
        new(ScalarConversionForm.KeysOnlyRecord, "Guid", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? goldenpropAttr.S ?? string.Empty : default!,
            """),
        new(ScalarConversionForm.KeysOnlyRecord, "Ulid", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? goldenpropAttr.S ?? string.Empty : default!,
            """),
        new(ScalarConversionForm.KeysOnlyRecord, "Color", null, null,
            """
            Table.FromDynamoDb | GoldenProp = attributes.TryGetValue("golden_attr", out var goldenpropAttr) ? goldenpropAttr.S ?? string.Empty : default!,
            """),

        // ---- Table class: SetKey for a non-string, unprefixed key ----
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.TableSetKey, "int", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.TableSetKey, "long", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.TableSetKey, "short", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.TableSetKey, "byte", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.TableSetKey, "sbyte", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.TableSetKey, "ushort", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.TableSetKey, "uint", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.TableSetKey, "ulong", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.TableSetKey, "float", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.TableSetKey, "double", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        // #277: a number is written with ToString(InvariantCulture) and read with the invariant culture and NumberStyles without AllowThousands (a text such as "3,5" fails and never reads as 35).
        new(ScalarConversionForm.TableSetKey, "decimal", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        new(ScalarConversionForm.TableSetKey, "bool", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { BOOL = pK }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { BOOL = pK }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { BOOL = pK }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { BOOL = pK }; });
            """),
        new(ScalarConversionForm.TableSetKey, "DateTime", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("O") }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("O") }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("O") }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("O") }; });
            """),
        new(ScalarConversionForm.TableSetKey, "DateTimeOffset", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("O") }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("O") }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("O") }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("O") }; });
            """),
        new(ScalarConversionForm.TableSetKey, "DateOnly", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("O", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("O", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("O", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("O", System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        new(ScalarConversionForm.TableSetKey, "TimeOnly", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("O", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("O", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("O", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("O", System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        new(ScalarConversionForm.TableSetKey, "TimeSpan", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { N = pK.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        new(ScalarConversionForm.TableSetKey, "char", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            """),
        new(ScalarConversionForm.TableSetKey, "Guid", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            """),
        new(ScalarConversionForm.TableSetKey, "Ulid", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            """),
        new(ScalarConversionForm.TableSetKey, "Color", null, null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            """),
        new(ScalarConversionForm.TableSetKey, "DateTime", "Utc", null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        new(ScalarConversionForm.TableSetKey, "DateTime", "Local", null,
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToLocalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToLocalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToLocalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToLocalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        new(ScalarConversionForm.TableSetKey, "DateTime", null, "yyyy-MM-dd",
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        new(ScalarConversionForm.TableSetKey, "DateTime", "Utc", "yyyy-MM-dd",
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToUniversalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToUniversalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToUniversalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToUniversalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        new(ScalarConversionForm.TableSetKey, "int", null, "D5",
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("D5", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("D5", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("D5", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("D5", System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        new(ScalarConversionForm.TableSetKey, "decimal", null, "F2",
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        new(ScalarConversionForm.TableSetKey, "DateTimeOffset", null, "o",
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("o", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("o", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("o", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("o", System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        new(ScalarConversionForm.TableSetKey, "DateOnly", null, "yyyy-MM-dd",
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        new(ScalarConversionForm.TableSetKey, "Color", null, "D",
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("D", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("D", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("D", System.Globalization.CultureInfo.InvariantCulture) }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString("D", System.Globalization.CultureInfo.InvariantCulture) }; });
            """),
        new(ScalarConversionForm.TableSetKey, "Guid", null, "N",
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            """),
        new(ScalarConversionForm.TableSetKey, "bool", null, "G",
            """
            Table.Get | _table.Get<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.Delete | _table.Delete<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.Update | builder.SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            Table.ConditionCheck | _table.ConditionCheck<<Entity>>().SetKey(k => { k["golden_attr"] = new AttributeValue { S = pK.ToString() }; });
            """),

        // ---- Time to live: [TimeToLive] DateTime and DateTimeOffset as Unix epoch seconds in an N attribute (current-culture ToString and long.Parse; DateTimeKind is ignored) ----
        // #277: the epoch seconds are written with ToString(InvariantCulture) and read with the invariant culture.
        new(ScalarConversionForm.TimeToLive, "DateTime", null, null,
            """
            Entity.ToDynamoDb | var dateTimeUtc = typedEntity.GoldenProp.ToUniversalTime();
            Entity.ToDynamoDb | item["GoldenProp"] = new AttributeValue { N = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | new AttributeValue { S = typedEntity.GoldenProp.ToString("O") },
            Entity.ToDynamoDb | .WithContext("TtlValue", typedEntity.GoldenProp.ToString("O"))
            Entity.FromDynamoDb | if (item.TryGetValue("GoldenProp", out var goldenpropValue) && goldenpropValue.N != null)
            Entity.FromDynamoDb | var seconds = long.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.FromDynamoDb | entity.GoldenProp = epoch.AddSeconds(seconds);
            Entity.FromDynamoDb | .WithContext("TtlValue", goldenpropValue.N ?? "<null>")
            """),
        // #277: the epoch seconds are written with ToString(InvariantCulture) and read with the invariant culture.
        new(ScalarConversionForm.TimeToLive, "DateTime?", null, null,
            """
            Entity.ToDynamoDb | if (typedEntity.GoldenProp.Value.ToUniversalTime() < epoch)
            Entity.ToDynamoDb | throw new ArgumentOutOfRangeException(nameof(typedEntity.GoldenProp), $"DateTime value {typedEntity.GoldenProp.Value.ToUniversalTime()} is before Unix epoch (1970-01-01). TTL values must be after 1970-01-01.");
            Entity.ToDynamoDb | if (typedEntity.GoldenProp.Value.ToUniversalTime() > new DateTime(2038, 1, 19, 3, 14, 7, DateTimeKind.Utc))
            Entity.ToDynamoDb | throw new ArgumentOutOfRangeException(nameof(typedEntity.GoldenProp), $"DateTime value {typedEntity.GoldenProp.Value.ToUniversalTime()} exceeds maximum Unix timestamp (2038-01-19). Consider using DateTimeOffset for dates beyond 2038.");
            Entity.ToDynamoDb | var seconds = (long)(typedEntity.GoldenProp.Value.ToUniversalTime() - epoch).TotalSeconds;
            Entity.ToDynamoDb | item["GoldenProp"] = new AttributeValue { N = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | new AttributeValue { S = typedEntity.GoldenProp.Value.ToString("O") },
            Entity.ToDynamoDb | .WithContext("TtlValue", typedEntity.GoldenProp.Value.ToString("O"))
            Entity.FromDynamoDb | if (item.TryGetValue("GoldenProp", out var goldenpropValue) && goldenpropValue.N != null)
            Entity.FromDynamoDb | var seconds = long.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.FromDynamoDb | entity.GoldenProp = epoch.AddSeconds(seconds);
            Entity.FromDynamoDb | .WithContext("TtlValue", goldenpropValue.N ?? "<null>")
            """),
        // #277: the epoch seconds are written with ToString(InvariantCulture) and read with the invariant culture.
        new(ScalarConversionForm.TimeToLive, "DateTime", "Local", null,
            """
            Entity.ToDynamoDb | var dateTimeUtc = typedEntity.GoldenProp.ToUniversalTime();
            Entity.ToDynamoDb | item["GoldenProp"] = new AttributeValue { N = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | new AttributeValue { S = typedEntity.GoldenProp.ToString("O") },
            Entity.ToDynamoDb | .WithContext("TtlValue", typedEntity.GoldenProp.ToString("O"))
            Entity.FromDynamoDb | if (item.TryGetValue("GoldenProp", out var goldenpropValue) && goldenpropValue.N != null)
            Entity.FromDynamoDb | var seconds = long.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.FromDynamoDb | entity.GoldenProp = epoch.AddSeconds(seconds);
            Entity.FromDynamoDb | .WithContext("TtlValue", goldenpropValue.N ?? "<null>")
            """),
        // #305: a DateTimeOffset is read with DateTimeOffset.Parse(text, InvariantCulture), so the current culture and its calendar play no part (the stored text is the invariant "O" text).
        new(ScalarConversionForm.TimeToLive, "DateTimeOffset", null, null,
            """
            Entity.ToDynamoDb | var seconds = typedEntity.GoldenProp.ToUnixTimeSeconds();
            Entity.ToDynamoDb | item["GoldenProp"] = new AttributeValue { N = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | new AttributeValue { S = typedEntity.GoldenProp.ToString("O") },
            Entity.ToDynamoDb | .WithContext("TtlValue", typedEntity.GoldenProp.ToString("O"))
            Entity.FromDynamoDb | if (item.TryGetValue("GoldenProp", out var goldenpropValue) && goldenpropValue.N != null)
            Entity.FromDynamoDb | var seconds = long.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.FromDynamoDb | entity.GoldenProp = DateTimeOffset.FromUnixTimeSeconds(seconds);
            Entity.FromDynamoDb | .WithContext("TtlValue", goldenpropValue.N ?? "<null>")
            """),
        // #305: a DateTimeOffset is read with DateTimeOffset.Parse(text, InvariantCulture), so the current culture and its calendar play no part (the stored text is the invariant "O" text).
        new(ScalarConversionForm.TimeToLive, "DateTimeOffset?", null, null,
            """
            Entity.ToDynamoDb | var seconds = typedEntity.GoldenProp.Value.ToUnixTimeSeconds();
            Entity.ToDynamoDb | item["GoldenProp"] = new AttributeValue { N = seconds.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | new AttributeValue { S = typedEntity.GoldenProp.Value.ToString("O") },
            Entity.ToDynamoDb | .WithContext("TtlValue", typedEntity.GoldenProp.Value.ToString("O"))
            Entity.FromDynamoDb | if (item.TryGetValue("GoldenProp", out var goldenpropValue) && goldenpropValue.N != null)
            Entity.FromDynamoDb | var seconds = long.Parse(goldenpropValue.N, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture);
            Entity.FromDynamoDb | entity.GoldenProp = DateTimeOffset.FromUnixTimeSeconds(seconds);
            Entity.FromDynamoDb | .WithContext("TtlValue", goldenpropValue.N ?? "<null>")
            """),
        // ---- GeoLocation with [StoreCoordinates]: latitude and longitude as N attributes (InvariantCulture, unlike every other double) ----
        new(ScalarConversionForm.GeoLocationCoordinates, "GeoLocation", null, null,
            """
            Entity.ToDynamoDb | item["GoldenProp"] = new AttributeValue { S = goldenpropIndex };
            Entity.ToDynamoDb | item["GoldenProp_lat"] = new AttributeValue { N = typedEntity.GoldenProp.Latitude.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["GoldenProp_lon"] = new AttributeValue { N = typedEntity.GoldenProp.Longitude.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | goldenpropLatValue.N != null && goldenpropLonValue.N != null)
            Entity.FromDynamoDb | var latitude = double.Parse(goldenpropLatValue.N, System.Globalization.CultureInfo.InvariantCulture);
            Entity.FromDynamoDb | var longitude = double.Parse(goldenpropLonValue.N, System.Globalization.CultureInfo.InvariantCulture);
            Entity.FromDynamoDb | if (item.TryGetValue("GoldenProp", out var goldenpropIndexValue) && goldenpropIndexValue.S != null)
            Entity.FromDynamoDb | spatialIndexValue = goldenpropIndexValue.S;
            Entity.FromDynamoDb | $"Failed to deserialize GeoLocation property 'GoldenProp' from coordinate attributes ('GoldenProp_lat', 'GoldenProp_lon'). " +
            Entity.FromDynamoDb | $"Latitude: '{goldenpropLatValue.N}', Longitude: '{goldenpropLonValue.N}'. " +
            Entity.FromDynamoDb | else if (item.TryGetValue("GoldenProp", out var goldenpropValue) && goldenpropValue.S != null)
            Entity.FromDynamoDb | var spatialIndexString = goldenpropValue.S;
            Entity.FromDynamoDb | $"Failed to deserialize GeoLocation property 'GoldenProp' (DynamoDB attribute: 'GoldenProp') from GeoHash string '{goldenpropValue.S}'. " +
            Entity.FromDynamoDb | $"Ensure the stored value is a valid GeoHash string.",
            """),
        new(ScalarConversionForm.GeoLocationCoordinates, "GeoLocation?", null, null,
            """
            Entity.ToDynamoDb | item["GoldenProp"] = new AttributeValue { S = goldenpropIndex };
            Entity.ToDynamoDb | item["GoldenProp_lat"] = new AttributeValue { N = typedEntity.GoldenProp.Value.Latitude.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.ToDynamoDb | item["GoldenProp_lon"] = new AttributeValue { N = typedEntity.GoldenProp.Value.Longitude.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            Entity.FromDynamoDb | goldenpropLatValue.N != null && goldenpropLonValue.N != null)
            Entity.FromDynamoDb | var latitude = double.Parse(goldenpropLatValue.N, System.Globalization.CultureInfo.InvariantCulture);
            Entity.FromDynamoDb | var longitude = double.Parse(goldenpropLonValue.N, System.Globalization.CultureInfo.InvariantCulture);
            Entity.FromDynamoDb | if (item.TryGetValue("GoldenProp", out var goldenpropIndexValue) && goldenpropIndexValue.S != null)
            Entity.FromDynamoDb | spatialIndexValue = goldenpropIndexValue.S;
            Entity.FromDynamoDb | $"Failed to deserialize GeoLocation property 'GoldenProp' from coordinate attributes ('GoldenProp_lat', 'GoldenProp_lon'). " +
            Entity.FromDynamoDb | $"Latitude: '{goldenpropLatValue.N}', Longitude: '{goldenpropLonValue.N}'. " +
            Entity.FromDynamoDb | else if (item.TryGetValue("GoldenProp", out var goldenpropValue) && goldenpropValue.S != null)
            Entity.FromDynamoDb | var spatialIndexString = goldenpropValue.S;
            Entity.FromDynamoDb | $"Failed to deserialize GeoLocation property 'GoldenProp' (DynamoDB attribute: 'GoldenProp') from GeoHash string '{goldenpropValue.S}'. " +
            Entity.FromDynamoDb | $"Ensure the stored value is a valid GeoHash string.",
            """),
    };
}
