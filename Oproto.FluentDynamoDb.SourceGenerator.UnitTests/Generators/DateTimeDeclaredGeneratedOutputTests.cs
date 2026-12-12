using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;
/// <summary>
/// GitHub issue #330, PR 3: the <c>Declared</c> mode emits nothing. An entity with every problem that the rules report generates
/// the same files, with the same text, in <c>Lenient</c>, <c>Declared</c> and <c>Strict</c>; the build messages are the only
/// difference. <c>Lenient</c> reports none of the new diagnostics. A backslash pattern (#383) builds and is classified.
/// </summary>
[Trait("Category", "Unit")]
public class DateTimeDeclaredGeneratedOutputTests
{
    private static readonly Regex Timestamp = new(@"^(\s*///)?\s*(<para>)?(// )?Generated( on)?: \d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} UTC(</para>)?\s*$", RegexOptions.Multiline);
    private static readonly string[] NewIds =
    {
        "DYNDB148", "DYNDB149", "DYNDB150", "DYNDB151", "DYNDB152", "DYNDB153", "DYNDB154", "DYNDB155", "DYNDB158"
    };
    // Every rule has a site: C1 (property, nullable, encrypted, key), C2 (list, map), C3, C5 (Separator and Format), C6a, C6b, C7
    private static string Entity(string table, string property, string nested) => $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{{
    [DynamoDbTable(""events""{table})]
    public partial class Event
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""Day"", ""Marker"", Separator = ""#"")]
        public string Pk {{ get; set; }} = string.Empty;
        [Extracted(""Pk"", 0, DateTimeKind = DateTimeKind.Local)] public DateTime Day {{ get; set; }}
        [Extracted(""Pk"", 1)] public string Marker {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] [Computed(""Local"", ""Marker2"", Format = ""L#{{0:u}}#{{1}}"")]
        public string Sk {{ get; set; }} = string.Empty;
        [Extracted(""Sk"", 1)] public string Marker2 {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""local"", DateTimeKind = DateTimeKind.Local{property})] public DateTime Local {{ get; set; }}
        [DynamoDbAttribute(""plain""{property})] public DateTime Plain {{ get; set; }}
        [DynamoDbAttribute(""u"", DateTimeKind = DateTimeKind.Local, Format = ""u""{property})] public DateTime FalseClaim {{ get; set; }}
        [DynamoDbAttribute(""d"", DateTimeKind = DateTimeKind.Local, Format = ""yyyy-MM-dd""{property})] public DateTime ZoneLoss {{ get; set; }}
        [DynamoDbAttribute(""n"")] public DateTime? Nullable {{ get; set; }}
        [DynamoDbAttribute(""dates"")] public List<DateTime> Dates {{ get; set; }} = new();
        [DynamoDbAttribute(""meta"")] public Dictionary<string, DateTime> Meta {{ get; set; }} = new();
        [Encrypted] [DynamoDbAttribute(""secret"")] public DateTime Secret {{ get; set; }}
        [TimeToLive] [DynamoDbAttribute(""ttl"")] public DateTime Ttl {{ get; set; }}
        [DynamoDbAttribute(""offset"", DateTimeKind = DateTimeKind.Utc)] public DateTimeOffset Offset {{ get; set; }}
        [DynamoDbMap] [DynamoDbAttribute(""inner"")] public Inner Inner {{ get; set; }} = new();
    }}
    [DynamoDbEntity{nested}]
    public partial class Inner
    {{
        [DynamoDbAttribute(""moment"")] public DateTime At {{ get; set; }}
        [DynamoDbAttribute(""when"", DateTimeKind = DateTimeKind.Local, Format = ""r"")] public DateTime When {{ get; set; }}
    }}
}}";
    private static string Setting(string mode) => $", DateTimeEnforcement = DateTimeEnforcement.{mode}";
    [Fact]
    public void Lenient_ReportsNoneOfTheNewDiagnostics()
    {
        var baseline = Generate(Entity("", "", ""));
        baseline.Errors.Should().BeEmpty(string.Join("\n", baseline.Errors));
        baseline.Diagnostics.Where(d => NewIds.Contains(d.Id)).Should().BeEmpty(string.Join("\n", baseline.Diagnostics.Select(d => d.Id)));
    }
    [Theory]
    [InlineData("Declared")]
    [InlineData("Strict")]
    public void TheMode_OnTheTable_DoesNotChangeTheGeneratedFiles(string mode) =>
        AssertSameAsBaseline(Entity(Setting(mode), "", ""));
    [Theory]
    [InlineData("Declared")]
    [InlineData("Strict")]
    public void TheMode_OnEveryProperty_DoesNotChangeTheGeneratedFiles(string mode) =>
        AssertSameAsBaseline(Entity("", Setting(mode), ""));
    [Theory]
    [InlineData("Declared")]
    [InlineData("Strict")]
    public void TheMode_OnTheNestedEntity_DoesNotChangeTheGeneratedFiles(string mode) =>
        AssertSameAsBaseline(Entity("", "", $"(DateTimeEnforcement = DateTimeEnforcement.{mode})"));
    [Fact]
    public void EveryModeAtOnce_DoesNotChangeTheGeneratedFiles() =>
        AssertSameAsBaseline(Entity(Setting("Declared"), Setting("Strict"), "(DateTimeEnforcement = DateTimeEnforcement.Declared)"));
    [Fact]
    public void Declared_ReportsTheRulesAsWarnings()
    {
        var declared = Generate(Entity(Setting("Declared"), "", "(DateTimeEnforcement = DateTimeEnforcement.Declared)"));
        declared.Errors.Should().BeEmpty(string.Join("\n", declared.Errors));
        var ids = declared.Diagnostics.Where(d => NewIds.Contains(d.Id)).Select(d => d.Id).ToList();
        ids.Should().Contain(new[] { "DYNDB148", "DYNDB150", "DYNDB152", "DYNDB154" });
        ids.Should().NotContain(new[] { "DYNDB149", "DYNDB151", "DYNDB153", "DYNDB158" });
        // No error reaches the build: the rules are warnings, so a Declared entity compiles
        declared.Diagnostics.Where(d => NewIds.Contains(d.Id)).Should().OnlyContain(d => d.Severity == DiagnosticSeverity.Warning);
    }
    [Fact]
    public void Strict_ReportsOnlyTheWarningsOfBothModes_InThisVersion()
    {
        var strict = Generate(Entity(Setting("Strict"), "", "(DateTimeEnforcement = DateTimeEnforcement.Strict)"));
        strict.Errors.Should().BeEmpty(string.Join("\n", strict.Errors));
        var ids = strict.Diagnostics.Where(d => NewIds.Contains(d.Id)).Select(d => d.Id).Distinct().OrderBy(x => x).ToList();
        // DYNDB154 (zone loss) and DYNDB155 (DateTimeKind on a DateTimeOffset) are warnings in both modes. DYNDB148, 150 and 152 are
        // Declared only, and their errors (149, 151, 153) are later pull requests
        ids.Should().Equal("DYNDB154", "DYNDB155");
    }
    // #383 (merged): a backslash in a Format or a key specifier builds, and the classifier reads it as the literal Z
    [Fact]
    public void ABackslashPattern_BuildsAndIsClassified_InAPropertyFormatAndAKeySpecifier()
    {
        const string source = @"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbTable(""events"", DateTimeEnforcement = DateTimeEnforcement.Declared)]
    public partial class Event
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(@""G#{Day:yyyy-MM-ddTHH:mm:ss\Z}#M#{Marker}"")]
        public string Pk { get; set; } = string.Empty;
        [Extracted(""Pk"", 0, DateTimeKind = DateTimeKind.Local)] public DateTime Day { get; set; }
        [Extracted(""Pk"", 1)] public string Marker { get; set; } = string.Empty;
        [DynamoDbAttribute(""stamp"", DateTimeKind = DateTimeKind.Unspecified, Format = ""yyyy-MM-ddTHH:mm:ss\\Z"")] public DateTime Stamp { get; set; }
    }
}";
        var result = Generate(source);
        result.Errors.Should().BeEmpty("no CS1009 and no other error: " + string.Join("\n", result.Errors));
        var findings = result.Diagnostics.Where(d => NewIds.Contains(d.Id)).ToList();
        findings.Select(d => d.Id).Should().Equal("DYNDB152", "DYNDB152");
        findings.Select(d => d.GetMessage()).Should().Contain(m => m.StartsWith("Property 'Stamp'") && m.Contains(@"the pattern 'yyyy-MM-ddTHH:mm:ss\Z' writes the zone word 'Z'"));
        findings.Select(d => d.GetMessage()).Should().Contain(m => m.StartsWith("Key component 'Day'") && m.Contains(@"the pattern 'yyyy-MM-ddTHH:mm:ss\Z' writes the zone word 'Z'"));
    }
    private static void AssertSameAsBaseline(string source)
    {
        var baseline = Generate(Entity("", "", ""));
        var variant = Generate(source);
        variant.Errors.Should().BeEmpty(string.Join("\n", variant.Errors));
        variant.Files.Keys.Should().BeEquivalentTo(baseline.Files.Keys);
        foreach (var (name, text) in baseline.Files)
        {
            variant.Files[name].Should().Be(text, $"generated file {name} must not depend on DateTimeEnforcement");
        }
        variant.Files.Values.Should().OnlyContain(text => !text.Contains("DateTimeEnforcement"));
    }
    private sealed record Result(Dictionary<string, string> Files, string[] Errors, Diagnostic[] Diagnostics);
    private static Result Generate(string source)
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
        var driverResult = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);
        var files = driverResult.GetRunResult().GeneratedTrees.ToDictionary(
            t => t.FilePath,
            t => Timestamp.Replace(t.GetText().ToString(), "<TIMESTAMP>"));
        var all = diagnostics.Concat(output.GetDiagnostics()).ToArray();
        var errors = all
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => $"{d.Id}: {d.GetMessage()} at {d.Location.GetLineSpan().Path}:{d.Location.GetLineSpan().StartLinePosition.Line}")
            .ToArray();
        return new Result(files, errors, all);
    }
}
