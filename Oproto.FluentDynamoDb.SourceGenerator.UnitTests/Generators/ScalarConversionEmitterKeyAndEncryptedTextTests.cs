using Oproto.FluentDynamoDb.SourceGenerator.Generators;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Feeds the key text, encrypted text and keys-only rows of the golden table of
/// <see cref="ScalarConversionGoldenCases"/> into the dispatchers of <see cref="ScalarConversionEmitter"/> for every
/// type: <c>KeyTextWrite</c>, <c>KeyTextReadForKeysClass</c>, <c>KeyTextReadForMapper</c>, <c>EncryptedTextWrite</c>,
/// <c>EncryptedTextRead</c> and <c>KeysOnlyAttributeValueRead</c>. The generator-level test
/// (<see cref="ScalarConversionGoldenTests"/>) pins what the generator emits. This test pins what the emitter
/// returns for the same (type, form, nullable, format) combination: each row must contain the expression that the
/// emitter returns for it, so a conversion that is changed in the emitter shows up as the same row in both tests.
/// </summary>
/// <remarks>
/// The rows that keep a difference between two sites on purpose are checked here: the extraction of the generated
/// <c>Keys</c> class has no <c>DateOnly</c> and <c>TimeOnly</c> arm (#295) and the mapper has, the key text of a
/// <c>DateTimeOffset</c> is written like a <c>DateTime</c> (#304), and an encrypted <c>DateTime</c> is written with
/// <c>ToString()</c> (#305). The stream mapper rows are covered by the sibling tests, because the stream mapper only
/// calls leaf methods of the emitter.
/// </remarks>
[Trait("Category", "Unit")]
public class ScalarConversionEmitterKeyAndEncryptedTextTests
{
    // The enum of the probe: the golden table names it Color, the generated code Gold.Color.
    private const string EnumTypeName = "Color";
    private const string EnumEmittedName = "Gold.Color";

    private static readonly string[] Keywords =
    {
        "int", "long", "short", "byte", "sbyte", "ushort", "uint", "ulong", "float", "double", "decimal", "bool",
        "char", "string", "byte[]"
    };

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

    private static readonly IReadOnlyList<ScalarConversionGoldenCase> Cases = ScalarConversionGoldenCases.All
        .Where(c => !c.Strict) // the Strict rows are checked by ScalarConversionStrictEmitterTests
        .Where(c => KeyTextForms.Contains(c.Form)
            || c.Form == ScalarConversionForm.EncryptedText
            || c.Form == ScalarConversionForm.KeysOnlyRecord)
        .Where(c => !c.Expected.Contains("<no conversion line>"))
        .Where(c => !BaseType(c.TypeName).Contains('<'))
        .ToList();

    public static IEnumerable<object[]> CaseIds() => Cases.Select(c => new object[] { c.Id });

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void Emitter_ReturnsTheExpressionsOfTheGoldenRow(string id)
    {
        var row = Cases.Single(c => c.Id == id);
        var lines = row.Expected.Replace("\r\n", "\n").Split('\n');
        var fragments = Fragments(row);

        fragments.Should().NotBeEmpty(because: id + " has no fragment");
        foreach (var fragment in fragments)
        {
            lines.Should().Contain(l => l.Contains(fragment), because: id + ": " + fragment);
        }
    }

    [Fact]
    public void Cases_CoverEveryFormAndTypeThatTheEmitterOwns()
    {
        // Guard against a table that stops reaching the emitter.
        var forms = Cases.Select(c => c.Form).Distinct().ToList();
        forms.Should().Contain(KeyTextForms);
        forms.Should().Contain(new[] { ScalarConversionForm.EncryptedText, ScalarConversionForm.KeysOnlyRecord });

        var types = Cases.Select(c => BaseType(c.TypeName)).Distinct().ToList();
        types.Should().Contain(new[]
        {
            "string", "int", "long", "double", "float", "decimal", "short", "bool", "DateTime", "DateTimeOffset",
            "DateOnly", "TimeOnly", "TimeSpan", "char", "Guid", "Ulid", EnumTypeName
        });
        Cases.Should().Contain(c => c.TypeName.EndsWith("?"));
        Cases.Should().Contain(c => c.Form == ScalarConversionForm.EncryptedText && c.Kind != null);
    }

    // The exact expressions are pinned by the golden rows (the fragments below). The tests here pin how the
    // emitter chooses between them.

