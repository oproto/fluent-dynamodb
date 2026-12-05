using Oproto.FluentDynamoDb.SourceGenerator.Generators;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Feeds the golden table of <see cref="ScalarConversionGoldenCases"/> into <see cref="ScalarConversionEmitter"/>
/// directly for the <c>DateTimeOffset</c>, <c>DateOnly</c>, <c>TimeOnly</c>, <c>TimeSpan</c> and <c>char</c> rows (plain,
/// nullable, with a format string and as the element of a list). The generator-level test
/// (<see cref="ScalarConversionGoldenTests"/>) pins what the generator emits. This test pins what the emitter
/// returns for the same (type, form, nullable, format, element of a collection) combination: each row must
/// contain the expression that the emitter returns for it, so a conversion that is changed in the emitter shows up
/// as the same row in both tests.
/// </summary>
/// <remarks>
/// The siblings <see cref="ScalarConversionEmitterTests"/> (<c>DateTime</c>) and
/// <see cref="ScalarConversionEmitterBasicTypesTests"/> (numbers, <c>bool</c>, <c>Guid</c>, <c>Ulid</c>, enums,
/// <c>string</c>) cover the other families. The rows that keep a difference between two sites on purpose are
/// checked here as well: the extraction of the generated <c>Keys</c> class has no <c>DateOnly</c> and
/// <c>TimeOnly</c> arm (#295), and the key text of a <c>DateTimeOffset</c> is written like a <c>DateTime</c> (#304).
/// </remarks>
[Trait("Category", "Unit")]
public class ScalarConversionEmitterDateAndTimeTypesTests
{
    private const string Value = "goldenpropValue";

    private static readonly ScalarConversionForm[] AttributeValueForms =
    {
        ScalarConversionForm.AttributeValue,
        ScalarConversionForm.KeyTextGsi,
        ScalarConversionForm.KeyTextPartitionPrefixed,
        ScalarConversionForm.KeyTextSortPrefixed,
    };

    // The forms that build a key string from the property and extract it again.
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

    private static readonly string[] Families = { "DateTimeOffset", "DateOnly", "TimeOnly", "TimeSpan", "char" };

    private static readonly IReadOnlyList<ScalarConversionGoldenCase> Cases = ScalarConversionGoldenCases.All
        .Where(c => c.Form != ScalarConversionForm.TimeToLive && c.Form != ScalarConversionForm.GeoLocationCoordinates)
        .Where(c => Fragments(c) != null)
        .ToList();

    public static IEnumerable<object[]> CaseIds() => Cases.Select(c => new object[] { c.Id });

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void Emitter_ReturnsTheExpressionsOfTheGoldenRow(string id)
    {
        var row = Cases.Single(c => c.Id == id);
        var lines = row.Expected.Replace("\r\n", "\n").Split('\n');
        foreach (var fragment in Fragments(row)!)
        {
            lines.Should().Contain(l => l.Contains(fragment), because: id + ": " + fragment);
        }
    }

    [Fact]
    public void Cases_CoverEveryFormAndTypeThatTheEmitterOwns()
    {
        // Guard against a table that stops reaching the emitter.
        var forms = Cases.Select(c => c.Form).Distinct().ToList();
        forms.Should().Contain(AttributeValueForms);
        forms.Should().Contain(KeyTextForms);
        forms.Should().Contain(new[]
        {
            ScalarConversionForm.EncryptedText, ScalarConversionForm.Stream,
            ScalarConversionForm.KeysOnlyRecord, ScalarConversionForm.TableSetKey
        });
        var types = Cases.Select(c => ElementOrSelf(c.TypeName)).Distinct().ToList();
        types.Should().Contain(Families);
        Cases.Should().Contain(c => c.Form == ScalarConversionForm.AttributeValue && c.TypeName.StartsWith("List<"));
        Cases.Should().Contain(c => c.Form == ScalarConversionForm.AttributeValue && c.Format != null);
        Cases.Should().Contain(c => c.TypeName.EndsWith("?"));
    }

    [Theory]
    [InlineData("v", false, "v.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)")]
    [InlineData("v", true, "v?.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)")]
    public void TimeSpanToText_UsesConditionalAccessForANullableKeyComponent(string value, bool conditionalAccess, string expected)
    {
        ScalarConversionEmitter.TimeSpanToText(value, conditionalAccess).Should().Be(expected);
    }

