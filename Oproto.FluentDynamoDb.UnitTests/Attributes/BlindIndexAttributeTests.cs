using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.SourceGenerator.Analysis;
namespace Oproto.FluentDynamoDb.UnitTests.Attributes;
public class BlindIndexAttributeTests
{
    [Fact]
    public void Defaults_AreNoSource_KeyVersion1_DefaultProvider_NoNormalization_256Bits()
    {
        var attribute = new BlindIndexAttribute();
        attribute.Source.Should().BeNull("Source is optional by design, so that a form without a source can be added later");
        attribute.KeyVersion.Should().Be(1);
        attribute.Provider.Should().BeNull();
        attribute.Normalization.Should().Be(BlindIndexNormalization.None);
        attribute.Bits.Should().Be(256);
    }
    [Fact]
    public void AllSettings_CanBeSet()
    {
        var attribute = new BlindIndexAttribute
        {
            Source = "Ssn", KeyVersion = 2, Provider = "local", Normalization = BlindIndexNormalization.DigitsOnly, Bits = 64
        };
        attribute.Source.Should().Be("Ssn");
        attribute.KeyVersion.Should().Be(2);
        attribute.Provider.Should().Be("local");
        attribute.Normalization.Should().Be(BlindIndexNormalization.DigitsOnly);
        attribute.Bits.Should().Be(64);
    }
    [Fact]
    public void Usage_IsOnePropertyAtATime_AndTheClassIsSealed()
    {
        var usage = (AttributeUsageAttribute)Attribute.GetCustomAttribute(typeof(BlindIndexAttribute), typeof(AttributeUsageAttribute))!;
        usage.ValidOn.Should().Be(AttributeTargets.Property);
        usage.AllowMultiple.Should().BeFalse();
        typeof(BlindIndexAttribute).IsSealed.Should().BeTrue();
    }
    [Fact]
    public void Source_IsSettableAsANamedPropertyOnly_NoConstructorParameter()
    {
        typeof(BlindIndexAttribute).GetConstructors().Should().ContainSingle().Which.GetParameters().Should().BeEmpty();
    }
    [Fact]
    public void GeneratorNormalizerNames_AreExactlyTheMembersOfTheEnum()
    {
        // The generator has no copy of the enum: its accepted names must follow the enum, so a new member forces a change here
        BlindIndexAnalyzer.Normalizations.Should().BeEquivalentTo(Enum.GetNames<BlindIndexNormalization>());
    }
}
