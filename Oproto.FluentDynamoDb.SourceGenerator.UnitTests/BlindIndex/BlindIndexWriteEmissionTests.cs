using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.BlindIndex.BlindIndexTestHarness;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.BlindIndex;

/// <summary>
/// The code that the generator emits for a valid bound <c>[BlindIndex]</c>: the hash step of <c>ToDynamoDbAsync</c>, the
/// read-back, the exclusions (update model, stream mapper, projections), <c>IBlindIndexSource</c>, the metadata and the
/// sensitivity of the index property. A declaration with an error emits nothing.
/// </summary>
[Trait("Category", "Integration")]
public class BlindIndexWriteEmissionTests
{
    private const string Rotation =
        "[BlindIndex(Source = nameof(Ssn), KeyVersion = 2, Provider = \"local\", Normalization = BlindIndexNormalization.DigitsOnly, Bits = 64)] "
        + "[GsiPartitionKey(\"ssn-index-2\")] [DynamoDbAttribute(\"ssn_idx2\")] public string? SsnIndex2 { get; set; }";

    private const string Third =
        "[BlindIndex(Source = nameof(Ssn), KeyVersion = 3, Normalization = BlindIndexNormalization.Trim, Bits = 128)] "
        + "[GsiPartitionKey(\"ssn-index-3\")] [DynamoDbAttribute(\"ssn_idx3\")] public string? SsnIndex3 { get; set; }";

    private static string File(GeneratorRun run, string suffix) =>
        run.Files.Single(f => f.Path.EndsWith(suffix, StringComparison.Ordinal)).Text;

    private static string Mapper(GeneratorRun run) => File(run, "E.g.cs");

    private static GeneratorRun Valid(string extra = "", string extraTypes = "")
    {
        var run = Generate(EncryptedSsn + SsnIndex + extra, extraTypes);
        run.CompilationErrors.Should().BeEmpty(string.Join("\n", run.CompilationErrors.Select(e => e.ToString())));
        return run;
    }

    [Fact]
    public void ToDynamoDbAsync_HashesTheSourceAfterItIsEncrypted_AndWritesAnSAttributeOnlyForANonNullResult()
    {
        var text = Mapper(Valid());
        var encrypt = text.IndexOf("fieldEncryptor.EncryptAsync", StringComparison.Ordinal);
        var hash = text.IndexOf("BlindIndexWriteSupport.ComputeStoredValueAsync", StringComparison.Ordinal);
        encrypt.Should().BeGreaterThan(0);
        hash.Should().BeGreaterThan(encrypt, "the missing-encryptor error and the encryption come first");
        text.Should().Contain("options, \"ssn_idx\", null, 1, BlindIndexNormalization.None, 256,");
        text.Should().Contain("typedEntity.Ssn, cancellationToken).ConfigureAwait(false);");
        text.Should().Contain("if (blindIndex0 != null)");
        text.Should().Contain("item[\"ssn_idx\"] = new AttributeValue { S = blindIndex0 };");
    }

