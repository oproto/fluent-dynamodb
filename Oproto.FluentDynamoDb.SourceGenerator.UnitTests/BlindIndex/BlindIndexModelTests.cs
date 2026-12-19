using AwesomeAssertions;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.BlindIndex.BlindIndexTestHarness;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.BlindIndex;
/// <summary>
/// What the analysis records for <c>[BlindIndex]</c>: the arguments are read through the semantic model (constants,
/// <c>nameof</c>, <c>using static</c>), the declaration is in the property model, and the source property has the reverse link.
/// </summary>
[Trait("Category", "Unit")]
public class BlindIndexModelTests
{
    private static BlindIndexModel IndexOf(string attributeArguments)
    {
        var index = $"[BlindIndex({attributeArguments})] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex {{ get; set; }}";
        var (model, diagnostics) = Analyze(EncryptedSsn + index);
        // BIDX012 (a truncated index) is the only diagnostic a valid declaration may report; it has its own tests
        Ids(diagnostics).Where(id => id != "BIDX012").Should().BeEmpty();
        return model!.Properties.Single(p => p.PropertyName == "SsnIndex").BlindIndex!;
    }
    [Fact]
    public void Defaults_AreKeyVersion1_NoProvider_NoNormalization_256Bits()
    {
        var index = IndexOf("Source = nameof(Ssn)");
        index.KeyVersion.Should().Be(1);
        index.ProviderName.Should().BeNull();
        index.Normalization.Should().Be("None");
        index.Bits.Should().Be(256);
        index.IsValid.Should().BeTrue();
    }
    [Fact]
    public void Declaration_HasTheLabelTheSourceAndEverySetting()
    {
        var index = IndexOf("Source = nameof(Ssn), KeyVersion = 3, Provider = \"local\", Normalization = BlindIndexNormalization.DigitsOnly, Bits = 64");
        index.PropertyName.Should().Be("SsnIndex");
        index.Label.Should().Be("ssn_idx", "the label is the attribute name of the index property");
        index.SourcePropertyName.Should().Be("Ssn");
        index.KeyVersion.Should().Be(3);
        index.ProviderName.Should().Be("local");
        index.Normalization.Should().Be("DigitsOnly");
        index.Bits.Should().Be(64);
    }
    [Theory]
    [InlineData("Source = \"Ssn\"")]
    [InlineData("Source = nameof(Ssn)")]
    [InlineData("Source = SsnName")] // a const of a type that is imported with using static
    [InlineData("Source = C.SsnName")]
    [InlineData("Source = \"S\" + \"sn\"")]
    [InlineData("Source = nameof(E.Ssn)")]
    public void Source_IsReadAsAConstant(string argument)
    {
        IndexOf(argument).SourcePropertyName.Should().Be("Ssn");
    }
    [Theory]
    [InlineData("KeyVersion = 2", 2)]
    [InlineData("KeyVersion = Two", 2)]
    [InlineData("KeyVersion = C.Two", 2)]
    [InlineData("KeyVersion = Two + 1", 3)]
    [InlineData("KeyVersion = (int)2L", 2)]
    public void KeyVersion_IsReadAsAConstant(string argument, int expected)
    {
        IndexOf($"Source = nameof(Ssn), {argument}").KeyVersion.Should().Be(expected);
    }
    [Theory]
    [InlineData("Bits = Bits64", 64)]
    [InlineData("Bits = C.Bits64", 64)]
    [InlineData("Bits = 64", 64)]
    public void Bits_IsReadAsAConstant(string argument, int expected)
    {
        IndexOf($"Source = nameof(Ssn), {argument}").Bits.Should().Be(expected);
    }
    [Theory]
    [InlineData("Provider = \"local\"")]
    [InlineData("Provider = ProviderName")]
    [InlineData("Provider = C.ProviderName")]
    [InlineData("Provider = \"lo\" + \"cal\"")]
    public void Provider_IsReadAsAConstant(string argument)
    {
        IndexOf($"Source = nameof(Ssn), {argument}").ProviderName.Should().Be("local");
    }
    [Theory]
    [InlineData("Normalization = BlindIndexNormalization.Email", "Email")]
    [InlineData("Normalization = Oproto.FluentDynamoDb.Attributes.BlindIndexNormalization.Trim", "Trim")]
    [InlineData("Normalization = AsciiLowercase", "AsciiLowercase")] // using static
    [InlineData("Normalization = (BlindIndexNormalization)4", "DigitsOnly")]
    [InlineData("Normalization = BlindIndexNormalization.None", "None")]
    public void Normalization_IsReadAsAnEnumConstant(string argument, string expected)
    {
        IndexOf($"Source = nameof(Ssn), {argument}").Normalization.Should().Be(expected);
    }
    [Fact]
    public void Normalization_ThatTheEnumDoesNotDefine_IsBidx005Only_AndTheDeclarationIsInvalid()
    {
        var index = "[BlindIndex(Source = nameof(Ssn), Normalization = (BlindIndexNormalization)99)] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }";
        var (model, diagnostics) = Analyze(EncryptedSsn + index);
        diagnostics.Select(d => d.Id).Where(id => id.StartsWith("BIDX") || id.StartsWith("DYNDB")).Should().Equal("BIDX005");
        var declaration = model!.Properties.Single(p => p.PropertyName == "SsnIndex").BlindIndex!;
        declaration.IsValid.Should().BeFalse();
        model.Properties.Single(p => p.PropertyName == "Ssn").BoundBlindIndexes.Should().BeEmpty();
    }
    [Fact]
    public void ReverseLink_OnTheSource_ListsTheValidIndexesByKeyVersion()
    {
        var members = EncryptedSsn
            + "[BlindIndex(Source = nameof(Ssn), KeyVersion = 3)] [GsiPartitionKey(\"i3\")] [DynamoDbAttribute(\"ssn_idx3\")] public string? SsnIndex3 { get; set; }"
            + "[BlindIndex(Source = nameof(Ssn), KeyVersion = 1)] [GsiPartitionKey(\"i1\")] [DynamoDbAttribute(\"ssn_idx1\")] public string? SsnIndex1 { get; set; }"
            + "[BlindIndex(Source = nameof(Ssn), KeyVersion = 2, Provider = \"local\")] [GsiPartitionKey(\"i2\")] [DynamoDbAttribute(\"ssn_idx2\")] public string? SsnIndex2 { get; set; }";
        var (model, diagnostics) = Analyze(members);
        Ids(diagnostics).Should().BeEmpty("three indexes of one source with distinct key versions are valid");
        var source = model!.Properties.Single(p => p.PropertyName == "Ssn");
        source.BoundBlindIndexes.Select(i => (i.PropertyName, i.KeyVersion)).Should().Equal(("SsnIndex1", 1), ("SsnIndex2", 2), ("SsnIndex3", 3));
        source.BoundBlindIndexes.Select(i => i.Label).Should().Equal("ssn_idx1", "ssn_idx2", "ssn_idx3");
        source.BlindIndex.Should().BeNull("the source is not an index");
        model.Properties.Where(p => p.PropertyName != "Ssn").Should().OnlyContain(p => p.BoundBlindIndexes.Length == 0);
    }
    [Fact]
    public void ReverseLink_DoesNotListADeclarationThatHasAnError()
    {
        var members = EncryptedSsn
            + "[BlindIndex(Source = nameof(Ssn), Bits = 7)] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }";
        var (model, diagnostics) = Analyze(members);
        Ids(diagnostics).Should().Equal("BIDX005");
        var index = model!.Properties.Single(p => p.PropertyName == "SsnIndex").BlindIndex!;
        index.IsValid.Should().BeFalse();
        model.Properties.Single(p => p.PropertyName == "Ssn").BoundBlindIndexes.Should().BeEmpty();
    }
    [Fact]
    public void SameKeyVersion_IsNotLinked_AndDifferentKeyVersionIs()
    {
        var clash = EncryptedSsn + SsnIndex
            + "[BlindIndex(Source = nameof(Ssn))] [GsiPartitionKey(\"i2\")] [DynamoDbAttribute(\"ssn_idx2\")] public string? SsnIndex2 { get; set; }";
        Analyze(clash).Model!.Properties.Single(p => p.PropertyName == "Ssn").BoundBlindIndexes.Should().BeEmpty();
        var rotation = EncryptedSsn + SsnIndex
            + "[BlindIndex(Source = nameof(Ssn), KeyVersion = 2)] [GsiPartitionKey(\"i2\")] [DynamoDbAttribute(\"ssn_idx2\")] public string? SsnIndex2 { get; set; }";
        Analyze(rotation).Model!.Properties.Single(p => p.PropertyName == "Ssn").BoundBlindIndexes.Should().HaveCount(2);
    }
    [Fact]
    public void EntityWithoutBlindIndex_HasNoBlindIndexInTheModel()
    {
        var (model, _) = Analyze(EncryptedSsn);
        model!.Properties.Should().OnlyContain(p => p.BlindIndex == null && p.BoundBlindIndexes.Length == 0);
    }
    [Fact]
    public void ErrorOfTheBlindIndex_DoesNotStopTheGenerationOfTheEntity()
    {
        var (model, diagnostics) = Analyze(EncryptedSsn + "[BlindIndex(Source = \"Missing\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }");
        Ids(diagnostics).Should().Contain("BIDX002");
        model.Should().NotBeNull();
    }
}
