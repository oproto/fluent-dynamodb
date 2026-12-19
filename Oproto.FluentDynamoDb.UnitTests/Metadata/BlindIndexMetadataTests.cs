using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Metadata;
namespace Oproto.FluentDynamoDb.UnitTests.MetadataTests;
public class BlindIndexMetadataTests
{
    [Fact]
    public void Defaults_HaveNoSource_KeyVersion1_DefaultProvider_NoNormalization_256Bits()
    {
        var metadata = new BlindIndexMetadata();
        metadata.Label.Should().BeEmpty();
        metadata.SourcePropertyName.Should().BeNull("the metadata must not assume that a source exists");
        metadata.KeyVersion.Should().Be(1);
        metadata.ProviderName.Should().BeNull();
        metadata.Normalization.Should().Be(BlindIndexNormalization.None);
        metadata.Bits.Should().Be(256);
    }
    [Fact]
    public void Declaration_IsReadBackAsSet()
    {
        var metadata = new BlindIndexMetadata
        {
            Label = "ssn_idx", SourcePropertyName = "Ssn", KeyVersion = 2, ProviderName = "local",
            Normalization = BlindIndexNormalization.Email, Bits = 64
        };
        (metadata.Label, metadata.SourcePropertyName, metadata.KeyVersion, metadata.ProviderName, metadata.Normalization, metadata.Bits)
            .Should().Be(("ssn_idx", "Ssn", 2, "local", BlindIndexNormalization.Email, 64));
    }
    [Fact]
    public void Type_IsSealed_AndHasNoPublicSetters()
    {
        typeof(BlindIndexMetadata).IsSealed.Should().BeTrue();
        foreach (var property in typeof(BlindIndexMetadata).GetProperties())
        {
            var setter = property.SetMethod!;
            setter.ReturnParameter.GetRequiredCustomModifiers().Should().Contain(typeof(System.Runtime.CompilerServices.IsExternalInit),
                $"{property.Name} is init-only");
        }
    }
    [Fact]
    public void PropertyMetadata_HasNoBlindIndexByDefault_AndHoldsTheReverseLinkAsAList()
    {
        var property = new PropertyMetadata();
        property.BlindIndex.Should().BeNull();
        property.BoundBlindIndexes.Should().BeNull();
        var first = new BlindIndexMetadata { Label = "a", KeyVersion = 1 };
        var second = new BlindIndexMetadata { Label = "b", KeyVersion = 2 };
        property.BoundBlindIndexes = new[] { first, second };
        property.BoundBlindIndexes.Should().HaveCount(2, "there is no upper bound on the indexes of one source");
    }
}