    [Theory]
    [InlineData("DateTimeOffset", "DateTimeOffset.Parse(t)")]
    [InlineData("DateOnly", "DateOnly.Parse(t)")]
    [InlineData("TimeOnly", "TimeOnly.Parse(t)")]
    public void KeyTextRead_ParsesWithTheCurrentCulture(string type, string expected)
    {
        var actual = type switch
        {
            "DateTimeOffset" => ScalarConversionEmitter.DateTimeOffsetFromText("t"),
            "DateOnly" => ScalarConversionEmitter.DateOnlyKeyTextRead("t"),
            _ => ScalarConversionEmitter.TimeOnlyKeyTextRead("t")
        };
        actual.Should().Be(expected);
    }

    [Theory]
    [InlineData("DateTimeOffset", "'o' (ISO 8601), 'yyyy-MM-dd HH:mm:ss zzz' (with timezone)")]
    [InlineData("System.DateOnly", "'o' (ISO 8601), 'yyyy-MM-dd' (ISO date), 'MM/dd/yyyy' (US format), 'd' (short date)")]
    [InlineData("TimeOnly", "'o' (ISO 8601), 'HH:mm:ss' (24-hour), 'h:mm tt' (12-hour with AM/PM), 't' (short time)")]
    public void FormattedWriteExamples_NamesTheFormatsOfTheType(string type, string expected)
    {
        ScalarConversionEmitter.FormattedWriteExamples(type).Should().Be(expected);
    }

    [Fact]
    public void AttributeValueWrite_IgnoresTheDeclaredKindOfADateTimeOffset()
    {
        // The declared kind applies to a DateTime only. A DateTimeOffset keeps its own offset.
        var plain = ScalarConversionEmitter.AttributeValueWrite("DateTimeOffset", false, null, null, "v");
        var withKind = ScalarConversionEmitter.AttributeValueWrite("DateTimeOffset", false, DateTimeKind.Utc, null, "v");

        withKind.Should().Be(plain);
        plain.Should().Be("new AttributeValue { S = v.ToString(\"O\") }");
    }

    [Theory]
    [InlineData("TimeSpan?", "new AttributeValue { N = v.Value.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) }")]
    [InlineData("char?", "new AttributeValue { S = v.Value.ToString() }")]
    [InlineData("DateOnly?", "new AttributeValue { S = v.Value.ToString(\"O\", System.Globalization.CultureInfo.InvariantCulture) }")]
    public void AttributeValueWrite_UnwrapsANullableValueType(string propertyType, string expected)
    {
        ScalarConversionEmitter.AttributeValueWrite(propertyType, false, null, null, "v").Should().Be(expected);
    }

    [Fact]
    public void AttributeValueWrite_IgnoresTheFormatOfATypeWithoutOne()
    {
        // A format string on a type that has no format of its own (TimeSpan, char) is dropped in the attribute value write.
        ScalarConversionEmitter.AttributeValueWrite("TimeSpan", false, null, "c", "v")
            .Should().Be("new AttributeValue { S = v.ToString() }");
        ScalarConversionEmitter.AttributeValueWrite("DateOnly", false, null, "yyyy", "v")
            .Should().Be("new AttributeValue { S = v.ToString(\"yyyy\", System.Globalization.CultureInfo.InvariantCulture) }");
    }

    // ---- The fragments of a row ------------------------------------------------------------------------------
    // The substrings that the generated code of the row must contain, or null when the emitter owns no conversion
    // of the row.

