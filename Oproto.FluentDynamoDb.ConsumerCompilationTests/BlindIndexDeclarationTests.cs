using System.Reflection;
using Oproto.FluentDynamoDb.Attributes;
using Xunit;
namespace ConsumerApp;
/// <summary>
/// Issue #320: the attribute is part of the compiled entity and carries the declaration. Nothing is generated for it in this
/// version, so the property is an ordinary string attribute at run time.
/// </summary>
[Trait("Category", "Unit")]
public class BlindIndexDeclarationTests
{
    private static BlindIndexAttribute Declaration(string property) =>
        typeof(BlindIndexEmployee).GetProperty(property)!.GetCustomAttribute<BlindIndexAttribute>()!;
    [Fact]
    public void Declaration_IsReadableFromTheCompiledEntity()
    {
        var first = Declaration(nameof(BlindIndexEmployee.SsnIndex));
        Assert.Equal("Ssn", first.Source);
        Assert.Equal(1, first.KeyVersion);
        Assert.Null(first.Provider);
        Assert.Equal(BlindIndexNormalization.DigitsOnly, first.Normalization);
        Assert.Equal(256, first.Bits);
        var second = Declaration(nameof(BlindIndexEmployee.SsnIndexV2));
        Assert.Equal("Ssn", second.Source);
        Assert.Equal(2, second.KeyVersion);
        Assert.Equal("local", second.Provider);
        Assert.Equal(64, second.Bits);
    }
    [Fact]
    public void Attribute_HasTheDefaultsOfTheSpecification()
    {
        var attribute = new BlindIndexAttribute();
        Assert.Null(attribute.Source);
        Assert.Equal(1, attribute.KeyVersion);
        Assert.Null(attribute.Provider);
        Assert.Equal(BlindIndexNormalization.None, attribute.Normalization);
        Assert.Equal(256, attribute.Bits);
    }
    [Fact]
    public void GeneratedEntityMetadata_DoesNotCarryTheBlindIndexYet()
    {
        var metadata = BlindIndexEmployee.GetEntityMetadata();
        Assert.Contains(metadata.Properties, p => p.AttributeName == "ssn_idx");
        Assert.All(metadata.Properties, p =>
        {
            Assert.Null(p.BlindIndex);
            Assert.Null(p.BoundBlindIndexes);
        });
    }
}
