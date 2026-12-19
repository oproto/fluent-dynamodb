using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Oproto.FluentDynamoDb.SourceGenerator;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Tests for issue #315: <c>[GenerateEntityProperty(Modifier = ...)]</c> and
/// <c>[GenerateAccessors(Operations = ...)]</c> are read as constant values, so static imports,
/// named constants, casts and parentheses behave like the <c>Type.Member</c> form.
/// </summary>
[Trait("Category", "Unit")]
public class AttributeConstantResolutionTests
{
    private const string Header = @"
using System;
using System.Threading.Tasks;
using Oproto.FluentDynamoDb.Attributes;
";

    [Theory]
    [InlineData("AccessModifier.Private", "private")]
    [InlineData("AccessModifier.Protected", "protected")]
    [InlineData("AccessModifier.Internal", "internal")]
    [InlineData("Private", "private")]
    [InlineData("Protected", "protected")]
    [InlineData("Hidden", "private")]
    [InlineData("Visibility.Hidden", "private")]
    [InlineData("(AccessModifier)3", "private")]
    [InlineData("(AccessModifier)1", "internal")]
    [InlineData("(Private)", "private")]
    public void GenerateEntityProperty_Modifier_ResolvesConstantExpression(string expression, string expectedKeyword)
    {
        // Arrange
        var source = BuildSource(
            "using static Oproto.FluentDynamoDb.Attributes.AccessModifier;\nusing static TestNamespace.Visibility;",
            "public static class Visibility { public const AccessModifier Hidden = AccessModifier.Private; }",
            $"[GenerateEntityProperty(Modifier = {expression})]",
            "");

        // Act
        var result = Run(source);

        // Assert
        result.CompilationErrors.Should().BeEmpty();
        result.TableSource.Should().Contain($"{expectedKeyword} UserAccessor Users {{ get; }}");
    }

    [Fact]
    public void GenerateEntityProperty_NamedConstantDeclaredInEntity_Resolves()
    {
        // Arrange: a const on the entity class itself
        var source = BuildSource(
            "",
            "",
            "[GenerateEntityProperty(Modifier = User.Hidden)]",
            "public const AccessModifier Hidden = AccessModifier.Private;");

        // Act
        var result = Run(source);

        // Assert
        result.CompilationErrors.Should().BeEmpty();
        result.TableSource.Should().Contain("private UserAccessor Users { get; }");
    }

    [Fact]
    public void GenerateEntityProperty_NoModifier_StaysPublic()
    {
        // Arrange
        var source = BuildSource("", "", "[GenerateEntityProperty(Name = \"People\")]", "");

        // Act
        var result = Run(source);

        // Assert
        result.CompilationErrors.Should().BeEmpty();
        result.TableSource.Should().Contain("public UserAccessor People { get; }");
    }

    [Fact]
    public void GenerateEntityProperty_StaticImportAndQualified_GenerateIdenticalText()
    {
        // Arrange
        var qualified = Run(BuildSource("", "", "[GenerateEntityProperty(Modifier = AccessModifier.Private)]", ""));
        var imported = Run(BuildSource(
            "using static Oproto.FluentDynamoDb.Attributes.AccessModifier;", "",
            "[GenerateEntityProperty(Modifier = Private)]", ""));

        // Assert
        imported.TableSource.Should().Be(qualified.TableSource);
    }

    [Theory]
    [InlineData("TableOperation.Scan", "Scan")]
    [InlineData("Scan", "Scan")]
    [InlineData("(Scan)", "Scan")]
    [InlineData("TableOperation.Scan | TableOperation.Query", "Scan,Query")]
    [InlineData("Scan | Query", "Scan,Query")]
    [InlineData("Scan | TableOperation.Query", "Scan,Query")]
    [InlineData("ReadOps", "Scan,Query")]
    [InlineData("Ops.ReadOps", "Scan,Query")]
    [InlineData("(TableOperation)6", "Scan,Query")]
    [InlineData("(TableOperation)4", "Scan")]
    [InlineData("TableOperation.All", "Scan,Query,Get,Put,Delete,Update")]
    [InlineData("All", "Scan,Query,Get,Put,Delete,Update")]
    public void GenerateAccessors_Operations_ResolvesConstantExpression(string expression, string expectedOperations)
    {
        // Arrange
        var source = BuildSource(
            "using static Oproto.FluentDynamoDb.Attributes.TableOperation;\nusing static TestNamespace.Ops;",
            "public static class Ops { public const TableOperation ReadOps = TableOperation.Scan | TableOperation.Query; }",
            $"[GenerateAccessors(Operations = {expression}, Generate = false)]",
            "",
            scannable: true);

        // Act
        var result = Run(source);

        // Assert
        result.CompilationErrors.Should().BeEmpty();
        var expected = expectedOperations.Split(',');
        foreach (var operation in new[] { "Scan", "Query", "Get", "Put", "Delete", "Update" })
        {
            // Generate = false removes exactly the listed operations
            HasOperation(result.TableSource, operation).Should().Be(!expected.Contains(operation), $"operation {operation}");
        }
    }

    [Fact]
    public void GenerateAccessors_NoOperations_GeneratesAll()
    {
        // Arrange
        var source = BuildSource("", "", "[GenerateAccessors(Modifier = AccessModifier.Internal)]", "", scannable: true);

        // Act
        var result = Run(source);

        // Assert
        result.CompilationErrors.Should().BeEmpty();
        foreach (var operation in new[] { "Scan", "Query", "Get", "Put", "Delete", "Update" })
        {
            HasOperation(result.TableSource, operation).Should().BeTrue(operation);
        }
    }