    private static IReadOnlyList<string>? Fragments(ScalarConversionGoldenCase c)
    {
        if (c.Expected.Contains("<no conversion line>"))
        {
            return null;
        }
        var type = BaseType(c.TypeName);
        if (type.StartsWith("HashSet<"))
        {
            return null;
        }
        var isCollection = type.Contains('<');
        if (!Families.Contains(ElementOrSelf(c.TypeName)))
        {
            return null;
        }
        var result = new List<string>();

        if (AttributeValueForms.Contains(c.Form))
        {
            if (isCollection)
            {
                CollectionFragments(c, result);
            }
            else if (c.Format != null)
            {
                FormattedAttributeValueFragments(c, result);
            }
            else
            {
                AttributeValueFragments(c, result);
            }
        }
        else if (c.Form == ScalarConversionForm.EncryptedText)
        {
            EncryptedTextFragments(c, result);
        }
        else if (c.Form == ScalarConversionForm.Stream)
        {
            StreamFragments(c, result);
        }
        else if (c.Form == ScalarConversionForm.KeysOnlyRecord)
        {
            KeysOnlyFragments(c, result);
        }
        else if (c.Form == ScalarConversionForm.TableSetKey)
        {
            TableSetKeyFragments(c, result);
        }

        if (KeyTextForms.Contains(c.Form) && !isCollection)
        {
            KeyTextFragments(c, result);
        }

        return result.Count == 0 ? null : result;
    }

