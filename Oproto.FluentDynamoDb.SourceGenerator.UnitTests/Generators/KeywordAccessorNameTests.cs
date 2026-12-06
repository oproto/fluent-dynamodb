using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using Oproto.FluentDynamoDb.SourceGenerator.Models;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;
using SourceGenAccessModifier = Oproto.FluentDynamoDb.SourceGenerator.Models.AccessModifier;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Issue #337: the generated table class must parse and compile when a name derived from an
/// entity or a property is a reserved C# keyword. The entity accessor property is the entity
/// class name made plural, so an entity named <c>a</c> gets a property named <c>as</c>.
/// </summary>
[Trait("Category", "Unit")]
public class KeywordAccessorNameTests
{
    private const string TableName = "kwtest";
    private const string TableClassName = "KwtestTable";
    private const string TestNamespace = "KeywordTests";

    private static readonly Lazy<List<MetadataReference>> References = new(() =>
    {
        var references = DynamicCompilationHelper.GetFluentDynamoDbReferences().ToList();
        references.Add(DynamicCompilationHelper.CreateReferenceFromType(typeof(global::FluentResults.Result)));
        references.Add(DynamicCompilationHelper.CreateReferenceFromType(typeof(Oproto.FluentDynamoDb.FluentResults.DynamoDbError)));
        references.Add(DynamicCompilationHelper.CreateReferenceFromRuntime("System.Threading.Tasks.dll"));
        return references;
    });

    public enum Shape
    {
        /// <summary>No [UseFluentResults].</summary>
        Plain,
        /// <summary>[UseFluentResults] with the default HideGeneratedAsyncMethods = true.</summary>
        FluentResultsHidden,
        /// <summary>[UseFluentResults(HideGeneratedAsyncMethods = false)].</summary>
        FluentResultsBoth
    }

    // ------------------------------------------------------------------------------------
    // Deterministic regression: the exact failing inputs of the CI runs on #334 and #336.
    // No FsCheck: these run on every build.
    // ------------------------------------------------------------------------------------

    [Theory]
    [InlineData("a", "a", true, true)]
    [InlineData("a", "a", true, false)]
    [InlineData("a", "a", false, true)]
    [InlineData("a", "a", false, false)]
    [InlineData("i", "i", true, true)]
    [InlineData("i", "i", false, false)]
    public void GenerateTableClass_ForCiFailureInputs_ParsesWithoutErrors(
        string tableName, string entityName, bool useFluentResults, bool hideGeneratedAsyncMethods)
    {
        var entities = CreateModelEntities(entityName, tableName, useFluentResults, hideGeneratedAsyncMethods);

        var code = TableGenerator.GenerateTableClass(tableName, entities);

        var errors = CSharpSyntaxTree.ParseText(code).GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
        errors.Should().BeEmpty("the accessor property of entity '{0}' must be escaped when it is a keyword", entityName);
        var accessor = entityName + "s";
        code.Should().Contain($"@{accessor} {{ get; }}", "the accessor name '{0}' is a C# keyword and is declared with @", accessor);
        code.Should().Contain($"@{accessor} = new {entityName}Accessor(this);");
    }

    // ------------------------------------------------------------------------------------
    // End to end: the real generator, then a real compilation of its output.
    // ------------------------------------------------------------------------------------

    public static IEnumerable<object[]> EntityNameCases()
    {
        // 'a' -> 'as', 'i' -> 'is', 'clas' -> 'class' and 'param' -> 'params' make the derived
        // accessor name a keyword; 'Order' -> 'Orders' is the control. An entity whose own type name
        // is a keyword (declared as @do) is a separate problem, see the follow-up issue draft.
        var names = new[] { "Order", "a", "i", "clas", "param" };
        foreach (var name in names)
        foreach (var shape in Enum.GetValues<Shape>())
        foreach (var multiEntity in new[] { false, true })
        {
            yield return new object[] { name, shape, multiEntity };
        }
    }

    [Theory]
    [MemberData(nameof(EntityNameCases))]
    public void GeneratedCode_ForKeywordEntityName_CompilesAndAccessorIsUsable(string entityName, Shape shape, bool multiEntity)
    {
        var source = BuildEntitySource(entityName, shape, multiEntity, accessorName: null, keywordProperties: false);

        var compilation = GenerateAndCompile(source, out var generatorDiagnostics);

        AssertNoErrors(generatorDiagnostics, compilation);
        if (multiEntity)
        {
            AssertAccessorUsable(compilation, entityName + "s");
        }
    }

