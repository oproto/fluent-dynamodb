using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.BlindIndex.BlindIndexTestHarness;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.BlindIndex;
/// <summary>
/// BIDX001 to BIDX007, BIDX009, BIDX010 and BIDX011 of the blind index attribute (issue #320). Every diagnostic has a
/// positive and a negative case. The valid shapes must produce no BIDX diagnostic at all.
/// </summary>
[Trait("Category", "Unit")]
public class BlindIndexDiagnosticsTests
{
    // A related entity must not be the entity itself: the generator recurses without end on a self reference
    private const string RelatedChild = "[DynamoDbTable(\"employees\")] public partial class RelatedChild { [PartitionKey] [DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = string.Empty; [SortKey] [DynamoDbAttribute(\"sk\")] public string Sk { get; set; } = string.Empty; }";
    private static string[] Bidx(string members, string extraTypes = "") => Ids(Analyze(members, extraTypes).Diagnostics);
    // ---- valid shapes ------------------------------------------------------------------------------------------------------
    [Fact]
    public void ValidBoundIndex_ProducesNoDiagnostic()
    {
        Bidx(EncryptedSsn + SsnIndex).Should().BeEmpty();
    }
    [Theory]
    [InlineData("string?")]
    [InlineData("string")]
    public void StringAndNullableString_AreAccepted(string type)
    {
        var index = $"[BlindIndex(Source = nameof(Ssn))] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public {type} SsnIndex {{ get; set; }}";
        Bidx(EncryptedSsn + index).Should().BeEmpty();
    }
    [Fact]
    public void AllSettings_InRange_ProduceNoDiagnostic()
    {
        var index = "[BlindIndex(Source = nameof(Ssn), KeyVersion = 2147483647, Provider = \"local\", Normalization = BlindIndexNormalization.Email, Bits = 8)] "
            + "[GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }";
        Bidx(EncryptedSsn + index).Should().BeEmpty();
    }
    [Fact]
    public void IndexAlsoSortKeyOfGsi_AndSensitive_AreAllowed()
    {
        var index = "[BlindIndex(Source = nameof(Ssn))] [Sensitive] [GsiSortKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }";
        Bidx(EncryptedSsn + index + " [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"g\")] public string G { get; set; } = \"\";").Should().BeEmpty();
    }
    // ---- BIDX001 -----------------------------------------------------------------------------------------------------------
    [Theory]
    [InlineData("int")]
    [InlineData("int?")]
    [InlineData("byte[]")]
    [InlineData("List<string>")]
    public void Bidx001_NotAString_IsAnError(string type)
    {
        var index = $"[BlindIndex(Source = nameof(Ssn))] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public {type} SsnIndex {{ get; set; }}";
        Bidx(EncryptedSsn + index).Should().Contain("BIDX001");
    }
    [Fact]
    public void Bidx001_WithoutDynamoDbAttribute_IsAnError()
    {
        var index = "[BlindIndex(Source = nameof(Ssn))] public string? SsnIndex { get; set; }";
        var ids = Bidx(EncryptedSsn + index);
        ids.Should().Contain("BIDX001");
    }
    // ---- BIDX002 -----------------------------------------------------------------------------------------------------------
    [Theory]
    [InlineData("\"Missing\"")]
    [InlineData("\"\"")]
    [InlineData("\"ssn\"")] // the attribute name is not the property name
    [InlineData("nameof(Plain)")] // not [Encrypted] is BIDX003, but a property without [DynamoDbAttribute] is not mapped
    [InlineData("nameof(Count)")] // not a string
    public void Bidx002_SourceIsNotAMappedStringProperty_IsAnError(string source)
    {
        var members = EncryptedSsn
            + "public string? Plain { get; set; } [Encrypted] [DynamoDbAttribute(\"count\")] public int Count { get; set; }"
            + $"[BlindIndex(Source = {source})] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex {{ get; set; }}";
        Bidx(members).Should().Contain("BIDX002");
    }
    [Fact]
    public void Bidx002_Message_NamesThePropertyTheSourceAndTheEntity_NotAValue()
    {
        var (_, diagnostics) = Analyze(EncryptedSsn + "[BlindIndex(Source = \"Missing\")] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }");
        diagnostics.Single(d => d.Id == "BIDX002").GetMessage().Should().Be("[BlindIndex] Source 'Missing' on 'SsnIndex' is not a mapped string property of 'E'");
    }
    // ---- BIDX003 -----------------------------------------------------------------------------------------------------------
    [Fact]
    public void Bidx003_SourceWithoutEncrypted_IsAnError()
    {
        var members = "[DynamoDbAttribute(\"ssn\")] public string? Ssn { get; set; }" + SsnIndex;
        var (model, diagnostics) = Analyze(members);
        diagnostics.Single(d => d.Id == "BIDX003").Severity.Should().Be(DiagnosticSeverity.Error);
        diagnostics.Where(d => d.Id.StartsWith("BIDX")).Select(d => d.Id).Should().Equal("BIDX003");
        // The entity is still generated, so that the error is the only one
        model.Should().NotBeNull();
    }
    [Fact]
    public void Bidx003_EncryptedSource_IsAccepted()
    {
        Bidx(EncryptedSsn + SsnIndex).Should().NotContain("BIDX003");
    }
    // ---- BIDX004 -----------------------------------------------------------------------------------------------------------
    [Theory]
    [InlineData("[Encrypted]", "[Encrypted]")]
    [InlineData("[PartitionKey]", "[PartitionKey]")]
    [InlineData("[SortKey]", "[SortKey]")]
    [InlineData("[JsonBlob]", "[JsonBlob]")]
    [InlineData("[BlobStorage]", "[BlobStorage]")]
    [InlineData("[DynamoDbMap]", "[DynamoDbMap]")]
    [InlineData("[TimeToLive]", "[TimeToLive]")]
    [InlineData("[RelatedEntity(\"X#*\", EntityType = typeof(RelatedChild))]", "[RelatedEntity]")]
    [InlineData("[Computed(\"Ssn\", Separator = \"#\")]", "[Computed]")]
    [InlineData("[Extracted(\"Ssn\", 0)]", "[Extracted]")]
    public void Bidx004_CombinedAttribute_IsAnError(string other, string named)
    {
        var index = $"[BlindIndex(Source = nameof(Ssn))] {other} [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex {{ get; set; }}";
        var (_, diagnostics) = Analyze(EncryptedSsn + index, RelatedChild);
        var conflict = diagnostics.Where(d => d.Id == "BIDX004").ToArray();
        conflict.Should().NotBeEmpty();
        conflict.Select(d => d.GetMessage()).Should().Contain($"[BlindIndex] cannot be combined with {named} on 'SsnIndex'");
    }
    [Fact]
    public void Bidx004_SpatialProperty_IsAnError()
    {
        var index = "[BlindIndex(Source = nameof(Ssn))] [DynamoDbAttribute(\"loc\", SpatialIndexType = SpatialIndexType.GeoHash)] [GsiPartitionKey(\"i\")] public string? SsnIndex { get; set; }";
        Bidx(EncryptedSsn + index).Should().Contain("BIDX004");
    }
    [Fact]
    public void Bidx004_SourceIsThePropertyItself_IsAnError_NotAMissingSource()
    {
        var index = "[BlindIndex(Source = nameof(SsnIndex))] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }";
        var (_, diagnostics) = Analyze(EncryptedSsn + index);
        diagnostics.Where(d => d.Id.StartsWith("BIDX")).Select(d => d.Id).Should().Equal("BIDX004");
    }
    // ---- BIDX005 -----------------------------------------------------------------------------------------------------------
    [Theory]
    [InlineData("Bits = 7", "Bits")]
    [InlineData("Bits = 0", "Bits")]
    [InlineData("Bits = 257", "Bits")]
    [InlineData("Bits = -1", "Bits")]
    [InlineData("KeyVersion = 0", "KeyVersion")]
    [InlineData("KeyVersion = -5", "KeyVersion")]
    [InlineData("Provider = \"\"", "Provider")]
    [InlineData("Provider = \"   \"", "Provider")]
    public void Bidx005_OutOfRange_IsAnError(string setting, string named)
    {
        var index = $"[BlindIndex(Source = nameof(Ssn), {setting})] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex {{ get; set; }}";
        var (_, diagnostics) = Analyze(EncryptedSsn + index);
        diagnostics.Where(d => d.Id == "BIDX005").Select(d => d.GetMessage()).Should().ContainSingle().Which.Should().StartWith(named);
    }
    [Fact]
    public void Bidx005_ProviderLongerThan64Characters_IsAnError_And64IsAccepted()
    {
        string Index(int length) => $"[BlindIndex(Source = nameof(Ssn), Provider = \"{new string('p', length)}\")] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex {{ get; set; }}";
        Bidx(EncryptedSsn + Index(65)).Should().Contain("BIDX005");
        Bidx(EncryptedSsn + Index(64)).Should().BeEmpty();
    }
    [Theory]
    [InlineData("Bits = 8")]
    [InlineData("Bits = 256")]
    [InlineData("KeyVersion = 1")]
    [InlineData("KeyVersion = 2147483647")]
    [InlineData("Provider = \"p\"")]
    public void Bidx005_Boundaries_AreAccepted(string setting)
    {
        var index = $"[BlindIndex(Source = nameof(Ssn), {setting})] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex {{ get; set; }}";
        Bidx(EncryptedSsn + index).Should().BeEmpty();
    }
    [Fact]
    public void Bidx005_MessageNamesTheSettingAndNeverTheProvider()
    {
        var index = "[BlindIndex(Source = nameof(Ssn), Bits = 300)] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }";
        var (_, diagnostics) = Analyze(EncryptedSsn + index);
        diagnostics.Single(d => d.Id == "BIDX005").GetMessage().Should().Be("Bits 300 on 'SsnIndex' is out of range: use 8 to 256");
    }
    // ---- BIDX006 -----------------------------------------------------------------------------------------------------------
    [Fact]
    public void Bidx006_NoSource_IsTheOnlyDiagnostic()
    {
        var index = "[BlindIndex] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }";
        var (model, diagnostics) = Analyze(EncryptedSsn + index);
        diagnostics.Where(d => d.Id.StartsWith("BIDX")).Select(d => d.Id).Should().Equal("BIDX006");
        model.Should().NotBeNull("an error of the blind index does not stop the generation of the entity");
        model!.Properties.Single(p => p.PropertyName == "SsnIndex").BlindIndex!.SourcePropertyName.Should().BeNull();
    }
    [Fact]
    public void Bidx006_SourceThatIsNull_IsTheSameAsNoSource()
    {
        var index = "[BlindIndex(Source = null)] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }";
        Bidx(EncryptedSsn + index).Should().Equal("BIDX006");
    }
    [Fact]
    public void Bidx006_SourceThatIsNotAConstant_ReportsDyndb159AndTheMissingSource()
    {
        var index = "[BlindIndex(Source = NotConstSource)] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }";
        var (_, diagnostics) = Analyze(EncryptedSsn + index);
        diagnostics.Select(d => d.Id).Should().Contain(new[] { "DYNDB159", "BIDX006" });
    }
    // ---- BIDX007 -----------------------------------------------------------------------------------------------------------
    private static string Second(string settings, string property = "SsnIndex2", string attribute = "ssn_idx2", string gsi = "i2") =>
        $"[BlindIndex(Source = nameof(Ssn){settings})] [GsiPartitionKey(\"{gsi}\")] [DynamoDbAttribute(\"{attribute}\")] public string? {property} {{ get; set; }}";
    [Theory]
    [InlineData("")]
    [InlineData(", KeyVersion = 1")]
    [InlineData(", Provider = \"local\"")] // whatever the provider
    public void Bidx007_TwoIndexesOfOneSource_WithTheSameKeyVersion_IsAnError(string settings)
    {
        Bidx(EncryptedSsn + SsnIndex + Second(settings)).Should().Equal("BIDX007");
    }
    [Fact]
    public void Bidx007_TwoIndexesOfOneSource_WithDifferentKeyVersions_AreValid()
    {
        Bidx(EncryptedSsn + SsnIndex + Second(", KeyVersion = 2")).Should().BeEmpty();
    }
    [Fact]
    public void Bidx007_ThreeIndexesWithDistinctKeyVersions_AreValid_AndTwoOfThreeWithTheSameVersionAreNot()
    {
        var three = EncryptedSsn + SsnIndex + Second(", KeyVersion = 2") + Second(", KeyVersion = 3", "SsnIndex3", "ssn_idx3", "i3");
        Bidx(three).Should().BeEmpty();
        var clash = EncryptedSsn + SsnIndex + Second(", KeyVersion = 2") + Second(", KeyVersion = 2", "SsnIndex3", "ssn_idx3", "i3");
        Bidx(clash).Should().Equal("BIDX007");
    }
    [Fact]
    public void Bidx007_SameKeyVersionOnDifferentSources_IsValid()
    {
        var email = "[Encrypted] [DynamoDbAttribute(\"email\")] public string? Email { get; set; }"
            + "[BlindIndex(Source = nameof(Email))] [GsiPartitionKey(\"e\")] [DynamoDbAttribute(\"email_idx\")] public string? EmailIndex { get; set; }";
        Bidx(EncryptedSsn + SsnIndex + email).Should().BeEmpty();
    }
    [Fact]
    public void Bidx007_TwoBlindIndexProperties_WithTheSameAttributeName_IsAnError()
    {
        Bidx(EncryptedSsn + SsnIndex + Second(", KeyVersion = 2", "SsnIndex2", "ssn_idx")).Should().Equal("BIDX007");
    }
    // ---- BIDX009 -----------------------------------------------------------------------------------------------------------
    [Fact]
    public void Bidx009_IndexThatIsNotAGsiKey_IsInformation()
    {
        var index = "[BlindIndex(Source = nameof(Ssn))] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }";
        var (_, diagnostics) = Analyze(EncryptedSsn + index);
        var info = diagnostics.Single(d => d.Id == "BIDX009");
        info.Severity.Should().Be(DiagnosticSeverity.Info);
        info.GetMessage().Should().StartWith("No GSI on 'SsnIndex'");
    }
    [Fact]
    public void Bidx009_IndexThatIsAGsiKey_HasNoInformation()
    {
        Bidx(EncryptedSsn + SsnIndex).Should().NotContain("BIDX009");
    }
    // ---- BIDX010 -----------------------------------------------------------------------------------------------------------
    private static string Projected(string projection) =>
        $"[BlindIndex(Source = nameof(Ssn))] [GsiPartitionKey(\"i\"{projection})] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex {{ get; set; }}";
    [Fact]
    public void Bidx010_KeysOnly_IsAnError()
    {
        var (_, diagnostics) = Analyze(EncryptedSsn + Projected(", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly"));
        diagnostics.Where(d => d.Id == "BIDX010").Select(d => d.GetMessage()).Should().ContainSingle()
            .Which.Should().Be("The index 'i' does not project 'Ssn', so a search by 'SsnIndex' cannot be re-checked");
    }
    [Fact]
    public void Bidx010_IncludeWithoutTheSource_IsAnError_AndWithTheSourceIsValid()
    {
        var other = "[DynamoDbAttribute(\"total\")] public decimal Total { get; set; }";
        const string include = ", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.Include, ProjectedProperties = new[] { nameof(@) }";
        Bidx(EncryptedSsn + other + Projected(include.Replace("@", "Total"))).Should().Equal("BIDX010");
        Bidx(EncryptedSsn + other + Projected(include.Replace("@", "Ssn"))).Should().BeEmpty();
    }
    [Fact]
    public void Bidx010_ProjectionTypeAll_IsValid()
    {
        Bidx(EncryptedSsn + Projected(", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.All")).Should().BeEmpty();
    }
    [Fact]
    public void Bidx010_IsReportedAtEveryBitsValue()
    {
        var index = "[BlindIndex(Source = nameof(Ssn), Bits = 256)] [GsiPartitionKey(\"i\", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }";
        Bidx(EncryptedSsn + index).Should().Equal("BIDX010");
    }
    // ---- BIDX011 -----------------------------------------------------------------------------------------------------------
    [Fact]
    public void Bidx011_ProjectionWithTheIndexProperty_IsAnError()
    {
        var projection = "[DynamoDbProjection(typeof(E))] public partial class View { public string Pk { get; set; } = string.Empty; public string? SsnIndex { get; set; } }";
        var run = Generate(EncryptedSsn + SsnIndex, projection);
        var diagnostic = run.Diagnostics.Single(d => d.Id == "BIDX011");
        diagnostic.Severity.Should().Be(DiagnosticSeverity.Error);
        diagnostic.GetMessage().Should().Be("Projection 'View' cannot contain the blind index property 'SsnIndex'");
    }
    [Fact]
    public void Bidx011_ProjectionWithTheSourceProperty_IsValid()
    {
        var projection = "[DynamoDbProjection(typeof(E))] public partial class View { public string Pk { get; set; } = string.Empty; public string? Ssn { get; set; } }";
        var run = Generate(EncryptedSsn + SsnIndex, projection);
        Ids(run.Diagnostics).Should().BeEmpty();
        run.Diagnostics.Where(d => d.Id.StartsWith("PROJ")).Should().BeEmpty();
    }
    // ---- no value in any message -------------------------------------------------------------------------------------------
    [Fact]
    public void Bidx005_ForAProvider_DoesNotRepeatTheProviderName()
    {
        var name = new string('q', 70);
        var index = $"[BlindIndex(Source = nameof(Ssn), Provider = \"{name}\")] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex {{ get; set; }}";
        var (_, diagnostics) = Analyze(EncryptedSsn + index);
        diagnostics.Single(d => d.Id == "BIDX005").GetMessage().Should().NotContain(name)
            .And.Be("Provider (longer than 64 characters) on 'SsnIndex' is out of range: use a name of 1 to 64 characters, or omit it for the default provider");
    }
}