    private static void AttributeValueFragments(ScalarConversionGoldenCase c, List<string> result)
    {
        var type = BaseType(c.TypeName);
        var access = "typedEntity.GoldenProp" + (c.TypeName.EndsWith("?") ? ".Value" : string.Empty);
        switch (type)
        {
            case "DateTimeOffset":
                result.Add("item[\"golden_attr\"] = " + ScalarConversionEmitter.DateTimeOffsetAttributeValueWrite(access) + ";");
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.DateTimeOffsetAttributeValueRead(Value) + ";");
                break;
            case "DateOnly":
                result.Add("item[\"golden_attr\"] = " + ScalarConversionEmitter.DateOnlyAttributeValueWrite(access) + ";");
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.DateOnlyAttributeValueRead(Value) + ";");
                break;
            case "TimeOnly":
                result.Add("item[\"golden_attr\"] = " + ScalarConversionEmitter.TimeOnlyAttributeValueWrite(access) + ";");
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.TimeOnlyAttributeValueRead(Value) + ";");
                break;
            case "TimeSpan":
                result.Add("item[\"golden_attr\"] = " + ScalarConversionEmitter.TimeSpanAttributeValueWrite(access) + ";");
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.TimeSpanAttributeValueRead(Value) + ";");
                break;
            case "char":
                result.Add("item[\"golden_attr\"] = " + ScalarConversionEmitter.CharAttributeValueWrite(access) + ";");
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.CharAttributeValueRead(Value) + ";");
                break;
        }
    }

    private static void FormattedAttributeValueFragments(ScalarConversionGoldenCase c, List<string> result)
    {
        // Only DateTimeOffset, DateOnly and TimeOnly have a format of their own (the analyzer rejects a format on
        // TimeSpan and char).
        var type = BaseType(c.TypeName);
        var format = c.Format!;
        var access = "typedEntity.GoldenProp" + (c.TypeName.EndsWith("?") ? ".Value" : string.Empty);
        switch (type)
        {
            case "DateTimeOffset":
                result.Add("var formatted = " + ScalarConversionEmitter.DateTimeOffsetFormattedText(access, format) + ";");
                result.Add("if (" + ScalarConversionEmitter.DateTimeOffsetFormattedTryParse(Value, format) + ")");
                result.Add("Common DateTimeOffset formats: " + ScalarConversionEmitter.DateTimeOffsetFormatExamples + ".");
                break;
            case "DateOnly":
                result.Add("var formatted = " + ScalarConversionEmitter.DateOnlyFormattedText(access, format) + ";");
                result.Add("if (" + ScalarConversionEmitter.DateOnlyFormattedTryParse(Value, format) + ")");
                result.Add("Common DateOnly formats: " + ScalarConversionEmitter.DateOnlyFormatExamples + ".");
                break;
            case "TimeOnly":
                result.Add("var formatted = " + ScalarConversionEmitter.TimeOnlyFormattedText(access, format) + ";");
                result.Add("if (" + ScalarConversionEmitter.TimeOnlyFormattedTryParse(Value, format) + ")");
                result.Add("Common TimeOnly formats: " + ScalarConversionEmitter.TimeOnlyFormatExamples + ".");
                break;
        }
    }

    private static void CollectionFragments(ScalarConversionGoldenCase c, List<string> result)
    {
        // Only a list converts its elements (a set of these types is rejected by the generator with a throw).
        if (!c.TypeName.StartsWith("List<"))
        {
            return;
        }
        var element = ElementOrSelf(c.TypeName);
        var (write, read) = element switch
        {
            "DateTimeOffset" => (ScalarConversionEmitter.DateTimeOffsetAttributeValueWrite("x"), ScalarConversionEmitter.DateTimeOffsetAttributeValueReadElement()),
            "DateOnly" => (ScalarConversionEmitter.DateOnlyAttributeValueWrite("x"), ScalarConversionEmitter.DateOnlyAttributeValueReadElement()),
            "TimeOnly" => (ScalarConversionEmitter.TimeOnlyAttributeValueWrite("x"), ScalarConversionEmitter.TimeOnlyAttributeValueReadElement()),
            "TimeSpan" => (ScalarConversionEmitter.TimeSpanAttributeValueWrite("x"), ScalarConversionEmitter.TimeSpanAttributeValueReadElement()),
            _ => (ScalarConversionEmitter.CharAttributeValueWrite("x"), ScalarConversionEmitter.CharAttributeValueReadElement()),
        };
        result.Add("L = typedEntity.GoldenProp.Select(x => " + write + ").ToList()");
        result.Add("goldenpropValue.L.Select(" + read + ")");
    }

    private static void EncryptedTextFragments(ScalarConversionGoldenCase c, List<string> result)
    {
        var type = BaseType(c.TypeName);
        var nullable = c.TypeName.EndsWith("?");
        string write;
        string read;
        switch (type)
        {
            case "TimeSpan":
                // The tick count, the same text that an unencrypted property stores.
                write = ScalarConversionEmitter.TimeSpanToText(nullable ? "typedEntity.GoldenProp!.Value" : "typedEntity.GoldenProp");
                read = ScalarConversionEmitter.TimeSpanFromText("GoldenPropString");
                break;
            case "char":
                write = nullable
                    ? ScalarConversionEmitter.EncryptedTextWriteDefault("typedEntity.GoldenProp!", type) + "!"
                    : ScalarConversionEmitter.EncryptedTextWriteDefault("typedEntity.GoldenProp", type);
                read = ScalarConversionEmitter.CharFromText("GoldenPropString");
                break;
            default:
                // DateTimeOffset, DateOnly and TimeOnly have no arm of their own: ToString() and {type}.Parse. The
                // generated code names the type with its full name.
                write = nullable
                    ? ScalarConversionEmitter.EncryptedTextWriteDefault("typedEntity.GoldenProp!", type) + "!"
                    : ScalarConversionEmitter.EncryptedTextWriteDefault("typedEntity.GoldenProp", type);
                read = ScalarConversionEmitter.ParseFromText("System." + type, "GoldenPropString");
                break;
        }
        result.Add("GetBytes(" + write + ")");
        result.Add("entity.GoldenProp = " + read + ";");
    }

    private static void KeyTextFragments(ScalarConversionGoldenCase c, List<string> result)
    {
        var type = BaseType(c.TypeName);
        var nullable = c.TypeName.EndsWith("?");
        var isExtractionForm = c.Form is ScalarConversionForm.KeyTextPartitionSeparator or ScalarConversionForm.KeyTextSortSeparator
            or ScalarConversionForm.KeyTextPartitionFormat or ScalarConversionForm.KeyTextSortFormat
            or ScalarConversionForm.KeyTextSortSingle;

        // Write: a non-nullable component without a format specifier. A TimeSpan is its tick count, a nullable
        // TimeSpan reads it with ?. and any other nullable component is written as it is. A DateTimeOffset is
        // written like a DateTime (issue #304). Any other type is its ToString().
        if (c.Format == null && (!nullable || type == "TimeSpan"))
        {
            result.Add(type switch
            {
                "DateTimeOffset" => ScalarConversionEmitter.DateTimeKeyTextWrite("goldenProp"),
                "TimeSpan" => ScalarConversionEmitter.TimeSpanToText("goldenProp", conditionalAccess: nullable),
                _ => ScalarConversionEmitter.ToStringText("goldenProp")
            });
        }

        if (!isExtractionForm)
        {
            return;
        }

        // Read: the component of a key string. The mapper has an arm for every type. The static extraction of the
        // Keys class has none for DateOnly and TimeOnly, so it falls to Enum.Parse<T> (issue #295).
        string MapperRead(string text) => type switch
        {
            "DateTimeOffset" => ScalarConversionEmitter.DateTimeOffsetFromText(text),
            "DateOnly" => ScalarConversionEmitter.DateOnlyKeyTextRead(text),
            "TimeOnly" => ScalarConversionEmitter.TimeOnlyKeyTextRead(text),
            "TimeSpan" => ScalarConversionEmitter.TimeSpanFromText(text),
            _ => ScalarConversionEmitter.CharFromText(text)
        };
        string StaticRead(string text) => type switch
        {
            "DateOnly" or "TimeOnly" => ScalarConversionEmitter.EnumFromText("System." + type, text),
            _ => MapperRead(text)
        };
        var (mapperParts, index) = c.Form switch
        {
            ScalarConversionForm.KeyTextPartitionSeparator => ("pkParts", 0),
            ScalarConversionForm.KeyTextSortSeparator => ("skParts", 0),
            ScalarConversionForm.KeyTextPartitionFormat => ("pkParts", 1),
            _ => ("skParts", 1)
        };
        result.Add(MapperRead(mapperParts + "[" + index + "]"));
        result.Add(StaticRead("parts[" + index + "]"));
    }

    private static void StreamFragments(ScalarConversionGoldenCase c, List<string> result)
    {
        var type = BaseType(c.TypeName);
        if (type.Contains('<'))
        {
            return;
        }
        switch (type)
        {
            case "char":
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.StreamCharRead(Value) + ";");
                break;
            case "TimeSpan":
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.StreamTimeSpanRead(Value + ".N") + ";");
                break;
            // DateTimeOffset, DateOnly and TimeOnly are deserialized as JSON, which the emitter does not own.
        }
    }

    private static void KeysOnlyFragments(ScalarConversionGoldenCase c, List<string> result)
    {
        var type = BaseType(c.TypeName);
        const string attr = "goldenpropAttr";
        var read = type switch
        {
            "TimeSpan" => ScalarConversionEmitter.KeysOnlyTimeSpanRead(attr),
            "char" => ScalarConversionEmitter.KeysOnlyCharRead(attr),
            // DateTimeOffset, DateOnly and TimeOnly have no arm: the text of the S, or an empty string.
            _ => ScalarConversionEmitter.KeysOnlyStringRead(attr)
        };
        result.Add("? " + read + " :");
    }

    private static void TableSetKeyFragments(ScalarConversionGoldenCase c, List<string> result)
    {
        var type = BaseType(c.TypeName);
        string write;
        if (c.Format != null)
        {
            write = type switch
            {
                "DateTimeOffset" => ScalarConversionEmitter.DateTimeOffsetFormattedAttributeValueWrite("pK", c.Format),
                "DateOnly" => ScalarConversionEmitter.DateOnlyFormattedAttributeValueWrite("pK", c.Format),
                "TimeOnly" => ScalarConversionEmitter.TimeOnlyFormattedAttributeValueWrite("pK", c.Format),
                // A type without a format of its own ignores it.
                _ => ScalarConversionEmitter.FormatIgnoredAttributeValueWrite("pK")
            };
        }
        else
        {
            write = type switch
            {
                "DateTimeOffset" => ScalarConversionEmitter.DateTimeOffsetAttributeValueWrite("pK"),
                "DateOnly" => ScalarConversionEmitter.DateOnlyAttributeValueWrite("pK"),
                "TimeOnly" => ScalarConversionEmitter.TimeOnlyAttributeValueWrite("pK"),
                "TimeSpan" => ScalarConversionEmitter.TimeSpanAttributeValueWrite("pK"),
                _ => ScalarConversionEmitter.CharAttributeValueWrite("pK")
            };
        }
        result.Add("k[\"golden_attr\"] = " + write + ";");
    }

    private static string BaseType(string typeName) => typeName.TrimEnd('?');

    private static string ElementOrSelf(string typeName)
    {
        var type = BaseType(typeName);
        var start = type.IndexOf('<');
        return start < 0 ? type : type.Substring(start + 1, type.Length - start - 2).TrimEnd('?');
    }
}