    [Fact]
    public void GenerateAccessors_StaticImportAndQualified_GenerateIdenticalText()
    {
        // Arrange
        var qualified = Run(BuildSource("", "",
            "[GenerateAccessors(Operations = TableOperation.Scan | TableOperation.Query, Modifier = AccessModifier.Internal)]\n    [GenerateAccessors(Operations = TableOperation.Put, Generate = false)]", "", scannable: true));
        var imported = Run(BuildSource(
            "using static Oproto.FluentDynamoDb.Attributes.TableOperation;\nusing static Oproto.FluentDynamoDb.Attributes.AccessModifier;", "",
            "[GenerateAccessors(Operations = Scan | Query, Modifier = (AccessModifier)1)]\n    [GenerateAccessors(Operations = (TableOperation)8, Generate = false)]", "", scannable: true));

        // Assert
        imported.TableSource.Should().Be(qualified.TableSource);
        imported.CompilationErrors.Should().BeEmpty();
        imported.TableSource.Should().Contain("internal ScanRequestBuilder<User> Scan(");
        imported.TableSource.Should().Contain("public GetItemRequestBuilder<User> Get(");
        HasOperation(imported.TableSource, "Put").Should().BeFalse();
    }

    [Fact]
    public void GenerateAccessors_OperationsGenerateFalse_ThroughConstant_RemovesOnlyThoseOperations()
    {
        // Arrange
        var source = BuildSource(
            "using static Oproto.FluentDynamoDb.Attributes.TableOperation;", "",
            "[GenerateAccessors(Operations = Put | Delete | Update, Generate = false)]", "", scannable: true);

        // Act
        var result = Run(source);

        // Assert
        result.CompilationErrors.Should().BeEmpty();
        HasOperation(result.TableSource, "Get").Should().BeTrue();
        HasOperation(result.TableSource, "Put").Should().BeFalse();
        HasOperation(result.TableSource, "Delete").Should().BeFalse();
        HasOperation(result.TableSource, "Update").Should().BeFalse();
    }

    [Theory]
    [InlineData("Private")]
    [InlineData("Protected")]
    public void GenerateAccessors_StaticImportedModifier_StillReportsFddb007(string modifier)
    {
        // Arrange
        var source = BuildSource(
            "using static Oproto.FluentDynamoDb.Attributes.AccessModifier;\nusing static Oproto.FluentDynamoDb.Attributes.TableOperation;", "",
            $"[GenerateAccessors(Operations = Scan | Query, Modifier = {modifier})]", "", scannable: true);

        // Act
        var result = Run(source);

        // Assert
        result.GeneratorDiagnostics.Should().ContainSingle(d => d.Id == "FDDB007");
    }

    [Fact]
    public void GenerateAccessors_ConflictingOperationsThroughConstants_ReportsFddb003()
    {
        // Arrange: Scan | Query and Query overlap
        var source = BuildSource(
            "using static Oproto.FluentDynamoDb.Attributes.TableOperation;", "",
            "[GenerateAccessors(Operations = Scan | Query)]\n    [GenerateAccessors(Operations = Query)]", "", scannable: true);

        // Act
        var result = Run(source);

        // Assert
        result.GeneratorDiagnostics.Should().Contain(d => d.Id == "FDDB003");
    }

    // The accessor methods are declared in the nested UserAccessor class. Query() and Scan() are the
    // request builder factories, Get/Put/Delete/Update the single item operations.
    private static bool HasOperation(string tableSource, string operation)
    {
        var classStart = tableSource.IndexOf("class UserAccessor", StringComparison.Ordinal);
        classStart.Should().BeGreaterThan(-1, "the accessor class is generated");
        var open = tableSource.IndexOf('{', classStart);
        var depth = 0;
        var end = open;
        for (; end < tableSource.Length; end++)
        {
            if (tableSource[end] == '{') depth++;
            else if (tableSource[end] == '}' && --depth == 0) break;
        }
        var accessor = tableSource.Substring(open, end - open);
        var marker = operation switch
        {
            "Get" => "GetItemRequestBuilder<User> Get(",
            "Put" => "PutItemRequestBuilder<User> Put(",
            "Delete" => "DeleteItemRequestBuilder<User> Delete(",
            "Update" => " Update(",
            "Query" => "QueryRequestBuilder<User> Query(",
            "Scan" => "ScanRequestBuilder<User> Scan(",
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
        return accessor.Contains(marker);
    }

    private static string BuildSource(string extraUsings, string extraDeclarations, string entityAttributes, string entityMembers,
        bool scannable = false)
    {
        return Header + extraUsings + @"
namespace TestNamespace
{
    " + extraDeclarations + @"
    [DynamoDbTable(""users"", IsDefault = true)]
    " + (scannable ? "[Scannable]\n    " : "") + entityAttributes + @"
    public partial class User
    {
        " + entityMembers + @"
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string UserId { get; set; } = string.Empty;
    }
}";
    }

    private static (ImmutableArray<Diagnostic> GeneratorDiagnostics, Diagnostic[] CompilationErrors, string TableSource) Run(string source)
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
        var driverResult = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var diagnostics);
        var compilationErrors = outputCompilation.GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToArray();
        var tableSource = string.Join("\n", driverResult.GetRunResult().GeneratedTrees
            .Where(t => t.FilePath.Contains("Table"))
            .Select(t => System.Text.RegularExpressions.Regex.Replace(
                t.GetText().ToString(), @"^// Generated: .*$", "// Generated:", System.Text.RegularExpressions.RegexOptions.Multiline)));
        return (diagnostics, compilationErrors, tableSource);
    }
}
