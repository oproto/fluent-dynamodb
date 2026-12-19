using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Oproto.FluentDynamoDb.SourceGenerator.UnitTests.Generators;

/// <summary>
/// GitHub issue #330, PR 5: the property metadata that the expression translators read. <c>DateTimeEnforcement = Strict</c> is emitted
/// for a <c>Strict</c> property that is a <c>DateTime</c>, a <c>DateTime?</c>, a list of <c>DateTime</c> or a
/// <c>Dictionary&lt;string, DateTime&gt;</c>, and for nothing else. <c>Lenient</c> and <c>Declared</c> generate the same text as before.
/// </summary>
[Trait("Category", "Unit")]
public class DateTimeStrictMetadataGeneratedOutputTests
{
    private const string Line = "DateTimeEnforcement = global::Oproto.FluentDynamoDb.Attributes.DateTimeEnforcement.Strict,";
    private static readonly Regex Timestamp = new(@"^(\s*///)?\s*(<para>)?(// )?Generated( on)?: \d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} UTC(</para>)?\s*$", RegexOptions.Multiline);

    private static string Source(string tableMode, string innerMode = "") => $@"
using System;
using System.Collections.Generic;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{{
    [DynamoDbTable(""events""{tableMode})]
    public partial class Event
    {{
        [PartitionKey] [DynamoDbAttribute(""pk"")] public string Pk {{ get; set; }} = string.Empty;
        [SortKey] [DynamoDbAttribute(""sk"", DateTimeKind = DateTimeKind.Utc)] public DateTime Sk {{ get; set; }}
        [DynamoDbAttribute(""moment"", DateTimeKind = DateTimeKind.Utc)] public DateTime At {{ get; set; }}
        [DynamoDbAttribute(""maybe"", DateTimeKind = DateTimeKind.Local)] public DateTime? Maybe {{ get; set; }}
        [DynamoDbAttribute(""lenient_one"", DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.Lenient)] public DateTime LenientOne {{ get; set; }}
        [DynamoDbAttribute(""strict_one"", DateTimeKind = DateTimeKind.Utc, DateTimeEnforcement = DateTimeEnforcement.Strict)] public DateTime StrictOne {{ get; set; }}
        [DynamoDbAttribute(""dates"", DateTimeKind = DateTimeKind.Utc)] public List<DateTime> Dates {{ get; set; }} = new();
        [DynamoDbAttribute(""stream"", DateTimeKind = DateTimeKind.Utc)] public IEnumerable<DateTime> Stream {{ get; set; }} = new List<DateTime>();
        [DynamoDbAttribute(""meta"", DateTimeKind = DateTimeKind.Utc)] public Dictionary<string, DateTime> Meta {{ get; set; }} = new();
        [TimeToLive] [DynamoDbAttribute(""ttl"")] public DateTime Ttl {{ get; set; }}
        [DynamoDbAttribute(""offset"")] public DateTimeOffset Offset {{ get; set; }}
        [DynamoDbAttribute(""names"")] public List<string> Names {{ get; set; }} = new();
        [DynamoDbAttribute(""label"")] public string Label {{ get; set; }} = string.Empty;
        [DynamoDbMap] [DynamoDbAttribute(""inner"")] public Inner Inner {{ get; set; }} = new();
    }}
    [DynamoDbEntity{innerMode}]
    public partial class Inner
    {{
        [DynamoDbAttribute(""moment"", DateTimeKind = DateTimeKind.Utc)] public DateTime At {{ get; set; }}
    }}
    [DynamoDbProjection(typeof(Event))]
    public partial class EventSummary
    {{
        public string Pk {{ get; set; }} = string.Empty;
        public DateTime At {{ get; set; }}
        public string Label {{ get; set; }} = string.Empty;
    }}
}}";

    private const string Strict = ", DateTimeEnforcement = DateTimeEnforcement.Strict";

    /// <summary>The metadata initializer of each property of one generated file: the property name and the text of its initializer.</summary>
    private static Dictionary<string, string> Initializers(string file)
    {
        var markers = Regex.Matches(file, "PropertyName = \"(\\w+)\",");
        var result = new Dictionary<string, string>();
        for (var i = 0; i < markers.Count; i++)
        {
            var end = i + 1 < markers.Count ? markers[i + 1].Index : file.Length;
            result[markers[i].Groups[1].Value] = file.Substring(markers[i].Index, end - markers[i].Index);
        }
        return result;
    }

