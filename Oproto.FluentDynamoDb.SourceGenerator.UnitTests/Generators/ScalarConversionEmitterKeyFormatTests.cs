using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using static Oproto.FluentDynamoDb.SourceGenerator.Generators.ScalarConversionEmitter;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Pins the rule that the mapper and the generated key builder share for the components of a computed key
/// <c>Format</c> (issue #326): <see cref="ScalarConversionEmitter.KeyFormatArgument"/> and
/// <see cref="ScalarConversionEmitter.KeyFormatCall"/>.
/// </summary>
[Trait("Category", "Unit")]
public class ScalarConversionEmitterKeyFormatTests
{
    private const string DateTimeText = "x.ToString(\"yyyy-MM-ddTHH:mm:ss.fffZ\", System.Globalization.CultureInfo.InvariantCulture)";

    [Theory]
    [InlineData("DateTime")]
    [InlineData("System.DateTime")]
    public void DateTimeWithoutSpecifierIsItsKeyTextOnBothSides(string type)
    {
        KeyFormatArgument("x", type, false, KeyFormatSide.Mapper).Should().Be(DateTimeText);
        KeyFormatArgument("x", type, false, KeyFormatSide.Keys).Should().Be(DateTimeText);
    }
    [Theory]
    [InlineData("DateTimeOffset")]
    [InlineData("System.DateTimeOffset")]
    [InlineData("DateOnly")]
    [InlineData("TimeOnly")]
    [InlineData("TimeSpan")]
    [InlineData("int")]
    [InlineData("long")]
    [InlineData("float")]
    [InlineData("double")]
    [InlineData("decimal")]
    [InlineData("System.Decimal")]
    public void CultureSensitiveTypesWithoutSpecifierAreTheirKeyTextOnBothSides(string type)
    {
        // #295, #304 and #277 in the key text: the mapper does not hand the typed value to string.Format, which would
        // format it with the culture of the call
        var expected = KeyTextWrite("x", type);
        KeyFormatArgument("x", type, false, KeyFormatSide.Mapper).Should().Be(expected);
        KeyFormatArgument("x", type, false, KeyFormatSide.Keys).Should().Be(expected);
    }
    [Theory]
    [InlineData("DateTime")]
    [InlineData("DateTimeOffset")]
    [InlineData("DateOnly")]
    [InlineData("decimal")]
    [InlineData("int")]
    public void ComponentWithSpecifierIsTheTypedValue(string type)
    {
        KeyFormatArgument("x", type, true, KeyFormatSide.Mapper).Should().Be("x");
        KeyFormatArgument("x", type, true, KeyFormatSide.Keys).Should().Be("(object)x");
    }
    [Theory]
    [InlineData("string")]
    [InlineData("bool")]
    [InlineData("Guid")]
    [InlineData("char")]
    [InlineData("DateTime?")]
    public void OtherComponentsKeepTheFormTheyHad(string type)
    {
        // The mapper passes the typed value, the key builder the key text, as before this change. The text of
        // these types does not depend on the culture.
        KeyFormatArgument("x", type, false, KeyFormatSide.Mapper).Should().Be("x");
        KeyFormatArgument("x", type, false, KeyFormatSide.Keys).Should().Be(KeyTextWrite("x", type));
    }
    [Fact]
    public void CallUsesTheInvariantCultureOnlyWhenAPlaceholderHasASpecifier()
    {
        KeyFormatCall("G#{0}", "a", false).Should().Be("string.Format(\"G#{0}\", a)");
        KeyFormatCall("G#{0:D4}", "a", true)
            .Should().Be("string.Format(System.Globalization.CultureInfo.InvariantCulture, \"G#{0:D4}\", a)");
    }
}
