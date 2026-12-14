using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #330, PR 2: the <c>DateTimeEnforcement</c> setting is accepted and validated, and nothing consumes it. An entity
/// that sets <c>Lenient</c>, <c>Declared</c> or <c>Strict</c>, on the table, on a property, on a nested entity or on an
/// <c>[Extracted]</c> key component, generates exactly the files of the same entity without the setting: same file names, same
/// text. In particular the property metadata does not mention the mode. <c>Strict</c> is the exception since PR 4: it emits the
/// run-time check of the kind, and <c>DateTimeStrictGeneratedOutputTests</c> pins what it changes. A <c>Strict</c> key component is
/// the exception since PR 6 (<c>DateTimeStrictKeyComponentGeneratedOutputTests</c>).
/// </summary>
[Trait("Category", "Unit")]
public class DateTimeEnforcementGeneratedOutputTests
{
    private static readonly Regex Timestamp = new(@"^(\s*///)?\s*(<para>)?(// )?Generated( on)?: \d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} UTC(</para>)?\s*$", RegexOptions.Multiline);

    private static string Entity(string table, string property, string nested, string extracted) => $@"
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
        [Extracted(""Pk"", 0{extracted})] public DateTime Day {{ get; set; }}
        [Extracted(""Pk"", 1)] public string Marker {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"")] public string Sk {{ get; set; }} = string.Empty;
        [DynamoDbAttribute(""moment"", DateTimeKind = DateTimeKind.Utc{property})] public DateTime At {{ get; set; }}
        [DynamoDbAttribute(""created"", DateTimeKind = DateTimeKind.Utc, Format = ""yyyy-MM-dd""{property})] public DateTime Created {{ get; set; }}
        [DynamoDbAttribute(""plain""{property})] public DateTime Plain {{ get; set; }}
        [DynamoDbAttribute(""updated"", DateTimeKind = DateTimeKind.Local{property})] public DateTime? Updated {{ get; set; }}
        [DynamoDbAttribute(""dates"", DateTimeKind = DateTimeKind.Utc{property})] public List<DateTime> Dates {{ get; set; }} = new();
        [DynamoDbAttribute(""meta"", DateTimeKind = DateTimeKind.Utc{property})] public Dictionary<string, DateTime> Meta {{ get; set; }} = new();
        [TimeToLive] [DynamoDbAttribute(""ttl""{property})] public DateTime Ttl {{ get; set; }}
        [Encrypted] [DynamoDbAttribute(""secret""{property})] public DateTime Secret {{ get; set; }}
        [DynamoDbAttribute(""offset"")] public DateTimeOffset Offset {{ get; set; }}
        [DynamoDbMap] [DynamoDbAttribute(""inner"")] public Inner Inner {{ get; set; }} = new();
        [GsiPartitionKey(""by-start"")] [DynamoDbAttribute(""start"", DateTimeKind = DateTimeKind.Utc{property})] public DateTime Start {{ get; set; }}
    }}
    [DynamoDbEntity{nested}]
    public partial class Inner
    {{
        [DynamoDbAttribute(""moment"", DateTimeKind = DateTimeKind.Utc{property})] public DateTime At {{ get; set; }}
        [DynamoDbAttribute(""when"", Format = ""yyyy-MM-dd"")] public DateTime When {{ get; set; }}
    }}
}}";

    private static string Setting(string mode) => $", DateTimeEnforcement = DateTimeEnforcement.{mode}";

    [Fact]
    public void BaselineEntity_Generates_AndCompiles()
    {
        var baseline = Generate(Entity("", "", "", ""));
        baseline.Errors.Should().BeEmpty(string.Join("\n", baseline.Errors));
        baseline.Files.Keys.Should().Contain(k => k.Contains("Event"));
        baseline.Files.Values.Should().OnlyContain(text => !text.Contains("DateTimeEnforcement"));
    }

    [Theory]
    [InlineData("Lenient")]
    [InlineData("Declared")]
    public void SettingTheModeOnTheTable_DoesNotChangeTheGeneratedFiles(string mode) =>
        AssertSameAsBaseline(Entity(Setting(mode), "", "", ""));

    [Theory]
    [InlineData("Lenient")]
    [InlineData("Declared")]
    public void SettingTheModeOnEveryDateTimeProperty_DoesNotChangeTheGeneratedFiles(string mode) =>
        AssertSameAsBaseline(Entity("", Setting(mode), "", ""));

    [Theory]
    [InlineData("Lenient")]
    [InlineData("Declared")]
    public void SettingTheModeOnTheNestedEntity_DoesNotChangeTheGeneratedFiles(string mode) =>
        AssertSameAsBaseline(Entity("", "", $"(DateTimeEnforcement = DateTimeEnforcement.{mode})", ""));

    // Strict on a key component is not in this list: it emits the run-time check of the kind and needs a declared kind (DYNDB149), and
    // DateTimeStrictKeyComponentGeneratedOutputTests pins what it changes
    [Theory]
    [InlineData("Lenient")]
    [InlineData("Declared")]
    public void SettingTheModeOnTheExtractedKeyComponent_DoesNotChangeTheGeneratedFiles(string mode) =>
        AssertSameAsBaseline(Entity("", "", "", Setting(mode)));

    [Theory]
    [InlineData("Lenient")]
    [InlineData("Declared")]
    [InlineData("Strict")]
    public void SettingTheKindOfTheExtractedKeyComponent_DoesNotChangeTheGeneratedFiles(string kind) =>
        AssertSameAsBaseline(Entity("", "", "", $", DateTimeKind = DateTimeKind.{(kind == "Lenient" ? "Unspecified" : kind == "Declared" ? "Local" : "Utc")}"));

    [Fact]
    public void SettingEverythingAtOnceButStrictOnTheEntity_DoesNotChangeTheGeneratedFiles() =>
        AssertSameAsBaseline(Entity(Setting("Declared"), Setting("Declared"), "(DateTimeEnforcement = DateTimeEnforcement.Declared)", Setting("Declared") + ", DateTimeKind = DateTimeKind.Utc"));

    private static void AssertSameAsBaseline(string source)
    {
        var baseline = Generate(Entity("", "", "", ""));
        var variant = Generate(source);
        variant.Errors.Should().BeEmpty(string.Join("\n", variant.Errors));
        variant.Files.Keys.Should().BeEquivalentTo(baseline.Files.Keys);
        foreach (var (name, text) in baseline.Files)
        {
            variant.Files[name].Should().Be(text, $"generated file {name} must not depend on DateTimeEnforcement");
        }
        variant.Files.Values.Should().OnlyContain(text => !text.Contains("DateTimeEnforcement"));
    }

    private sealed record Result(Dictionary<string, string> Files, string[] Errors);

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
        var errors = diagnostics.Concat(output.GetDiagnostics())
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .Select(d => $"{d.Id}: {d.GetMessage()} at {d.Location.GetLineSpan().Path}:{d.Location.GetLineSpan().StartLinePosition.Line}")
            .ToArray();
        return new Result(files, errors);
    }
}
