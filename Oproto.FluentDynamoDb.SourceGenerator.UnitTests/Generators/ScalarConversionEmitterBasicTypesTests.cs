using Oproto.FluentDynamoDb.SourceGenerator.Generators;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Feeds the golden table of <see cref="ScalarConversionGoldenCases"/> into <see cref="ScalarConversionEmitter"/>
/// directly for the number, <c>bool</c>, <c>Guid</c>, <c>Ulid</c>, enum, <c>string</c> and unknown-type rows. The
/// generator-level test (<see cref="ScalarConversionGoldenTests"/>) pins what the generator emits. This test pins
/// what the emitter returns for the same (type, form, nullable, format, element of a collection) combination: each
/// row must contain the expression that the emitter returns for it, so a conversion that is changed in the emitter
/// shows up as the same row in both tests.
/// </summary>
/// <remarks>
/// The sibling <see cref="ScalarConversionEmitterTests"/> covers the <c>DateTime</c> family. The rows of the types
/// that a later commit migrates (<c>DateOnly</c>, <c>TimeOnly</c>, <c>TimeSpan</c>, <c>char</c>,
/// <c>DateTimeOffset</c>), the time-to-live rows and the GeoLocation rows are not part of this test.
/// </remarks>
[Trait("Category", "Unit")]
public class ScalarConversionEmitterBasicTypesTests
{
    private const string Value = "goldenpropValue";
    // The enum of the probe: the golden table names it Color, the generated code Gold.Color.
    private const string EnumTypeName = "Color";
    private const string EnumEmittedName = "Gold.Color";

    // The attribute value forms: ToDynamoDb and FromDynamoDb of the plain property line (S, N, BOOL).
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

