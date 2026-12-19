using System.Linq;
using System.Reflection;
using Oproto.FluentDynamoDb.Attributes;
using Xunit;
namespace ConsumerApp;
/// <summary>
/// Issue #320: the attribute is part of the compiled entity and carries the declaration. The generator reads it and emits the
/// write path and the metadata for a valid declaration (generated code in a consumer project that has no global usings).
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
    public void GeneratedEntityMetadata_CarriesTheBlindIndexDeclarations()
    {
        var properties = BlindIndexEmployee.GetEntityMetadata().Properties.ToDictionary(p => p.PropertyName);

        var first = properties[nameof(BlindIndexEmployee.SsnIndex)].BlindIndex;
        Assert.NotNull(first);
        Assert.Equal("ssn_idx", first!.Label);
        Assert.Equal("Ssn", first.SourcePropertyName);
        Assert.Equal(1, first.KeyVersion);
        Assert.Null(first.ProviderName);
        Assert.Equal(BlindIndexNormalization.DigitsOnly, first.Normalization);
        Assert.Equal(256, first.Bits);
        Assert.True(properties[nameof(BlindIndexEmployee.SsnIndex)].IsSensitive);

        var second = properties[nameof(BlindIndexEmployee.SsnIndexV2)].BlindIndex;
        Assert.Equal(2, second!.KeyVersion);
        Assert.Equal("local", second.ProviderName);
        Assert.Equal(64, second.Bits);

        var bound = properties[nameof(BlindIndexEmployee.Ssn)].BoundBlindIndexes;
        Assert.Equal(new[] { "ssn_idx", "ssn_idx_v2" }, bound!.Select(i => i.Label).ToArray());
        Assert.Null(properties[nameof(BlindIndexEmployee.Pk)].BlindIndex);
        Assert.Null(properties[nameof(BlindIndexEmployee.Pk)].BoundBlindIndexes);
    }

    [Fact]
    public void TheEntityGivesTheSourceTextOfItsIndexes_AndHasNoIndexPropertyInTheUpdateModel()
    {
        var entity = new BlindIndexEmployee { Ssn = "123-45-6789" };

        Assert.Equal("123-45-6789", ((Oproto.FluentDynamoDb.Entities.IBlindIndexSource)entity).GetBlindIndexSourceText("ssn_idx"));
        Assert.Null(typeof(BlindIndexEmployeeUpdateModel).GetProperty(nameof(BlindIndexEmployee.SsnIndex)));
    }
}
