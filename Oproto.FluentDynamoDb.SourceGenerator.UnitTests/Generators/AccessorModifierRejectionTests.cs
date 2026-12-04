using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Oproto.FluentDynamoDb.SourceGenerator;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Tests for FDDB007: [GenerateAccessors] with Modifier = Private or Protected is rejected
/// because the accessor class is nested in the table class, and the table class cannot
/// call private or protected members of a nested class (issue #240).
/// Unlike the text-only tests in <see cref="OperationMethodGenerationTests"/>, these tests
/// compile the generated code together with a user partial class that calls the accessor.
/// </summary>
[Trait("Category", "Unit")]
public class AccessorModifierRejectionTests
{
    private const string UserPartialClass = @"
    public partial class UsersTable
    {
        public Task<User?> GetUserAsync(string userId) => Users.GetAsync(userId);
        public Task CreateUserAsync(User user) => Users.PutAsync(user);
    }";

    [Theory]
    [InlineData("Private")]
    [InlineData("Protected")]
    public void GenerateAccessors_PrivateOrProtectedModifier_ReportsFddb007(string modifier)
    {
        // Arrange
        var source = BuildSource($"[GenerateAccessors(Operations = TableOperation.All, Modifier = AccessModifier.{modifier})]");

        // Act
        var result = Run(source);

        // Assert
        var diagnostic = result.GeneratorDiagnostics.Should().ContainSingle(d => d.Id == "FDDB007").Subject;
        diagnostic.Severity.Should().Be(DiagnosticSeverity.Error);
        diagnostic.GetMessage().Should().Contain("'User'").And.Contain(modifier);
        diagnostic.GetMessage().Should().NotEndWith(".");
        diagnostic.Location.GetLineSpan().StartLinePosition.Line.Should().Be(
            source.Split('\n').ToList().FindIndex(l => l.Contains("[GenerateAccessors")));
    }

