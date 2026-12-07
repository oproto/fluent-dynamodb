using AwesomeAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Oproto.FluentDynamoDb.SourceGenerator.Diagnostics;
using Oproto.FluentDynamoDb.SourceGenerator.UnitTests.TestHelpers;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Diagnostics;

/// <summary>
/// Runs the real generator on entities whose index attributes set <c>ProjectedProperties</c> (GitHub issue #300),
/// and on <c>[UseProjection]</c> with a missing or invalid type (PROJ005, issue #301).
/// </summary>
[Trait("Category", "Integration")]
public class IndexProjectedPropertiesTests
{
    private const string Header = @"
using Oproto.FluentDynamoDb.Attributes;
using Oproto.FluentDynamoDb.Metadata;
[assembly: FluentDynamoDbSchemaVersion(1, 0)]
namespace TestNamespace
{
";

    private const string Footer = "\n}";

    private static string Entity(string indexProperties, string extraMembers = "") => Header + $@"
    [DynamoDbTable(""orders"")]
    public partial class Order
    {{
        [PartitionKey]
        [DynamoDbAttribute(""pk"")]
        public string Pk {{ get; set; }} = string.Empty;
        [SortKey]
        [DynamoDbAttribute(""sk"")]
        public string Sk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""total"")]
        public decimal Total {{ get; set; }}
        [DynamoDbAttribute(""cust_name"")]
        public string CustomerName {{ get; set; }} = string.Empty;
{indexProperties}
{extraMembers}
    }}
