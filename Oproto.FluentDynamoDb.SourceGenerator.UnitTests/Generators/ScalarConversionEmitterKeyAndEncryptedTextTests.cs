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

    [Theory]
    [InlineData("v", "string", "v")]
    [InlineData("v", "int?", "v")]
    [InlineData("v", "System.Guid", "v.ToString()")]
    [InlineData("v", "System.Ulid", "v.ToString()")]
    [InlineData("v", "int", "v.ToString()")]
    [InlineData("v", "System.UInt64", "v.ToString()")]
    [InlineData("v", "System.DateTime", "v.ToString(\"yyyy-MM-ddTHH:mm:ss.fffZ\")")]
    [InlineData("v", "System.DateTimeOffset", "v.ToString(\"yyyy-MM-ddTHH:mm:ss.fffZ\")")]
    [InlineData("v", "System.TimeSpan", "v.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)")]
    [InlineData("v", "System.TimeSpan?", "v?.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)")]
    [InlineData("v", "bool", "v.ToString()")]
    [InlineData("v", "Gold.Color", "v.ToString()")]
    public void KeyTextWrite_TestsTheTypeInTheOrderOfTheKeyBuilder(string parameter, string type, string expected)
    {
        // The nullable test comes before the type tests, so every nullable type but TimeSpan? is written as it is
        // and a DateTimeOffset is written through the DateTime arm.
        ScalarConversionEmitter.KeyTextWrite(parameter, type).Should().Be(expected);
    }

    [Theory]
    [InlineData("DateOnly", "Enum.Parse<DateOnly>(t)", "DateOnly.Parse(t)")]
    [InlineData("System.TimeOnly", "Enum.Parse<System.TimeOnly>(t)", "TimeOnly.Parse(t)")]
    [InlineData("short", "Enum.Parse<short>(t)", "Enum.Parse<short>(t)")]
    [InlineData("int", "int.Parse(t)", "int.Parse(t)")]
    [InlineData("Gold.Color", "Enum.Parse<Gold.Color>(t)", "Enum.Parse<Gold.Color>(t)")]
    public void KeyTextRead_OnlyTheMapperHasTheDateOnlyAndTimeOnlyArms(string type, string keysClass, string mapper)
    {
        ScalarConversionEmitter.KeyTextReadForKeysClass("t", type).Should().Be(keysClass);
        ScalarConversionEmitter.KeyTextReadForMapper("t", type, isEnum: false).Should().Be(mapper);
    }

    [Fact]
    public void KeyTextReadForMapper_ChecksTheEnumFlagFirst()
    {
        // The analyzer's flag wins over the name of the type, even for a name that has an arm.
        ScalarConversionEmitter.KeyTextReadForMapper("t", "int", isEnum: true).Should().Be("Enum.Parse<int>(t)");
        ScalarConversionEmitter.KeyTextReadForKeysClass("t", "int").Should().Be("int.Parse(t)");
    }

    [Theory]
    [InlineData("string", "p", false, "p")]
    [InlineData("string", "p", true, "p!")]
    [InlineData("System.String", "p", true, "p!")]
    [InlineData("System.TimeSpan", "p", false, "p.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)")]
    [InlineData("System.TimeSpan", "p", true, "p!.Value.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)")]
    [InlineData("int", "p", false, "p.ToString()")]
    [InlineData("int", "p", true, "p!.ToString()!")]
    [InlineData("System.DateTime", "p", true, "p!.ToString()!")]
    public void EncryptedTextWrite_NullForgivingAfterTheNullCheck(string type, string access, bool nullForgiving, string expected)
    {
        ScalarConversionEmitter.EncryptedTextWrite(type, access, nullForgiving).Should().Be(expected);
    }

    [Theory]
    [InlineData("string", "s")]
    [InlineData("System.String", "s")]
    [InlineData("int", "int.Parse(s)")]
    [InlineData("bool", "bool.Parse(s)")]
    [InlineData("System.Guid", "Guid.Parse(s)")]
    [InlineData("System.TimeSpan", "TimeSpan.FromTicks(long.Parse(s, System.Globalization.CultureInfo.InvariantCulture))")]
    [InlineData("char", "char.Parse(s)")]
    [InlineData("float", "float.Parse(s)")]
    [InlineData("Gold.Color", "Gold.Color.Parse(s)")]
    public void EncryptedTextRead_ParsesTheTypesThatHaveAnArmAndGuessesTheOthers(string type, string expected)
    {
        // A float has no arm and is parsed with {type}.Parse. An enum is parsed the same way, which does not compile.
        ScalarConversionEmitter.EncryptedTextRead(type, null, "s").Should().Be(expected);
    }

    [Theory]
    [InlineData("int", "goldenpropAttr.N")]
    [InlineData("long", "goldenpropAttr.N")]
    [InlineData("bool", "goldenpropAttr.BOOL")]
    [InlineData("System.Guid", "goldenpropAttr.S ?? string.Empty")]
    [InlineData("float", "goldenpropAttr.S ?? string.Empty")]
    [InlineData("string", "goldenpropAttr.S ?? string.Empty")]
    public void KeysOnlyAttributeValueRead_ReadsTheArmOfTheTypeOrTheText(string type, string expectedPart)
    {
        ScalarConversionEmitter.KeysOnlyAttributeValueRead(type, "goldenpropAttr").Should().Contain(expectedPart);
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
        else if (c.Form == ScalarConversionForm.EncryptedText)
        {
            result.Add("GetBytes(" + ScalarConversionEmitter.EncryptedTextWrite(emittedBase, "typedEntity.GoldenProp", nullable) + ")");

            // A string is read as it is, and the row has no line for it.
            var read = ScalarConversionEmitter.EncryptedTextRead(emittedBase, Kind(c.Kind), "GoldenPropString");
            if (read != "GoldenPropString")
            {
                result.Add("entity.GoldenProp = " + read + ";");
            }
        }
        else
        {
            result.Add("? " + ScalarConversionEmitter.KeysOnlyAttributeValueRead(emittedBase, "goldenpropAttr") + " :");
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
        var mapperRead = ScalarConversionEmitter.KeyTextReadForMapper(mapperParts + "[" + index + "]", emittedBase, isEnum);
        if (mapperRead != mapperParts + "[" + index + "]")
        {
            result.Add(mapperRead);
            result.Add(ScalarConversionEmitter.KeyTextReadForKeysClass("parts[" + index + "]", emittedBase));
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
