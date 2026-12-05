using System.Text.RegularExpressions;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Feeds the golden table of <see cref="ScalarConversionGoldenCases"/> into <see cref="ScalarConversionEmitter"/>
/// directly, without running the generator, for the types that the emitter owns. The generator-level test
/// (<see cref="ScalarConversionGoldenTests"/>) pins what the generator emits. This test pins what the emitter
/// returns for the same (type, form, nullable, kind, format) combination, so a conversion that is changed in the
/// emitter shows up here as the same row, and a call site that no longer uses the emitter shows up as a row of
/// the generator-level test.
/// </summary>
/// <remarks>
/// The emitter owns the <c>DateTime</c> and <c>DateTime?</c> conversions (and the <c>DateTime</c> element of a
/// list). Each row is checked against the lines of its expected text: the emitter's expression for the row must
/// be one of them. The stream mapper, keys-only record and time-to-live rows have no <c>DateTime</c> conversion
/// from the emitter and are not part of this test.
/// </remarks>
[Trait("Category", "Unit")]
public class ScalarConversionEmitterTests
{
    private const string KeyTextFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";

    // The attribute value forms: the plain property lines (S) of ToDynamoDb and FromDynamoDb.
    private static readonly ScalarConversionForm[] AttributeValueForms =
    {
        ScalarConversionForm.AttributeValue,
        ScalarConversionForm.KeyTextGsi,
        ScalarConversionForm.KeyTextPartitionPrefixed,
        ScalarConversionForm.KeyTextSortPrefixed,
    };

    // The key text forms that have an [Extracted] DateTime property: the key builder and the extraction.
    private static readonly ScalarConversionForm[] KeyTextForms =
    {
        ScalarConversionForm.KeyTextPartitionPrefixed,
        ScalarConversionForm.KeyTextSortPrefixed,
        ScalarConversionForm.KeyTextPartitionSeparator,
        ScalarConversionForm.KeyTextSortSeparator,
        ScalarConversionForm.KeyTextPartitionFormat,
        ScalarConversionForm.KeyTextSortFormat,
        ScalarConversionForm.KeyTextSortSingle,
    };

    private static readonly ScalarConversionForm[] KeyTextReadForms =
    {
        ScalarConversionForm.KeyTextPartitionSeparator,
        ScalarConversionForm.KeyTextSortSeparator,
        ScalarConversionForm.KeyTextPartitionFormat,
        ScalarConversionForm.KeyTextSortFormat,
        ScalarConversionForm.KeyTextSortSingle,
    };

    // Rows whose generated code has no DateTime conversion that the emitter owns.
    private static readonly ScalarConversionForm[] FormsWithoutEmitterConversion =
    {
        ScalarConversionForm.Stream,
        ScalarConversionForm.KeysOnlyRecord,
        ScalarConversionForm.TimeToLive,
        ScalarConversionForm.GeoLocationCoordinates,
    };

    private static readonly IReadOnlyList<ScalarConversionGoldenCase> DateTimeCases = ScalarConversionGoldenCases.All
        .Where(c => IsDateTimeScalar(c) || IsDateTimeList(c))
        .Where(c => !FormsWithoutEmitterConversion.Contains(c.Form))
        .ToList();