    public static IEnumerable<object[]> CustomAccessorNameCases()
    {
        var names = new[] { "orders", "as", "is", "do", "in", "if", "class", "string", "namespace", "event" };
        foreach (var name in names)
        foreach (var shape in Enum.GetValues<Shape>())
        {
            yield return new object[] { name, shape };
        }
    }

    [Theory]
    [MemberData(nameof(CustomAccessorNameCases))]
    public void GeneratedCode_ForKeywordCustomAccessorName_CompilesAndAccessorIsUsable(string accessorName, Shape shape)
    {
        var source = BuildEntitySource("Order", shape, multiEntity: true, accessorName, keywordProperties: false);

        var compilation = GenerateAndCompile(source, out var generatorDiagnostics);

        AssertNoErrors(generatorDiagnostics, compilation);
        AssertAccessorUsable(compilation, accessorName);
    }

    public static IEnumerable<object[]> KeywordPropertyCases()
    {
        foreach (var shape in Enum.GetValues<Shape>())
        foreach (var multiEntity in new[] { false, true })
        {
            yield return new object[] { shape, multiEntity };
        }
    }

    [Theory]
    [MemberData(nameof(KeywordPropertyCases))]
    public void GeneratedCode_ForKeywordPropertyNames_Compiles(Shape shape, bool multiEntity)
    {
        var source = BuildEntitySource("Order", shape, multiEntity, accessorName: null, keywordProperties: true);

        var compilation = GenerateAndCompile(source, out var generatorDiagnostics);

        AssertNoErrors(generatorDiagnostics, compilation);
    }

    [Fact]
    public void GeneratedCode_ForNonKeywordNames_IsNotEscaped()
    {
        // The fix only changes names that are keywords: a contextual keyword or a plain name
        // keeps its current spelling.
        var entities = CreateModelEntities("Order", TableName, useFluentResults: false, hideGeneratedAsyncMethods: true);

        var code = TableGenerator.GenerateTableClass(TableName, entities);

        code.Should().Contain("public OrderAccessor Orders { get; }");
        code.Should().Contain("Orders = new OrderAccessor(this);");
        code.Should().NotContain("@Orders");
    }

    // ------------------------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------------------------

    private static void AssertAccessorUsable(Compilation compilation, string accessorName)
    {
        var table = compilation.GetTypeByMetadataName($"{TestNamespace}.{TableClassName}");
        table.Should().NotBeNull($"the generated {TableClassName} must exist");
        table!.GetMembers(accessorName).OfType<IPropertySymbol>().Should().ContainSingle(
            $"the table must expose the accessor property '{accessorName}'");
    }