    [Fact]
    public void TheIndexPropertyIsNeverWrittenFromItsOwnValue()
    {
        var text = Mapper(Valid());
        text.Should().NotContain("typedEntity.SsnIndex");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void OneBlockIsEmittedPerIndex_WithItsOwnProviderKeyVersionNormalizationAndBits(int count)
    {
        var text = Mapper(Valid(Rotation + (count == 3 ? Third : string.Empty)));
        text.Split("BlindIndexWriteSupport.ComputeStoredValueAsync").Length.Should().Be(count + 1);
        text.Should().Contain("options, \"ssn_idx2\", \"local\", 2, BlindIndexNormalization.DigitsOnly, 64,");
        if (count == 3)
        {
            text.Should().Contain("options, \"ssn_idx3\", null, 3, BlindIndexNormalization.Trim, 128,");
        }
        text.IndexOf("\"ssn_idx\"", StringComparison.Ordinal).Should().BeLessThan(text.IndexOf("\"ssn_idx2\"", StringComparison.Ordinal),
            "the indexes are written in declaration order");
    }

    [Fact]
    public void TheSyncMapperStillThrowsNotSupported_AndTheEntityIsAsync()
    {
        var text = Mapper(Valid());
        text.Should().Contain("requires async methods");
        text.Should().Contain("public static async Task<Dictionary<string, AttributeValue>> ToDynamoDbAsync<TSelf>(");
    }

    [Fact]
    public void ReadsDoNotLookAtTheIndexAttribute_AndAssignNull()
    {
        var text = Mapper(Valid(Rotation));
        text.Should().NotContain("TryGetValue(\"ssn_idx\"");
        text.Should().NotContain("TryGetValue(\"ssn_idx2\"");
        // the async reader (the multi item reader of an entity without related entities delegates to it)
        System.Text.RegularExpressions.Regex.Matches(text, @"entity\.SsnIndex = null;").Count.Should().Be(1);
        System.Text.RegularExpressions.Regex.Matches(text, @"entity\.SsnIndex2 = null;").Count.Should().Be(1);
    }

    [Fact]
    public void ANonNullableIndexPropertyIsAssignedNullForgiving()
    {
        var index = "[BlindIndex(Source = nameof(Ssn))] [GsiPartitionKey(\"ssn-index\")] [DynamoDbAttribute(\"ssn_idx\")] public string SsnIndex { get; set; } = string.Empty;";
        var run = Generate(EncryptedSsn + index);
        run.CompilationErrors.Should().BeEmpty(string.Join("\n", run.CompilationErrors.Select(e => e.ToString())));
        Mapper(run).Should().Contain("entity.SsnIndex = null!;");
    }

    [Fact]
    public void DynamicFieldsEntity_KeepsTheIndexAttributeInTheMappedNames()
    {
        var run = Generate(EncryptedSsn + SsnIndex, tableAttribute: "[DynamoDbTable(\"employees\")][EnableDynamicFields]");
        run.CompilationErrors.Should().BeEmpty(string.Join("\n", run.CompilationErrors.Select(e => e.ToString())));
        var text = Mapper(run);
        var set = text.Substring(text.IndexOf("_mappedAttributeNames = new", StringComparison.Ordinal), 400);
        set.Should().Contain("\"ssn_idx\"");
    }

    [Fact]
    public void Metadata_CarriesTheDeclarationOfTheIndexAndTheReverseLinkOfTheSource()
    {
        var text = Mapper(Valid(Rotation));
        text.Should().Contain("BlindIndex =");
        text.Should().Contain("BoundBlindIndexes = new BlindIndexMetadata[]");
        text.Should().Contain("Label = \"ssn_idx2\",");
        text.Should().Contain("SourcePropertyName = \"Ssn\",");
        text.Should().Contain("KeyVersion = 2,");
        text.Should().Contain("ProviderName = \"local\",");
        text.Should().Contain("ProviderName = null,");
        text.Should().Contain("Normalization = BlindIndexNormalization.DigitsOnly,");
        text.Should().Contain("Bits = 64,");
    }

    [Fact]
    public void TheIndexPropertyIsSensitive_InTheSecurityMetadataAndTheEntityMetadata()
    {
        var run = Valid();
        File(run, "ESecurityMetadata.g.cs").Should().Contain("\"ssn_idx\"");
        var text = Mapper(run);
        var start = text.IndexOf("PropertyName = \"SsnIndex\"", StringComparison.Ordinal);
        start.Should().BeGreaterThan(0);
        text.Substring(start, 900).Should().Contain("IsSensitive = true,");
    }

    [Fact]
    public void UpdateModelAndUpdateExpressions_LeaveTheIndexPropertyOut()
    {
        var run = Valid(Rotation);
        File(run, "EUpdateModel.g.cs").Should().NotContain("SsnIndex");
        File(run, "EUpdateExpressions.g.cs").Should().NotContain("SsnIndex");
        File(run, "EUpdateModel.g.cs").Should().Contain("Ssn");
    }

    [Fact]
    public void StreamMapper_DoesNotReadTheIndexProperty_AndReportsNothingForIt()
    {
        var run = Generate(EncryptedSsn + SsnIndex, tableAttribute: "[DynamoDbTable(\"employees\")][GenerateStreamConversion]");
        // the test compilation has no Streams package, so only the generated text and the diagnostics are checked
        Ids(run.Diagnostics, "DYNDB131").Should().BeEmpty();
        var stream = File(run, "EStreamMapper.g.cs");
        stream.Should().Contain("FromDynamoDbStreamAsync");
        stream.Should().NotContain("ssn_idx");
    }

    [Fact]
    public void Entity_ImplementsIBlindIndexSource_WithACasePerIndexAttribute()
    {
        var text = Mapper(Valid(Rotation + Third));
        text.Should().Contain(": IDynamoDbEntity, IBlindIndexSource");
        text.Should().Contain("case \"ssn_idx\":");
        text.Should().Contain("case \"ssn_idx2\":");
        text.Should().Contain("case \"ssn_idx3\":");
        text.Should().Contain("return this.Ssn;");
        text.Should().Contain("throw new ArgumentException(\"The type has no blind index with this attribute name.\"");
    }

    [Fact]
    public void Projection_ThatListsTheSource_ImplementsIBlindIndexSource_AndCarriesTheReverseLink()
    {
        var run = Valid(extraTypes: "[DynamoDbProjection(typeof(E))] public partial class EView { public string Pk { get; set; } = string.Empty; public string? Ssn { get; set; } }");
        var view = File(run, "EView.g.cs");
        view.Should().Contain("IBlindIndexSource");
        view.Should().Contain("case \"ssn_idx\":");
        view.Should().Contain("BoundBlindIndexes = new global::Oproto.FluentDynamoDb.Metadata.BlindIndexMetadata[]");
        view.Should().Contain("global::Oproto.FluentDynamoDb.Attributes.BlindIndexNormalization.None");
        view.Should().NotContain("TryGetValue(\"ssn_idx\"");
    }

    [Fact]
    public void Projection_WithoutTheSource_DoesNotImplementIBlindIndexSource_AndDoesNotRequestTheIndex()
    {
        var run = Valid(extraTypes: "[DynamoDbProjection(typeof(E))] public partial class EView { public string Pk { get; set; } = string.Empty; }");
        var view = File(run, "EView.g.cs");
        view.Should().NotContain("IBlindIndexSource");
        view.Should().NotContain("BlindIndexMetadata");
        view.Should().NotContain("TryGetValue(\"ssn_idx\"");
        var names = view.Substring(view.IndexOf("ProjectedAttributeNames", StringComparison.Ordinal), 400);
        names.Should().NotContain("ssn_idx");
    }

    [Fact]
    public void ProjectionOfTheIndexProperty_IsBidx011_AndTheIndexIsNotProjected()
    {
        var run = Generate(EncryptedSsn + SsnIndex, "[DynamoDbProjection(typeof(E))] public partial class EView { public string Pk { get; set; } = string.Empty; public string? SsnIndex { get; set; } }");
        Ids(run.Diagnostics).Should().Contain("BIDX011");
    }

    [Fact]
    public void KeysOnlyIndex_IsBidx010_AndNothingElse_AndTheRecordNeverMentionsTheIndexProperty()
    {
        var keysOnly = "[BlindIndex(Source = nameof(Ssn))] [GsiPartitionKey(\"i\", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }";
        var run = Generate(EncryptedSsn + keysOnly);
        Ids(run.Diagnostics).Should().Equal("BIDX010");
        run.CompilationErrors.Should().BeEmpty(string.Join("\n", run.CompilationErrors.Select(e => e.ToString())));
        // an invalid declaration is not emitted: the property is mapped like any string property
        Mapper(run).Should().NotContain("BlindIndexWriteSupport");
    }

    [Fact]
    public void KeysOnlyRecordOfAnotherIndex_DoesNotMentionTheBlindIndexAttribute()
    {
        var other = "[GsiPartitionKey(\"o\", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)] [DynamoDbAttribute(\"other\")] public string? Other { get; set; }";
        var run = Generate(EncryptedSsn + SsnIndex + other);
        Ids(run.Diagnostics).Should().BeEmpty();
        run.CompilationErrors.Should().BeEmpty(string.Join("\n", run.CompilationErrors.Select(e => e.ToString())));
        var table = File(run, "EmployeesTable.g.cs");
        table.Should().NotContain("ssn_idx\"", "a keys-only record holds the keys of its own index only");
    }

    [Fact]
    public void ADeclarationWithAnError_EmitsNothingForIt()
    {
        var run = Generate(EncryptedSsn + "[BlindIndex(Source = \"Missing\")] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }");
        Ids(run.Diagnostics).Should().Equal("BIDX002");
        var all = string.Join("\n", run.Files.Select(f => f.Text));
        all.Should().NotContain("BlindIndexWriteSupport");
        all.Should().NotContain("IBlindIndexSource");
        all.Should().NotContain("BoundBlindIndexes");
        File(run, "EUpdateModel.g.cs").Should().Contain("SsnIndex", "an invalid declaration keeps the plain string behavior");
    }

    [Fact]
    public void TheHydratorIsGeneratedAndRegistered_SoEveryWritePathReachesToDynamoDbAsync()
    {
        var run = Valid();
        var hydrator = File(run, "EHydrator.g.cs");
        hydrator.Should().Contain("ToDynamoDbAsync");
        File(run, "EmployeesTable.g.cs").Should().Contain("EHydrator");
    }

    [Fact]
    public void RequiresAsync_IsUnchangedForTheIndexProperty_BecauseItsSourceIsEncrypted()
    {
        var (model, _) = Analyze(EncryptedSsn + SsnIndex);
        var index = model!.Properties.Single(p => p.PropertyName == "SsnIndex");
        index.IsEmittedBlindIndex.Should().BeTrue();
        Oproto.FluentDynamoDb.SourceGenerator.Generators.PropertyMappingEmitter.RequiresAsync(index).Should().BeFalse();
        model.Properties.Any(Oproto.FluentDynamoDb.SourceGenerator.Generators.PropertyMappingEmitter.RequiresAsync).Should().BeTrue();
    }
}