    [Fact]
    public void KeyTextWrite_TestsTheTypeInTheOrderOfTheKeyBuilder()
    {
        // The nullable test comes before the type tests, so every nullable type but TimeSpan? is written as it is.
        // A DateTimeOffset is its UTC instant (#304): the DateTime arm would write the clock time and lose the offset.
        ScalarConversionEmitter.KeyTextWrite("v", "string").Should().Be("v");
        ScalarConversionEmitter.KeyTextWrite("v", "int?").Should().Be("v");
        ScalarConversionEmitter.KeyTextWrite("v", "System.DateTimeOffset").Should().Be(ScalarConversionEmitter.DateTimeOffsetKeyTextWrite("v"));
        ScalarConversionEmitter.KeyTextWrite("v", "DateTimeOffset").Should().NotBe(ScalarConversionEmitter.KeyTextWrite("v", "DateTime"));
        ScalarConversionEmitter.KeyTextWrite("v", "DateOnly").Should().Be(ScalarConversionEmitter.DateOnlyToText("v"));
        ScalarConversionEmitter.KeyTextWrite("v", "System.TimeOnly").Should().Be(ScalarConversionEmitter.TimeOnlyToText("v"));
        ScalarConversionEmitter.KeyTextWrite("v", "decimal").Should().Be(ScalarConversionEmitter.NumberToText("v"));
        ScalarConversionEmitter.KeyTextWrite("v", "System.TimeSpan?").Should().Be(ScalarConversionEmitter.TimeSpanToText("v", conditionalAccess: true));
        ScalarConversionEmitter.KeyTextWrite("v", "System.TimeSpan").Should().Be(ScalarConversionEmitter.TimeSpanToText("v", conditionalAccess: false));
    }

    [Theory]
    [InlineData("DateOnly", "dd.MM.yyyy", "DateOnly.ParseExact(t, \"dd.MM.yyyy\", System.Globalization.CultureInfo.InvariantCulture)")]
    [InlineData("TimeOnly", "HHmm", "TimeOnly.ParseExact(t, \"HHmm\", System.Globalization.CultureInfo.InvariantCulture)")]
    [InlineData("DateTimeOffset", "dd/MM/yyyy HH:mm zzz", "DateTimeOffset.ParseExact(t, \"dd/MM/yyyy HH:mm zzz\", System.Globalization.CultureInfo.InvariantCulture)")]
    [InlineData("DateTime", "dd/MM/yyyy HH:mm", "DateTime.ParseExact(t, \"dd/MM/yyyy HH:mm\", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind)")]
    public void KeyTextRead_AComponentWithASpecifierIsReadWithThatSpecifier(string type, string specifier, string expected)
    {
        // The specifier that wrote the text reads it: a lenient Parse would read 05.12.2024 month first
        ScalarConversionEmitter.KeyTextReadForKeysClass("t", type, specifier).Should().Be(expected);
        ScalarConversionEmitter.KeyTextReadForMapper("t", type, isEnum: false, specifier).Should().Be(expected);
    }

    [Fact]
    public void KeyTextRead_TheSpecifierIsEscapedForTheStringLiteral()
    {
        ScalarConversionEmitter.DateTimeKeyTextRead("t", "yyyy\\MM\"dd").Should().Contain("\"yyyy\\\\MM\\\"dd\"");
    }

    [Theory]
    [InlineData("short")]
    [InlineData("System.UInt16")]
    [InlineData("uint")]
    [InlineData("ulong")]
    [InlineData("byte")]
    [InlineData("sbyte")]
    public void KeyTextRead_TheOtherIntegerTypesAreReadAsNumbersNotAsEnums(string type)
    {
        var keyword = ScalarConversionEmitter.NumberKeyword(type)!;
        ScalarConversionEmitter.KeyTextReadForKeysClass("t", type).Should().Be(ScalarConversionEmitter.NumberFromText(keyword, "t"));
        ScalarConversionEmitter.KeyTextReadForMapper("t", type, isEnum: false).Should().Be(ScalarConversionEmitter.NumberFromText(keyword, "t"));
    }

