using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #335: the <c>{Entity}UpdateExpressions</c> class types a map property whose update model is nested
/// (<c>[DynamoDbMap]</c> of a <c>[DynamoDbEntity]</c> class) as the <c>{Type}UpdateExpressions</c> class of the map type,
/// so that a lambda can read <c>x.Meta.Counter</c>. Every other property keeps <c>UpdateExpressionProperty&lt;T&gt;</c>.
/// </summary>
[Trait("Category", "Unit")]
[Trait("Generator", "NestedUpdateExpressions")]
public class NestedUpdateExpressionsGeneratorTests
{
    private const string NestedMapSource = @"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbEntity]
    public partial class Meta
    {
        [DynamoDbAttribute(""counter"")] public int Counter { get; set; }
        [DynamoDbAttribute(""keywords"")] public List<string> Keywords { get; set; } = new();
        [DynamoDbMap] [DynamoDbAttribute(""inner"")] public Inner Inner { get; set; } = new();
    }
    [DynamoDbEntity]
    public partial class Inner
    {
        [DynamoDbAttribute(""hits"")] public int Hits { get; set; }
    }
    [DynamoDbTable(""products"")]
    public partial class Product
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Id { get; set; } = string.Empty;
        [DynamoDbAttribute(""name"")] public string Name { get; set; } = string.Empty;
        [DynamoDbMap] [DynamoDbAttribute(""meta"")] public Meta Meta { get; set; } = new();
        [DynamoDbMap] [DynamoDbAttribute(""dict"")] public Dictionary<string, string> Dict { get; set; } = new();
    }
}";

    [Fact]
    public void MapOfAnEntityType_IsTypedAsTheUpdateExpressionsClassOfTheMapType()
    {
        var code = GetGenerated(NestedMapSource, "ProductUpdateExpressions.g.cs");

        code.Should().Contain("global::TestNamespace.MetaUpdateExpressions Meta");
        code.Should().NotContain("UpdateExpressionProperty<TestNamespace.Meta>");
    }

    [Fact]
    public void MapOfAnEntityType_InsideAMap_IsTypedAsTheUpdateExpressionsClassToo()
    {
        var code = GetGenerated(NestedMapSource, "MetaUpdateExpressions.g.cs");

        code.Should().Contain("global::TestNamespace.InnerUpdateExpressions Inner");
        code.Should().Contain("UpdateExpressionProperty<int> Counter");
    }

    [Fact]
    public void OtherProperties_KeepUpdateExpressionProperty()
    {
        var code = GetGenerated(NestedMapSource, "ProductUpdateExpressions.g.cs");

        code.Should().Contain("UpdateExpressionProperty<string> Name");
        code.Should().Contain("UpdateExpressionProperty<System.Collections.Generic.Dictionary<string, string>> Dict");
    }

    [Fact]
    public void NestedExpressionsProperty_IsCreatedOnFirstUse_SoATypeCycleCannotRecurseWhenConstructed()
    {
        var code = GetGenerated(NestedMapSource, "ProductUpdateExpressions.g.cs");

        code.Should().Contain("??= new()");
    }

    [Fact]
    public void GeneratedCode_WithNestedMaps_Compiles()
    {
        var errors = Compile(NestedMapSource);

        errors.Should().BeEmpty();
    }

    [Fact]
    public void SelfReferencingMap_Compiles()
    {
        var source = @"
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbEntity]
    public partial class Node
    {
        [DynamoDbAttribute(""label"")] public string Label { get; set; } = string.Empty;
        [DynamoDbMap] [DynamoDbAttribute(""child"")] public Node? Child { get; set; }
    }
    [DynamoDbTable(""tree"")]
    public partial class Tree
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Id { get; set; } = string.Empty;
        [DynamoDbMap] [DynamoDbAttribute(""root"")] public Node Root { get; set; } = new();
    }
}";
        var code = GetGenerated(source, "NodeUpdateExpressions.g.cs");

        code.Should().Contain("global::TestNamespace.NodeUpdateExpressions Child");
        Compile(source).Should().BeEmpty();
    }

    [Fact]
    public void MapOfAnEntityTypeInTheGlobalNamespace_Compiles()
    {
        var source = @"
using Oproto.FluentDynamoDb.Attributes;
[DynamoDbEntity]
public partial class GlobalMeta
{
    [DynamoDbAttribute(""counter"")] public int Counter { get; set; }
}
[DynamoDbTable(""g"")]
public partial class GlobalHost
{
    [PartitionKey] [DynamoDbAttribute(""pk"")] public string Id { get; set; } = string.Empty;
    [DynamoDbMap] [DynamoDbAttribute(""meta"")] public GlobalMeta Meta { get; set; } = new();
}";
        var code = GetGenerated(source, "GlobalHostUpdateExpressions.g.cs");

        code.Should().Contain("global::GlobalMetaUpdateExpressions Meta");
        Compile(source).Should().BeEmpty();
    }

    [Fact]
    public void EncryptedMemberOfAMap_CarriesTheEncryptedAttributeOnItsUpdateExpressionsProperty()
    {
        var source = @"
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbEntity]
    public partial class Vault
    {
        [Encrypted] [DynamoDbAttribute(""pin"")] public string Pin { get; set; } = string.Empty;
        [DynamoDbAttribute(""label"")] public string Label { get; set; } = string.Empty;
    }
    [DynamoDbTable(""vaults"")]
    public partial class VaultHost
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Id { get; set; } = string.Empty;
        [DynamoDbMap] [DynamoDbAttribute(""vault"")] public Vault Vault { get; set; } = new();
    }
}";
        var code = GetGenerated(source, "VaultUpdateExpressions.g.cs");
        var lines = code.Split('\n').Select(l => l.Trim()).ToList();
        lines[lines.FindIndex(l => l.Contains("UpdateExpressionProperty<string> Pin")) - 1]
            .Should().Be("[global::Oproto.FluentDynamoDb.Attributes.Encrypted]");
        lines[lines.FindIndex(l => l.Contains("UpdateExpressionProperty<string> Label")) - 1]
            .Should().NotContain("Encrypted");
        Compile(source).Should().BeEmpty();
    }
    // GitHub issue #452: NoUpdate() on the expressions class of a map type skips the nested map in a conditional.
    [Fact]
    public void ExpressionsClass_HasANoUpdateMethodThatReturnsItsUpdateModel()
    {
        var code = GetGenerated(NestedMapSource, "MetaUpdateExpressions.g.cs");
        code.Should().Contain("public MetaUpdateModel NoUpdate()");
        code.Should().Contain("[global::Oproto.FluentDynamoDb.Expressions.ExpressionOnly]");
        GetGenerated(NestedMapSource, "InnerUpdateExpressions.g.cs").Should().Contain("public InnerUpdateModel NoUpdate()");
    }
    [Fact]
    public void NoUpdate_InAConditionalOfANestedMap_Compiles()
    {
        var source = NestedMapSource + @"
namespace TestNamespace
{
    public static class Probe
    {
        public static ProductUpdateModel Build(bool flag, ProductUpdateExpressions x) =>
            new ProductUpdateModel { Meta = flag ? new MetaUpdateModel { Counter = 1 } : x.Meta.NoUpdate() };
    }
}";
        Compile(source).Should().BeEmpty();
    }
    [Fact]
    public void ANoUpdateProperty_KeepsItsPlace_AndNoMethodIsEmitted()
    {
        var source = @"
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbEntity]
    public partial class Flags
    {
        [DynamoDbAttribute(""noUpdate"")] public string NoUpdate { get; set; } = string.Empty;
        [DynamoDbAttribute(""other"")] public string Other { get; set; } = string.Empty;
    }
    [DynamoDbTable(""flagged"")]
    public partial class FlagHost
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Id { get; set; } = string.Empty;
        [DynamoDbMap] [DynamoDbAttribute(""flags"")] public Flags Flags { get; set; } = new();
    }
}";
        var code = GetGenerated(source, "FlagsUpdateExpressions.g.cs");
        code.Should().Contain("UpdateExpressionProperty<string> NoUpdate { get; }");
        code.Should().NotContain("NoUpdate()");
        Compile(source).Should().BeEmpty();
        // The host class and its other types are not affected
        GetGenerated(source, "FlagHostUpdateExpressions.g.cs").Should().Contain("public FlagHostUpdateModel NoUpdate()");
    }
    private static string GetGenerated(string source, string fileName)
    {
        var (_, outputCompilation, sourceTreeCount) = Run(source);
        var tree = outputCompilation.SyntaxTrees
            .Skip(sourceTreeCount)
            .FirstOrDefault(t => Path.GetFileName(t.FilePath) == fileName);
        tree.Should().NotBeNull($"the generator must produce {fileName}");
        return tree!.GetText().ToString();
    }

    private static List<string> Compile(string source)
    {
        var (generatorDiagnostics, outputCompilation, _) = Run(source);
        return generatorDiagnostics
            .Concat(outputCompilation.GetDiagnostics())
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => d.ToString())
            .ToList();
    }

    private static (IEnumerable<Diagnostic> GeneratorDiagnostics, Compilation OutputCompilation, int SourceTreeCount) Run(string source)
    {
        var compilation = CSharpCompilation.Create(
            $"NestedUpdateExpressions_{Guid.NewGuid():N}",
            new[]
            {
                CSharpSyntaxTree.ParseText(source),
                CSharpSyntaxTree.ParseText("[assembly: Oproto.FluentDynamoDb.Attributes.FluentDynamoDbSchemaVersion(1, 0)]")
            },
            DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var diagnostics);
        return (diagnostics, outputCompilation, compilation.SyntaxTrees.Count());
    }
}
