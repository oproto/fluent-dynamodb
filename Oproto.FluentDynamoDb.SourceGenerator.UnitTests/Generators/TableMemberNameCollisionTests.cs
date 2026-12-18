using Oproto.FluentDynamoDb.SourceGenerator.Generators;
using static Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators.ProjectionSharedEmitterTestSupport;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issue #368: an entity accessor property or an index property that has the name of a member that the generated
/// table class always declares (<c>Options</c>, <c>Name</c>, <c>Query</c>, ...) gave <c>CS0102</c> in the generated
/// table file. The generator now reports DYNDB146 on the entity or the index, naming the property, and generates no table
/// class for the table. The entity classes are still generated.
/// </summary>
[Trait("Category", "Unit")]
public class TableMemberNameCollisionTests
{
    private static string EntitySource(string ns, string accessorAttribute, string className = "Widget", string extraMembers = "") => $@"
using Oproto.FluentDynamoDb.Attributes;
namespace {ns}
{{
    public partial class WidgetsTable {{ }}
    [DynamoDbTable(typeof(WidgetsTable))]
    {accessorAttribute}
    public partial class {className}
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        {extraMembers}
    }}
}}";
    private static IEnumerable<Diagnostic> Errors(IEnumerable<Diagnostic> diagnostics) =>
        diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error);
    private static bool GeneratesTheTableClass(IReadOnlyList<string> generated) =>
        generated.Any(g => g.Contains("partial class WidgetsTable"));
    private static readonly string[] FluentResultsNames = { "QueryAsyncResult", "GetAsyncResult", "PutAsyncResult", "DeleteAsyncResult" };
    // The members that every table class declares
    public static TheoryData<string> FixedNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in TableGenerator.FixedTableMemberNames.Except(FluentResultsNames).OrderBy(n => n, StringComparer.Ordinal))
        {
            data.Add(name);
        }
        return data;
    }
    public static TheoryData<string> FluentResultsMemberNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in FluentResultsNames)
        {
            data.Add(name);
        }
        return data;
    }
    [Theory]
    [MemberData(nameof(FluentResultsMemberNames))]
    public void AccessorNamedLikeAFluentResultsMember_IsNotReported_WithoutFluentResults(string name)
    {
        // The ...AsyncResult methods exist only for an entity with [UseFluentResults]: the name is free otherwise (as before)
        var (generated, diagnostics) = Generate(EntitySource(NextNamespace("Tbl368r"), $"[GenerateEntityProperty(Name = \"{name}\")]"));
        Errors(diagnostics).Select(d => d.ToString()).Should().BeEmpty();
        GeneratesTheTableClass(generated).Should().BeTrue();
    }
    [Theory]
    [MemberData(nameof(FluentResultsMemberNames))]
    public void AccessorNamedLikeAFluentResultsMember_IsReported_WithFluentResults(string name)
    {
        var (generated, diagnostics) = Generate(EntitySource(NextNamespace("Tbl368s"), $"[UseFluentResults] [GenerateEntityProperty(Name = \"{name}\")]"));
        Errors(diagnostics).Where(d => d.Id == "DYNDB146").Should().ContainSingle().Which.GetMessage().Should().Contain($"'{name}'");
        GeneratesTheTableClass(generated).Should().BeFalse();
    }
    [Theory]
    [MemberData(nameof(FixedNames))]
    public void AccessorNamedLikeAFixedMember_IsReported_AndNoTableClassIsGenerated(string name)
    {
        var (generated, diagnostics) = Generate(EntitySource(NextNamespace("Tbl368"), $"[GenerateEntityProperty(Name = \"{name}\")]"));
        var error = Errors(diagnostics).Should().ContainSingle($"'{name}' is one error and no CS0102 follows").Subject;
        error.Id.Should().Be("DYNDB146");
        var message = error.GetMessage();
        message.Should().Contain($"'{name}'").And.Contain("'Widget'").And.Contain("GenerateEntityProperty");
        GeneratesTheTableClass(generated).Should().BeFalse("the table class of an invalid shape is not generated");
        generated.Should().Contain(g => g.Contains("partial class Widget") && g.Contains("ToDynamoDb"), "the entity itself is generated");
    }
    [Fact]
    public void PluralizedEntityNameEqualToAFixedMember_IsReported()
    {
        // An entity named Option has the default accessor name Options, the issue's example
        var (generated, diagnostics) = Generate(EntitySource(NextNamespace("Tbl368p"), "", className: "Option"));
        var error = Errors(diagnostics).Should().ContainSingle().Subject;
        error.Id.Should().Be("DYNDB146");
        error.GetMessage().Should().Contain("'Options'").And.Contain("'Option'").And.Contain("GenerateEntityProperty(Name");
        GeneratesTheTableClass(generated).Should().BeFalse();
    }
    [Fact]
    public void ReportedLocation_IsTheGenerateEntityPropertyAttribute_WhenTheNameComesFromIt()
    {
        var source = EntitySource(NextNamespace("Tbl368l"), "[GenerateEntityProperty(Name = \"Options\")]");
        var (_, diagnostics) = Generate(source);
        var error = Errors(diagnostics).Single();
        var text = error.Location.SourceTree!.GetText().ToString(error.Location.SourceSpan);
        text.Should().Contain("GenerateEntityProperty");
    }
    [Fact]
    public void AccessorWithGenerateFalse_NamedLikeAFixedMember_IsNotReported()
    {
        // The accessor of Option is not generated, so its name Options collides with nothing. The default entity keeps
        // its accessor (Generate = false on a default entity is a separate defect: its table-level methods call the accessor)
        var source = $@"
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Tbl368g")}
{{
    public partial class WidgetsTable {{ }}
    [DynamoDbTable(typeof(WidgetsTable), IsDefault = true)]
    public partial class Widget
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
    }}
    [DynamoDbTable(typeof(WidgetsTable))]
    [GenerateEntityProperty(Generate = false)]
    public partial class Option
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
    }}
}}";
        var (generated, diagnostics) = Generate(source);
        Errors(diagnostics).Select(d => d.ToString()).Should().BeEmpty();
        GeneratesTheTableClass(generated).Should().BeTrue();
    }
    [Fact]
    public void AccessorWithAnotherName_FixesTheCollision()
    {
        var (generated, diagnostics) = Generate(EntitySource(NextNamespace("Tbl368f"), "[GenerateEntityProperty(Name = \"OptionItems\")]", className: "Option"));
        Errors(diagnostics).Select(d => d.ToString()).Should().BeEmpty();
        GeneratesTheTableClass(generated).Should().BeTrue();
    }
    [Theory]
    [InlineData("[GsiPartitionKey(\"status-index\", Name = \"Options\")]")]
    [InlineData("[GsiPartitionKey(\"status-index\", Name = \"Name\")]")]
    [InlineData("[GsiPartitionKey(\"status-index\", Name = \"Query\")]")]
    [InlineData("[GsiPartitionKey(\"options\")]")]
    [InlineData("[GsiPartitionKey(\"query\")]")]
    [InlineData("[GsiPartitionKey(\"logger\")]")]
    public void IndexPropertyNamedLikeAFixedMember_IsReported_AndNoTableClassIsGenerated(string attribute)
    {
        var (generated, diagnostics) = Generate(EntitySource(NextNamespace("Tbl368i"), "", extraMembers: attribute + " [DynamoDbAttribute(\"status\")] public string Status { get; set; } = string.Empty;"));
        var error = Errors(diagnostics).Should().ContainSingle().Subject;
        error.Id.Should().Be("DYNDB146");
        error.GetMessage().Should().Contain("index").And.Contain("Name =");
        GeneratesTheTableClass(generated).Should().BeFalse();
        generated.Should().Contain(g => g.Contains("partial class Widget") && g.Contains("ToDynamoDb"));
    }
    [Fact]
    public void IndexWithAnotherName_IsNotReported()
    {
        var (generated, diagnostics) = Generate(EntitySource(NextNamespace("Tbl368j"), "",
            extraMembers: "[GsiPartitionKey(\"status-index\", Name = \"StatusIndex\")] [DynamoDbAttribute(\"status\")] public string Status { get; set; } = string.Empty;"));
        Errors(diagnostics).Select(d => d.ToString()).Should().BeEmpty();
        GeneratesTheTableClass(generated).Should().BeTrue();
    }
    [Fact]
    public void TwoEntitiesWithTheSameAccessorName_AreReported()
    {
        var source = $@"
using Oproto.FluentDynamoDb.Attributes;
namespace {NextNamespace("Tbl368d")}
{{
    public partial class WidgetsTable {{ }}
    [DynamoDbTable(typeof(WidgetsTable), IsDefault = true)]
    [GenerateEntityProperty(Name = ""Things"")]
    public partial class Widget
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
    }}
    [DynamoDbTable(typeof(WidgetsTable))]
    [GenerateEntityProperty(Name = ""Things"")]
    public partial class Gadget
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
    }}
}}";
        var (generated, diagnostics) = Generate(source);
        var error = Errors(diagnostics).Where(d => d.Id == "DYNDB146").Should().ContainSingle().Subject;
        error.GetMessage().Should().Contain("'Things'");
        Errors(diagnostics).Select(d => d.Id).Should().NotContain(id => id.StartsWith("CS", StringComparison.Ordinal), "no CS0102 follows");
        GeneratesTheTableClass(generated).Should().BeFalse();
    }
    [Fact]
    public void IndexNamedLikeAnEntityAccessor_IsReported()
    {
        var (generated, diagnostics) = Generate(EntitySource(NextNamespace("Tbl368a"), "[GenerateEntityProperty(Name = \"Statuses\")]",
            extraMembers: "[GsiPartitionKey(\"status-index\", Name = \"Statuses\")] [DynamoDbAttribute(\"status\")] public string Status { get; set; } = string.Empty;"));
        Errors(diagnostics).Where(d => d.Id == "DYNDB146").Should().ContainSingle().Which.GetMessage().Should().Contain("'Statuses'");
        Errors(diagnostics).Select(d => d.Id).Should().NotContain(id => id.StartsWith("CS", StringComparison.Ordinal));
        GeneratesTheTableClass(generated).Should().BeFalse();
    }
    [Fact]
    public void EntitiesWithoutACollision_GenerateTheTableClass_AsBefore()
    {
        var (generated, diagnostics) = Generate(EntitySource(NextNamespace("Tbl368ok"), ""));
        Errors(diagnostics).Select(d => d.ToString()).Should().BeEmpty();
        GeneratesTheTableClass(generated).Should().BeTrue();
    }
}
