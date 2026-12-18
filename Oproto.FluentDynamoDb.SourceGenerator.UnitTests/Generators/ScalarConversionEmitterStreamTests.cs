using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.Models;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// The stream forms of <see cref="ScalarConversionEmitter"/> (GitHub issue #292). The exact generated text is pinned by the
/// golden rows of the stream form; these tests pin the decisions: which member of the attribute value holds a type, which
/// types have a stream conversion and that the conversion is the one of the entity mapper.
/// </summary>
[Trait("Category", "Unit")]
public class ScalarConversionEmitterStreamTests
{
    [Theory]
    [InlineData("int", false, "N")]
    [InlineData("System.UInt64", false, "N")]
    [InlineData("decimal", false, "N")]
    [InlineData("TimeSpan", false, "N")]
    [InlineData("bool", false, "BOOL")]
    [InlineData("byte[]", false, "B")]
    [InlineData("string", false, "S")]
    [InlineData("System.DateTime", false, "S")]
    [InlineData("Guid", false, "S")]
    [InlineData("char", false, "S")]
    [InlineData("int", true, "S")]
    [InlineData("System.DateOnly", true, "S")]
    [InlineData("System.DateTimeOffset", true, "S")]
    [InlineData("TimeSpan", true, "N")]
    [InlineData("bool", true, "BOOL")]
    public void StreamAttributeMember_IsTheMemberThatTheEntityMapperWrites(string type, bool hasFormat, string expected)
    {
        ScalarConversionEmitter.StreamAttributeMember(type, hasFormat).Should().Be(expected);
    }

    [Theory]
    [InlineData("int", false, true)]
    [InlineData("sbyte", false, true)]
    [InlineData("System.UInt32", false, true)]
    [InlineData("string", false, true)]
    [InlineData("byte[]", false, true)]
    [InlineData("System.DateTime", false, true)]
    [InlineData("System.DateTimeOffset", false, true)]
    [InlineData("System.DateOnly", false, true)]
    [InlineData("System.TimeOnly", false, true)]
    [InlineData("System.TimeSpan", false, true)]
    [InlineData("char", false, true)]
    [InlineData("System.Guid", false, true)]
    [InlineData("System.Ulid", false, true)]
    [InlineData("Gold.Color", true, true)]
    [InlineData("Gold.Color", false, false)]
    [InlineData("System.Uri", false, false)]
    [InlineData("object", false, false)]
    public void IsStreamScalar_IsTheSetOfTypesThatTheEntityMapperConverts(string type, bool isEnum, bool expected)
    {
        ScalarConversionEmitter.IsStreamScalar(type, isEnum).Should().Be(expected);
    }

    [Theory]
    [InlineData("int", "int")]
    [InlineData("Int32", "int")]
    [InlineData("System.UInt64", "ulong")]
    [InlineData("UInt16", "ushort")]
    [InlineData("SByte", "sbyte")]
    public void StreamNumberRead_ParsesEveryNumberTypeInTheInvariantCulture(string type, string keyword)
    {
        var read = ScalarConversionEmitter.StreamNumberRead(type, "v.N");

        read.Should().Be(ScalarConversionEmitter.NumberFromText(keyword, "v.N"));
        read.Should().Contain("CultureInfo.InvariantCulture").And.NotContain("Convert.ChangeType");
    }

    [Fact]
    public void StreamNumberRead_RejectsATypeThatIsNotANumber()
    {
        var act = () => ScalarConversionEmitter.StreamNumberRead("System.DateTime", "v.N");

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData("System.DateTime", null)]
    [InlineData("System.DateTime", DateTimeKind.Utc)]
    [InlineData("System.DateTimeOffset", null)]
    [InlineData("System.DateOnly", null)]
    [InlineData("System.TimeOnly", null)]
    [InlineData("System.Guid", null)]
    [InlineData("System.Ulid", null)]
    public void StreamAttributeValueRead_IsTheConversionOfTheEntityMapper(string type, DateTimeKind? kind)
    {
        var stream = ScalarConversionEmitter.StreamAttributeValueRead(type, false, kind, "v");

        stream.Should().Be(ScalarConversionEmitter.AttributeValueRead(type, false, false, kind, "v"));
    }

    [Fact]
    public void StreamAttributeValueRead_ReadsAnEnumByName()
    {
        ScalarConversionEmitter.StreamAttributeValueRead("Gold.Color?", true, null, "v")
            .Should().Be(ScalarConversionEmitter.EnumAttributeValueRead("Gold.Color", "v"));
    }

    [Theory]
    [InlineData("System.DateTime", "yyyy-MM-dd", true)]
    [InlineData("System.DateTimeOffset", "o", true)]
    [InlineData("System.DateOnly", "MM/dd/yyyy", true)]
    [InlineData("System.TimeOnly", "h:mm tt", true)]
    [InlineData("int", "D5", true)]
    [InlineData("System.UInt64", "D", true)]
    [InlineData("decimal", "F2", true)]
    [InlineData("string", "X", false)]
    [InlineData("bool", "G", false)]
    [InlineData("System.Guid", "N", false)]
    public void StreamFormattedTryParse_ExistsForTheTypesThatTheEntityMapperWritesWithAFormat(string type, string format, bool expected)
    {
        var tryParse = ScalarConversionEmitter.StreamFormattedTryParse(type, "v", format, null);

        (tryParse != null).Should().Be(expected);
        if (expected)
        {
            tryParse.Should().Contain("CultureInfo.InvariantCulture").And.Contain("out var parsed");
        }
    }

    [Fact]
    public void StreamFormattedParsedValue_AppliesTheDeclaredKindToADateTimeOnly()
    {
        ScalarConversionEmitter.StreamFormattedParsedValue("System.DateTime", DateTimeKind.Utc).Should().Contain("DateTimeKind.Utc");
        // With no declared kind the text is parsed to a DateTimeOffset that keeps the clock of the text (issue #381)
        ScalarConversionEmitter.StreamFormattedParsedValue("System.DateTime", null).Should().Be("parsed.DateTime");
        ScalarConversionEmitter.StreamFormattedParsedValue("int", DateTimeKind.Utc).Should().Be("parsed");
    }

    [Theory]
    [InlineData("string", true)]
    [InlineData("string?", true)]
    [InlineData("int", true)]
    [InlineData("System.DateTime", true)]
    [InlineData("System.Guid", true)]
    [InlineData("byte[]", true)]
    [InlineData("int?", false)]
    [InlineData("System.DateTime?", false)]
    [InlineData("Gold.Color", false)]
    [InlineData("System.Uri", false)]
    public void StreamListElementRead_ExistsForTheElementTypesThatTheEntityMapperConverts(string element, bool expected)
    {
        (ScalarConversionEmitter.StreamListElementRead(element) != null).Should().Be(expected);
    }

    [Fact]
    public void StreamNumberSetReadElement_HasAnArmForSbyteWhichTheEntityMapperLacks()
    {
        ScalarConversionEmitter.StreamNumberSetReadElement("sbyte").Should().Contain("sbyte.Parse");
        ScalarConversionEmitter.NumberSetReadElement("sbyte").Should().Be("x => x");
    }

    [Fact]
    public void TtlEpochDeclaration_DeclaresTheEpochThatTtlDateTimeReadUses()
    {
        ScalarConversionEmitter.TtlEpochDeclaration().Should().StartWith("var epoch = ");
        ScalarConversionEmitter.TtlDateTimeRead().Should().Contain("epoch.");
    }
}