    public static IEnumerable<object[]> CaseIds() => DateTimeCases.Select(c => new object[] { c.Id });

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void Emitter_ReturnsTheExpressionOfTheGoldenRow(string id)
    {
        var row = DateTimeCases.Single(c => c.Id == id);
        var lines = Lines(row);
        var kind = row.Kind == null ? (DateTimeKind?)null : Enum.Parse<DateTimeKind>(row.Kind);
        var isNullable = row.TypeName.EndsWith("?", StringComparison.Ordinal);

        if (IsDateTimeList(row))
        {
            // The kind and format of the property are not applied to an element of a list.
            lines.Should().Contain(l => l.Contains("Select(x => " + ScalarConversionEmitter.DateTimeAttributeValueWriteElement() + ")"), because: id);
            lines.Should().Contain(l => l.Contains("goldenpropValue.L.Select(" + ScalarConversionEmitter.DateTimeAttributeValueReadElement() + ")"), because: id);
            return;
        }

        switch (row.Form)
        {
            case var form when AttributeValueForms.Contains(form):
                CheckAttributeValue(row, lines, kind, isNullable);
                break;
            case ScalarConversionForm.EncryptedText:
                lines.Should().Contain(
                    l => l.Contains("entity.GoldenProp = " + ScalarConversionEmitter.DateTimeEncryptedTextRead(kind, "GoldenPropString") + ";"),
                    because: id);
                break;
            case ScalarConversionForm.TableSetKey:
                var tableLines = lines.Where(l => l.Contains("k[\"golden_attr\"]")).ToList();
                tableLines.Should().NotBeEmpty(because: id);
                tableLines.Should().OnlyContain(
                    l => l.Contains("k[\"golden_attr\"] = " + ScalarConversionEmitter.DateTimeAttributeValueWrite("pK", kind, row.Format) + ";"),
                    because: id);
                return;
        }

        if (KeyTextForms.Contains(row.Form))
        {
            CheckKeyText(row, lines, isNullable);
        }
    }

    [Fact]
    public void DateTimeCases_CoverEveryFormThatTheEmitterOwns()
    {
        // Guard against a table that stops reaching the emitter: every form that the emitter serves has rows.
        var forms = DateTimeCases.Select(c => c.Form).Distinct().ToList();
        forms.Should().Contain(AttributeValueForms);
        forms.Should().Contain(KeyTextForms);
        forms.Should().Contain(ScalarConversionForm.EncryptedText);
        forms.Should().Contain(ScalarConversionForm.TableSetKey);
        DateTimeCases.Should().Contain(c => IsDateTimeList(c));
        DateTimeCases.Should().Contain(c => c.Kind == "Utc" && c.Format != null);
        DateTimeCases.Should().Contain(c => c.Kind == "Local" && c.TypeName == "DateTime?");
    }

    [Theory]
    [InlineData(null, null, "new AttributeValue { S = v.ToString(\"O\") }")]
    [InlineData(null, "yyyy-MM-dd", "new AttributeValue { S = v.ToString(\"yyyy-MM-dd\", System.Globalization.CultureInfo.InvariantCulture) }")]
    [InlineData(DateTimeKind.Utc, null, "new AttributeValue { S = v.ToUniversalTime().ToString(\"O\", System.Globalization.CultureInfo.InvariantCulture) }")]
    [InlineData(DateTimeKind.Local, "o", "new AttributeValue { S = v.ToLocalTime().ToString(\"o\", System.Globalization.CultureInfo.InvariantCulture) }")]
    [InlineData(DateTimeKind.Unspecified, null, "new AttributeValue { S = v.ToString(\"O\", System.Globalization.CultureInfo.InvariantCulture) }")]
    public void DateTimeAttributeValueWrite_AppliesKindAndFormat(DateTimeKind? kind, string? format, string expected)
    {
        ScalarConversionEmitter.DateTimeAttributeValueWrite("v", kind, format).Should().Be(expected);
    }

    [Fact]
    public void DateTimeAttributeValueWrite_TreatsAnEmptyFormatAsNoFormat()
    {
        ScalarConversionEmitter.DateTimeAttributeValueWrite("v", null, "")
            .Should().Be("new AttributeValue { S = v.ToString(\"O\") }");
        ScalarConversionEmitter.DateTimeAttributeValueWrite("v", DateTimeKind.Utc, "")
            .Should().Be("new AttributeValue { S = v.ToUniversalTime().ToString(\"O\", System.Globalization.CultureInfo.InvariantCulture) }");
    }

