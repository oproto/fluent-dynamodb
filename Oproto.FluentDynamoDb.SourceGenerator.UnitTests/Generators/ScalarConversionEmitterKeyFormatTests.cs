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
    private const string DateTimeText = "x.ToString(\"yyyy-MM-ddTHH:mm:ss.fffZ\")";

    [Theory]
    [InlineData("DateTime", false, false)]
    [InlineData("System.DateTime", false, false)]
    [InlineData("DateTime", false, true)]
    public void DateTimeWithoutSpecifierIsItsKeyTextOnBothSides(string type, bool hasSpecifier, bool anySpecifier)
    {
        KeyFormatArgument("x", type, hasSpecifier, anySpecifier, KeyFormatSide.Mapper).Should().Be(DateTimeText);
        KeyFormatArgument("x", type, hasSpecifier, anySpecifier, KeyFormatSide.Keys).Should().Be(DateTimeText);
    }

    [Theory]
    [InlineData("TimeSpan", false)]
    [InlineData("TimeSpan", true)]
    public void TimeSpanWithoutSpecifierIsItsTickCountOnBothSides(string type, bool anySpecifier)
    {
        var expected = KeyTextWrite("x", type);
        KeyFormatArgument("x", type, false, anySpecifier, KeyFormatSide.Mapper).Should().Be(expected);
        KeyFormatArgument("x", type, false, anySpecifier, KeyFormatSide.Keys).Should().Be(expected);
    }

    [Theory]
    [InlineData("DateTime")]
    [InlineData("decimal")]
    [InlineData("int")]
    public void ComponentWithSpecifierIsTheTypedValue(string type)
    {
        KeyFormatArgument("x", type, true, true, KeyFormatSide.Mapper).Should().Be("x");
        KeyFormatArgument("x", type, true, true, KeyFormatSide.Keys).Should().Be("(object)x");
    }

    [Theory]
    [InlineData("decimal")]
    [InlineData("System.Decimal")]
    [InlineData("double")]
    [InlineData("System.Double")]
    public void DecimalAndDoubleAreTheTypedValueOnBothSidesWhenAnotherPlaceholderHasASpecifier(string type)
    {
        KeyFormatArgument("x", type, false, true, KeyFormatSide.Mapper).Should().Be("x");
        KeyFormatArgument("x", type, false, true, KeyFormatSide.Keys).Should().Be("x");
    }

    [Theory]
    [InlineData("string")]
    [InlineData("int")]
    [InlineData("long")]
    [InlineData("bool")]
    [InlineData("Guid")]
    [InlineData("decimal")]
    [InlineData("double")]
    [InlineData("float")]
    [InlineData("DateOnly")]
    [InlineData("TimeOnly")]
    [InlineData("DateTimeOffset")]
    [InlineData("DateTime?")]
    public void OtherComponentsKeepTheFormTheyHad(string type)
    {
        // The mapper passes the typed value, the key builder the key text, as before this change.
        KeyFormatArgument("x", type, false, false, KeyFormatSide.Mapper).Should().Be("x");
        KeyFormatArgument("x", type, false, false, KeyFormatSide.Keys).Should().Be(KeyTextWrite("x", type));
    }

    [Theory]
    [InlineData("int")]
    [InlineData("float")]
    [InlineData("DateOnly")]
    [InlineData("TimeOnly")]
    [InlineData("DateTimeOffset")]
    public void OtherComponentsKeepTheFormTheyHadWhenAnotherPlaceholderHasASpecifier(string type)
    {
        KeyFormatArgument("x", type, false, true, KeyFormatSide.Mapper).Should().Be("x");
        KeyFormatArgument("x", type, false, true, KeyFormatSide.Keys).Should().Be(KeyTextWrite("x", type));
    }

    [Fact]
    public void CallUsesTheInvariantCultureOnlyWhenAPlaceholderHasASpecifier()
    {
        KeyFormatCall("G#{0}", "a", false).Should().Be("string.Format(\"G#{0}\", a)");
        KeyFormatCall("G#{0:D4}", "a", true)
            .Should().Be("string.Format(System.Globalization.CultureInfo.InvariantCulture, \"G#{0:D4}\", a)");
    }
}
