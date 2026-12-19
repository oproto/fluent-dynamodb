using Oproto.FluentDynamoDb.SourceGenerator.Generators;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Pins the encrypted read of <see cref="ScalarConversionEmitter.EncryptedTextReadLines"/> (issue #344): the decrypted
/// text is parsed with <c>TryParse</c> or <c>TryParseExact</c>, and a text that does not parse throws a
/// <see cref="FormatException"/> whose message names the property and the type and never holds the text. The exact
/// generated lines are pinned by the golden rows.
/// </summary>
[Trait("Category", "Unit")]
public class ScalarConversionEmitterEncryptedReadTests
{
    public static IEnumerable<object[]> TypesWithAnArm() => new[]
    {
        "int", "long", "short", "byte", "sbyte", "ushort", "uint", "ulong", "float", "double", "decimal", "bool",
        "DateTime", "DateTimeOffset", "DateOnly", "TimeOnly", "TimeSpan", "char", "Guid",
        "System.Int32", "System.DateTime", "System.TimeSpan",
    }.Select(t => new object[] { t });

    private static IReadOnlyList<string> Lines(string type, DateTimeKind? kind = null) =>
        ScalarConversionEmitter.EncryptedTextReadLines(type, kind, "BirthDateString", "BirthDate", "entity.BirthDate", "BirthDateParsed");

    [Theory]
    [MemberData(nameof(TypesWithAnArm))]
    public void EveryType_IsReadWithATryParseAndNeverWithAParse(string type)
    {
        var text = string.Join("\n", Lines(type));

        text.Should().Contain("TryParse");
        text.Should().NotMatchRegex(@"(?<!Try)Parse(Exact)?\(", because: "Parse and ParseExact throw an exception that quotes the decrypted text");
        text.Should().NotContain("catch", because: "a type with an arm needs no catch block");
    }

    [Theory]
    [MemberData(nameof(TypesWithAnArm))]
    public void EveryType_ThrowsASanitizedFormatExceptionThatNamesThePropertyAndTheType(string type)
    {
        var lines = Lines(type);
        var typeName = type.StartsWith("System.", StringComparison.Ordinal) ? type.Substring("System.".Length) : type;

        lines.Should().Contain(
            $"    throw new FormatException(\"The decrypted value of 'BirthDate' is not a valid {typeName} in the expected invariant text form.\");");
        lines[0].Should().StartWith("if (!").And.Contain("BirthDateString").And.Contain("out var BirthDateParsed");
        lines.Last().Should().StartWith("entity.BirthDate = ");
    }

    [Fact]
    public void ThrownMessage_HoldsNothingButThePropertyAndTheType()
    {
        ScalarConversionEmitter.SanitizedParseFailureMessage("BirthDate", "DateOnly")
            .Should().Be("The decrypted value of 'BirthDate' is not a valid DateOnly in the expected invariant text form.");
    }

    [Fact]
    public void AString_IsAssignedAsItIs()
    {
        Lines("string").Should().Equal("entity.BirthDate = BirthDateString;");
        Lines("System.String").Should().Equal("entity.BirthDate = BirthDateString;");
    }

    [Fact]
    public void ATypeWithoutAnArm_IsParsedInATryBlockWhoseCatchDropsTheException()
    {
        var lines = Lines("Gold.Color");

        lines.Should().Contain("    entity.BirthDate = " + ScalarConversionEmitter.ParseFromText("Gold.Color", "BirthDateString") + ";");
        lines.Should().Contain("catch (Exception)", because: "the exception is not bound to a variable, so nothing of it reaches the new exception");
        lines.Should().Contain("    throw new FormatException(\"The decrypted value of 'BirthDate' is not a valid Gold.Color in the expected invariant text form.\");");
    }

    // An encrypted enum is stored as its name and read with Enum.TryParse. Before, the fallback arm emitted
    // Color.Parse(text), which does not compile for an enum (issue #314).
    [Fact]
    public void AnEnum_IsReadWithEnumTryParseAndThrowsTheSanitizedException()
    {
        var lines = ScalarConversionEmitter.EncryptedTextReadLines(
            "Gold.Color", null, "BirthDateString", "BirthDate", "entity.BirthDate", "BirthDateParsed", isEnum: true);
        lines.Should().Equal(
            "if (!Enum.TryParse<Gold.Color>(BirthDateString, out var BirthDateParsed))",
            "{",
            "    throw new FormatException(\"The decrypted value of 'BirthDate' is not a valid Gold.Color in the expected invariant text form.\");",
            "}",
            "entity.BirthDate = BirthDateParsed;");
        string.Join("\n", lines).Should().NotContain("catch");
    }

    [Theory]
    [InlineData("int", "NumberStyles.Integer")]
    [InlineData("long", "NumberStyles.Integer")]
    [InlineData("float", "NumberStyles.Float")]
    [InlineData("double", "NumberStyles.Float")]
    [InlineData("decimal", "NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint")]
    public void ANumber_KeepsTheInvariantStylesOfTheParse(string type, string styles)
    {
        Lines(type)[0].Should().Contain(styles).And.Contain("System.Globalization.CultureInfo.InvariantCulture");
        ScalarConversionEmitter.NumberFromText(type, "t").Should().Contain(styles);
    }

    [Fact]
    public void ADateTime_AppliesTheDeclaredKindToTheParsedValue()
    {
        Lines("DateTime", DateTimeKind.Utc)[0].Should().Contain("DateTime.TryParseExact(BirthDateString, \"O\"").And.Contain("AdjustToUniversal");
        Lines("DateTime", DateTimeKind.Utc).Last().Should().Be("entity.BirthDate = DateTime.SpecifyKind(BirthDateParsed, DateTimeKind.Utc);");
        Lines("DateTime", DateTimeKind.Local)[0].Should().Contain("AssumeLocal");
        // With no declared kind the text is parsed to a DateTimeOffset that assumes UTC for a text without a zone, and the
        // value is its DateTime: the clock of the text in every time zone, not RoundtripKind, which converts an offset to local time (issue #381)
        Lines("DateTime", null)[0].Should().Contain("DateTimeOffset.TryParseExact(BirthDateString, \"O\"").And.Contain("AssumeUniversal").And.NotContain("RoundtripKind");
        Lines("DateTime", null).Last().Should().Be("entity.BirthDate = BirthDateParsed.DateTime;");
    }

    [Fact]
    public void ATimeSpan_IsParsedFromItsTickCount()
    {
        var lines = Lines("TimeSpan");

        lines[0].Should().Contain("long.TryParse(BirthDateString, System.Globalization.NumberStyles.Integer");
        lines.Last().Should().Be("entity.BirthDate = TimeSpan.FromTicks(BirthDateParsed);");
    }
}
