using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Oproto.FluentDynamoDb.SourceGenerator;
using Oproto.FluentDynamoDb.SourceGenerator.Generators;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// Issue #351. An entity whose class name is a reserved word (<c>@do</c>) or a name that the generated
/// table class also uses for a member (<c>Options</c>, or an accessor property named like the entity)
/// must compile: an explicit [RelatedEntity] EntityType is validated through the resolved type symbol,
/// and generated static references to the entity type are qualified when a table member has its name.
/// </summary>
[Trait("Category", "Unit")]
public class KeywordEntityTypeTests
{
    private const string Header = @"
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Oproto.FluentDynamoDb.Attributes;
";

    // ------------------------------------------------------------------------------------
    // Part 1: explicit RelatedEntity type validated through the symbol
    // ------------------------------------------------------------------------------------

    [Theory]
    [InlineData("@do")]
    [InlineData("@class")]
    [InlineData("invoiceLine")]
    [InlineData("InvoiceLine")]
    public void RelatedEntity_ExplicitEntityType_NamedLikeKeywordOrLowercase_IsAccepted(string childName)
    {
        // Arrange
        var source = Header + $@"
namespace TestNamespace
{{
    [DynamoDbTable(""t"", IsDefault = true)]
    public partial class Parent
    {{
        [PartitionKey(Prefix = ""P"")]
        [DynamoDbAttribute(""pk"")]
        public string Pk {{ get; set; }} = string.Empty;
        [SortKey]
        [DynamoDbAttribute(""sk"")]
        public string Sk {{ get; set; }} = string.Empty;
        [RelatedEntity(""CHILD#*"", EntityType = typeof({childName}))]
        public List<{childName}> Children {{ get; set; }} = new();
    }}
    [DynamoDbTable(""t"")]
    public partial class {childName}
    {{
        [PartitionKey(Prefix = ""P"")]
        [DynamoDbAttribute(""pk"")]
        public string Pk {{ get; set; }} = string.Empty;
        [SortKey(Prefix = ""CHILD"")]
        [DynamoDbAttribute(""sk"")]
        public string Sk {{ get; set; }} = string.Empty;
    }}
}}";

        // Act
        var result = Run(source);

        // Assert
        result.GeneratorDiagnostics.Should().NotContain(d => d.Id == "DYNDB015");
        result.GeneratorDiagnostics.Should().NotContain(d => d.Severity == DiagnosticSeverity.Error);
        result.CompilationErrors.Should().BeEmpty();
    }

    [Fact]
    public void RelatedEntity_ExplicitEntityType_UnknownType_ReportsDyndb015()
    {
        // Arrange
        var source = Header + @"
namespace TestNamespace
{
    [DynamoDbTable(""t"", IsDefault = true)]
    public partial class Parent
    {
        [PartitionKey(Prefix = ""P"")]
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;
        [SortKey]
        [DynamoDbAttribute(""sk"")]
        public string Sk { get; set; } = string.Empty;
        [RelatedEntity(""CHILD#*"", EntityType = typeof(Unknown))]
        public List<object> Children { get; set; } = new();
    }
}";

        // Act
        var result = Run(source);

        // Assert
        var diagnostic = result.GeneratorDiagnostics.Should().ContainSingle(d => d.Id == "DYNDB015").Subject;
        diagnostic.GetMessage().Should().Contain("'Children'").And.Contain("'Unknown'");
        diagnostic.GetMessage().Should().NotEndWith(".");
    }

    // ------------------------------------------------------------------------------------
    // Part 2: a table member with the name of the entity type
    // ------------------------------------------------------------------------------------

    private const string ComputedKeyMembers = @"
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        [Computed(""Year"", ""Month"", Separator = ""#"")]
        public string Pk { get; set; } = string.Empty;
        [Extracted(""Pk"", 0)]
        public int Year { get; set; }
        [Extracted(""Pk"", 1)]
        public int Month { get; set; }
        [SortKey]
        [DynamoDbAttribute(""sk"")]
        public string Sk { get; set; } = string.Empty;";

    [Theory]
    [InlineData("@do", "do")]
    [InlineData("Widget", "Widget")]
    [InlineData("Options", null)]
    [InlineData("Client", null)]
    [InlineData("Order", null)]
    public void ComputedKeyEntity_WithAccessorNamedLikeTheEntityType_Compiles(string entityName, string? accessorName)
    {
        // Arrange: the accessor property (or a fixed table member) has the name of the entity type, so
        // <Entity>.Keys.Pk(...) and <Entity>.GetEntityMetadata() inside the table class must be qualified.
        var nameArgument = accessorName == null ? "" : $"[GenerateEntityProperty(Name = \"{accessorName}\")]";
        var source = Header + $@"
namespace TestNamespace
{{
    [DynamoDbTable(""t"", IsDefault = true)]
    {nameArgument}
    public partial class {entityName}
    {{{ComputedKeyMembers}
    }}
}}";

        // Act
        var result = Run(source);

        // Assert
        result.GeneratorDiagnostics.Should().NotContain(d => d.Severity == DiagnosticSeverity.Error);
        result.CompilationErrors.Should().BeEmpty();
    }

    [Fact]
    public void ComputedKeyEntity_Control_Order_QualifiesNothing()
    {
        // Arrange: the zero-diff rule, a name without a collision stays unqualified
        var source = Header + $@"
namespace TestNamespace
{{
    [DynamoDbTable(""t"", IsDefault = true)]
    public partial class Order
    {{{ComputedKeyMembers}
    }}
}}";

        // Act
        var result = Run(source);

        // Assert
        result.CompilationErrors.Should().BeEmpty();
        result.TableSource.Should().Contain("Order.Keys.Pk(");
        result.TableSource.Should().NotContain("global::TestNamespace.Order");
    }

    [Fact]
    public void ComputedKeyEntity_WithCollidingName_QualifiesTheEntityType()
    {
        // Arrange
        var source = Header + $@"
namespace TestNamespace
{{
    [DynamoDbTable(""t"", IsDefault = true)]
    [GenerateEntityProperty(Name = ""Widget"")]
    public partial class Widget
    {{{ComputedKeyMembers}
    }}
}}";

        // Act
        var result = Run(source);

        // Assert
        result.CompilationErrors.Should().BeEmpty();
        result.TableSource.Should().Contain("global::TestNamespace.Widget.Keys.Pk(");
        result.TableSource.Should().NotContain(" Widget.Keys.Pk(");
    }

    [Fact]
    public void MultiEntityTable_EntityNamedLikeAnotherEntitysAccessor_Compiles()
    {
        // Arrange: Customer's accessor property is "Orders", and an entity class is named Orders
        var source = Header + $@"
namespace TestNamespace
{{
    [DynamoDbTable(""t"", IsDefault = true)]
    [GenerateEntityProperty(Name = ""Orders"")]
    public partial class Customer
    {{{ComputedKeyMembers}
    }}
    [DynamoDbTable(""t"")]
    public partial class Orders
    {{{ComputedKeyMembers}
    }}
}}";

        // Act
        var result = Run(source);

        // Assert
        result.GeneratorDiagnostics.Should().NotContain(d => d.Severity == DiagnosticSeverity.Error);
        result.CompilationErrors.Should().BeEmpty();
    }

    [Fact]
    public void GeneratedTableClass_EveryMemberName_IsInTheFixedMemberList()
    {
        // Arrange: the fixed list drives the decision to qualify an entity type, so it must hold every
        // member that the table class declares besides the entity accessor and index properties.
        var source = Header + $@"
namespace TestNamespace
{{
    [DynamoDbTable(""t"", IsDefault = true)]
    [Scannable]
    [UseFluentResults]
    public partial class Order
    {{{ComputedKeyMembers}
        [GsiPartitionKey(""status-index"")]
        [DynamoDbAttribute(""status"")]
        public string Status {{ get; set; }} = string.Empty;
    }}
}}";

        // Act
        var result = Run(source);

        // Assert
        var tree = CSharpSyntaxTree.ParseText(result.TableSource);
        var tableClass = tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
            .First(c => c.Identifier.ValueText == "TOrdersTable" || c.Identifier.ValueText.EndsWith("Table"));
        var memberNames = new HashSet<string>();
        foreach (var member in tableClass.Members)
        {
            switch (member)
            {
                case MethodDeclarationSyntax m: memberNames.Add(m.Identifier.ValueText); break;
                case PropertyDeclarationSyntax p: memberNames.Add(p.Identifier.ValueText); break;
                case FieldDeclarationSyntax f: foreach (var v in f.Declaration.Variables) memberNames.Add(v.Identifier.ValueText); break;
                case ClassDeclarationSyntax c: memberNames.Add(c.Identifier.ValueText); break;
                case ConstructorDeclarationSyntax: break;
                case EventFieldDeclarationSyntax e: foreach (var v in e.Declaration.Variables) memberNames.Add(v.Identifier.ValueText); break;
                case TypeDeclarationSyntax t: memberNames.Add(t.Identifier.ValueText); break;
                case EnumDeclarationSyntax en: memberNames.Add(en.Identifier.ValueText); break;
                case DelegateDeclarationSyntax d: memberNames.Add(d.Identifier.ValueText); break;
                default: throw new InvalidOperationException($"Unhandled member kind {member.Kind()}");
            }
        }
        // The entity accessor property and class, and the index property, depend on the entity
        memberNames.ExceptWith(new[] { "Orders", "OrderAccessor", "StatusIndex", "StatusIndexIndex" });
        var unlisted = memberNames.Where(n => !TableGenerator.FixedTableMemberNames.Contains(n)).ToList();
        unlisted.Should().BeEmpty("FixedTableMemberNames must list every fixed member of the generated table class");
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
            .Select(t => t.GetText().ToString()));
        return (diagnostics, compilationErrors, tableSource);
    }
}