" + Footer;

    private const string StatusIndexInclude = @"
        [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.Include, ProjectedProperties = new[] { nameof(Total), nameof(CustomerName) })]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;";

    [Fact]
    public void GsiPartitionKey_IncludeWithProjectedProperties_IsResolved_AndEmitsAttributeNames()
    {
        var result = Run(Entity(StatusIndexInclude));

        result.GeneratorDiagnostics.Select(d => d.Id).Should().NotContain("FDDB070");
        result.GeneratorDiagnostics.Where(d => d.Id.StartsWith("DYNDB14")).Should().BeEmpty();
        result.CompilationErrors.Should().BeEmpty(Format(result.CompilationErrors));
        // The metadata carries the DynamoDB attribute names, which table creation uses as NonKeyAttributes
        result.EntityCode.Should().Contain("ProjectedProperties = new[] { \"total\", \"cust_name\" }");
        result.EntityCode.Should().Contain("ProjectionType = Oproto.FluentDynamoDb.Metadata.ProjectionType.Include");
    }

    [Fact]
    public void ProjectedProperties_AcceptsStringLiteralsAndCollectionExpression()
    {
        var literals = Run(Entity(@"
        [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.Include, ProjectedProperties = new string[] { ""Total"" })]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;"));
        var collection = Run(Entity(@"
        [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.Include, ProjectedProperties = [""Total""])]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;"));

        foreach (var result in new[] { literals, collection })
        {
            result.GeneratorDiagnostics.Select(d => d.Id).Should().NotContain("FDDB070");
            result.CompilationErrors.Should().BeEmpty(Format(result.CompilationErrors));
            result.EntityCode.Should().Contain("ProjectedProperties = new[] { \"total\" }");
        }
    }

    [Fact]
    public void GsiSortKey_ProjectedProperties_IsTheFallback_WhenPartitionKeyHasNone()
    {
        var result = Run(Entity(@"
        [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.Include)]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;
        [GsiSortKey(""status-index"", ProjectedProperties = new[] { nameof(CustomerName) })]
        [DynamoDbAttribute(""created"")]
        public string Created { get; set; } = string.Empty;"));

        result.GeneratorDiagnostics.Select(d => d.Id).Should().NotContain("FDDB070").And.NotContain("DYNDB143");
        result.EntityCode.Should().Contain("ProjectedProperties = new[] { \"cust_name\" }");
    }

    [Fact]
    public void PartitionKeyList_Wins_AndADifferentSortKeyList_IsDYNDB143()
    {
        var result = Run(Entity(@"
        [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.Include, ProjectedProperties = new[] { nameof(Total) })]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;
        [GsiSortKey(""status-index"", ProjectedProperties = new[] { nameof(CustomerName) })]
        [DynamoDbAttribute(""created"")]
        public string Created { get; set; } = string.Empty;"));

        var conflict = result.GeneratorDiagnostics.Where(d => d.Id == "DYNDB143").Should().ContainSingle().Subject;
        conflict.Severity.Should().Be(DiagnosticSeverity.Warning);
        conflict.GetMessage().Should().Contain("status-index").And.Contain("Total").And.Contain("CustomerName");
        result.EntityCode.Should().Contain("ProjectedProperties = new[] { \"total\" }");
        result.EntityCode.Should().NotContain("\"cust_name\" }");
    }

    [Fact]
    public void EqualLists_InAnotherOrder_AreNotAConflict()
    {
        var result = Run(Entity(@"
        [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.Include, ProjectedProperties = new[] { nameof(Total), nameof(CustomerName) })]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;
        [GsiSortKey(""status-index"", ProjectedProperties = new[] { nameof(CustomerName), nameof(Total) })]
        [DynamoDbAttribute(""created"")]
        public string Created { get; set; } = string.Empty;"));

        result.GeneratorDiagnostics.Select(d => d.Id).Should().NotContain("DYNDB143");
    }

    [Fact]
    public void LsiSortKey_IncludeWithProjectedProperties_IsResolved()
    {
        var result = Run(Entity(@"
        [LsiSortKey(""created-index"", ProjectionType = ProjectionType.Include, ProjectedProperties = new[] { nameof(CustomerName) })]
        [DynamoDbAttribute(""created_at"")]
        public string CreatedAt { get; set; } = string.Empty;"));

        result.GeneratorDiagnostics.Select(d => d.Id).Should().NotContain("FDDB070");
        result.CompilationErrors.Should().BeEmpty(Format(result.CompilationErrors));
        result.EntityCode.Should().Contain("ProjectedProperties = new[] { \"cust_name\" }");
    }

    [Fact]
    public void UnknownProperty_IsDYNDB142_NamesTheProperty_AndGeneratesNoEntityCode()
    {
        var result = Run(Entity(@"
        [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.Include, ProjectedProperties = new[] { ""Totl"" })]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;"));

        var diagnostic = result.GeneratorDiagnostics.Where(d => d.Id == "DYNDB142").Should().ContainSingle().Subject;
        diagnostic.Severity.Should().Be(DiagnosticSeverity.Error);
        diagnostic.GetMessage().Should().Contain("'Totl'").And.Contain("status-index").And.Contain("Order");
        result.EntityCode.Should().BeEmpty();
    }

    [Fact]
    public void PropertyThatIsNotStored_IsDYNDB142()
    {
        var result = Run(Entity(@"
        [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.Include, ProjectedProperties = new[] { nameof(Note) })]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;", "        public string Note { get; set; } = string.Empty;"));

        result.GeneratorDiagnostics.Any(d => d.Id == "DYNDB142" && Msg(d).Contains("'Note'")).Should().BeTrue();
    }

    [Fact]
    public void UnknownProperty_OnTheLosingSortKeyAttribute_IsStillReported()
    {
        var result = Run(Entity(@"
        [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.Include, ProjectedProperties = new[] { nameof(Total) })]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;
        [GsiSortKey(""status-index"", ProjectedProperties = new[] { ""Nope"" })]
        [DynamoDbAttribute(""created"")]
        public string Created { get; set; } = string.Empty;"));

        result.GeneratorDiagnostics.Any(d => d.Id == "DYNDB142" && Msg(d).Contains("'Nope'")).Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData(", ProjectionType = ProjectionType.KeysOnly")]
    public void ProjectedProperties_OnAnIndexThatIsNotInclude_IsDYNDB144_AndEmitsNoNonKeyAttributes(string projectionType)
    {
        var result = Run(Entity($@"
        [GsiPartitionKey(""status-index"", ProjectedProperties = new[] {{ nameof(Total) }}{projectionType})]
        [DynamoDbAttribute(""status"")]
        public string Status {{ get; set; }} = string.Empty;"));

        var diagnostic = result.GeneratorDiagnostics.Where(d => d.Id == "DYNDB144").Should().ContainSingle().Subject;
        diagnostic.Severity.Should().Be(DiagnosticSeverity.Warning);
        result.EntityCode.Should().NotContain("ProjectedProperties = new[] { \"total\"");
    }

    [Fact]
    public void KeyProperties_AreNotProjectedTwice_AndAKeyOnlyList_IsFDDB070()
    {
        var withExtra = Run(Entity(@"
        [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.Include, ProjectedProperties = new[] { nameof(Pk), nameof(Status), nameof(Total), nameof(Total) })]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;"));
        var onlyKeys = Run(Entity(@"
        [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.Include, ProjectedProperties = new[] { nameof(Pk), nameof(Status) })]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;"));

        withExtra.GeneratorDiagnostics.Select(d => d.Id).Should().NotContain("FDDB070");
        withExtra.EntityCode.Should().Contain("ProjectedProperties = new[] { \"total\" }");
        onlyKeys.GeneratorDiagnostics.Select(d => d.Id).Should().Contain("FDDB070");
    }

    [Fact]
    public void IncludeWithoutProjectedProperties_StillReportsFDDB070()
    {
        var result = Run(Entity(@"
        [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.Include)]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;"));

        result.GeneratorDiagnostics.Select(d => d.Id).Should().Contain("FDDB070");
    }

    [Fact]
    public void IncludeIndexWithProjectedProperties_QueriesWithTheEntity()
    {
        var source = Entity(StatusIndexInclude).Replace(Footer,
            @"
    public static class Usage
    {
        public static void Run(OrdersTable table)
        {
            _ = table.StatusIndex.Query(x => x.Status == ""open"");
        }
    }" + Footer);

        var result = Run(source);

        result.CompilationErrors.Should().BeEmpty(Format(result.CompilationErrors));
    }

    [Fact]
    public void IncludeIndexWithProjectedProperties_OfAMultiEntityTable_IsAPlainIndex()
    {
        var source = Header + @"
    [DynamoDbTable(""orders"", IsDefault = true)]
    public partial class Order
    {
        [PartitionKey(Prefix = ""ORDER"")]
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;
        [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.Include, ProjectedProperties = new[] { nameof(Total) })]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;
        [DynamoDbAttribute(""total"")]
        public decimal Total { get; set; }
    }
    [DynamoDbTable(""orders"")]
    public partial class Note
    {
        [PartitionKey(Prefix = ""NOTE"")]
        [DynamoDbAttribute(""pk"")]
        public string Pk { get; set; } = string.Empty;
    }" + Footer;

        var result = Run(source);

        result.GeneratorDiagnostics.Select(d => d.Id).Should().NotContain("FDDB070");
        result.CompilationErrors.Should().BeEmpty(Format(result.CompilationErrors));
        // Listing the projected properties does not turn the index into a typed index class
        result.TableCode.Should().Contain("public DynamoDbIndex StatusIndex => new DynamoDbIndex(this, \"status-index\");");
        result.TableCode.Should().NotContain("class StatusIndexIndex");
        result.EntityCode.Should().Contain("ProjectedProperties = new[] { \"total\" }");
    }

    #region PROJ005

    [Fact]
    public void UseProjection_OfAMissingType_IsPROJ005()
    {
        var result = Run(Entity(@"
        [GsiPartitionKey(""status-index"")]
        [UseProjection(typeof(MissingSummary))]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;"));

        var diagnostic = result.GeneratorDiagnostics.Where(d => d.Id == "PROJ005").Should().ContainSingle().Subject;
        diagnostic.Severity.Should().Be(DiagnosticSeverity.Error);
        diagnostic.GetMessage().Should().Contain("status-index").And.Contain("MissingSummary");
    }

    [Fact]
    public void UseProjection_OfAClassThatIsNotAProjection_IsPROJ005()
    {
        var result = Run(Entity(@"
        [GsiPartitionKey(""status-index"")]
        [UseProjection(typeof(PlainSummary))]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;").Replace(Footer, @"
    public class PlainSummary { public string Pk { get; set; } = string.Empty; }" + Footer));

        result.GeneratorDiagnostics.Any(d => d.Id == "PROJ005" && Msg(d).Contains("PlainSummary")).Should().BeTrue();
    }

    [Fact]
    public void UseProjection_OfAProjection_IsNotReported()
    {
        var result = Run(Entity(@"
        [GsiPartitionKey(""status-index"")]
        [UseProjection(typeof(OrderSummary))]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;").Replace(Footer, @"
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary { public string Pk { get; set; } = string.Empty; public string Status { get; set; } = string.Empty; }" + Footer));

        result.GeneratorDiagnostics.Select(d => d.Id).Should().NotContain("PROJ005");
        result.CompilationErrors.Should().BeEmpty(Format(result.CompilationErrors));
    }

    #endregion

    #region FDDB072 and removed descriptors

    [Fact]
    public void KeysOnlyWithUseProjection_StillGeneratesTheKeysOnlyRecord_AsTheDescriptionSays()
    {
        var result = Run(Entity(@"
        [GsiPartitionKey(""status-index"", ProjectionType = ProjectionType.KeysOnly)]
        [UseProjection(typeof(OrderSummary))]
        [DynamoDbAttribute(""status"")]
        public string Status { get; set; } = string.Empty;").Replace(Footer, @"
    [DynamoDbProjection(typeof(Order))]
    public partial class OrderSummary { public string Pk { get; set; } = string.Empty; public string Status { get; set; } = string.Empty; }" + Footer));

        result.GeneratorDiagnostics.Select(d => d.Id).Should().Contain("FDDB072");
        result.TableCode.Should().Contain("record StatusIndexKeysProjection");
        DiagnosticDescriptors.KeysOnlyWithUseProjection.Description.ToString()
            .Should().Contain("is still generated").And.NotContain("will not be generated");
        DiagnosticDescriptors.KeysOnlyWithUseProjection.MessageFormat.ToString()
            .Should().Contain("is still generated").And.NotContain("will not be used");
    }

    [Fact]
    public void NeverReportedDescriptors_AreRemoved()
    {
        var ids = typeof(DiagnosticDescriptors).GetFields()
            .Where(f => f.FieldType == typeof(DiagnosticDescriptor))
            .Select(f => ((DiagnosticDescriptor)f.GetValue(null)!).Id)
            .ToList();

        ids.Should().NotContain("PROJ006").And.NotContain("FDDB062");
        ids.Should().Contain(new[] { "PROJ005", "DYNDB142", "DYNDB143", "DYNDB144" });
    }

    #endregion

    private sealed record RunResult(
        IReadOnlyList<Diagnostic> GeneratorDiagnostics,
        IReadOnlyList<Diagnostic> CompilationErrors,
        string EntityCode,
        string TableCode);

    private static RunResult Run(string source)
    {
        var compilation = CSharpCompilation.Create(
            $"IndexProjectedPropertiesTest_{Guid.NewGuid():N}",
            new[] { CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest)) },
            DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
                .WithNullableContextOptions(NullableContextOptions.Enable));

        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);

        var errors = output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToList();
        var generated = output.SyntaxTrees.Skip(1).Select(t => t.ToString()).ToList();
        return new RunResult(
            generatorDiagnostics,
            errors,
            string.Join("\n", generated.Where(g => !g.Contains("class OrdersTable"))),
            string.Join("\n", generated.Where(g => g.Contains("class OrdersTable"))));
    }

    private static string Msg(Diagnostic d) => d.GetMessage(null);

    private static string Format(IEnumerable<Diagnostic> errors) =>
        string.Join(", ", errors.Select(e => $"{e.Id}: {Msg(e)}"));
}
