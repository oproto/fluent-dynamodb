using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Oproto.FluentDynamoDb.SourceGenerator;
using Oproto.FluentDynamoDb.SourceGenerator.Analysis;
using Oproto.FluentDynamoDb.SourceGenerator.Models;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Analysis;

/// <summary>
/// GitHub issue #379: <c>DateTimeKind</c> and <c>Format</c> of <c>[DynamoDbAttribute]</c> are read as constants from the
/// semantic model, like the other arguments (issue #369). A named constant, a static import, a cast, a parenthesis, a
/// concatenation, an interpolated constant and a verbatim or raw string give the same declaration as the literal, and an
/// argument that is present but not a constant is reported with DYNDB159 instead of being treated as not written.
/// </summary>
[Trait("Category", "Unit")]
public class DateTimeAttributeArgumentTests
{
    private const string DefaultPk = @"[PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;";

    [Theory]
    [InlineData("DateTimeKind.Utc", DateTimeKind.Utc)]
    [InlineData("System.DateTimeKind.Utc", DateTimeKind.Utc)]
    [InlineData("Utc", DateTimeKind.Utc)]
    [InlineData("ConstKind", DateTimeKind.Utc)]
    [InlineData("C.ConstKind", DateTimeKind.Utc)]
    [InlineData("(System.DateTimeKind)1", DateTimeKind.Utc)]
    [InlineData("(DateTimeKind)UtcNumber", DateTimeKind.Utc)]
    [InlineData("(DateTimeKind.Utc)", DateTimeKind.Utc)]
    [InlineData("Local", DateTimeKind.Local)]
    [InlineData("(DateTimeKind)2", DateTimeKind.Local)]
    [InlineData("DateTimeKind.Unspecified", DateTimeKind.Unspecified)]
    [InlineData("(DateTimeKind)0", DateTimeKind.Unspecified)]
    [InlineData("default", DateTimeKind.Unspecified)]
    [InlineData("default(DateTimeKind)", DateTimeKind.Unspecified)]
    public void DateTimeKind_EverySpelling_IsRead(string expression, DateTimeKind expected)
    {
        var (model, analyzer) = Analyze($"[DynamoDbAttribute(\"ts\", DateTimeKind = {expression})] public System.DateTime Ts {{ get; set; }}");
        model.Should().NotBeNull(Describe(analyzer));
        model!.Properties.Single(p => p.PropertyName == "Ts").DateTimeKind.Should().Be(expected);
        analyzer.Diagnostics.Should().NotContain(d => d.Id == "DYNDB159");
    }

    [Theory]
    [InlineData("\"yyyy-MM-dd\"")]
    [InlineData("@\"yyyy-MM-dd\"")]
    [InlineData("\"\"\"yyyy-MM-dd\"\"\"")]
    [InlineData("DateFormat")]
    [InlineData("C.DateFormat")]
    [InlineData("(\"yyyy-MM-dd\")")]
    [InlineData("\"yyyy\" + \"-MM-dd\"")]
    [InlineData("Year + Rest")]
    [InlineData("$\"{Year}-MM-dd\"")]
    public void Format_EverySpelling_IsRead(string expression)
    {
        var (model, analyzer) = Analyze($"[DynamoDbAttribute(\"ts\", Format = {expression})] public System.DateTime Ts {{ get; set; }}");
        model.Should().NotBeNull(Describe(analyzer));
        model!.Properties.Single(p => p.PropertyName == "Ts").Format.Should().Be("yyyy-MM-dd");
        analyzer.Diagnostics.Should().NotContain(d => d.Id == "DYNDB159");
    }

    [Fact]
    public void NotWritten_IsNotDeclared()
    {
        var (model, analyzer) = Analyze("[DynamoDbAttribute(\"ts\")] public System.DateTime Ts { get; set; }");
        var ts = model!.Properties.Single(p => p.PropertyName == "Ts");
        ts.DateTimeKind.Should().BeNull();
        ts.Format.Should().BeNull();
        analyzer.Diagnostics.Should().NotContain(d => d.Id == "DYNDB159");
    }