    [Fact]
    public void KeyTextRead_TheKeysClassAndTheMapperBothHaveTheDateOnlyAndTimeOnlyArms()
    {
        // #295: the extraction of the Keys class used to read DateOnly and TimeOnly as an enum and threw
        ScalarConversionEmitter.KeyTextReadForKeysClass("t", "DateOnly").Should().Be(ScalarConversionEmitter.DateOnlyKeyTextRead("t"));
        ScalarConversionEmitter.KeyTextReadForMapper("t", "DateOnly", isEnum: false).Should().Be(ScalarConversionEmitter.DateOnlyKeyTextRead("t"));
        ScalarConversionEmitter.KeyTextReadForKeysClass("t", "System.TimeOnly").Should().Be(ScalarConversionEmitter.TimeOnlyKeyTextRead("t"));
        ScalarConversionEmitter.KeyTextReadForMapper("t", "System.TimeOnly", isEnum: false).Should().Be(ScalarConversionEmitter.TimeOnlyKeyTextRead("t"));
        ScalarConversionEmitter.KeyTextReadForKeysClass("t", "DateOnly", "dd.MM.yyyy").Should().Be(ScalarConversionEmitter.DateOnlyKeyTextRead("t", "dd.MM.yyyy"));
        ScalarConversionEmitter.KeyTextReadForKeysClass("t", "int").Should().Be(ScalarConversionEmitter.NumberFromText("int", "t"));
        ScalarConversionEmitter.KeyTextReadForMapper("t", "int", isEnum: false).Should().Be(ScalarConversionEmitter.NumberFromText("int", "t"));
    }

    [Fact]
    public void KeyTextReadForMapper_ChecksTheEnumFlagFirst()
    {
        // The analyzer's flag wins over the name of the type, even for a name that has an arm.
        ScalarConversionEmitter.KeyTextReadForMapper("t", "int", isEnum: true).Should().Be(ScalarConversionEmitter.EnumFromText("int", "t"));
        ScalarConversionEmitter.KeyTextReadForKeysClass("t", "int").Should().Be(ScalarConversionEmitter.NumberFromText("int", "t"));
    }

    [Fact]
    public void EncryptedTextWrite_NullForgivingAfterTheNullCheck()
    {
        ScalarConversionEmitter.EncryptedTextWrite("string", "p", false).Should().Be("p");
        ScalarConversionEmitter.EncryptedTextWrite("System.String", "p", true).Should().Be(ScalarConversionEmitter.EncryptedTextWrite("string", "p", true));
        ScalarConversionEmitter.EncryptedTextWrite("string", "p", true).Should().StartWith(ScalarConversionEmitter.EncryptedTextWrite("string", "p", false));
    }

    [Fact]
    public void KeysOnlyAttributeValueRead_ReadsAStringAsTextAndEveryOtherTypeLikeTheEntityMapper()
    {
        // Issue #319: only a string is read as the text of its S. Every other type is read with the attribute value
        // form of the entity mapper, and none falls to the text of the S (which does not compile for a Guid, a
        // DateTime or an enum).
        var text = ScalarConversionEmitter.KeysOnlyAttributeValueRead("string", false, false, null, "goldenpropAttr");
        text.Should().Be("goldenpropAttr.S ?? string.Empty");
        ScalarConversionEmitter.KeysOnlyAttributeValueRead("System.String", false, false, null, "goldenpropAttr").Should().Be(text);
        foreach (var type in new[]
                 {
                     "Guid", "Ulid", "DateTime", "DateTimeOffset", "DateOnly", "TimeOnly", "TimeSpan", "char", "bool",
                     "int", "long", "short", "byte", "sbyte", "ushort", "uint", "ulong", "float", "double", "decimal"
                 })
        {
            var read = ScalarConversionEmitter.KeysOnlyAttributeValueRead(type, false, false, null, "goldenpropAttr");
            read.Should().Be(ScalarConversionEmitter.AttributeValueRead(type, false, false, null, "goldenpropAttr"), type);
            read.Should().NotBe(text, type);
        }
        ScalarConversionEmitter.KeysOnlyAttributeValueRead("Gold.Color?", true, true, null, "goldenpropAttr")
            .Should().Be(ScalarConversionEmitter.EnumAttributeValueRead("Gold.Color", "goldenpropAttr"));
    }

    [Fact]
    public void KeysOnlyAttributeValueRead_AppliesTheDeclaredKindAndTheNullabilityOfTheProperty()
    {
        ScalarConversionEmitter.KeysOnlyAttributeValueRead("DateTime", false, false, DateTimeKind.Utc, "a")
            .Should().Be(ScalarConversionEmitter.DateTimeAttributeValueRead("a", DateTimeKind.Utc))
            .And.NotBe(ScalarConversionEmitter.KeysOnlyAttributeValueRead("DateTime", false, false, null, "a"));
        // A bool that is not nullable is false when the attribute has no BOOL: the record property is a bool.
        ScalarConversionEmitter.KeysOnlyAttributeValueRead("bool", false, false, null, "a").Should().Be("a.BOOL ?? false");
        ScalarConversionEmitter.KeysOnlyAttributeValueRead("bool?", false, true, null, "a").Should().Be("a.BOOL");
    }

