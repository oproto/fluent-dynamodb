using System.Collections.Immutable;
using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.Analyzers;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.BlindIndex;
/// <summary>BIDX008: <c>[BlindIndex]</c> on a type that is not a <c>[DynamoDbTable]</c> entity.</summary>
[Trait("Category", "Unit")]
public class BlindIndexTypeAnalyzerTests
{
    private const string Index = "[BlindIndex(Source = \"Ssn\")] [DynamoDbAttribute(\"ssn_idx\")] public string? SsnIndex { get; set; }";
    private static async Task<Diagnostic[]> RunAsync(string types)
    {
        var source = "using Oproto.FluentDynamoDb.Attributes;\nnamespace T {\n" + types + "\n}";
        var compilation = CSharpCompilation.Create(
            $"BidxTypeTest_{Guid.NewGuid():N}",
            new[] { CSharpSyntaxTree.ParseText(source) },
            DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary).WithNullableContextOptions(NullableContextOptions.Enable));
        var result = await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new BlindIndexTypeAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
        return result.Where(d => d.Id == "BIDX008").ToArray();
    }
    [Theory]
    [InlineData("[DynamoDbEntity] public partial class Nested")]
    [InlineData("[DynamoDbProjection(typeof(Other))] public partial class Nested")]
    [InlineData("public class Nested")]
    [InlineData("public record Nested")]
    public async Task Bidx008_OnATypeThatIsNotATableEntity_IsAnError(string declaration)
    {
        var diagnostics = await RunAsync($"[DynamoDbTable(\"o\")] public partial class Other {{ [PartitionKey] [DynamoDbAttribute(\"pk\")] public string Pk {{ get; set; }} = \"\"; }}\n{declaration} {{ {Index} }}");
        var diagnostic = diagnostics.Should().ContainSingle().Subject;
        diagnostic.Severity.Should().Be(DiagnosticSeverity.Error);
        diagnostic.GetMessage().Should().Be("[BlindIndex] on 'SsnIndex' is supported on table entities only, and 'Nested' is not one");
    }
    [Fact]
    public async Task Bidx008_OnATableEntity_IsNotReported()
    {
        var diagnostics = await RunAsync($"[DynamoDbTable(\"o\")] public partial class Other {{ [PartitionKey] [DynamoDbAttribute(\"pk\")] public string Pk {{ get; set; }} = \"\"; {Index} }}");
        diagnostics.Should().BeEmpty();
    }
    [Fact]
    public async Task Bidx008_TypeWithoutBlindIndex_IsNotReported()
    {
        var diagnostics = await RunAsync("[DynamoDbEntity] public partial class Nested { [DynamoDbAttribute(\"a\")] public string? A { get; set; } }");
        diagnostics.Should().BeEmpty();
    }
    [Fact]
    public async Task Bidx008_IsReportedOnTheAttribute()
    {
        var diagnostics = await RunAsync($"[DynamoDbEntity] public partial class Nested {{ {Index} }}");
        var location = diagnostics.Single().Location;
        location.SourceTree!.ToString().Substring(location.SourceSpan.Start, location.SourceSpan.Length).Should().StartWith("BlindIndex(");
    }
}