    // Before 1.2 the null and default literals were read as the format text "null" and "default" (Token.ValueText).
    [Theory]
    [InlineData("null")]
    [InlineData("default")]
    public void FormatNull_IsTheDefaultAndNotReported(string literal)
    {
        var (model, analyzer) = Analyze($"[DynamoDbAttribute(\"ts\", Format = {literal})] public System.DateTime Ts {{ get; set; }}");
        model!.Properties.Single(p => p.PropertyName == "Ts").Format.Should().BeNull();
        analyzer.Diagnostics.Should().NotContain(d => d.Id == "DYNDB159");
    }

    [Theory]
    [InlineData("DateTimeKind = NotConstKind", "DateTimeKind")]
    [InlineData("DateTimeKind = (DateTimeKind)99", "DateTimeKind")]
    [InlineData("DateTimeKind = Missing.Kind", "DateTimeKind")]
    [InlineData("Format = NotConst", "Format")]
    [InlineData("Format = Missing.Format", "Format")]
    [InlineData("Format = 42", "Format")]
    public void ArgumentThatIsNotAReadableConstant_ReportsDyndb159(string argument, string name)
    {
        var (model, analyzer) = Analyze($"[DynamoDbAttribute(\"ts\", {argument})] public System.DateTime Ts {{ get; set; }}");
        var diagnostics = analyzer.Diagnostics.Where(d => d.Id == "DYNDB159").ToArray();
        diagnostics.Should().ContainSingle(Describe(analyzer));
        diagnostics[0].Severity.Should().Be(DiagnosticSeverity.Warning);
        diagnostics[0].GetMessage().Should().Contain($"'{name}'").And.Contain("[DynamoDbAttribute]");
        var ts = model!.Properties.Single(p => p.PropertyName == "Ts");
        ts.DateTimeKind.Should().BeNull();
        ts.Format.Should().BeNull();
    }