    private static void AssertNoErrors(IEnumerable<Diagnostic> generatorDiagnostics, Compilation compilation)
    {
        var errors = generatorDiagnostics
            .Concat(compilation.GetDiagnostics())
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.ToString())
            .Distinct()
            .Take(10)
            .ToList();
        errors.Should().BeEmpty("the generated code must compile, first errors: {0}", string.Join(Environment.NewLine, errors));
    }

    private static Compilation GenerateAndCompile(string source, out IReadOnlyList<Diagnostic> generatorDiagnostics)
    {
        var compilation = CSharpCompilation.Create(
            "KeywordTestAssembly",
            new[] { CSharpSyntaxTree.ParseText(source) },
            References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var diagnostics);
        generatorDiagnostics = diagnostics;
        return outputCompilation;
    }

    /// <summary>
    /// Builds a source file with the entity named <paramref name="entityName"/> (declared with @ when
    /// it is a keyword) and, for a multi-entity table, a second entity <c>Other</c>.
    /// </summary>
    private static string BuildEntitySource(
        string entityName, Shape shape, bool multiEntity, string? accessorName, bool keywordProperties)
    {
        var declared = IsKeyword(entityName) ? "@" + entityName : entityName;
        var sb = new StringBuilder();
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using Oproto.FluentDynamoDb.Attributes;");
        sb.AppendLine($"namespace {TestNamespace}");
        sb.AppendLine("{");

        var fluentResults = shape switch
        {
            Shape.FluentResultsHidden => "[UseFluentResults]",
            Shape.FluentResultsBoth => "[UseFluentResults(HideGeneratedAsyncMethods = false)]",
            _ => string.Empty
        };
        var entityProperty = accessorName == null
            ? string.Empty
            : $"[GenerateEntityProperty(Name = \"{accessorName}\")]";

        sb.AppendLine($"    [DynamoDbTable(\"{TableName}\", IsDefault = true)]");
        if (fluentResults.Length > 0) sb.AppendLine($"    {fluentResults}");
        if (entityProperty.Length > 0) sb.AppendLine($"    {entityProperty}");
        sb.AppendLine($"    public partial class {declared}");
        sb.AppendLine("    {");
        if (keywordProperties)
        {
            // Keys and ordinary properties named like reserved words.
            sb.AppendLine("        [PartitionKey(Prefix = \"E\")] [DynamoDbAttribute(\"pk\")] public string @namespace { get; set; } = string.Empty;");
            sb.AppendLine("        [SortKey] [DynamoDbAttribute(\"sk\")] public string @event { get; set; } = string.Empty;");
            sb.AppendLine("        [DynamoDbAttribute(\"class\")] public string @class { get; set; } = string.Empty;");
            sb.AppendLine("        [DynamoDbAttribute(\"string\")] public string @string { get; set; } = string.Empty;");
            sb.AppendLine("        [DynamoDbAttribute(\"params\")] public int @params { get; set; }");
            sb.AppendLine("        [DynamoDbAttribute(\"base\")] public DateTime @base { get; set; }");
            sb.AppendLine("        [DynamoDbAttribute(\"in\")] public List<string> @in { get; set; } = new();");
            sb.AppendLine("        [GsiPartitionKey(\"lock-index\")] [DynamoDbAttribute(\"lock\")] public string @lock { get; set; } = string.Empty;");
            sb.AppendLine("        [GsiSortKey(\"lock-index\")] [DynamoDbAttribute(\"checked\")] public string @checked { get; set; } = string.Empty;");
        }
        else
        {
            sb.AppendLine("        [PartitionKey(Prefix = \"E\")] [DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = string.Empty;");
            sb.AppendLine("        [SortKey] [DynamoDbAttribute(\"sk\")] public string Sk { get; set; } = string.Empty;");
            sb.AppendLine("        [DynamoDbAttribute(\"name\")] public string Name { get; set; } = string.Empty;");
        }
        sb.AppendLine("    }");

        if (multiEntity)
        {
            sb.AppendLine($"    [DynamoDbTable(\"{TableName}\")]");
            if (fluentResults.Length > 0) sb.AppendLine($"    {fluentResults}");
            sb.AppendLine("    public partial class Other");
            sb.AppendLine("    {");
            sb.AppendLine("        [PartitionKey(Prefix = \"O\")] [DynamoDbAttribute(\"pk\")] public string Pk { get; set; } = string.Empty;");
            sb.AppendLine("        [SortKey] [DynamoDbAttribute(\"sk\")] public string Sk { get; set; } = string.Empty;");
            sb.AppendLine("    }");
        }

        // A consumer that uses the accessor the way user code would: table.@as
        var accessor = accessorName ?? entityName + "s";
        if (multiEntity)
        {
            sb.AppendLine("    public static class AccessorUse");
            sb.AppendLine("    {");
            sb.AppendLine($"        public static object? Use({TableClassName} table) => table.@{accessor};");
            sb.AppendLine("    }");
        }

        sb.AppendLine("}");
        return sb.ToString();
    }

    private static bool IsKeyword(string name) => SyntaxFacts.GetKeywordKind(name) != SyntaxKind.None;

    private static List<EntityModel> CreateModelEntities(
        string entityName, string tableName, bool useFluentResults, bool hideGeneratedAsyncMethods)
    {
        return new List<EntityModel>
        {
            new EntityModel
            {
                ClassName = entityName,
                Namespace = TestNamespace,
                TableName = tableName,
                UseFluentResults = useFluentResults,
                HideGeneratedAsyncMethods = hideGeneratedAsyncMethods,
                Properties = new[]
                {
                    new PropertyModel { PropertyName = "Pk", PropertyType = "string", AttributeName = "pk", IsPartitionKey = true },
                    new PropertyModel { PropertyName = "Sk", PropertyType = "string", AttributeName = "sk", IsSortKey = true }
                },
                Indexes = Array.Empty<IndexModel>(),
                IsScannable = false,
                IsDefault = true,
                EntityPropertyConfig = new EntityPropertyConfig { Generate = true, Modifier = SourceGenAccessModifier.Public },
                AccessorConfigs = new List<AccessorConfig>()
            }
        };
    }
}