    private static readonly string[] NumberKeywords =
    {
        "int", "long", "short", "byte", "sbyte", "ushort", "uint", "ulong", "float", "double", "decimal"
    };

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
    public void Cases_CoverEveryFormAndFamilyThatTheEmitterOwns()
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
        var families = Cases.Select(c => Family(ElementOrSelf(c.TypeName))).Distinct().ToList();
        families.Should().Contain(new[] { "number", "bool", "Guid", "Ulid", "enum", "string", "other" });
        Cases.Should().Contain(c => c.Form == ScalarConversionForm.AttributeValue && c.TypeName.StartsWith("List<"));
        Cases.Should().Contain(c => c.Form == ScalarConversionForm.AttributeValue && c.TypeName.StartsWith("HashSet<"));
        Cases.Should().Contain(c => c.Form == ScalarConversionForm.AttributeValue && c.Format != null);
    }

    [Fact]
    public void NumberSetReadElement_AcceptsTheSystemNameAndFallsBackToTheText()
    {
        // The exact expressions are pinned by the golden rows (the number set rows). The number set read has no
        // arm for sbyte: the text is returned as it is, like a string.
        ScalarConversionEmitter.NumberSetReadElement("System.Int64").Should().Be(ScalarConversionEmitter.NumberSetReadElement("long"));
        ScalarConversionEmitter.NumberSetReadElement("sbyte").Should().Be(ScalarConversionEmitter.NumberSetReadElement("string"));
    }

    [Theory]
    [InlineData("Int32", "int")]
    [InlineData("System.Int16", "short")]
    public void StreamNumberRead_AcceptsTheClrAndSystemNamesOfANumberType(string type, string keyword)
    {
        // The stream mapper has its own set of number types. The exact expressions are pinned by the golden rows.
        ScalarConversionEmitter.StreamNumberRead(type, "v").Should().Be(ScalarConversionEmitter.StreamNumberRead(keyword, "v"));
        ScalarConversionEmitter.StreamNumberRead("sbyte", "v").Should().NotBe(ScalarConversionEmitter.StreamNumberRead("int", "v"));
    }

    [Theory]
    [InlineData("int", true)]
    [InlineData("System.UInt64", true)]
    [InlineData("sbyte", true)]
    [InlineData("decimal", true)]
    [InlineData("Int32", false)]
    [InlineData("bool", false)]
    [InlineData("Guid", false)]
    [InlineData("string", false)]
    public void IsNumber_MatchesTheElevenNumberTypes(string baseType, bool expected)
    {
        ScalarConversionEmitter.IsNumber(baseType).Should().Be(expected);
    }

    [Fact]
    public void BoolAttributeValueRead_KeepsANullablePropertyNull()
    {
        // The exact expressions are pinned by the golden rows. A nullable property keeps the null.
        ScalarConversionEmitter.BoolAttributeValueRead("v", isNullable: false)
            .Should().StartWith(ScalarConversionEmitter.BoolAttributeValueRead("v", isNullable: true))
            .And.NotBe(ScalarConversionEmitter.BoolAttributeValueRead("v", isNullable: true));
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
        var isCollection = BaseType(c.TypeName).Contains('<');
        var result = new List<string>();

        switch (c.Form)
        {
            case var form when AttributeValueForms.Contains(form):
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
                break;
            case ScalarConversionForm.EncryptedText:
                EncryptedTextFragments(c, result);
                break;
            case ScalarConversionForm.Stream:
                StreamFragments(c, result);
                break;
            case ScalarConversionForm.KeysOnlyRecord:
                KeysOnlyFragments(c, result);
                break;
            case ScalarConversionForm.TableSetKey:
                TableSetKeyFragments(c, result);
                break;
        }

        if (KeyTextForms.Contains(c.Form))
        {
            KeyTextFragments(c, result);
        }

        // A row of a type that a later commit migrates (or that the emitter does not own) has no fragment.
        return result.Count == 0 ? null : result;
    }

    private static void AttributeValueFragments(ScalarConversionGoldenCase c, List<string> result)
    {
        var type = BaseType(c.TypeName);
        var nullable = c.TypeName.EndsWith("?");
        var family = Family(type);
        var access = "typedEntity.GoldenProp" + (nullable && type != "string" ? ".Value" : string.Empty);
        switch (family)
        {
            case "number":
                result.Add("item[\"golden_attr\"] = " + ScalarConversionEmitter.NumberAttributeValueWrite(access) + ";");
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.NumberAttributeValueRead(type, Value) + ";");
                break;
            case "bool":
                result.Add("item[\"golden_attr\"] = " + ScalarConversionEmitter.BoolAttributeValueWrite(access) + ";");
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.BoolAttributeValueRead(Value, nullable) + ";");
                break;
            case "Guid":
                result.Add("item[\"golden_attr\"] = " + ScalarConversionEmitter.GuidAttributeValueWrite(access) + ";");
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.GuidAttributeValueRead(Value) + ";");
                break;
            case "Ulid":
                result.Add("item[\"golden_attr\"] = " + ScalarConversionEmitter.UlidAttributeValueWrite(access) + ";");
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.UlidAttributeValueRead(Value) + ";");
                break;
            case "enum":
                result.Add("item[\"golden_attr\"] = " + ScalarConversionEmitter.EnumAttributeValueWrite(access) + ";");
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.EnumAttributeValueRead(EnumEmittedName, Value) + ";");
                break;
            case "string":
                result.Add("item[\"golden_attr\"] = " + ScalarConversionEmitter.StringAttributeValueWrite("typedEntity.GoldenProp") + ";");
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.StringAttributeValueRead(Value) + ";");
                break;
            case "other":
                // A type without an arm is stored with ToString() and read as an enum.
                result.Add("item[\"golden_attr\"] = " + ScalarConversionEmitter.DefaultAttributeValueWrite(access) + ";");
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.EnumAttributeValueRead(type, Value) + ";");
                break;
        }
    }

    private static void FormattedAttributeValueFragments(ScalarConversionGoldenCase c, List<string> result)
    {
        var type = BaseType(c.TypeName);
        var nullable = c.TypeName.EndsWith("?");
        var family = Family(type);
        if (family == "later" || family == "other")
        {
            return;
        }
        var format = c.Format!;
        var access = "typedEntity.GoldenProp" + (nullable ? ".Value" : string.Empty);

        // Write: a number is formatted directly, every other type through IFormattable.
        result.Add("var formatted = " + (family == "number"
            ? ScalarConversionEmitter.NumberFormattedText(access, format)
            : ScalarConversionEmitter.FormattableText(access, format)) + ";");

        // Read: int, long, double, float and decimal are parsed, every other type is read as its text.
        if (type is "int" or "long" or "double" or "float" or "decimal")
        {
            result.Add("if (" + ScalarConversionEmitter.NumberFormattedTryParse(type, Value) + ")");
        }
        else
        {
            result.Add("entity.GoldenProp = " + ScalarConversionEmitter.FormattedReadFallback(Value) + ";");
        }
    }

    private static void CollectionFragments(ScalarConversionGoldenCase c, List<string> result)
    {
        var element = ElementOrSelf(c.TypeName);
        var family = Family(element);
        var isList = c.TypeName.StartsWith("List<");
        if (isList)
        {
            string? write = null;
            string? read = null;
            switch (family)
            {
                case "number":
                    write = ScalarConversionEmitter.NumberAttributeValueWrite("x");
                    read = ScalarConversionEmitter.NumberAttributeValueReadElement(element);
                    break;
                case "bool":
                    write = ScalarConversionEmitter.BoolAttributeValueWrite("x");
                    read = ScalarConversionEmitter.BoolAttributeValueReadElement();
                    break;
                case "Guid":
                    write = ScalarConversionEmitter.GuidAttributeValueWrite("x");
                    read = ScalarConversionEmitter.GuidAttributeValueReadElement();
                    break;
                case "Ulid":
                    write = ScalarConversionEmitter.UlidAttributeValueWrite("x");
                    read = ScalarConversionEmitter.UlidAttributeValueReadElement();
                    break;
                case "string":
                    write = ScalarConversionEmitter.StringAttributeValueWrite("x");
                    read = ScalarConversionEmitter.StringAttributeValueReadElement();
                    break;
                case "enum":
                    // An enum element has no arm of its own: it is written with the default and read as its text.
                    write = ScalarConversionEmitter.DefaultAttributeValueWriteElement();
                    read = ScalarConversionEmitter.StringAttributeValueReadElement();
                    break;
                case "byte[]":
                    write = ScalarConversionEmitter.ByteArrayAttributeValueWriteElement();
                    read = ScalarConversionEmitter.ByteArrayAttributeValueReadElement();
                    break;
            }
            if (write != null)
            {
                result.Add("L = typedEntity.GoldenProp.Select(x => " + write + ").ToList()");
                result.Add("goldenpropValue.L.Select(" + read + ")");
            }
            return;
        }

        // A set: only a number set converts its elements here (a string set and a binary set copy them). A set of
        // sbyte or of an unsigned type is rejected by the generator with a throw.
        if (family == "number" && c.Expected.Contains("NS = "))
        {
            result.Add("NS = typedEntity.GoldenProp.Select(" + ScalarConversionEmitter.NumberSetWriteElement() + ").ToList()");
            result.Add("goldenpropValue.NS.Select(" + ScalarConversionEmitter.NumberSetReadElement(element) + ")");
        }
    }

    private static void EncryptedTextFragments(ScalarConversionGoldenCase c, List<string> result)
    {
        var type = BaseType(c.TypeName);
        var nullable = c.TypeName.EndsWith("?");
        var family = Family(type);
        if (family == "later" || family == "byte[]" || family == "string")
        {
            return;
        }
        var write = nullable
            ? ScalarConversionEmitter.EncryptedTextWriteDefault("typedEntity.GoldenProp!", type) + "!"
            : ScalarConversionEmitter.EncryptedTextWriteDefault("typedEntity.GoldenProp", type);
        result.Add("GetBytes(" + write + ")");

        // Read: int, long, double, decimal, bool and Guid have an arm. Every other type is parsed with
        // {type}.Parse (which does not compile for an enum).
        var read = type switch
        {
            "int" or "long" or "double" or "decimal" => ScalarConversionEmitter.NumberFromText(type, "GoldenPropString"),
            "bool" => ScalarConversionEmitter.BoolFromText("GoldenPropString"),
            "Guid" => ScalarConversionEmitter.GuidFromText("GoldenPropString"),
            // The generated code names the Ulid and the enum of the probe with their full names.
            "Ulid" => ScalarConversionEmitter.ParseFromText("System.Ulid", "GoldenPropString"),
            EnumTypeName => ScalarConversionEmitter.ParseFromText(EnumEmittedName, "GoldenPropString"),
            _ => ScalarConversionEmitter.ParseFromText(type, "GoldenPropString")
        };
        result.Add("entity.GoldenProp = " + read + ";");
    }

    private static void KeyTextFragments(ScalarConversionGoldenCase c, List<string> result)
    {
        var type = BaseType(c.TypeName);
        var nullable = c.TypeName.EndsWith("?");
        var family = Family(type);
        if (family == "later" || family == "byte[]")
        {
            return;
        }

        // Write: a non-nullable component without a format specifier is its ToString(). A string and a nullable
        // component are written as they are.
        var isExtractionForm = c.Form is ScalarConversionForm.KeyTextPartitionSeparator or ScalarConversionForm.KeyTextSortSeparator
            or ScalarConversionForm.KeyTextPartitionFormat or ScalarConversionForm.KeyTextSortFormat
            or ScalarConversionForm.KeyTextSortSingle;
        if (family != "string" && !nullable && c.Format == null)
        {
            var text = family switch
            {
                "number" => ScalarConversionEmitter.NumberToText("goldenProp"),
                "Guid" => ScalarConversionEmitter.GuidToText("goldenProp"),
                "Ulid" => ScalarConversionEmitter.UlidToText("goldenProp"),
                _ => ScalarConversionEmitter.ToStringText("goldenProp")
            };
            result.Add("var keyValue = ");
            result.Add(text);
        }

        // Read: the extraction parses the component of a key string.
        if (!isExtractionForm || family == "string")
        {
            return;
        }
        var template = family switch
        {
            // Only these five number types have an arm. The others fall to Enum.Parse<T> (issue #295).
            "number" when type is "int" or "long" or "double" or "float" or "decimal" => ScalarConversionEmitter.NumberFromText(type, "\u0001"),
            "number" => ScalarConversionEmitter.EnumFromText(type, "\u0001"),
            "bool" => ScalarConversionEmitter.BoolFromText("\u0001"),
            "Guid" => ScalarConversionEmitter.GuidFromText("\u0001"),
            "Ulid" => ScalarConversionEmitter.UlidFromText("\u0001"),
            "enum" => ScalarConversionEmitter.EnumFromText(EnumEmittedName, "\u0001"),
            _ => ScalarConversionEmitter.EnumFromText(type, "\u0001")
        };
        // The component is parts[n] in the static extraction and pkParts[n] / skParts[n] in the mapper.
        var (mapperParts, index) = c.Form switch
        {
            ScalarConversionForm.KeyTextPartitionSeparator => ("pkParts", 0),
            ScalarConversionForm.KeyTextSortSeparator => ("skParts", 0),
            ScalarConversionForm.KeyTextPartitionFormat => ("pkParts", 1),
            _ => ("skParts", 1)
        };
        result.Add(template.Replace("\u0001", mapperParts + "[" + index + "]"));
        result.Add(template.Replace("\u0001", "parts[" + index + "]"));
    }

    private static void StreamFragments(ScalarConversionGoldenCase c, List<string> result)
    {
        var type = BaseType(c.TypeName);
        if (type.Contains('<'))
        {
            var element = ElementOrSelf(type);
            if (Family(element) == "number" && c.Expected.Contains("item.N"))
            {
                result.Add("list.Add(" + ScalarConversionEmitter.StreamNumberRead(element, "item.N") + ")");
            }
            else if (Family(element) == "number" && c.Expected.Contains(".NS"))
            {
                result.Add("set.Add(" + ScalarConversionEmitter.StreamNumberRead(element, "item") + ")");
            }
            else if (element == "bool" && c.Expected.Contains("item.BOOL"))
            {
                result.Add("list.Add(" + ScalarConversionEmitter.StreamBoolRead("item") + ")");
            }
            else if (element == "string" && c.Expected.Contains("item.S"))
            {
                result.Add("list.Add(" + ScalarConversionEmitter.StringAttributeValueRead("item") + ")");
            }
            return;
        }
        switch (Family(type))
        {
            case "number" when c.Expected.Contains("goldenpropValue.N != null"):
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.StreamNumberRead(type, Value + ".N") + ";");
                break;
            case "bool":
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.StreamBoolRead(Value) + ";");
                break;
            case "string":
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.StringAttributeValueRead(Value) + ";");
                break;
            case "byte[]":
                result.Add("entity.GoldenProp = " + ScalarConversionEmitter.ByteArrayAttributeValueRead(Value) + ";");
                break;
        }
    }

    private static void KeysOnlyFragments(ScalarConversionGoldenCase c, List<string> result)
    {
        var type = BaseType(c.TypeName);
        const string attr = "goldenpropAttr";
        var read = type switch
        {
            "int" or "long" or "double" or "decimal" => ScalarConversionEmitter.NumberAttributeValueRead(type, attr),
            "bool" => ScalarConversionEmitter.KeysOnlyBoolRead(attr),
            // string, Guid, Ulid, enums and the number types without an arm
            _ when Family(type) != "later" => ScalarConversionEmitter.KeysOnlyStringRead(attr),
            _ => null
        };
        if (read != null)
        {
            result.Add("? " + read + " :");
        }
    }

    private static void TableSetKeyFragments(ScalarConversionGoldenCase c, List<string> result)
    {
        var type = BaseType(c.TypeName);
        var family = Family(type);
        string write;
        if (c.Format != null)
        {
            // A format string on a number or an enum formats the value, any other type ignores it.
            write = family switch
            {
                "number" => ScalarConversionEmitter.NumberFormattedAttributeValueWrite("pK", c.Format),
                "enum" => ScalarConversionEmitter.EnumFormattedAttributeValueWrite("pK", c.Format),
                "later" => string.Empty,
                _ => ScalarConversionEmitter.FormatIgnoredAttributeValueWrite("pK")
            };
        }
        else
        {
            write = family switch
            {
                "number" => ScalarConversionEmitter.NumberAttributeValueWrite("pK"),
                "bool" => ScalarConversionEmitter.BoolAttributeValueWrite("pK"),
                "Guid" => ScalarConversionEmitter.GuidAttributeValueWrite("pK"),
                "Ulid" => ScalarConversionEmitter.UlidAttributeValueWrite("pK"),
                "enum" => ScalarConversionEmitter.EnumAttributeValueWrite("pK"),
                _ => string.Empty
            };
        }
        if (write.Length > 0)
        {
            result.Add("k[\"golden_attr\"] = " + write + ";");
        }
    }

    // ---- Type families ---------------------------------------------------------------------------------------

    private static string BaseType(string typeName) => typeName.TrimEnd('?');

    private static string ElementOrSelf(string typeName)
    {
        var type = BaseType(typeName);
        var start = type.IndexOf('<');
        return start < 0 ? type : type.Substring(start + 1, type.Length - start - 2).TrimEnd('?');
    }

    private static string Family(string type)
    {
        if (NumberKeywords.Contains(type))
        {
            return "number";
        }
        return type switch
        {
            "bool" => "bool",
            "Guid" => "Guid",
            "Ulid" => "Ulid",
            EnumTypeName => "enum",
            "string" => "string",
            "byte[]" => "byte[]",
            "DateTime" or "DateTimeOffset" or "DateOnly" or "TimeOnly" or "TimeSpan" or "char"
                or "GeoLocation" or "Dictionary<string, string>" => "later",
            _ => "other"
        };
    }
}
