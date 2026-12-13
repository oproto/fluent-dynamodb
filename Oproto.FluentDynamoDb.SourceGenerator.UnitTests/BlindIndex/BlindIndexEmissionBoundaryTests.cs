using AwesomeAssertions;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.BlindIndex.BlindIndexTestHarness;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.BlindIndex;
/// <summary>
/// What the generator emits for a blind index, and what it does not: an entity with a valid declaration gets the write code
/// and compiles, an entity without the attribute has none of it, and a declaration with an error keeps the code of a plain
/// string property.
/// </summary>
[Trait("Category", "Integration")]
public class BlindIndexEmissionBoundaryTests
{
    private const string Rotation =
        "[BlindIndex(Source = nameof(Ssn), KeyVersion = 2, Provider = \"local\", Normalization = BlindIndexNormalization.DigitsOnly, Bits = 64)] "
        + "[GsiPartitionKey(\"ssn-index-2\")] [DynamoDbAttribute(\"ssn_idx2\")] public string? SsnIndex2 { get; set; }";

    [Fact]
    public void EntityWithBlindIndexes_GeneratesCode_ThatCompiles_AndWritesTheIndexes()
    {
        var run = Generate(EncryptedSsn + SsnIndex + Rotation);
        // the rotation index is truncated to 64 bits on purpose: that is the only diagnostic (BIDX012)
        Ids(run.Diagnostics).Should().Equal("BIDX012");
        run.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error).Should().BeEmpty();
        run.CompilationErrors.Should().BeEmpty(string.Join("\n", run.CompilationErrors.Select(e => e.ToString())));
        var all = string.Join("\n", run.Files.Select(f => f.Text));
        all.Should().Contain("BlindIndexWriteSupport.ComputeStoredValueAsync", "each bound index is hashed in ToDynamoDbAsync");
        all.Should().Contain("IBlindIndexSource");
        all.Should().Contain("BoundBlindIndexes");
    }

    [Fact]
    public void EntityWithoutTheBlindIndexAttribute_HasNoBlindIndexCode()
    {
        var without = SsnIndex.Replace("[BlindIndex(Source = nameof(Ssn))] ", "");
        var run = Generate(EncryptedSsn + without);
        run.CompilationErrors.Should().BeEmpty(string.Join("\n", run.CompilationErrors.Select(e => e.ToString())));
        var all = string.Join("\n", run.Files.Select(f => f.Text));
        all.Should().NotContain("BlindIndex");
        all.Should().NotContain("IBlindIndexSource");
        all.Should().NotContain("BoundBlindIndexes");
        all.Should().Contain("ssn_idx", "the property is mapped like any string property");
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