    [Fact]
    public void Generator_StaticImportAndConstants_ApplyKindAndFormat()
    {
        var result = RunGenerator(@"
using System;
using static System.DateTimeKind;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    public static class F { public const string Day = ""yyyy-MM-dd""; public const DateTimeKind K = DateTimeKind.Utc; }
    [DynamoDbTable(""events"")]
    public partial class Event
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;
        [DynamoDbAttribute(""a"", DateTimeKind = Utc)] public DateTime A { get; set; }
        [DynamoDbAttribute(""b"", DateTimeKind = F.K, Format = F.Day)] public DateTime B { get; set; }
        [DynamoDbAttribute(""c"", Format = F.Day)] public DateTime C { get; set; }
    }
}");
        result.CompilationErrors.Should().BeEmpty();
        result.GeneratorDiagnostics.Should().NotContain(d => d.Id == "DYNDB159");
        result.AllSource.Should().Contain(".A.ToUniversalTime().ToString(\"O\"");
        result.AllSource.Should().Contain(".B.ToUniversalTime().ToString(\"yyyy-MM-dd\"");
        result.AllSource.Should().Contain(".C.ToString(\"yyyy-MM-dd\"");
    }

    [Fact]
    public void Generator_UnreadableArgument_ReportsDyndb159WithoutErrorsInGeneratedCode()
    {
        var result = RunGenerator(@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    public static class F { public static readonly string Day = ""yyyy-MM-dd""; }
    [DynamoDbTable(""events"")]
    public partial class Event
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk { get; set; } = string.Empty;
        [DynamoDbAttribute(""a"", Format = F.Day)] public DateTime A { get; set; }
    }
}");
        result.GeneratorDiagnostics.Should().Contain(d => d.Id == "DYNDB159");
        result.CompilationErrors.Where(e => e.Location.SourceTree?.FilePath.Contains(".g.cs") == true).Should().BeEmpty();
    }

    // Format is read for every property type, so a constant on a type that takes no format is the same build error as a
    // literal (before 1.2 the constant was ignored and the entity compiled).
    [Theory]
    [InlineData("string", "X", "DYNDB145")]
    [InlineData("System.Guid", "N", "DYNDB145")]
    [InlineData("bool", "X", "DYNDB145")]
    [InlineData("byte[]", "X", "DYNDB145")]
    [InlineData("char", "X", "DYNDB128")]
    [InlineData("System.TimeSpan", "c", "DYNDB128")]
    [InlineData("System.DayOfWeek", "X", "DYNDB138")]
    public void ConstantFormat_OnATypeWithoutAFormat_IsTheSameBuildErrorAsALiteral(string type, string format, string id)
    {
        string Source(string formatExpression) => $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{{
    public static class F {{ public const string Text = ""{format}""; }}
    [DynamoDbTable(""holders"")]
    public partial class Holder
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""v"", Format = {formatExpression})] public {type} V {{ get; set; }}
    }}
}}";
        var viaLiteral = RunGenerator(Source($"\"{format}\""));
        var viaConstant = RunGenerator(Source("F.Text"));
        viaLiteral.GeneratorDiagnostics.Select(d => d.Id).Should().Contain(id);
        viaConstant.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.Id).Should().Equal(new[] { id });
        viaConstant.CompilationErrors.Where(e => e.Location.SourceTree?.FilePath.Contains(".g.cs") == true).Should().BeEmpty();
    }
    // A constant Format on a type that takes one is applied like the literal (number, enum D, DateTimeOffset, DateOnly, TimeOnly).
    [Theory]
    [InlineData("decimal", "F2")]
    [InlineData("int", "D5")]
    [InlineData("System.DayOfWeek", "D")]
    [InlineData("System.DateTimeOffset", "yyyy-MM-dd")]
    [InlineData("System.DateOnly", "MM/dd/yyyy")]
    [InlineData("System.TimeOnly", "HH:mm")]
    public void ConstantFormat_OnATypeThatTakesAFormat_IsReadLikeTheLiteral(string type, string format)
    {
        var (model, analyzer) = Analyze($"[DynamoDbAttribute(\"v\", Format = C.DateFormat)] public {type} V {{ get; set; }}", format);
        model.Should().NotBeNull(Describe(analyzer));
        model!.Properties.Single(p => p.PropertyName == "V").Format.Should().Be(format);
        analyzer.Diagnostics.Should().NotContain(d => d.Id == "DYNDB159");
    }
    // ---- Helpers ----------------------------------------------------------------------------------------------
    private static string Describe(EntityAnalyzer analyzer) =>
        string.Join("; ", analyzer.Diagnostics.Select(d => $"{d.Id}: {d.GetMessage()}"));

    private static (EntityModel? Model, EntityAnalyzer Analyzer) Analyze(string members, string dateFormat = "yyyy-MM-dd")
    {
        var source = $@"
using System;
using Oproto.FluentDynamoDb.Attributes;
using static System.DateTimeKind;
using static TestNamespace.C;
namespace TestNamespace
{{
    public static class C
    {{
        public const DateTimeKind ConstKind = DateTimeKind.Utc;
        public const int UtcNumber = 1;
        public const string DateFormat = ""{dateFormat}"";
        public const string Year = ""yyyy"";
        public const string Rest = ""-MM-dd"";
        public static readonly DateTimeKind NotConstKind = DateTimeKind.Utc;
        public static readonly string NotConst = ""yyyy-MM-dd"";
    }}
    [DynamoDbTable(""e"")]
    public partial class E
    {{
        {DefaultPk}
        {members}
    }}
}}";
        var syntaxTree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest));
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            new[] { syntaxTree },
            TestHelpers.DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var semanticModel = compilation.GetSemanticModel(syntaxTree);
        var classDecl = syntaxTree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "E");
        var analyzer = new EntityAnalyzer();
        var model = analyzer.AnalyzeEntity(classDecl, semanticModel);
        return (model, analyzer);
    }

    private sealed record GeneratorRun(ImmutableArray<Diagnostic> GeneratorDiagnostics, Diagnostic[] CompilationErrors, string AllSource);

    private static GeneratorRun RunGenerator(string source)
    {
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            new[]
            {
                CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest)),
                CSharpSyntaxTree.ParseText("[assembly: Oproto.FluentDynamoDb.Attributes.FluentDynamoDbSchemaVersion(1, 0)]")
            },
            TestHelpers.DynamicCompilationHelper.GetFluentDynamoDbReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary).WithNullableContextOptions(NullableContextOptions.Enable));
        var driver = CSharpGeneratorDriver.Create(new DynamoDbSourceGenerator());
        var driverResult = driver.RunGeneratorsAndUpdateCompilation(compilation, out var outputCompilation, out var diagnostics);
        var trees = driverResult.GetRunResult().GeneratedTrees;
        return new GeneratorRun(
            diagnostics,
            outputCompilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray(),
            string.Join("\n", trees.Select(t => t.GetText().ToString())));
    }
}