    [Theory]
    [InlineData("Private")]
    [InlineData("Protected")]
    public void GenerateAccessors_PrivateOrProtectedModifier_DoesNotCascadeIntoCompilerErrors(string modifier)
    {
        // Arrange
        var source = BuildSource($"[GenerateAccessors(Operations = TableOperation.All, Modifier = AccessModifier.{modifier})]");

        // Act
        var result = Run(source);

        // Assert: FDDB007 is the only error, no CS0122 in the generated table class or the user's partial class
        result.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.Id).Should().Equal("FDDB007");
        result.CompilationErrors.Should().BeEmpty();
    }

    [Fact]
    public void GenerateAccessors_PrivateOnSomeOperations_ReportsOncePerAttribute()
    {
        // Arrange
        var source = BuildSource(
            "[GenerateAccessors(Operations = TableOperation.Get | TableOperation.Query, Modifier = AccessModifier.Private)]",
            "[GenerateAccessors(Operations = TableOperation.Put | TableOperation.Update, Modifier = AccessModifier.Protected)]",
            "[GenerateAccessors(Operations = TableOperation.Delete, Modifier = AccessModifier.Internal)]");

        // Act
        var result = Run(source);

        // Assert
        result.GeneratorDiagnostics.Count(d => d.Id == "FDDB007").Should().Be(2);
    }

    [Fact]
    public void GenerateAccessors_PrivateWithGenerateFalse_DoesNotReport()
    {
        // Arrange: nothing is generated for these operations, so the modifier has no effect
        var source = BuildSource(
            "[GenerateAccessors(Operations = TableOperation.Delete, Generate = false, Modifier = AccessModifier.Private)]");

        // Act
        var result = Run(source);

        // Assert
        result.GeneratorDiagnostics.Should().NotContain(d => d.Id == "FDDB007");
        result.CompilationErrors.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Public")]
    [InlineData("Internal")]
    public void GenerateAccessors_PublicOrInternalModifier_CompilesWithoutDiagnostics(string modifier)
    {
        // Arrange
        var source = BuildSource($"[GenerateAccessors(Operations = TableOperation.All, Modifier = AccessModifier.{modifier})]");

        // Act
        var result = Run(source);

        // Assert
        result.GeneratorDiagnostics.Should().NotContain(d => d.Id == "FDDB007");
        result.GeneratorDiagnostics.Should().NotContain(d => d.Severity == DiagnosticSeverity.Error);
        result.CompilationErrors.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Private")]
    [InlineData("Protected")]
    public void GenerateEntityProperty_PrivateOrProtectedModifier_StillCompiles(string modifier)
    {
        // Arrange: the supported way to hide the accessor property from other code
        var source = BuildSource($"[GenerateEntityProperty(Modifier = AccessModifier.{modifier})]");

        // Act
        var result = Run(source);

        // Assert
        result.GeneratorDiagnostics.Should().NotContain(d => d.Id == "FDDB007");
        result.GeneratorDiagnostics.Should().NotContain(d => d.Severity == DiagnosticSeverity.Error);
        result.CompilationErrors.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Private")]
    [InlineData("Protected")]
    public void GenerateAccessors_StaticImportedModifier_ReportsFddb007(string modifier)
    {
        // Arrange: Modifier = Private is an identifier, not a member access
        var source = BuildSourceWith(
            "using static Oproto.FluentDynamoDb.Attributes.AccessModifier;",
            "",
            $"[GenerateAccessors(Operations = TableOperation.All, Modifier = {modifier})]");

        // Act
        var result = Run(source);

        // Assert
        result.GeneratorDiagnostics.Should().ContainSingle(d => d.Id == "FDDB007")
            .Which.GetMessage().Should().Contain(modifier);
        result.CompilationErrors.Should().BeEmpty();
    }

    [Theory]
    [InlineData("Private")]
    [InlineData("Protected")]
    public void GenerateAccessors_NamedConstantModifier_ReportsFddb007(string modifier)
    {
        // Arrange: the constant name is not an AccessModifier member name
        var source = BuildSourceWith(
            "",
            $"public static class Visibility {{ public const AccessModifier Hidden = AccessModifier.{modifier}; }}",
            "[GenerateAccessors(Operations = TableOperation.All, Modifier = Visibility.Hidden)]");

        // Act
        var result = Run(source);

        // Assert
        result.GeneratorDiagnostics.Should().ContainSingle(d => d.Id == "FDDB007")
            .Which.GetMessage().Should().Contain(modifier);
        result.CompilationErrors.Should().BeEmpty();
    }

    [Fact]
    public void GenerateAccessors_StaticImportedPublicModifier_CompilesWithoutDiagnostics()
    {
        // Arrange
        var source = BuildSourceWith(
            "using static Oproto.FluentDynamoDb.Attributes.AccessModifier;",
            "",
            "[GenerateAccessors(Operations = TableOperation.All, Modifier = Public)]");

        // Act
        var result = Run(source);

        // Assert
        result.GeneratorDiagnostics.Should().NotContain(d => d.Id == "FDDB007");
        result.CompilationErrors.Should().BeEmpty();
    }

    private static string BuildSource(params string[] entityAttributes)
    {
        return BuildSourceWith("", "", entityAttributes);
    }

    private static string BuildSourceWith(string extraUsings, string extraDeclarations, params string[] entityAttributes)
    {
        return @"
using System;
using System.Threading.Tasks;
using Oproto.FluentDynamoDb.Attributes;
" + extraUsings + @"
namespace TestNamespace
{
    " + extraDeclarations + @"
    [DynamoDbTable(""users"", IsDefault = true)]
    " + string.Join("\n    ", entityAttributes) + @"
    public partial class User
    {
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string UserId { get; set; } = string.Empty;
    }
" + UserPartialClass + @"
}";
    }

    private static (ImmutableArray<Diagnostic> GeneratorDiagnostics, Diagnostic[] CompilationErrors) Run(string source)
    {
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            new[]
            {
                CSharpSyntaxTree.ParseText(source),
                CSharpSyntaxTree.ParseText("[assembly: Oproto.FluentDynamoDb.Attributes.FluentDynamoDbSchemaVersion(1, 0)]")
            },
            TestHelpers.DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
                .WithNullableContextOptions(NullableContextOptions.Enable));

        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var diagnostics);

        var compilationErrors = outputCompilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToArray();

        return (diagnostics, compilationErrors);
    }
}