    [Fact]
    public void StrictEmitsTheModeForTheDateTimeShapedPropertiesOnly()
    {
        var files = Generate(Source(Strict));
        var properties = Initializers(files.Single(f => f.Key.EndsWith("/Event.g.cs", StringComparison.Ordinal)).Value);
        foreach (var name in new[] { "Sk", "At", "Maybe", "LenientOne", "StrictOne", "Dates", "Stream", "Meta", "Ttl" })
        {
            // LenientOne sets Lenient on the property itself: the property wins over the entity
            var expected = name != "LenientOne";
            properties[name].Contains(Line).Should().Be(expected, name);
        }
        foreach (var name in new[] { "Pk", "Offset", "Names", "Label", "Inner" })
        {
            properties[name].Should().NotContain(Line, $"{name} is not a DateTime, a list or a map of DateTime");
        }
        properties["At"].Should().Contain("DateTimeKind = DateTimeKind.Utc,");
        properties["Ttl"].Should().NotContain("DateTimeKind =", "a time-to-live property needs no declaration");
    }

    [Fact]
    public void APropertyThatSetsStrict_EmitsTheModeInALenientEntity_AndNothingElseDoes()
    {
        var files = Generate(Source(""));
        var properties = Initializers(files.Single(f => f.Key.EndsWith("/Event.g.cs", StringComparison.Ordinal)).Value);
        properties.Where(p => p.Value.Contains(Line)).Select(p => p.Key).Should().Equal("StrictOne");
    }

    [Theory]
    [InlineData("")]
    [InlineData(", DateTimeEnforcement = DateTimeEnforcement.Lenient")]
    [InlineData(", DateTimeEnforcement = DateTimeEnforcement.Declared")]
    public void LenientAndDeclared_EmitNoMode_ForAnyProperty(string mode)
    {
        // StrictOne is the one property that sets its own mode: remove it from the comparison by checking the other properties only
        var files = Generate(Source(mode));
        var properties = Initializers(files.Single(f => f.Key.EndsWith("/Event.g.cs", StringComparison.Ordinal)).Value);
        properties.Where(p => p.Key != "StrictOne").Should().OnlyContain(p => !p.Value.Contains("DateTimeEnforcement"));
    }

    [Fact]
    public void ANestedTypeEmitsItsOwnMode_NotTheOneOfItsParent()
    {
        var parentStrict = Generate(Source(Strict));
        Initializers(parentStrict.Single(f => f.Key.EndsWith("/Inner.g.cs", StringComparison.Ordinal)).Value)["At"].Should().NotContain(Line);
        var nestedStrict = Generate(Source("", "(DateTimeEnforcement = DateTimeEnforcement.Strict)"));
        Initializers(nestedStrict.Single(f => f.Key.EndsWith("/Inner.g.cs", StringComparison.Ordinal)).Value)["At"].Should().Contain(Line);
    }

    [Fact]
    public void AProjection_EmitsTheModeOfItsSourceProperty()
    {
        var files = Generate(Source(Strict));
        var summary = files.Single(f => f.Key.EndsWith("EventSummary.g.cs", StringComparison.Ordinal)).Value;
        var properties = Initializers(summary);
        properties["At"].Should().Contain(Line);
        properties["Pk"].Should().NotContain(Line);
        properties["Label"].Should().NotContain(Line);
        var lenient = Generate(Source(""));
        lenient.Single(f => f.Key.EndsWith("EventSummary.g.cs", StringComparison.Ordinal)).Value.Should().NotContain("DateTimeEnforcement =");
    }

    [Fact]
    public void AKeyComponent_IsNotDescribedAsStrictYet()
    {
        // The components of a computed key are checked where the key text is built, in a later change
        var source = @"
using System;
using Oproto.FluentDynamoDb.Attributes;
namespace TestNamespace
{
    [DynamoDbTable(""slots"", DateTimeEnforcement = DateTimeEnforcement.Strict)]
    public partial class Slot
    {
        [PartitionKey] [DynamoDbAttribute(""pk"")] [Computed(""Day"", ""Marker"", Separator = ""#"")] public string Pk { get; set; } = string.Empty;
        [Extracted(""Pk"", 0, DateTimeKind = DateTimeKind.Utc)] public DateTime Day { get; set; }
        [Extracted(""Pk"", 1)] public string Marker { get; set; } = string.Empty;
    }
}";
        var files = Generate(source);
        var mapper = files.Single(f => f.Key.EndsWith("/Slot.g.cs", StringComparison.Ordinal)).Value;
        mapper.Should().NotContain(Line, "no property of this entity is a mapped DateTime: the key component is checked where the key text is built");
    }

    private static Dictionary<string, string> Generate(string source)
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
        var errors = diagnostics.Concat(output.GetDiagnostics()).Where(d => d.Severity == DiagnosticSeverity.Error && d.Id != "DYNDB149").ToArray();
        errors.Should().BeEmpty(string.Join("\n", errors.Select(e => e.ToString())));
        // Roslyn builds the path of a generated tree with the separator of the operating system (a backslash on Windows): key by '/'
        return driverResult.GetRunResult().GeneratedTrees.ToDictionary(
            t => t.FilePath.Replace('\\', '/'),
            t => Timestamp.Replace(t.GetText().ToString(), "<TIMESTAMP>"));
    }
}
