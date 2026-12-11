using AwesomeAssertions;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.BlindIndex.BlindIndexTestHarness;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.BlindIndex;
/// <summary>
/// The limit of this version: the attribute is validated and the generator emits nothing for it. The index property is mapped
/// like any other string property, and the generated code compiles.
/// </summary>
[Trait("Category", "Integration")]
public class BlindIndexNoEmissionTests
{
    private const string Rotation =
        "[BlindIndex(Source = nameof(Ssn), KeyVersion = 2, Provider = \"local\", Normalization = BlindIndexNormalization.DigitsOnly, Bits = 64)] "
        + "[GsiPartitionKey(\"ssn-index-2\")] [DynamoDbAttribute(\"ssn_idx2\")] public string? SsnIndex2 { get; set; }";
    [Fact]
    public void EntityWithBlindIndexes_GeneratesCode_ThatCompiles_AndHasNoBlindIndexCode()
    {
        var run = Generate(EncryptedSsn + SsnIndex + Rotation);
        Ids(run.Diagnostics).Should().BeEmpty();
        run.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).Should().BeEmpty();
        run.CompilationErrors.Should().BeEmpty(string.Join("\n", run.CompilationErrors.Select(e => e.ToString())));
        var all = string.Join("\n", run.Files.Select(f => f.Text));
        all.Should().Contain("ssn_idx", "the index property is mapped like any string property");
        all.Should().NotContain("BlindIndex", "no blind index code is emitted in this version");
        all.Should().NotContain("IBlindIndexSource");
        all.Should().NotContain("BoundBlindIndexes");
    }
    [Fact]
    public void GeneratedFiles_OfAnEntity_AreTheSameWithAndWithoutTheBlindIndexAttribute()
    {
        var without = SsnIndex.Replace("[BlindIndex(Source = nameof(Ssn))] ", "");
        var withAttribute = Generate(EncryptedSsn + SsnIndex);
        var withoutAttribute = Generate(EncryptedSsn + without);
        string Normalize(string text) => System.Text.RegularExpressions.Regex.Replace(text, @"Generated(?: on)?: \d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} UTC", "Generated: <T>");
        withAttribute.Files.Select(f => (f.Path, Text: Normalize(f.Text))).Should().Equal(withoutAttribute.Files.Select(f => (f.Path, Text: Normalize(f.Text))));
    }
    [Fact]
    public void EntityWithAnErrorOfTheBlindIndex_StillGeneratesItsCode_SoThatTheErrorIsTheOnlyOne()
    {
        var run = Generate(EncryptedSsn + "[BlindIndex(Source = \"Missing\")] [GsiPartitionKey(\"i\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }");
        Ids(run.Diagnostics).Should().Equal("BIDX002");
        run.CompilationErrors.Should().BeEmpty(string.Join("\n", run.CompilationErrors.Select(e => e.ToString())));
        run.Files.Should().NotBeEmpty();
    }
    [Fact]
    public void KeysOnlyIndexOfABlindIndex_ReportsBidx010_AndStillGeneratesTheKeysOnlyRecord()
    {
        var index = "[BlindIndex(Source = nameof(Ssn))] [GsiPartitionKey(\"i\", ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.KeysOnly)] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }";
        var run = Generate(EncryptedSsn + index);
        Ids(run.Diagnostics).Should().Equal("BIDX010");
        run.CompilationErrors.Should().BeEmpty(string.Join("\n", run.CompilationErrors.Select(e => e.ToString())));
    }
}