    // ---- The fragments of a row ------------------------------------------------------------------------------

    private static IReadOnlyList<string> Fragments(ScalarConversionGoldenCase c)
    {
        var result = new List<string>();
        var baseType = BaseType(c.TypeName);
        var nullable = c.TypeName.EndsWith("?");
        var propertyType = EmittedTypeName(c.TypeName);
        var emittedBase = EmittedTypeName(baseType);

        if (KeyTextForms.Contains(c.Form))
        {
            KeyTextFragments(c, propertyType, emittedBase, result);
        }
        else if (c.Form == ScalarConversionForm.EncryptedText && ScalarConversionEmitter.IsByteArray(emittedBase))
        {
            // A byte[] is its own plaintext: a copy on write, the decrypted bytes as they are on read (issue #279).
            // The writer tests an array for null whatever its annotation, so the access is always null-forgiving.
            result.Add(ScalarConversionEmitter.EncryptedBytesWrite("typedEntity.GoldenProp", nullForgiving: true));
            result.Add(ScalarConversionEmitter.EncryptedBytesRead("entity.GoldenProp", "GoldenPropPlaintext"));
        }
        else if (c.Form == ScalarConversionForm.EncryptedText)
        {
            result.Add("GetBytes(" + ScalarConversionEmitter.EncryptedTextWrite(
                emittedBase, "typedEntity.GoldenProp", nullable, kind: Kind(c.Kind), format: c.Format, isEnum: BaseType(c.TypeName) == EnumTypeName) + ")");

            // A string is read as it is, and the row has no line for it.
            if (emittedBase is not ("string" or "System.String"))
            {
                result.AddRange(EncryptedTextReadFragments.For(emittedBase, Kind(c.Kind), BaseType(c.TypeName) == EnumTypeName, c.Format));
            }
        }
        else
        {
            result.Add("? " + ScalarConversionEmitter.KeysOnlyAttributeValueRead(propertyType, baseType == EnumTypeName, nullable, Kind(c.Kind), "goldenpropAttr") + " :");
        }

        return result;
    }

    private static void KeyTextFragments(ScalarConversionGoldenCase c, string propertyType, string emittedBase, List<string> result)
    {
        // Write: the key builder writes the component without a format specifier with the emitter (a placeholder
        // with a specifier is passed as (object)). A nullable component of a computed key has no builder line.
        if (c.Format == null && c.Expected.Contains("var keyValue"))
        {
            result.Add(ScalarConversionEmitter.KeyTextWrite("goldenProp", propertyType));
        }

        // The prefix code of the mapper writes the typed property. A string is passed as it is.
        if (c.Form is ScalarConversionForm.KeyTextPartitionPrefixed or ScalarConversionForm.KeyTextSortPrefixed)
        {
            result.Add(ScalarConversionEmitter.KeyTextWrite("typedEntity.GoldenProp", propertyType));
            return;
        }

        // Read: the extraction of the Keys class and the [Extracted] read of the mapper. A string is read as it is,
        // and the row has no line for it.
        var (mapperParts, index) = c.Form switch
        {
            ScalarConversionForm.KeyTextPartitionSeparator => ("pkParts", 0),
            ScalarConversionForm.KeyTextSortSeparator => ("skParts", 0),
            ScalarConversionForm.KeyTextPartitionFormat => ("pkParts", 1),
            _ => ("skParts", 1)
        };
        var isEnum = BaseType(c.TypeName) == EnumTypeName;
        var specifier = c.Format;
        var mapperRead = ScalarConversionEmitter.KeyTextReadForMapper(mapperParts + "[" + index + "]", emittedBase, isEnum, specifier);
        if (mapperRead != mapperParts + "[" + index + "]")
        {
            result.Add(mapperRead);
            result.Add(ScalarConversionEmitter.KeyTextReadForKeysClass("parts[" + index + "]", emittedBase, specifier));
        }
    }

    // ---- Type names ------------------------------------------------------------------------------------------

    private static string BaseType(string typeName) => typeName.TrimEnd('?');

    // The name that the analyzer writes into the model: a keyword, or the full name of any other type.
    private static string EmittedTypeName(string typeName)
    {
        var type = BaseType(typeName);
        var suffix = typeName.Substring(type.Length);
        if (Keywords.Contains(type))
        {
            return typeName;
        }

        return (type == EnumTypeName ? EnumEmittedName : "System." + type) + suffix;
    }

    private static DateTimeKind? Kind(string? kind) => kind == null ? null : (DateTimeKind)Enum.Parse(typeof(DateTimeKind), kind);
}