    [Theory]
    [InlineData("DateTime", true)]
    [InlineData("System.DateTime", true)]
    [InlineData("DateTimeOffset", false)]
    [InlineData("System.DateTimeOffset", false)]
    [InlineData("DateOnly", false)]
    [InlineData("datetime", false)]
    public void IsDateTime_MatchesOnlyDateTime(string baseType, bool expected)
    {
        ScalarConversionEmitter.IsDateTime(baseType).Should().Be(expected);
    }

    private static void CheckAttributeValue(ScalarConversionGoldenCase row, IReadOnlyList<string> lines, DateTimeKind? kind, bool isNullable)
    {
        var valueExpression = "typedEntity.GoldenProp" + (isNullable ? ".Value" : string.Empty);
        var write = ScalarConversionEmitter.DateTimeAttributeValueWrite(valueExpression, kind, row.Format);
        lines.Should().Contain(l => l.Contains("item[\"golden_attr\"] = " + write + ";"), because: row.Id);

        if (string.IsNullOrEmpty(row.Format))
        {
            var read = ScalarConversionEmitter.DateTimeAttributeValueRead("goldenpropValue", kind);
            lines.Should().Contain(l => l.Contains("entity.GoldenProp = " + read + ";"), because: row.Id);
            return;
        }

        // A property with a format reads through the TryParseExact block.
        lines.Should().Contain(
            l => l.Contains("if (" + ScalarConversionEmitter.DateTimeFormattedTryParse("goldenpropValue", row.Format!, kind) + ")"),
            because: row.Id);
        lines.Should().Contain(
            l => l.Contains("entity.GoldenProp = " + ScalarConversionEmitter.DateTimeFormattedParsedValue(kind) + ";"),
            because: row.Id);
        lines.Should().Contain(
            l => l.Contains("Common DateTime formats: " + ScalarConversionEmitter.DateTimeFormatExamples + "."),
            because: row.Id);
    }

    private static void CheckKeyText(ScalarConversionGoldenCase row, IReadOnlyList<string> lines, bool isNullable)
    {
        // Write: a non-nullable DateTime key component without a format specifier is its key text. A nullable
        // component and one with a specifier is written as it is.
        var writeLines = lines.Where(l => l.Contains(KeyTextFormat)).ToList();
        if (!isNullable && row.Format == null)
        {
            var write = new Regex(@"(goldenProp|typedEntity\.GoldenProp)" + Regex.Escape(ScalarConversionEmitter.DateTimeKeyTextWrite(string.Empty)));
            writeLines.Should().NotBeEmpty(because: row.Id);
            writeLines.Should().OnlyContain(l => write.IsMatch(l), because: row.Id);
        }
        else
        {
            writeLines.Should().BeEmpty(because: row.Id);
        }

        // Read: every extraction of the DateTime component parses it as the emitter does.
        var readTemplate = ScalarConversionEmitter.DateTimeKeyTextRead("\u0001").Split('\u0001');
        var read = new Regex(Regex.Escape(readTemplate[0]) + @"\w+(\[\d+\])?" + Regex.Escape(readTemplate[1]));
        var readLines = lines.Where(l => l.Contains("CultureInfo.CurrentCulture, System.Globalization.DateTimeStyles.RoundtripKind")).ToList();
        if (KeyTextReadForms.Contains(row.Form))
        {
            readLines.Should().NotBeEmpty(because: row.Id);
            readLines.Should().OnlyContain(l => read.IsMatch(l), because: row.Id);
        }
        else
        {
            readLines.Should().BeEmpty(because: row.Id);
        }
    }

    private static bool IsDateTimeScalar(ScalarConversionGoldenCase c) => c.TypeName is "DateTime" or "DateTime?";

    // HashSet<DateTime> is not supported by the generator (it emits a throw), so only a list has an element conversion.
    private static bool IsDateTimeList(ScalarConversionGoldenCase c) =>
        c.Form == ScalarConversionForm.AttributeValue && c.TypeName is "List<DateTime>" or "List<DateTime?>";

    private static IReadOnlyList<string> Lines(ScalarConversionGoldenCase c) =>
        c.Expected.Replace("\r\n", "\n").Split('\n');
}
